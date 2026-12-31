using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LayoutFixer.Core;

namespace LayoutFixer.Window;

public partial class MainWindow : System.Windows.Window
{
    private static readonly (string Name, string Label)[] LogoChoices = [("check", "מטעות לתיקון"), ("cursor", "J הסמן"), ("keycap", "המקש")];
    private static readonly double[] Margins = [2.5, 0.5, -1.0]; // careful, balanced (the default), eager

    private readonly IAppControl _app;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _loading = true;
    private int _shownFixes = -1;

    public MainWindow(IAppControl app)
    {
        _app = app;
        InitializeComponent();
        VersionText.Text = $"גרסה {app.Version}";
        var s = app.Settings;
        MidWord.IsChecked = s.MidWordFix;
        Sensitivity.SelectedIndex = s.AutoFixMargin > 1.5 ? 0 : s.AutoFixMargin < 0 ? 2 : 1;
        HotkeyBox.SelectedIndex = s.Hotkey == ManualHotkey.Pause ? 1 : 0;
        ShowLogos();
        TestWord(this, null!);
        Refresh();
        _loading = false;
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    public void BringForward()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    /// Isolates a word so Hebrew and English keep their order around arrows.
    private static string Isolate(string text) => $"\u2068{text}\u2069";

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (Pages is null) return;
        int page = int.Parse((string)((RadioButton)sender).Tag);
        for (int i = 0; i < Pages.Children.Count; i++) Pages.Children[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
        if (page == 1) ShowApps();
        if (page == 2) ShowWords();
    }

    /// Every second: the state may change from the tray menu or by switching apps.
    private void Refresh()
    {
        var s = _app.Settings;
        AutoFix.IsChecked = s.AutoFixEnabled;
        StartupBox.IsChecked = s.StartWithWindows;
        bool paused = _app.PausedUntil is not null;
        PauseButton.Content = paused ? "המשך עכשיו" : "הפסקה לשעה";
        string? reason = _app.OffReason;
        bool on = s.AutoFixEnabled && reason is null;
        Dot.Fill = Paint(on ? "#14835A" : "#C0392B");
        StatusText.Text = on ? "פעיל" : s.AutoFixEnabled ? "מושהה" : "כבוי";
        string app = _app.AppName.Length > 0 ? Isolate(AppLabel(_app.AppName)) : "";
        StatusNote.Text = !on && s.AutoFixEnabled ? reason : app.Length == 0 ? "" : _app.IsCareful ? $"באפליקציה האחרונה, {app}: מצב זהיר" : $"באפליקציה האחרונה, {app}: מצב רגיל";

        if (_shownFixes == _app.Activity.Fixes + _app.Activity.Undone) return;
        _shownFixes = _app.Activity.Fixes + _app.Activity.Undone;
        Counts.Text = _app.Activity.Fixes == 0 ? "עוד לא תוקנו מילים מאז ההפעלה" : $"תיקונים מאז ההפעלה: {_app.Activity.Fixes}, בוטלו: {_app.Activity.Undone}";
        RecentList.Items.Clear();
        foreach (var fix in _app.Activity.Recent().Take(8))
            RecentList.Items.Add(new TextBlock { Text = $"{fix.At:HH:mm}   {Isolate(fix.Before)}  \u2190  {Isolate(fix.After)}", Margin = new Thickness(0, 3, 0, 3), TextTrimming = TextTrimming.CharacterEllipsis });
    }

    /// Opens the browser. The app itself never connects to anything.
    private void OpenSite(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/sassongal/joya-layoutfixer/releases/latest") { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { } // no browser
    }

    private void TogglePause(object sender, RoutedEventArgs e)
    {
        _app.PausedUntil = _app.PausedUntil is null ? DateTime.Now.AddHours(1) : null;
        Refresh();
    }

    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _app.Settings;
        s.AutoFixEnabled = AutoFix.IsChecked == true;
        s.MidWordFix = MidWord.IsChecked == true;
        s.AutoFixMargin = Margins[Sensitivity.SelectedIndex];
        s.Hotkey = HotkeyBox.SelectedIndex == 1 ? ManualHotkey.Pause : ManualHotkey.DoubleShift;
        _app.Apply();
        Refresh();
    }

    private void StartupChanged(object sender, RoutedEventArgs e) => _app.SetStartup(StartupBox.IsChecked == true);

    private void TestWord(object sender, TextChangedEventArgs e)
    {
        string word = TestBox.Text.Trim().Split(' ')[^1];
        if (word.Length == 0) { TestResult.Text = ""; return; }
        var test = _app.Test(word);
        string to = Isolate(test.Fixed);
        TestResult.Text = test.Blocked ? $"חסומה אצלך ברשימת המילים, ולכן לא תתוקן ל-{to}."
            : test.Fix ? $"תתוקן ל-{to}." + (test.FixInCode ? "" : " בטרמינל ובעורך קוד היא תחכה למילה הבאה.")
            : test.WithNext ? $"לא תתוקן לבד. היא תהפוך ל-{to} כשהמילה הבאה תאשר את השפה."
            : test.Fixed.Length == 0 ? "יש כאן תו שלא קיים במקלדת." : $"לא תתוקן. בפריסה השנייה זה {to}. אם זו מילה אמיתית, הוסיפו אותה ל\"תמיד לתקן\".";
    }

