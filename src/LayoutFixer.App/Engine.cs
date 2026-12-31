using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

/// Wires the hooks to TypingSession and executes its commands on a background STA worker.
///
/// Threads: the hook thread (UI) decides and must stay fast; the worker types. Every job that types is announced to
/// the <see cref="CorrectionGate{TKey}"/> on the hook thread (Begin) before it is posted, and ends it exactly once in a
/// finally, so the user's keys typed meanwhile are held and replayed in order. Before every injection step the job checks
/// that focus did not move, nothing was clicked and the field is still allowed; otherwise it stops and resets the session.
///
/// Releases (hard cap, a click while keys are held, shutdown) send the held keys as our own input in one SendInput,
/// followed by an end marker; until the hook reaches that marker new keys keep queuing, so nothing overtakes them.
internal sealed class Engine : IDisposable
{
    private const long LateLimitMs = 200;   // spec 8: if the worker is late, send the key unfixed
    private const int PasteSettleMs = 50;   // after Ctrl+V, before the user's held keys are let through
    private const int RestoreDelayMs = 400; // after Ctrl+V, before the user's clipboard is put back
    private const int RestoreRetryMs = 500; // a restore that could not open the clipboard is tried again
    private const int RestoreAttempts = 4;
    private const int CopyWaitMs = 150;     // how long Ctrl+C may take to change the clipboard
    private const int HardCapMs = 2000;     // a worker without progress this long is bypassed: typing never freezes
    private const int WatchdogPeriodMs = 250;

    private enum SelResult { NoSelection, Converted, Failed }

    /// A posted job. Its blocked key (auto-fix only) belongs either to the job, once it starts typing, or to a forced
    /// release, never to both, so the key is delivered at most once.
    private sealed class InFlight(int token, RawKey? blocked)
    {
        private int _owner; // 0 nobody, 1 the job, 2 the forced release

        public int Token { get; } = token;
        public RawKey? Blocked { get; } = blocked;

        public bool ClaimForJob() => Interlocked.CompareExchange(ref _owner, 1, 0) != 2;
        public bool ClaimForRelease() => Interlocked.CompareExchange(ref _owner, 2, 0) == 0;
    }

    /// What a job compares before every injection step, all taken on the hook thread when it decided: the focus and
    /// click counters, the foreground and focus windows (these also catch focus moving to our own process, which the
    /// focus events skip, and a change whose event has not arrived yet), and its gate token.
    private readonly record struct Target(int Focus, int Clicks, IntPtr Foreground, IntPtr FocusWindow, InFlight Job);

    /// A held user key with the modifiers the user physically held when typing it.
    private readonly record struct HeldInput(RawKey Key, int Mods);

    /// The user's clipboard, owed back. Expected: the clipboard sequence our last change left (the restore is skipped
    /// if it changed since). Writer: a write of ours that had not finished; its own resulting sequence is used once it
    /// finishes. LateCopyFrom: after a Ctrl+C that seemed to copy nothing, restore only if the clipboard changed from it.
    private sealed record PendingRestore(ClipboardBackup Backup, uint Expected, ClipboardCall<bool>? Writer = null,
        uint? LateCopyFrom = null, int AttemptsLeft = RestoreAttempts);

    /// Modifiers and time of replayed key number <paramref name="Index"/>; the index travels in dwExtraInfo.
    private sealed record ReplayInfo(int Index, int Mods, long Time);

    private readonly Settings _settings;
    private readonly SettingsStore _store;
    private readonly LayoutMap _map;
    private readonly Lexicon _en, _he;
    private readonly WordModel _enModel, _heModel;
    private readonly IntPtr _hklEn, _hklHe;
    private readonly Detector _detector;
    private readonly TypingSession _session;
    private readonly ContextGuard _guard;
    private readonly KeyboardHook _keyboard;
    private readonly MouseHook _mouse;
    private readonly CorrectionGate<HeldInput> _gate;
    private readonly Func<int> _physicalMods;
    private readonly BlockingCollection<Action> _jobs = new();
    private readonly Thread _worker;
    private readonly List<InFlight> _inFlight = new(); // also the lock that makes Begin + register atomic against a forced release
    private readonly System.Threading.Timer _watchdog;
    private int _watchdogBusy;

    private volatile int _physMods;  // ModifierMask bits the user holds, from the hook stream (hook thread writes)
    private int _replaysSeen;        // replayed keys the hook has finished processing
    private int _clicks;             // mouse button presses
    private readonly ReplayInfo?[] _replayInfo = new ReplayInfo?[256]; // by replay index & 0xFF
    private int _replayIndex;
    private volatile bool _workerStuck; // a hard-cap release abandoned a job; cleared when the worker finishes any job
    private int _hardCapsWithoutMarker;  // hard-cap releases since the hook last saw an end marker
    private volatile bool _markersLost;  // releases finish without waiting for their end marker
    private int _loggedMarkersLost;

