using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LayoutFixer.Core;
using static LayoutFixer.Core.UiText;

namespace LayoutFixer.Window;

public partial class MainWindow : System.Windows.Window
{
    private static readonly double[] Margins = [2.5, 0.5, -1.0]; // careful, balanced (the default), eager

    private const int ShownWords = 200;
    private const long MostBytes = 20_000_000;

    private readonly IAppControl _app;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _loading = true;
    private int _shownFixes = -1;

    public MainWindow(IAppControl app)
    {
        _app = app;
        InitializeComponent();
        FlowDirection = IsHebrew ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        VersionText.Text = T("גרסה ", "Version ") + app.Version;
        var s = app.Settings;
        MidWord.IsChecked = s.MidWordFix;
        Hints.IsChecked = s.ShowHints;
        Sensitivity.SelectedIndex = s.AutoFixMargin > 1.5 ? 0 : s.AutoFixMargin < 0 ? 2 : 1;
        HotkeyBox.SelectedIndex = s.Hotkey == ManualHotkey.Pause ? 1 : 0;
        LanguageBox.SelectedIndex = s.Language switch { "he" => 1, "en" => 2, _ => 0 };
        LogoImage.Source = Logo(128);
        Icon = Logo(64);
        if (app.FromStore) SiteButton.Content = T("קוד המקור ב-GitHub", "Source code on GitHub");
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
    private static string Arrow => T("\u2190", "\u2192");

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
        PauseButton.Content = paused ? T("המשך עכשיו", "Resume now") : T("הפסקה לשעה", "Pause for an hour");
        string? reason = _app.OffReason;
        bool on = s.AutoFixEnabled && reason is null;
        Dot.Fill = Paint(on ? "#1E9E6A" : "#C0392B");
        StatusText.Text = on ? T("פעיל", "On") : s.AutoFixEnabled ? T("מושהה", "Waiting") : T("כבוי", "Off");
        string app = _app.AppName.Length > 0 ? Isolate(AppLabel(_app.AppName)) : "";
        StatusNote.Text = !on && s.AutoFixEnabled ? reason : app.Length == 0 ? "" : 
            T("באפליקציה האחרונה", "In the last app") + $", {app}: " + (_app.IsCareful ? T("מצב זהיר", "careful mode") : T("מצב רגיל", "normal mode"));

        if (_shownFixes == _app.Activity.Fixes + _app.Activity.Undone) return;
        _shownFixes = _app.Activity.Fixes + _app.Activity.Undone;
        Counts.Text = _app.Activity.Fixes == 0 ? T("עוד לא תוקנו מילים מאז ההפעלה", "No words fixed since the app started")
            : T("תיקונים מאז ההפעלה: ", "Fixes since the app started: ") + _app.Activity.Fixes + T(", בוטלו: ", ", undone: ") + _app.Activity.Undone;
        RecentList.Items.Clear();
        foreach (var fix in _app.Activity.Recent().Take(8))
            RecentList.Items.Add(new TextBlock { Text = $"{fix.At:HH:mm}   {Isolate(fix.Before)}  {Arrow}  {Isolate(fix.After)}", Margin = new Thickness(0, 3, 0, 3), TextTrimming = TextTrimming.CharacterEllipsis });
    }

    /// Opens the browser. The app itself never connects to anything.
    private void OpenSite(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/sassongal/joya-layoutfixer" + (_app.FromStore ? "" : "/releases/latest")) { UseShellExecute = true }); }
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
        s.ShowHints = Hints.IsChecked == true;
        s.AutoFixMargin = Margins[Sensitivity.SelectedIndex];
        s.Hotkey = HotkeyBox.SelectedIndex == 1 ? ManualHotkey.Pause : ManualHotkey.DoubleShift;
        _app.Apply();
        Refresh();
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _app.Settings.Language = LanguageBox.SelectedIndex switch { 1 => "he", 2 => "en", _ => "" };
        _app.Apply();
        UiText.Use(_app.Settings.Language);
        Reopen = true; // the text is chosen when a window is built
        Close();
    }

    /// The window closed only to come back in another language.
    public bool Reopen { get; private set; }

    private void StartupChanged(object sender, RoutedEventArgs e) => _app.SetStartup(StartupBox.IsChecked == true);

