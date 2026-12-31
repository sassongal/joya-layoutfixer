using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text;
using Accessibility;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

/// Caches facts about the focused window so the key hook can read them instantly.
/// Password detection uses MSAA (STATE_SYSTEM_PROTECTED), which Win32 edits, Chromium and Electron expose.
/// Fail-safe: when the probe cannot answer, the field counts as a password field for auto-fix (the manual hotkey still works).
internal sealed class ContextGuard : IDisposable
{
    /// Ordered by precedence: for one focus, a later probe can only raise the answer (Unknown → No → Yes).
    private enum Protection { Unknown, No, Yes }

    private sealed record ProcessSnapshot(string Name, bool Elevated, string Path = "");
    private sealed record PasswordSnapshot(int Sequence, Protection State);
    private readonly record struct ProbeRequest(int Sequence, IntPtr Hwnd, int IdObject, int IdChild, bool FromEvent, int Attempt);

    private static readonly bool SelfElevated = InspectProcess((uint)Environment.ProcessId).Elevated;
    private static readonly int[] RetryDelaysMs = [60, 150, 300, 600];

    /// Remote desktop and VM clients: clipboard redirection makes Ctrl+C / Ctrl+V timing unreliable there.
    private static readonly FrozenSet<string> RemoteHosts = new[]
    {
        "mstsc.exe", "msrdc.exe", "vmconnect.exe", "wfica32.exe", "CDViewer.exe", "vmware-vmx.exe", "vmware.exe",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> Browsers = new[]
    {
        "chrome.exe", "msedge.exe", "brave.exe", "opera.exe", "vivaldi.exe", "firefox.exe",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly Win32.WinEventProc _proc;
    private readonly BlockingCollection<ProbeRequest> _probes = new();
    private readonly Thread _probeThread;
    private readonly object _publishLock = new();
    private IntPtr _foregroundHook, _focusHook;
    private volatile ProcessSnapshot _process = new("", false);
    private volatile PasswordSnapshot _password = new(0, Protection.Unknown);
    private volatile FrozenSet<string> _excluded = FrozenSet<string>.Empty;
    private volatile FrozenSet<string> _careful = FrozenSet<string>.Empty;
    private readonly ConcurrentDictionary<string, byte> _seen = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _eventsBroken;
    private volatile bool _fullScreenGame;
    private volatile FrozenSet<string> _games = FrozenSet<string>.Empty; // full paths; filled by the probe thread
    private long _gamesReadAt = long.MinValue / 2; // probe thread only
    private int _focusSequence;
    private int _addressBarAt = -1; // the focus sequence for which the address bar had the focus
    private int _probeCount, _unknownAnswers, _unknownFields;
    private (IntPtr Hwnd, int IdObject, int IdChild) _focusedElement; // UI thread only
    private uint _processId; // UI thread only: whose facts _process holds

    public ContextGuard()
    {
        _proc = OnWinEvent;
        _probeThread = new Thread(ProbeLoop) { IsBackground = true, Name = "LayoutFixer focus probe" };
        _probeThread.SetApartmentState(ApartmentState.STA);
    }

    /// Raised on the UI thread when focus or the foreground window changes.
    public event Action? FocusChanged;

    /// Changes on every focus and foreground event. A job compares it before typing to make sure the target did not change.
    public int FocusSequence => Volatile.Read(ref _focusSequence);

    /// The focused field is known to be a password field.
    public bool IsPassword => CurrentProtection == Protection.Yes;

    public bool IsElevated => _process.Elevated;

    /// An excluded app, or a full-screen Direct3D app (a game) in front.
    public bool IsExcluded
    {
        get
        {
            if (_fullScreenGame) return true;
            string name = _process.Name;
            return name.Length > 0 && _excluded.Contains(name);
        }
    }

    /// A terminal or code editor: see <see cref="LayoutFixer.Core.TypingContext.Careful"/>.
    public bool IsCareful => _careful.Contains(_process.Name);

    /// The app in front (our own windows do not count) and every app seen in front since the start.
    public string AppName => _process.Name;
    public ICollection<string> SeenApps => _seen.Keys;

    /// Shell reports an exclusive full-screen Direct3D app (QUNS_RUNNING_D3D_FULL_SCREEN), read at each focus and
    /// foreground event. A game in a borderless window does not report itself, so a program that Windows lists as a game counts
    /// too while it covers the whole screen.
    public bool IsFullScreenGame => _fullScreenGame;

    /// The focused field is the address bar of a browser, which completes a word while it is typed.
    public bool IsAddressBar => Volatile.Read(ref _addressBarAt) == Volatile.Read(ref _focusSequence);

    /// The foreground app is a remote desktop or VM client: the manual hotkey never uses the clipboard there.
    public bool IsRemoteHost => RemoteHosts.Contains(_process.Name);

    /// Games get nothing at all, not even the manual hotkey.
    public bool ManualAllowed => !IsElevated && !IsPassword && !_fullScreenGame;

    /// The probe answered "not a password field" for the current focus. Only then may typing teach LearnedWords
    /// (which is saved to settings.json).
    public bool IsConfirmedNotPassword => !_eventsBroken && CurrentProtection == Protection.No;

    /// Also off while we cannot tell whether the field is a password field.
    public bool AutoFixAllowed => ManualAllowed && IsConfirmedNotPassword && !IsExcluded;

    /// Everything else allows auto-fix; the answer about the field is still on its way.
    public bool IsWaiting => ManualAllowed && !_eventsBroken && CurrentProtection == Protection.Unknown && !IsExcluded;

    private Protection CurrentProtection
    {
        get
        {
            var snapshot = _password;
            return snapshot.Sequence == Volatile.Read(ref _focusSequence) ? snapshot.State : Protection.Unknown;
        }
    }

    /// Why auto-fix is off right now, for the tray tooltip; null while it works.
    public string? OffReason =>
        IsElevated ? UiText.T("חלון שרץ כמנהל", "a window running as administrator")
        : _fullScreenGame ? UiText.T("משחק במסך מלא", "a full-screen game")
        : IsExcluded ? UiText.T($"{_process.Name} ברשימת ההחרגות", $"{_process.Name} is switched off")
        : IsPassword ? UiText.T("שדה סיסמה", "a password field")
        : IsConfirmedNotPassword ? null : UiText.T("לא ברור אם זה שדה סיסמה", "this may be a password field");

    /// Process names, with or without ".exe" or a folder. Safe to call from any thread.
    public void SetExcluded(IEnumerable<string>? names) => _excluded = Normalize(names);

    /// Like <see cref="SetExcluded"/>. Exclusion wins when an app is in both lists.
    public void SetCareful(IEnumerable<string>? names) => _careful = Normalize(names);

    private static FrozenSet<string> Normalize(IEnumerable<string>? names)
    {
        var normalized = new List<string>();
        foreach (var raw in names ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string name = Path.GetFileName(raw.Trim());
            if (name.Length == 0) continue;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
            normalized.Add(name);
        }
        return normalized.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// Must run on the UI thread (out-of-context WinEvents are delivered through its message loop).
    public void Install()
    {
        _probeThread.Start();
        uint flags = Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS;
        _foregroundHook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, flags);
        _focusHook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_FOCUS, Win32.EVENT_OBJECT_FOCUS, IntPtr.Zero, _proc, 0, 0, flags);
        if (_foregroundHook == IntPtr.Zero || _focusHook == IntPtr.Zero)
        {
            _eventsBroken = true;
            Log.Warn($"focus event hooks failed (foreground={_foregroundHook != IntPtr.Zero}, focus={_focusHook != IntPtr.Zero}); auto-fix off until an event arrives");
        }

        var foreground = Win32.GetForegroundWindow();
        Win32.GetWindowThreadProcessId(foreground, out uint pid);
        int sequence = Interlocked.Increment(ref _focusSequence);
        UpdateProcess(pid);
        UpdateFullScreen();
        RequestProbe(new ProbeRequest(sequence, foreground, 0, 0, FromEvent: false, Attempt: 0));
    }

    public void Dispose()
    {
        if (_foregroundHook != IntPtr.Zero) Win32.UnhookWinEvent(_foregroundHook);
        if (_focusHook != IntPtr.Zero) Win32.UnhookWinEvent(_focusHook);
        _foregroundHook = _focusHook = IntPtr.Zero;
        _probes.CompleteAdding(); // the probe thread is a background thread; it may be stuck in a hung app, so no join
        Log.Info($"password probes: {Volatile.Read(ref _probeCount)}, unknown answers: {Volatile.Read(ref _unknownAnswers)}, " +
            $"focus changes left unknown: {Volatile.Read(ref _unknownFields)}");
    }

    // ---- UI thread ----

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            if (hwnd == IntPtr.Zero) return;
            Win32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)Environment.ProcessId) return;

            // Programs in the background move their own focus too (pages, Electron apps). The user's field did not change, so
            // the word being typed must survive; asking about the real field again keeps password detection safe.
            if (eventType == Win32.EVENT_OBJECT_FOCUS && !BelongsToForeground(hwnd, pid))
            {
                if (_backgroundFocus++ % 100 == 0) Log.Info($"focus events from background windows ignored so far: {_backgroundFocus}");
                RequestProbe(new ProbeRequest(Volatile.Read(ref _focusSequence), hwnd, 0, 0, FromEvent: false, Attempt: RetryDelaysMs.Length));
                return;
            }

            // Browsers announce focus again for the field that already has it (suggestions, re-rendering). Nothing moved,
            // so the word being typed must not be forgotten.
            if (eventType == Win32.EVENT_OBJECT_FOCUS && _focusedElement == (hwnd, idObject, idChild)
                && CurrentProtection != Protection.Unknown) return;
            _focusedElement = eventType == Win32.EVENT_OBJECT_FOCUS ? (hwnd, idObject, idChild) : default;

            int sequence = Interlocked.Increment(ref _focusSequence);
            if (_focusHook != IntPtr.Zero) _eventsBroken = false; // foreground events alone do not report field changes
            bool foreground = eventType == Win32.EVENT_SYSTEM_FOREGROUND;
            if (foreground) UpdateProcess(pid);
            UpdateFullScreen();
            FocusChanged?.Invoke();
            RequestProbe(new ProbeRequest(sequence, hwnd, idObject, idChild, FromEvent: !foreground, Attempt: 0));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "win event");
        }
    }

    private int _backgroundFocus; // UI thread only

    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    /// Same process, or a window hosted in or owned by the foreground one (Store apps live in another process's frame).
    private static bool BelongsToForeground(IntPtr hwnd, uint pid)
    {
        const uint root = 2, rootOwner = 3;
        var foreground = Win32.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return true;
        Win32.GetWindowThreadProcessId(foreground, out uint foregroundPid);
        return pid == foregroundPid || GetAncestor(hwnd, root) == foreground || GetAncestor(hwnd, rootOwner) == foreground;
    }

    private delegate bool EnumWindowProc(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowProc callback, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    /// The process owns the foreground window or a window inside it (Store apps, embedded browser views). Old console
    /// windows name another process than the one that draws them, so there everything counts.
    private static bool IsPartOfForeground(uint pid)
    {
        var foreground = Win32.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        Win32.GetWindowThreadProcessId(foreground, out uint owner);
        if (owner == pid) return true;
        var type = new StringBuilder(64);
        GetClassName(foreground, type, type.Capacity);
        if (type.ToString() == "ConsoleWindowClass") return true;
        bool found = false;
        EnumWindowProc check = (child, _) =>
        {
            Win32.GetWindowThreadProcessId(child, out uint childPid);
            found = childPid == pid;
            return !found;
        };
        EnumChildWindows(foreground, check, IntPtr.Zero);
        GC.KeepAlive(check);
        return found;
    }

    /// Called every second on the UI thread. Focus events can be missed or arrive out of order, and a page may need
    /// longer than our retries to say what is focused. Without this, auto-fix stayed off until the next focus change.
    public void Recheck()
    {
        var foreground = Win32.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return;
        Win32.GetWindowThreadProcessId(foreground, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return;
        bool moved = pid != _processId;
        if (moved)
        {
            Interlocked.Increment(ref _focusSequence);
            _focusedElement = default;
            UpdateProcess(pid);
            FocusChanged?.Invoke();
        }
        UpdateFullScreen();
        if (moved || CurrentProtection == Protection.Unknown)
            RequestProbe(new ProbeRequest(Volatile.Read(ref _focusSequence), foreground, 0, 0, FromEvent: false, Attempt: moved ? 0 : RetryDelaysMs.Length));
    }

    /// True when our input cannot reach windows of <paramref name="pid"/> (UIPI: it runs elevated and we do not,
    /// or it cannot be inspected). Takes a few microseconds; meant for rare paths.
    public static bool CannotInjectInto(uint pid) =>
        pid != (uint)Environment.ProcessId && !SelfElevated && InspectProcess(pid).Elevated;

    private void UpdateProcess(uint pid)
    {
        _processId = pid;
        var (path, elevated) = InspectProcess(pid);
        string name = Path.GetFileName(path);
        _process = new ProcessSnapshot(name, elevated && !SelfElevated, path);
        if (name.Length > 0) _seen.TryAdd(name, 0);
    }

    private void UpdateFullScreen()
    {
        bool game;
        try
        {
            game = Win32.SHQueryUserNotificationState(out int state) == 0 && state == Win32.QUNS_RUNNING_D3D_FULL_SCREEN
                || _games.Contains(_process.Path) && CoversScreen(Win32.GetForegroundWindow());
        }
        catch (Exception)
        {
            game = false; // shell not available (no Explorer): nothing to tell
        }
        if (game != _fullScreenGame) Log.Info(game ? "full-screen game in front: LayoutFixer is off" : "full-screen game left");
        _fullScreenGame = game;
    }

    private void RequestProbe(ProbeRequest request)
    {
        try
        {
            if (!_probes.IsAddingCompleted) _probes.TryAdd(request);
        }
        catch (InvalidOperationException)
        {
            // shutting down
        }
    }

    // ---- probe thread ----

    private void ProbeLoop()
    {
        foreach (var request in _probes.GetConsumingEnumerable())
        {
            try
            {
                if (Environment.TickCount64 - _gamesReadAt > 60_000)
                {
                    _gamesReadAt = Environment.TickCount64;
                    _games = ReadGames();
                }
                if (request.Sequence != Volatile.Read(ref _focusSequence)) continue; // focus moved on: skip
                var result = request.FromEvent
                    ? ProbeEvent(request.Hwnd, request.IdObject, request.IdChild)
                    : ProbeFocusedWindow();
                if (result == Protection.Unknown) result = ProbeUiAutomation(lastTry: request.Attempt >= RetryDelaysMs.Length);
                Interlocked.Increment(ref _probeCount);
                if (result == Protection.Unknown) Interlocked.Increment(ref _unknownAnswers);
                Publish(request.Sequence, result);
                if (Browsers.Contains(_process.Name) && UiAutomation.FocusIsAddressBar()) Volatile.Write(ref _addressBarAt, request.Sequence);

                if (request.Attempt < RetryDelaysMs.Length)
                {
                    var retry = request with { Attempt = request.Attempt + 1 };
                    Task.Delay(RetryDelaysMs[request.Attempt]).ContinueWith(_ => RequestProbe(retry), TaskScheduler.Default);
                }
                else if (CurrentProtection == Protection.Unknown && request.Sequence == Volatile.Read(ref _focusSequence))
                {
                    Interlocked.Increment(ref _unknownFields); // Recheck keeps asking; the tray tooltip and log say it is paused
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "password probe");
            }
        }
    }

    /// Publishes atomically with its sequence: a result for an older focus never overwrites the current one.
    private void Publish(int sequence, Protection result)
    {
        lock (_publishLock)
        {
            if (sequence != Volatile.Read(ref _focusSequence)) return;
            var current = _password;
            var merged = current.Sequence == sequence && current.State > result ? current.State : result;
            _password = new PasswordSnapshot(sequence, merged);
        }
    }

    private static Protection ProbeUiAutomation(bool lastTry)
    {
        try
        {
            return UiAutomation.FocusIsPassword(acceptAnyElement: lastTry, IsPartOfForeground) switch
            {
                true => Protection.Yes,
                false => Protection.No,
                null => Protection.Unknown,
            };
        }
        catch (Exception)
        {
            return Protection.Unknown;
        }
    }

    private static Protection ProbeEvent(IntPtr hwnd, int idObject, int idChild)
    {
        IAccessible? accessible = null;
        try
        {
            if (Win32.AccessibleObjectFromEvent(hwnd, idObject, idChild, out accessible, out var child) != 0 || accessible is null)
                return Protection.Unknown;
            return StateOf(accessible.get_accState(child));
        }
        catch (Exception)
        {
            return Protection.Unknown;
        }
        finally
        {
            Release(accessible);
        }
    }

    /// For a foreground change: the focused window of the foreground thread, and its focused child if it reports one.
    private static Protection ProbeFocusedWindow()
    {
        IAccessible? accessible = null;
        object? focus = null;
        try
        {
            var info = new Win32.GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<Win32.GUITHREADINFO>() };
            if (!Win32.GetGUIThreadInfo(0, ref info) || info.hwndFocus == IntPtr.Zero) return Protection.Unknown;
            var iid = Win32.IID_IAccessible;
            if (Win32.AccessibleObjectFromWindow(info.hwndFocus, Win32.OBJID_CLIENT, ref iid, out accessible) != 0 || accessible is null)
                return Protection.Unknown;
            focus = accessible.accFocus;
            return focus switch
            {
                IAccessible child => StateOf(child.get_accState(Win32.CHILDID_SELF)),
                int childId => StateOf(accessible.get_accState(childId)),
                // VT_EMPTY: the window does not say what has focus inside it. Browser and Electron render windows
                // answer this way, and their own state says nothing about the focused field.
                _ => Protection.Unknown,
            };
        }
        catch (Exception)
        {
            return Protection.Unknown;
        }
        finally
        {
            Release(focus);
            Release(accessible);
        }
    }

    private static Protection StateOf(object? state) => state is int value
        ? (value & Win32.STATE_SYSTEM_PROTECTED) != 0 ? Protection.Yes : Protection.No
        : Protection.Unknown;

    private static void Release(object? comObject)
    {
        try
        {
            if (comObject is not null && Marshal.IsComObject(comObject)) Marshal.ReleaseComObject(comObject);
        }
        catch (Exception)
        {
            // already released or not releasable
        }
    }

    /// Process file name and whether it runs elevated. Unreadable processes count as elevated (we cannot type into them).
    /// The programs that Windows itself recognised as games (its Game Bar keeps this list).
    private static FrozenSet<string> ReadGames()
    {
        var games = new List<string>();
        try
        {
            using var list = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            foreach (string id in list?.GetSubKeyNames() ?? [])
            {
                using var game = list!.OpenSubKey(id);
                if (game?.GetValue("MatchedExeFullPath") is string path) games.Add(path);
            }
        }
        catch (Exception ex) { Log.Error(ex, "list of games"); }
        return games.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// Covers its whole monitor, the taskbar too. A maximised window does not.
    private static bool CoversScreen(IntPtr window) =>
        Win32.GetWindowRect(window, out var area) && Screen.FromHandle(window).Bounds is var screen
        && area.left <= screen.Left && area.top <= screen.Top && area.right >= screen.Right && area.bottom >= screen.Bottom;

    private static (string Path, bool Elevated) InspectProcess(uint pid)
    {
        IntPtr process = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == IntPtr.Zero) return ("", true);
        try
        {
            var buffer = new StringBuilder(1024);
            int size = buffer.Capacity;
            string path = Win32.QueryFullProcessImageName(process, 0, buffer, ref size) ? buffer.ToString() : "";
            bool elevated = true;
            if (Win32.OpenProcessToken(process, Win32.TOKEN_QUERY, out var token))
            {
                try { elevated = Win32.GetTokenInformation(token, Win32.TokenElevation, out int value, 4, out _) && value != 0; }
                finally { Win32.CloseHandle(token); }
            }
            return (path, elevated);
        }
        finally
        {
            Win32.CloseHandle(process);
        }
    }
}