    // ---- apps ----

    private static string AppLabel(string name) => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private void ShowApps()
    {
        var s = _app.Settings;
        AppList.Children.Clear();
        var seen = _app.SeenApps;
        var names = seen.Concat(s.ExcludedProcesses).Concat(s.CarefulProcesses).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(n => seen.Contains(n, StringComparer.OrdinalIgnoreCase)).ThenBy(n => n, StringComparer.OrdinalIgnoreCase);
        bool others = false;
        foreach (var name in names)
        {
            if (!others && !seen.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                others = true;
                AppList.Children.Add(new TextBlock { Text = "לא נפתחו מאז ההפעלה", Foreground = Paint("#59627A"), Margin = new Thickness(0, 16, 0, 6) });
            }
            var mode = new ComboBox { Width = 150, Padding = new Thickness(8, 5, 8, 5), ItemsSource = new[] { "רגיל", "זהיר", "כבוי" } };
            System.Windows.Automation.AutomationProperties.SetName(mode, AppLabel(name));
            mode.SelectedIndex = s.ExcludedProcesses.Contains(name, StringComparer.OrdinalIgnoreCase) ? 2 : s.CarefulProcesses.Contains(name, StringComparer.OrdinalIgnoreCase) ? 1 : 0;
            mode.SelectionChanged += (_, _) =>
            {
                // New lists, because the engine reads the old ones on its own thread.
                s.ExcludedProcesses = Changed(s.ExcludedProcesses, name, mode.SelectedIndex == 2);
                s.CarefulProcesses = Changed(s.CarefulProcesses, name, mode.SelectedIndex == 1);
                _app.Apply();
            };
            AppList.Children.Add(Row(AppLabel(name), mode));
        }
    }

    private static List<string> Changed(List<string> list, string name, bool present)
    {
        var result = list.Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (present) result.Add(name);
        return result;
    }

    private static DockPanel Row(string text, FrameworkElement control)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return row;
    }

    // ---- words ----

    private void AddWord(object sender, RoutedEventArgs e)
    {
        string word = TokenFilter.Core(NewWord.Text.Trim());
        if (word.Length < 2 || word.Contains(' ')) return;
        var lang = word.Any(c => c is >= 'א' and <= 'ת') ? Lang.He : Lang.En;
        var learned = _app.Settings.Learned;
        if ((string)((Button)sender).Tag == "never") learned.AddNeverFix(lang, word);
        else
        {
            learned.RecordManualFix(lang, word);
            learned.RecordManualFix(lang, word); // the second one makes it permanent
        }
        NewWord.Clear();
        ShowWords();
    }

    private void ShowWords()
    {
        var learned = _app.Settings.Learned;
        (string Key, string Kind)[] words;
        lock (learned.SyncRoot) words = [.. learned.NeverFix.Order().Select(k => (k, "לא מתוקנת")), .. learned.AlwaysFix.Order().Select(k => (k, "תמיד מתוקנת"))];
        WordList.Children.Clear();
        if (words.Length == 0) WordList.Children.Add(new TextBlock { Text = "אין עדיין מילים. ביטול של אותו תיקון פעמיים מוסיף אותה לכאן לבד.", Foreground = Paint("#59627A"), Margin = new Thickness(0, 6, 0, 6), TextWrapping = TextWrapping.Wrap });
        foreach (var (key, kind) in words)
        {
            var remove = new Button { Content = "הסרה" };
            remove.Click += (_, _) => { learned.Forget(key); ShowWords(); };
            WordList.Children.Add(Row($"{Isolate(_app.Describe(key))}   ({kind})", remove));
        }
    }

    // ---- logo ----

    private ImageSource Picture(string name, int size)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(_app.LogoPng(name, size));
        image.EndInit();
        return image;
    }

    private void ShowLogos()
    {
        Logo.Source = Picture(_app.Settings.Logo, 128);
        Icon = Picture(_app.Settings.Logo, 64);
        Logos.Children.Clear();
        foreach (var (name, label) in LogoChoices)
        {
            var content = new StackPanel();
            content.Children.Add(new Image { Source = Picture(name, 128), Width = 56, Height = 56, FlowDirection = FlowDirection.LeftToRight });
            content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            var button = new Button { Content = content, Margin = new Thickness(0, 0, 10, 0), Background = Paint(name == _app.Settings.Logo ? "#CFE9DD" : "#F0F2F7"), MinWidth = 130 };
            button.Click += (_, _) => { _app.Settings.Logo = name; _app.Apply(); ShowLogos(); };
            Logos.Children.Add(button);
        }
    }
}
