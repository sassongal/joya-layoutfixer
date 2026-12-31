// Draws every page of the settings window to PNG files, off screen, with a stand-in for the running app, and presses its controls.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LayoutFixer.Core;
using LayoutFixer.Window;

internal static class Program
{
    private sealed class FakeApp : IAppControl
    {
        public int Applied;
        public Settings Settings { get; } = new() { SettingsVersion = 3 };
        public Activity Activity { get; } = new();
        public string? OffReason => PausedUntil is null ? null : $"בהפסקה עד {PausedUntil:HH:mm}";
        public string AppName => "chrome.exe";
        public bool IsCareful => false;
        public IReadOnlyCollection<string> SeenApps => ["chrome.exe", "WindowsTerminal.exe", "WhatsApp.exe"];
        public DateTime? PausedUntil { get; set; }
        public string Version => "2.1.0";
        public byte[] LogoPng(string name, int size) => File.ReadAllBytes(Path.Combine(Logos, name + ".png"));
        public void Apply() => Applied++;
        public void SetStartup(bool enabled) => Settings.StartWithWindows = enabled;
        public WordTest Test(string word) => new("שלום", true, false, true, false);
        public string Describe(string key) => key[3..] + "  \u2190  שלום";
    }

    private static string Logos = "";

    [STAThread]
    private static void Main(string[] args)
    {
        string folder = args[0];
        Logos = args[1];
        var app = new FakeApp();
        app.Activity.AddFix("akuo nv akunl", "שלום מה שלומך");
        app.Activity.AddFix("אקך צק", "tell me");
        app.Settings.Learned.AddNeverFix(Lang.En, "akuo");
        var window = new MainWindow(app) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        ((TextBox)window.FindName("TestBox")).Text = "akuo";
        var pages = ((Panel)window.FindName("Nav")).Children.OfType<RadioButton>().ToList();
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i].IsChecked = true;
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var content = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)content.ActualWidth * 2, (int)content.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var mirrored = new TransformedBitmap(bitmap, new ScaleTransform(-1, 1)); // the window mirrors right-to-left content itself
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(mirrored) } };
            using var file = File.Create(Path.Combine(folder, $"window-{i}.png"));
            png.Save(file);
        }

        var auto = (CheckBox)window.FindName("AutoFix");
        auto.IsChecked = false;
        Press(auto);
        Check("turning auto-fix off", !app.Settings.AutoFixEnabled && app.Applied > 0);
        Press((ButtonBase)window.FindName("PauseButton"));
        Check("pause", app.PausedUntil is not null);
        ((ComboBox)window.FindName("Sensitivity")).SelectedIndex = 0;
        Check("sensitivity", app.Settings.AutoFixMargin > 2);
        Press(((Panel)window.FindName("Logos")).Children.OfType<Button>().ElementAt(1));
        Check("logo", app.Settings.Logo == "cursor");
        pages[1].IsChecked = true;
        var row = ((Panel)window.FindName("AppList")).Children.OfType<DockPanel>().First(r => r.Children.OfType<TextBlock>().Any(t => t.Text == "WindowsTerminal"));
        row.Children.OfType<ComboBox>().First().SelectedIndex = 2;
        Check("app mode", app.Settings.ExcludedProcesses.Contains("WindowsTerminal.exe") && !app.Settings.CarefulProcesses.Contains("WindowsTerminal.exe"));
        pages[2].IsChecked = true;
        Press(((Panel)window.FindName("WordList")).Children.OfType<DockPanel>().First().Children.OfType<Button>().First());
        Check("removing a word", app.Settings.Learned.NeverFix.Count == 0);
        window.Close();

        static void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        static void Check(string what, bool ok) => Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}");
    }
}
