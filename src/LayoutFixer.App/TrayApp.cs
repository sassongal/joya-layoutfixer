using System.Diagnostics;
using System.Runtime.InteropServices;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

/// The tray icon and its menu. The UI thread is also the hook thread, so nothing here may block: file and
/// registry work goes to the worker (settings) or to the thread pool (startup entry, opening the settings file).
internal sealed class TrayApp : ApplicationContext
{
    private readonly Engine _engine;
    private readonly Settings _settings;
    private readonly SettingsStore _store;
    private readonly NotifyIcon _icon;
    private Icon _onIcon, _offIcon;
    private string _logo;
    private readonly WindowHost _window;
    private readonly System.Windows.Forms.Timer _watchdog = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer _contextCheck = new() { Interval = 1000 };
    private string? _loggedReason;
    private readonly object _startupLock = new();
    private bool _startWithWindows;

    public TrayApp(Engine engine, Settings settings, SettingsStore store, bool showWindow)
    {
        _logo = settings.Logo;
        _onIcon = TrayIcons.Create(_logo, on: true);
        _offIcon = TrayIcons.Create(_logo, on: false);
        _window = new WindowHost(engine, settings);
        _engine = engine;
        _settings = settings;
        _store = store;
        _startWithWindows = settings.StartWithWindows;

        var autoFix = new ToolStripMenuItem("תיקון אוטומטי") { Checked = settings.AutoFixEnabled, CheckOnClick = true };
        autoFix.CheckedChanged += (_, _) => { settings.AutoFixEnabled = autoFix.Checked; Save(); UpdateIcon(); };

        var midWord = new ToolStripMenuItem("תיקון באמצע מילה (ניסיוני)") { Checked = settings.MidWordFix, CheckOnClick = true };
        midWord.CheckedChanged += (_, _) => { settings.MidWordFix = midWord.Checked; Save(); };

        var startup = new ToolStripMenuItem("הפעלה עם Windows") { Checked = settings.StartWithWindows, CheckOnClick = true };
        startup.CheckedChanged += (_, _) =>
        {
            settings.StartWithWindows = startup.Checked;
            Volatile.Write(ref _startWithWindows, startup.Checked);
            Save();
            Task.Run(ApplyStartup);
        };

        var open = new ToolStripMenuItem("פתיחת Joya-layoutfixer", null, (_, _) => _window.Show()) { Font = new Font(SystemFonts.MenuFont!, FontStyle.Bold) };
        var pause = new ToolStripMenuItem("הפסקה לשעה", null, (_, _) =>
        {
            engine.PausedUntil = engine.PausedUntil is null ? DateTime.Now.AddHours(1) : null;
            UpdateIcon();
        });

        var openSettings = new ToolStripMenuItem("פתיחת קובץ ההגדרות (החלה אחרי הפעלה מחדש)", null,
            (_, _) => Task.Run(() => { try { Process.Start(new ProcessStartInfo(store.Path) { UseShellExecute = true }); } catch (Exception ex) { Log.Error(ex, "open settings"); } }));
        var exit = new ToolStripMenuItem("יציאה", null, (_, _) => ExitThread());

        var menu = new ContextMenuStrip { RightToLeft = RightToLeft.Yes };
        menu.Items.AddRange(new ToolStripItem[]
        {
            open, new ToolStripSeparator(), autoFix, pause, midWord, startup, new ToolStripSeparator(), openSettings, new ToolStripSeparator(), exit,
        });

        menu.Opening += (_, _) => // the window changes these too
        {
            autoFix.Checked = settings.AutoFixEnabled;
            midWord.Checked = settings.MidWordFix;
            startup.Checked = settings.StartWithWindows;
            pause.Checked = engine.PausedUntil is not null;
        };

        _icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true, Text = Program.AppName };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _window.Show(); };
        if (showWindow) _window.Show();
        UpdateIcon();

        _watchdog.Tick += (_, _) => CheckHooks();
        _contextCheck.Tick += (_, _) => { _engine.RecheckContext(); UpdateIcon(); };
        Application.Idle += OnFirstIdle;
    }

    /// The message loop runs: from now on the hooks are answered at once, so install them.
    private void OnFirstIdle(object? sender, EventArgs e)
    {
        Application.Idle -= OnFirstIdle;
        if (_store.LastLoadCorrupt)
            _icon.ShowBalloonTip(10_000, Program.AppName,
                "קובץ ההגדרות היה פגום. נשמר עותק בשם settings.json.bad ונטענו הגדרות ברירת המחדל.", ToolTipIcon.Warning);
        try
        {
            _engine.Start();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "start");
            MessageBox.Show(ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            ExitThread();
            return;
        }
        Log.Info("hooks installed");
        _watchdog.Start();
        _contextCheck.Start();
    }

    /// Runs on the thread pool. Applies the latest state under a lock, so however the tasks of quick toggles
    /// interleave, the last one to run writes the last state and the Run key matches the menu.
    private void ApplyStartup()
    {
        lock (_startupLock)
        {
            try { Startup.Apply(Volatile.Read(ref _startWithWindows)); }
            catch (Exception ex) { Log.Error(ex, "startup entry"); }
        }
    }

    protected override void ExitThreadCore()
    {
        Application.Idle -= OnFirstIdle;
        _watchdog.Stop();
        _contextCheck.Stop();
        _icon.Visible = false;
        _icon.Dispose();
        _window.Close();
        _engine.Dispose();
        _onIcon.Dispose();
        _offIcon.Dispose();
        base.ExitThreadCore();
    }

    private void Save() => _engine.SaveSettings();

    private void UpdateIcon()
    {
        if (_settings.Logo != _logo)
        {
            _logo = _settings.Logo;
            (var oldOn, var oldOff) = (_onIcon, _offIcon);
            _onIcon = TrayIcons.Create(_logo, on: true);
            _offIcon = TrayIcons.Create(_logo, on: false);
            _icon.Icon = _onIcon;
            oldOn.Dispose();
            oldOff.Dispose();
        }
        var icon = _settings.AutoFixEnabled && _engine.PausedUntil is null ? _onIcon : _offIcon;
        if (_icon.Icon != icon) _icon.Icon = icon;
        UpdateStatus();
    }

    /// The tooltip says why nothing is being fixed, so a pause never looks like a bug.
    private void UpdateStatus()
    {
        string status = !_settings.AutoFixEnabled ? "כבוי" : _engine.OffReason is { } reason ? $"מושהה: {reason}" : _engine.IsCareful ? "פעיל, מצב זהיר" : "פעיל";
        string text = $"{Program.AppName} · {status}";
        if (text.Length > 127) text = text[..127];
        if (_icon.Text != text) _icon.Text = text;
        if (_engine.OffReason == _loggedReason) return;
        _loggedReason = _engine.OffReason;
        Log.Info(_loggedReason is null ? "auto-fix on" : $"auto-fix paused: {_loggedReason}");
    }

    /// Windows silently removes a low-level hook that once ran too slowly. A hook that did not see input the user
    /// gave for 2 s is put back; each hook is judged on its own (see <see cref="HookHealth"/>).
    private void CheckHooks()
    {
        if (!_engine.Started || _engine.ForegroundElevated) return;
        var info = new Win32.LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<Win32.LASTINPUTINFO>() };
        if (!Win32.GetLastInputInfo(ref info)) return;
        var (keyboard, mouse) = HookHealth.Stale(info.dwTime, _engine.KeyboardEventTick, _engine.MouseEventTick,
            unchecked((uint)Environment.TickCount));
        if (keyboard || mouse) _engine.ReinstallHooks(keyboard, mouse);
    }
}
