using LayoutFixer.Core;
using LayoutFixer.Window;

namespace LayoutFixer.App;

/// Runs the settings window on its own thread. The UI thread owns the keyboard hook, so it must never wait for drawing.
internal sealed class WindowHost(Engine engine, Settings settings) : IAppControl
{
    private Thread? _thread;
    private MainWindow? _open; // written on the window thread

    public Settings Settings => settings;
    public Activity Activity => engine.Activity;
    public string? OffReason => engine.OffReason;
    public string AppName => engine.AppName;
    public bool IsCareful => engine.IsCareful;
    public IReadOnlyCollection<string> SeenApps => [.. engine.SeenApps];
    public DateTime? PausedUntil { get => engine.PausedUntil; set => engine.PausedUntil = value; }
    public string Version => typeof(Program).Assembly.GetName().Version!.ToString(3);
    public byte[] LogoPng(int size) => TrayIcons.Png(size);
    public bool FromStore => Startup.IsPackaged;
    public void Apply() => engine.ApplySettings();

    public void SetStartup(bool enabled)
    {
        settings.StartWithWindows = enabled;
        Apply();
        Task.Run(() => { try { Startup.Change(enabled); } catch (Exception ex) { Log.Error(ex, "startup entry"); } });
    }

    public WordTest Test(string word)
    {
        var typedIn = word.Any(c => c is >= '\u05D0' and <= '\u05EA') ? Lang.He : Lang.En;
        try
        {
            var keys = engine.Map.ToKeys(word, typedIn);
            string fixedText = engine.Map.Render(keys, typedIn.Other());
            var verdict = engine.Detector.Evaluate(keys, typedIn);
            return new WordTest(fixedText, verdict.Fix, verdict.Borderline, engine.Detector.Evaluate(keys, typedIn, careful: true).Fix,
                settings.Learned.IsNeverFix(typedIn, TokenFilter.Core(word)));
        }
        catch (ArgumentException)
        {
            return new WordTest("", false, false, false, false); // a character no key types
        }
    }

    public string Describe(string learnedKey)
    {
        var lang = learnedKey.StartsWith("en:") ? Lang.En : Lang.He;
        string word = learnedKey[3..];
        try { return $"{word}  {UiText.T("\u2190", "\u2192")}  {engine.Map.Render(engine.Map.ToKeys(word, lang), lang.Other())}"; }
        catch (ArgumentException) { return word; }
    }

    public IReadOnlyList<string> Learn(string text) => MyWords.Learn(text, engine.Map, engine.Detector, settings.Learned);

    /// UI thread.
    public void Show()
    {
        if (_thread is { IsAlive: true })
        {
            _open?.Dispatcher.BeginInvoke(() => _open?.BringForward());
            return;
        }
        _thread = new Thread(() =>
        {
            try
            {
                do
                {
                    _open = new MainWindow(this);
                    _open.ShowDialog();
                } while (_open.Reopen);
            }
            catch (Exception ex) { Log.Error(ex, "window"); }
            finally { _open = null; }
        }) { IsBackground = true, Name = "window" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Close() => _open?.Dispatcher.BeginInvoke(() => _open?.Close());
}