    private void TestWord(object sender, TextChangedEventArgs e)
    {
        string word = TestBox.Text.Trim().Split(' ')[^1];
        if (word.Length == 0) { TestResult.Text = ""; return; }
        var test = _app.Test(word);
        string to = Isolate(test.Fixed);
        TestResult.Text = test.Blocked ? T($"חסומה אצלך ברשימת המילים, ולכן לא תתוקן ל-{to}.", $"It is on your list of words to leave alone, so it does not become {to}.")
            : test.Fix ? T($"תתוקן ל-{to}.", $"Becomes {to}.") + (test.FixInCode ? "" : T(" בטרמינל ובעורך קוד היא תחכה למילה הבאה.", " In a terminal or code editor it waits for the next word."))
            : test.WithNext ? T($"לא תתוקן לבד. היא תהפוך ל-{to} כשהמילה הבאה תאשר את השפה.", $"Not on its own. It becomes {to} when the next word confirms the language.")
            : test.Fixed.Length == 0 ? T("יש כאן תו שלא קיים במקלדת.", "One of these characters is not on the keyboard.")
            : T($"לא תתוקן. בפריסה השנייה זה {to}. אם זו מילה אמיתית, הוסיפו אותה ל\"תמיד לתקן\".", $"Not fixed. On the other layout it is {to}. If that is a real word, add it to \"Always fix\".");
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
                AppList.Children.Add(new TextBlock { Text = T("לא נפתחו מאז ההפעלה", "Not opened since the app started"), Foreground = Paint("#59627A"), Margin = new Thickness(0, 16, 0, 6) });
            }
            var mode = new ComboBox { Width = 150, Padding = new Thickness(8, 5, 8, 5), ItemsSource = new[] { T("רגיל", "Normal"), T("זהיר", "Careful"), T("כבוי", "Off") } };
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

    private void LearnFromFile(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = T("קובצי טקסט", "Text files") + "|*.txt;*.md;*.csv;*.srt" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > MostBytes) LearnResult.Text = T("הקובץ גדול מדי. עד 20MB.", "The file is too large. Up to 20 MB.");
            else Learn(File.ReadAllText(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LearnResult.Text = T("לא הצלחתי לקרוא את הקובץ.", "The file could not be read.");
        }
    }

    private void LearnFromClipboard(object sender, RoutedEventArgs e)
    {
        try { Learn(Clipboard.GetText()); }
        catch (System.Runtime.InteropServices.COMException) { LearnResult.Text = T("הלוח תפוס. נסו שוב.", "The clipboard is busy. Try again."); }
    }

    private void Learn(string text)
    {
        var added = _app.Learn(text);
        LearnResult.Text = added.Count == 0 ? T("לא נמצאו מילים חדשות שחוזרות בטקסט.", "No new words that repeat in this text.")
            : T($"נלמדו {added.Count} מילים: ", $"Learned {added.Count} words: ") + string.Join(", ", added.Take(5).Select(Isolate)) + (added.Count > 5 ? "…" : "");
        ShowWords();
    }

    private void ShowWords()
    {
        var learned = _app.Settings.Learned;
        (string Key, string Kind)[] words;
        int mine;
        lock (learned.SyncRoot)
        {
            mine = learned.MyWords.Count;
            words = [.. learned.NeverFix.Order().Select(k => (k, T("לא מתוקנת", "never fixed"))), .. learned.AlwaysFix.Order().Select(k => (k, T("תמיד מתוקנת", "always fixed"))),
                .. learned.MyWords.Order().Take(ShownWords).Select(k => (k, T("נלמדה מטקסט", "learned from a text")))];
        }
        WordList.Children.Clear();
        if (words.Length == 0) WordList.Children.Add(new TextBlock { Text = T("אין עדיין מילים. ביטול של אותו תיקון פעמיים מוסיף אותה לכאן לבד.", "No words yet. Undo the same fix twice and the word appears here by itself."), Foreground = Paint("#59627A"), Margin = new Thickness(0, 6, 0, 6), TextWrapping = TextWrapping.Wrap });
        int i = 0;
        foreach (var (key, kind) in words)
        {
            var remove = new Button { Content = T("הסרה", "Remove") };
            remove.Click += (_, _) => { learned.Forget(key); ShowWords(); };
            bool isMine = i++ >= words.Length - Math.Min(mine, ShownWords); // stored as it is meant, so there is no other reading to show
            WordList.Children.Add(Row($"{Isolate(isMine ? key[3..] : _app.Describe(key))}   ({kind})", remove));
        }
        if (mine == 0) return;
        var forget = new Button { Content = T("הסרת כולן", "Remove them all") };
        forget.Click += (_, _) => { learned.ForgetMyWords(); LearnResult.Text = ""; ShowWords(); };
        WordList.Children.Insert(0, Row(T($"מילים שנלמדו מטקסט: {mine}", $"Words learned from a text: {mine}"), forget));
    }

    private ImageSource Logo(int size)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(_app.LogoPng(size));
        image.EndInit();
        return image;
    }
}