    // hook thread only
    private int _slowDecisions;
    private long _lastSlowLog = long.MinValue;

    // worker thread only (and Dispose after the worker stopped)
    private PendingRestore? _pendingRestore;
    private readonly HintBubble _hint = new();

    private bool _disposed;

    public Engine(Settings settings, SettingsStore store, LayoutMap map, IntPtr hklEn, IntPtr hklHe, Lexicon en, Lexicon he,
        WordModel enModel, WordModel heModel)
    {
        _enModel = enModel;
        _heModel = heModel;
        _settings = settings;
        _store = store;
        _map = map;
        _en = en;
        _he = he;
        _hklEn = hklEn;
        _hklHe = hklHe;
        _detector = new Detector(map, en, he, settings.Learned, settings.AutoFixMargin, enModel, heModel);
        settings.ConfigureDetector(_detector);
        _session = new TypingSession(map, _detector, settings.Learned)
        {
            Hotkey = settings.Hotkey,
            DoubleShiftMaxGapMs = settings.DoubleShiftMaxGapMs,
        };
        _physicalMods = () => _physMods;
        _gate = new CorrectionGate<HeldInput>(ReplayHeld, batch => SendRelease(batch, click: null),
            () => Volatile.Read(ref _replaysSeen), HardCapMs, onError: ex => Log.Error(ex, "held keys"));
        _watchdog = new System.Threading.Timer(_ => CheckStuckWorker(), null, Timeout.Infinite, Timeout.Infinite);
        _guard = new ContextGuard();
        _guard.SetExcluded(settings.ExcludedProcesses);
        _guard.SetCareful(settings.CarefulProcesses);
        _guard.FocusChanged += _session.Reset;
        _guard.FocusChanged += _hint.Hide;
        _keyboard = new KeyboardHook(OnKey);
        _mouse = new MouseHook(OnMouseDown);
        settings.Learned.Changed += SaveSettings;
        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "LayoutFixer worker" };
        _worker.SetApartmentState(ApartmentState.STA);
    }

    public uint KeyboardEventTick => _keyboard.LastEventTick;
    public uint MouseEventTick => _mouse.LastEventTick;

    /// True once <see cref="Start"/> installed the hooks.
    public bool Started { get; private set; }

    /// Low-level hooks get no input while an elevated window is in front, so the watchdog must not count that as a dead hook.
    public bool ForegroundElevated => _guard.IsElevated;

    public string? OffReason => PausedUntil is { } until ? UiText.T("בהפסקה עד ", "paused until ") + until.ToString("HH:mm") : _guard.OffReason;

    public bool IsCareful => _guard.IsCareful;
    public string AppName => _guard.AppName;
    public ICollection<string> SeenApps => _guard.SeenApps;
    public LayoutFixer.Core.Activity Activity { get; } = new();
    public LayoutMap Map => _map;
    public Detector Detector => _detector;

    private long _pausedUntilTicks; // 0: not paused

    /// Set by the user from the menu or the window; any thread.
    public DateTime? PausedUntil
    {
        get => Volatile.Read(ref _pausedUntilTicks) is var ticks && ticks > DateTime.Now.Ticks ? new DateTime(ticks) : null;
        set => Volatile.Write(ref _pausedUntilTicks, value?.Ticks ?? 0);
    }

    /// See <see cref="ContextGuard.Recheck"/>. UI thread.
    public void RecheckContext() => _guard.Recheck();

    /// Call on the UI thread once its message loop runs: the hooks then get answers at once (input everywhere waits
    /// on a hook thread that is not pumping).
    public void Start()
    {
        WarmUp();
        _worker.Start();
        _hint.Start();
        _watchdog.Change(WatchdogPeriodMs, WatchdogPeriodMs);
        _keyboard.Install();
        _mouse.Install();
        _guard.Install();
        Started = true;
    }

    /// Saves the settings on the worker. Edits the user made to the file on disk are kept, and applied live.
    public void SaveSettings() => Post(SaveSettingsNow);

    private void SaveSettingsNow()
    {
        switch (_store.Save(_settings))
        {
            case SaveResult.SavedWithEdits:
                ApplySettingsFileEdits();
                break;
            case SaveResult.SkippedInvalidEdit:
                Log.Warn("settings not saved: the settings file was edited and does not parse; the next change saves once it does");
                break;
            case SaveResult.SkippedUnreadable:
                Log.Warn("settings not saved: the settings file could not be read");
                break;
            case SaveResult.SkippedLoadFailed:
                Log.Warn("settings not saved: the settings file could not be read at startup, so it is left alone until a restart");
                break;
        }
    }

    /// Worker thread, after a save picked up edits made on disk. Exclusions and detector knobs apply at once (the hook
    /// thread reads each knob atomically; a decision in flight may mix old and new values, which is harmless).
    private void ApplySettingsFileEdits()
    {
        ApplyKnobs();
        Log.Info("edits made to the settings file were applied");
    }

    /// Applies what the settings window changed, and saves.
    public void ApplySettings() => Post(() =>
    {
        ApplyKnobs();
        SaveSettingsNow();
    });

    private void ApplyKnobs()
    {
        _guard.SetExcluded(_settings.ExcludedProcesses);
        _guard.SetCareful(_settings.CarefulProcesses);
        _settings.ConfigureDetector(_detector);
        _session.Hotkey = _settings.Hotkey;
        _session.DoubleShiftMaxGapMs = _settings.DoubleShiftMaxGapMs;
    }

    /// Called by the watchdog for the hooks that look dead. A hook that fails to reinstall keeps its old handle and is
    /// retried on the next tick.
    public void ReinstallHooks(bool keyboard, bool mouse)
    {
        if (keyboard)
        {
            try
            {
                _keyboard.Reinstall();
                Log.Warn("keyboard hook reinstalled");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "keyboard hook reinstall");
            }
        }
        if (!mouse) return;
        try
        {
            _mouse.Reinstall();
            Log.Warn("mouse hook reinstalled");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "mouse hook reinstall");
        }
    }

    /// Runs <paramref name="job"/> on the worker. False when shutting down (the job will not run).
    public bool Post(Action job)
    {
        try
        {
            if (_jobs.IsAddingCompleted) return false;
            _jobs.Add(job);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false; // shutting down
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _keyboard.Dispose();
        _mouse.Dispose();
        _hint.Dispose();
        _guard.Dispose();
        _watchdog.Dispose();
        _jobs.CompleteAdding();
        if (_worker.IsAlive) _worker.Join(1000);
        // Known and accepted (review round 3, minor 7, not fixed): if the worker is still inside a job here (it did not
        // finish within the join), the held keys below can interleave with what that job still types, and a pending
        // clipboard restore is skipped. Fixing it needs a cancellable worker; at exit the cost is a few stray keys.
        _gate.Drain(batch => SendRelease(batch, click: null, endMarker: false)); // the hooks are gone: no end marker
        if (!_worker.IsAlive) FlushPendingRestore(); // the UI thread is STA
        Log.Flush();
    }

    /// Timer thread (not the hook, not the worker): the idle case of the hard cap, when no key arrives to release inline.
    private void CheckStuckWorker()
    {
        if (Interlocked.Exchange(ref _watchdogBusy, 1) == 1) return;
        try
        {
            _gate.ReleaseIfPastHardCap();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "stuck worker release");
        }
        finally
        {
            Volatile.Write(ref _watchdogBusy, 0);
        }
    }

    /// Any thread; the gate calls it outside its lock. Sends, in one SendInput as our own input: the blocked keys of the
    /// jobs this release made stale (in Begin order; those jobs never typed), the held keys, optionally the click that
    /// caused the release, and the end marker. Our own input does not reach the session, so it is reset. Returns false
    /// when Windows refused the batch; then the end marker never arrives, so the release is finished here.
    private bool SendRelease(ReleaseBatch<HeldInput> batch, MouseDown? click, bool endMarker = true)
    {
        var keys = new List<RawKey>(batch.Keys.Count + 2);
        int blockedKeys = 0;
        lock (_inFlight)
        {
            for (int i = 0; i < _inFlight.Count;)
            {
                var job = _inFlight[i];
                if (_gate.IsCurrent(job.Token))
                {
                    i++;
                    continue; // scheduled after this release
                }
                if (job.Blocked is { } key && job.ClaimForRelease())
                {
                    keys.Add(key);
                    blockedKeys++;
                }
                _inFlight.RemoveAt(i);
            }
        }
        _session.Reset();
        foreach (var item in batch.Keys) keys.Add(item.Key.Key);

        if (batch.HardCap && batch.AbandonedCorrections)
        {
            // Until the worker finishes a job, nothing new is scheduled. The no-op job makes sure one finishes.
            _workerStuck = true;
            Post(() => { });
        }
        if (batch.HardCap)
        {
            Log.Warn($"hard cap: released {batch.Keys.Count} held keys and {blockedKeys} blocked keys" +
                (batch.AbandonedCorrections ? "; the worker is treated as stuck" : ""));
            NoteHardCapWithoutMarker();
        }

        bool sent = InputSender.Release(keys, click, endMarker ? batch.Id : null);
        if (!sent)
        {
            Log.Warn($"release of {keys.Count} keys was refused by Windows (elevated window?); they are lost");
            if (endMarker) _gate.FinishRelease(batch.Id);
        }
        else if (endMarker && _markersLost)
        {
            // The marker is still sent (seeing it again ends this mode), but the release does not wait for it.
            _gate.FinishRelease(batch.Id);
        }
        return sent;
    }

    /// Two hard-cap releases with no end marker seen in between mean something (another hook, a remote session)
    /// swallows our markers, so every release would wait for the hard cap. Until a marker is seen again, releases
    /// finish as soon as their SendInput succeeded; keys already on their way to the hook may then overtake them.
    private void NoteHardCapWithoutMarker()
    {
        if (Interlocked.Increment(ref _hardCapsWithoutMarker) < 2 || _markersLost) return;
        _markersLost = true;
        if (Interlocked.Exchange(ref _loggedMarkersLost, 1) == 0)
            Log.Warn("release end markers are not reaching the hook; releases no longer wait for them until one arrives");
    }

    private void Unregister(InFlight job)
    {
        lock (_inFlight) _inFlight.Remove(job);
    }

    private void WorkerLoop()
    {
        foreach (var job in _jobs.GetConsumingEnumerable())
        {
            try { job(); }
            catch (Exception ex) { Log.Error(ex, "worker job"); }
            finally { _workerStuck = false; } // the worker is alive
        }
    }

    /// Runs the detector and a throwaway session on a few synthetic words, so the first real key does not pay for JIT.
    /// Uses its own LearnedWords: nothing is learned or saved.
    private void WarmUp()
    {
        try
        {
            long started = Stopwatch.GetTimestamp();
            var learned = new LearnedWords();
            var detector = new Detector(_map, _en, _he, learned, _settings.AutoFixMargin, _enModel, _heModel);
            _settings.ConfigureDetector(detector);
            var session = new TypingSession(_map, detector, learned);
            long time = 0;
            foreach (var lang in new[] { Lang.En, Lang.He })
            {
                var context = new TypingContext(lang, AutoFixAllowed: true, MidWordEnabled: true);
                foreach (var word in new[] { "hello", "akuo", "capv", "world", "tbh" })
                {
                    var keys = _map.ToKeys(word, Lang.En);
                    detector.Evaluate(keys, lang);
                    detector.EvaluatePrefix(keys, lang);
                    foreach (var key in keys)
                    {
                        session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, time += 40), context);
                        session.OnKey(new KeyInput(key.Vk, false, key.Shift, false, false, false, time += 40), context);
                    }
                    session.OnKey(new KeyInput(Vk.Space, true, false, false, false, false, time += 40), context);
                    session.OnKey(new KeyInput(Vk.Space, false, false, false, false, false, time += 40), context);
                }
                session.BuildManualCommand(time += 5000);
                session.Reset();
            }
            string sample = _map.Render(_map.ToKeys("akuo", Lang.En), Lang.He);
            _map.ConvertText(sample, TextLanguage.Guess(sample), Lang.En);
            Log.Info($"warm-up took {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "warm-up");
        }
    }

    // ---- hook thread: must stay fast ----

    /// Keys typed before a click belong to the field they were typed into. While keys are held, the press is blocked
    /// and sent again right after them (one SendInput); the jobs in flight go stale and type nothing. The button-up
    /// passes normally. When the press cannot be re-injected safely (swapped buttons, a target we cannot inject into),
    /// it passes and the released keys follow it.
    private bool OnMouseDown(MouseDown down)
    {
        Interlocked.Increment(ref _clicks);
        _session.Reset();
        _hint.Hide();
        if (!_gate.IsHolding) return false;
        bool reinject = InputSender.CanReinject(down) && !TargetRefusesInput(down);
        bool sent = false;
        int released = _gate.ForceRelease(batch => sent = SendRelease(batch, reinject ? down : null));
        if (released < 0) return false; // nothing was outstanding any more
        if (!reinject) Log.Warn("click while keys were held: they were released after the click (it could not be re-sent)");
        return reinject && sent;
    }

    private static bool TargetRefusesInput(MouseDown down)
    {
        var hwnd = Win32.WindowFromPoint(new Win32.POINT { x = down.X, y = down.Y });
        if (hwnd == IntPtr.Zero) return false;
        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        return ContextGuard.CannotInjectInto(pid);
    }

    private bool OnKey(RawKey key)
    {
        if (key.ExtraInfo == InputSender.SelfMarker) return false;
        if (InputSender.IsReleaseEnd(key.ExtraInfo, out int releaseId))
        {
            Volatile.Write(ref _hardCapsWithoutMarker, 0);
            _markersLost = false;
            _gate.FinishRelease(releaseId); // every key of that release is now ahead of anything still to come
            return true;                    // the marker is ours: no app sees it
        }
        bool replay = InputSender.IsReplay(key.ExtraInfo, out int index);
        try
        {
            long now = Environment.TickCount64;
            int mods;
            long time;
            if (replay)
            {
                // A held key: use the modifiers and time it was typed with.
                var info = Volatile.Read(ref _replayInfo[index & 0xFF]);
                if (info is not null && info.Index == index)
                {
                    mods = info.Mods;
                    time = info.Time;
                }
                else
                {
                    mods = _physMods; // cannot happen while replays wait for the hook one at a time
                    time = now;
                }
            }
            else
            {
                mods = TrackModifiers(key);
                time = now;
                if (_gate.TryHold(new HeldInput(key, mods), now)) return true;
            }
            return Decide(key, mods, time, now);
        }
        finally
        {
            if (replay) Interlocked.Increment(ref _replaysSeen); // after Decide, so a correction it started is already counted
        }
    }

    /// Updates the physical modifier mask from a user key and returns it. Windows does not always deliver the key-up
    /// (Win+L, Ctrl+Alt+Del, UAC prompts), so while nothing is held or pending, a non-modifier key clears bits whose
    /// keys Windows reports as up. Bits are never set that way. Not while the gate holds anything: then a replay,
    /// a release or our own modifier presses may be in flight and the async state does not match the user's.
    private int TrackModifiers(RawKey key)
    {
        int mods = _physMods;
        int bit = ModifierMask.Of(key.Vk);
        if (bit != 0) mods = key.IsDown ? mods | bit : mods & ~bit;
        else if (key.IsDown && mods != 0 && !_gate.IsHolding) mods &= ModifierMask.AsyncDown();
        _physMods = mods;
        return mods;
    }

    private bool Decide(RawKey key, int mods, long time, long now)
    {
        if (key.IsDown && !Vk.IsModifier(key.Vk)) _hint.Hide();
        if (_guard.IsPassword)
        {
            _session.Reset();
            return false;
        }
        var lang = LayoutSwitcher.Current();
        if (lang is null)
        {
            _session.Reset();
            return false;
        }

        bool capsLock = (Win32.GetKeyState(Vk.Capital) & 1) != 0;
        var input = new KeyInput(key.Vk, key.IsDown, (mods & ModifierMask.Shift) != 0, (mods & ModifierMask.Ctrl) != 0,
            (mods & ModifierMask.Alt) != 0, (mods & ModifierMask.Win) != 0, time, capsLock);
        bool careful = _guard.IsCareful;
        // Nothing typed in a possible password field reaches settings.json. A terminal never says it is asking for one.
        bool learn = _guard.IsConfirmedNotPassword && !careful;
        // After a forced release that abandoned a job, or while a release is on its way, nothing new is scheduled:
        // keys pass through and nothing is held.
        bool paused = _workerStuck || _gate.IsReleasing;
        var context = new TypingContext(lang.Value, _settings.AutoFixEnabled && _guard.AutoFixAllowed && !paused && PausedUntil is null,
            _settings.MidWordFix, learn, careful, Waiting: _settings.AutoFixEnabled && _guard.IsWaiting && !paused && PausedUntil is null, _guard.AppName);

        long started = Stopwatch.GetTimestamp();
        var result = _session.OnKey(input, context);
        NoteDecisionTime(started);

        if (result.Learned is { } learned) Post(() => _session.ApplyLearning(learned));
        if (result.Hint is { } other && _settings.ShowHints)
            _hint.Show(other, _settings.Hotkey == ManualHotkey.Pause ? "Pause" : UiText.T("Shift פעמיים", "Shift twice"));
        if (result.ManualRequested)
        {
            _hint.Hide();
            if (paused) Log.Info("manual conversion ignored: the worker is stuck or held keys are being released");
            else if (_guard.ManualAllowed) Schedule(target => RunManual(target, learn), blocked: null);
        }
        if (result.Command is { } command)
        {
            if (paused)
            {
                _session.Reset();
                return false;
            }
            Schedule(target => Execute(command, key, target, now), blocked: key);
        }
        return result.Action == KeyAction.Block;
    }

    /// Begin on the hook thread, before posting, so keys typed from now on are held until the job ends.
    private void Schedule(Action<Target> job, RawKey? blocked)
    {
        int focus = _guard.FocusSequence, clicks = Volatile.Read(ref _clicks);
        var (foreground, focusWindow) = Windows();
        InFlight inFlight;
        lock (_inFlight)
        {
            inFlight = new InFlight(_gate.Begin(), blocked);
            _inFlight.Add(inFlight);
        }
        var target = new Target(focus, clicks, foreground, focusWindow, inFlight);
        if (!Post(() => job(target)))
        {
            // shutting down: the job will never end it (the queue is empty here, so End replays nothing)
            Unregister(inFlight);
            _gate.End(inFlight.Token);
        }
    }

    /// The foreground window and the window with keyboard focus in its thread (zero when Windows cannot tell).
    private static (IntPtr Foreground, IntPtr Focus) Windows()
    {
        var foreground = Win32.GetForegroundWindow();
        var info = new Win32.GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<Win32.GUITHREADINFO>() };
        return (foreground, Win32.GetGUIThreadInfo(0, ref info) ? info.hwndFocus : IntPtr.Zero);
    }

    private void NoteDecisionTime(long started)
    {
        double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (ms <= 2) return;
        _slowDecisions++;
        long now = Environment.TickCount64;
        if (now - _lastSlowLog < 10_000) return;
        _lastSlowLog = now;
        Log.Warn($"key decision took {ms:F1} ms ({_slowDecisions} slow decisions so far)");
    }

    // ---- worker thread ----

    /// Gate callback: replays one held key. The hook processes it as typing, with the original modifiers and time,
    /// which it finds by the index carried in dwExtraInfo (a later replay cannot overwrite them before it reads them).
    private void ReplayHeld(HeldInput input, long timeMs)
    {
        int index = Interlocked.Increment(ref _replayIndex) & 0xFFFF;
        Volatile.Write(ref _replayInfo[index & 0xFF], new ReplayInfo(index, input.Mods, timeMs));
        InputSender.Replay([input.Key], InputSender.ReplayMarker(index));
    }

    /// Checked immediately before every injection step. A job whose token went stale (the watchdog released its keys)
    /// types nothing; a job that passes owns its blocked key from then on.
    private bool SafeToInject(Target target, bool autoFix)
    {
        if (!_gate.IsCurrent(target.Job.Token) || !target.Job.ClaimForJob()) return false;
        if (_guard.FocusSequence != target.Focus || Volatile.Read(ref _clicks) != target.Clicks) return false;
        if (Windows() != (target.Foreground, target.FocusWindow)) return false;
        if (_guard.IsPassword || !_guard.ManualAllowed) return false;
        return !autoFix || _guard.AutoFixAllowed;
    }

    /// A terminal that does not show the word just typed is asking for a password. It may need a moment to draw the last
    /// letters, so a "no" is asked again before it counts.
    private static bool InputIsHidden(string typed)
    {
        string word = typed[(typed.LastIndexOf(' ') + 1)..];
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                if (TerminalText.Shows(word) != false) return false;
                if (attempt == 3) return true;
                Thread.Sleep(25);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "terminal text");
            return false;
        }
    }

    /// The blocked key is never lost: it is replayed after a successful fix when the command asks for it,
    /// and always when the fix was skipped, stopped or failed.
    private void Execute(ReplaceCommand command, RawKey blocked, Target target, long queuedAt)
    {
        bool typed = false;
        bool blockedSent = false;
        bool reset = false;
        // Space, Enter and Tab type the same on both layouts, so they go out in the same SendInput as the fix, before
        // the layout switch: a click during the switch can then no longer send them into another field.
        bool blockedInBatch = command.ReplayBlockedKey && IsLayoutNeutral(blocked.Vk);
        try
        {
            if (Environment.TickCount64 - queuedAt > LateLimitMs)
            {
                Log.Warn("correction skipped: worker was late");
                reset = true;
                return;
            }
            if (!SafeToInject(target, autoFix: true))
            {
                Log.Warn("correction stopped: focus, click or field changed");
                reset = true;
                return;
            }
            if (_guard.IsCareful && command.Before is { } before && InputIsHidden(before))
            {
                Log.Info("correction skipped: the terminal does not show what is typed");
                reset = true;
                return;
            }
            InputSender.Replace(command.Backspaces, command.Text, _physicalMods, blockedInBatch ? blocked : null, command.CapsOff, _guard.IsAddressBar);
            typed = true;
            blockedSent = blockedInBatch;
            _session.ApplyLearning(command); // an undo teaches never-fix only once it was typed
            if (blocked.Vk == Vk.Back) Activity.AddUndo();
            else Activity.AddFix(!_guard.IsCareful && _guard.IsConfirmedNotPassword ? command.Before : null, command.Text);
            if (!SafeToInject(target, autoFix: true))
            {
                Log.Warn("layout switch skipped: focus, click or field changed");
                reset = true;
                return;
            }
            if (!LayoutSwitcher.SwitchTo(command.SwitchTo, Hkl(command.SwitchTo))) reset = true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "correction");
            reset = true;
        }
        finally
        {
            try
            {
                // Other blocked keys keep their order: after the switch (a mid-word letter is typed on the new layout).
                // A forced release may already have delivered the key (then the claim fails). If the release came after
                // this job claimed it, the key is sent anyway: late is better than lost.
                if (!blockedSent && (command.ReplayBlockedKey || !typed) && target.Job.ClaimForJob())
                {
                    if (!_gate.IsCurrent(target.Job.Token)) Log.Warn("blocked key sent late: its correction was released while typing");
                    InputSender.Replay([blocked], InputSender.SelfMarker);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "replay blocked key");
            }
            finally
            {
                if (reset) _session.Reset(); // before End, so it cannot wipe what the replayed keys build up
                Unregister(target.Job);
                _gate.End(target.Job.Token);
            }
        }
    }

    /// The manual hotkey. When the session knows a word next to the caret, no selection can exist (everything that
    /// makes one resets the session), so that word is converted with no Ctrl+C at all. Only an empty session uses the
    /// clipboard to convert a selection, and that path never sends Backspaces. Excluded apps (Ctrl+C stops a terminal's
    /// program) and remote/VM clients (clipboard redirection) use the session path only.
    /// Keys that type the same character on the English and Hebrew layouts (whitespace and line breaks).
    private static bool IsLayoutNeutral(int vk) => vk is Vk.Space or Vk.Enter or Vk.Tab;

    /// <paramref name="learn"/>: the field was confirmed not to be a password field when the hotkey was pressed;
    /// it must still be so now for the conversion to teach LearnedWords.
    private void RunManual(Target target, bool learn)
    {
        bool reset = false;
        try
        {
            if (!_session.HasManualTarget)
            {
                if (_guard.IsExcluded || _guard.IsCareful || _guard.IsRemoteHost) return; // Ctrl+C stops a program in a terminal
                if (!FlushPendingRestore())
                {
                    Log.Warn("selection conversion skipped: the user's clipboard is still owed back");
                    return;
                }
                var selection = TryConvertSelection(target);
                if (selection == SelResult.NoSelection) Log.Info("manual hotkey: no word typed and no selection");
                reset = true;
                return;
            }

            if (!SafeToInject(target, autoFix: false))
            {
                Log.Warn("manual conversion stopped: focus, click or field changed");
                reset = true;
                return;
            }
            var command = _session.BuildManualCommand(Environment.TickCount64, learn && _guard.IsConfirmedNotPassword);
            if (command is null) return;
            if (!SafeToInject(target, autoFix: false))
            {
                Log.Warn("manual conversion stopped: focus, click or field changed");
                reset = true;
                return;
            }
            InputSender.Replace(command.Backspaces, command.Text, _physicalMods, trailing: null, command.CapsOff, _guard.IsAddressBar);
            _session.ApplyLearning(command); // only now that the conversion was typed
            if (!SafeToInject(target, autoFix: false))
            {
                Log.Warn("layout switch skipped: focus, click or field changed");
                reset = true;
                return;
            }
            if (!LayoutSwitcher.SwitchTo(command.SwitchTo, Hkl(command.SwitchTo))) reset = true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "manual conversion");
            reset = true;
        }
        finally
        {
            if (reset) _session.Reset(); // before End
            Unregister(target.Job);
            _gate.End(target.Job.Token);
        }
    }

    /// Ctrl+C; if the clipboard changes within <see cref="CopyWaitMs"/> there is a selection: convert it, paste it,
    /// and put the user's clipboard back. Never sends Backspaces. Every path after the Ctrl+C leaves a restore owed
    /// (done now, or scheduled with retries when the clipboard is busy or a call of ours timed out).
    private SelResult TryConvertSelection(Target target)
    {
        if (!SafeToInject(target, autoFix: false)) return SelResult.Failed;

        var saved = ClipboardBackup.Capture();
        if (!saved.IsValid)
        {
            Log.Warn("selection conversion skipped: the clipboard could not be saved");
            return SelResult.Failed;
        }
        if (!SafeToInject(target, autoFix: false)) return SelResult.Failed;
        uint before = Win32.GetClipboardSequenceNumber();
        if (before != saved.Sequence) return SelResult.Failed; // changed after it was saved

        InputSender.Chord(Vk.Control, Vk.C, _physicalMods);
        var wait = Stopwatch.StartNew();
        while (Win32.GetClipboardSequenceNumber() == before)
        {
            if (wait.ElapsedMilliseconds > CopyWaitMs)
            {
                // A slow app may still copy: if the clipboard changes after all, the user's content goes back.
                ScheduleRestore(new PendingRestore(saved, before, LateCopyFrom: before), RestoreDelayMs);
                return SelResult.NoSelection;
            }
            Thread.Sleep(10);
        }

        // The clipboard now holds the copy: from here on every path puts the user's content back.
        var owed = new PendingRestore(saved, Win32.GetClipboardSequenceNumber());
        bool scheduled = false;
        try
        {
            string? text = ClipboardBackup.ReadText();
            if (text is null)
            {
                // The abandoned reader may still hold the clipboard open, so an immediate restore would fail.
                Log.Warn("selection conversion skipped: the copy could not be read in time");
                ScheduleRestore(owed, RestoreDelayMs);
                scheduled = true;
                return SelResult.Failed;
            }
            owed = owed with { Expected = Win32.GetClipboardSequenceNumber() };
            if (text.Length == 0)
            {
                Log.Warn("selection conversion skipped: no readable text in the selection");
                return SelResult.Failed;
            }
            if (LooksLikeWholeLineCopy(text))
            {
                Log.Info("selection conversion skipped: the copy looks like an editor's whole-line copy (nothing selected)");
                return SelResult.Failed;
            }
            var from = TextLanguage.Guess(text);
            var to = from.Other();
            string converted = _map.ConvertText(text, from, to);
            if (converted == text) return SelResult.Converted; // nothing to change: leave the selection alone

            if (!SafeToInject(target, autoFix: false)) return SelResult.Failed;
            var writer = ClipboardBackup.WriteText(converted);
            if (!writer.Wait(ClipboardBackup.WriteTimeoutMs) || !writer.Succeeded)
            {
                // A write that is still running may finish later: the restore waits for it and then uses its sequence.
                Log.Warn("selection conversion skipped: the clipboard could not be written in time");
                ScheduleRestore(owed with { Writer = writer }, RestoreDelayMs);
                scheduled = true;
                return SelResult.Failed;
            }
            owed = owed with { Expected = writer.SequenceAfter };
            if (!SafeToInject(target, autoFix: false)) return SelResult.Failed;
            InputSender.Chord(Vk.Control, Vk.V, _physicalMods);

            ScheduleRestore(owed, RestoreDelayMs); // the app reads the clipboard some time after Ctrl+V
            scheduled = true;
            Thread.Sleep(PasteSettleMs); // let the paste land before the user's held keys are replayed
            if (SafeToInject(target, autoFix: false) && !LayoutSwitcher.SwitchTo(to, Hkl(to)))
                Log.Warn("layout switch after selection conversion not confirmed");
            return SelResult.Converted;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "selection conversion");
            return SelResult.Failed;
        }
        finally
        {
            if (!scheduled)
            {
                _pendingRestore = owed;
                FlushPendingRestore(); // now; a busy clipboard schedules retries
            }
        }
    }

    /// VS Code, JetBrains IDEs and Visual Studio copy the whole current line when nothing is selected. Such a copy ends
    /// with its only line break; converting and pasting it would duplicate the line, so it is treated as no selection.
    internal static bool LooksLikeWholeLineCopy(string text) =>
        text.EndsWith('\n') && text.IndexOf('\n') == text.Length - 1;

    /// Runs the restore as its own worker job after <paramref name="delayMs"/>, unless another one replaced it.
    private void ScheduleRestore(PendingRestore restore, int delayMs)
    {
        _pendingRestore = restore;
        Task.Delay(delayMs).ContinueWith(_ =>
        {
            Post(() =>
            {
                if (ReferenceEquals(_pendingRestore, restore)) FlushPendingRestore();
            });
        }, TaskScheduler.Default);
    }

    /// Tries the owed restore now (sequence-guarded). Also called before the next selection conversion, so it never
    /// saves our text as the user's. True when nothing is owed any more (restored, not needed, or given up); false
    /// when a retry is scheduled.
    private bool FlushPendingRestore()
    {
        if (_pendingRestore is not { } restore) return true;
        _pendingRestore = null;
        if (TryRestore(restore) != ClipboardBackup.RestoreResult.Failed) return true;
        if (restore.AttemptsLeft <= 1)
        {
            Log.Warn("the user's clipboard could not be restored: the clipboard stayed busy");
            return true;
        }
        ScheduleRestore(restore with { AttemptsLeft = restore.AttemptsLeft - 1 }, RestoreRetryMs);
        return false;
    }

    private static ClipboardBackup.RestoreResult TryRestore(PendingRestore restore)
    {
        uint expected = restore.Expected;
        if (restore.Writer is { } writer)
        {
            if (!writer.Finished) return ClipboardBackup.RestoreResult.Failed; // our text may still land: wait for it
            if (writer.Succeeded) expected = writer.SequenceAfter;
        }
        if (restore.LateCopyFrom is { } from)
        {
            uint now = Win32.GetClipboardSequenceNumber();
            if (now == from) return ClipboardBackup.RestoreResult.Skipped; // no late copy: the user's content is intact
            expected = now;
        }
        return restore.Backup.Restore(expected);
    }

    private IntPtr Hkl(Lang lang) => lang == Lang.En ? _hklEn : _hklHe;
}
