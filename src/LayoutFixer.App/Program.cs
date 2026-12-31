using System.Text;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

internal static class Program
{
    public const string AppName = "Joya-layoutfixer";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--write-icon", var iconPath, ..]) // run after changing the drawing, then rebuild
        {
            if (iconPath.EndsWith(".png")) File.WriteAllBytes(iconPath, TrayIcons.Png(args.Length > 2 ? int.Parse(args[2]) : 256));
            else TrayIcons.WriteIcon(iconPath);
            return;
        }

        using var mutex = new Mutex(true, @"Local\LayoutFixer.SingleInstance", out bool firstInstance);
        if (!firstInstance) return;

        // After a crash Windows starts the app again by itself (once it ran for a minute, so a crash at startup does not repeat).
        const uint notAfterUpdateOrReboot = 4 | 8;
        Win32.RegisterApplicationRestart(null, notAfterUpdateOrReboot);
        ApplicationConfiguration.Initialize();
        try
        {
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(roaming, AppName);
            Directory.CreateDirectory(folder);
            string oldSettings = Path.Combine(roaming, "LayoutFixer", "settings.json"), newSettings = Path.Combine(folder, "settings.json");
            if (!File.Exists(newSettings) && File.Exists(oldSettings)) File.Copy(oldSettings, newSettings); // the name before 2.1
            Log.FilePath = Path.Combine(folder, "log.txt");
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex) Log.Error(ex, "crash");
                Log.Flush();
            };
            Microsoft.Win32.SystemEvents.SessionEnding += (_, e) => Log.Info($"Windows is closing the app: {e.Reason}");
            bool firstRun = !File.Exists(newSettings);
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            var settings = store.Load();
            settings.Upgrade();
            UiText.Use(settings.Language);
            if (store.LastLoadCorrupt) Log.Warn("the settings file was corrupt: kept as settings.json.bad, defaults used");

            // File and registry work happens here, before any hook exists: a hook thread that is busy instead of
            // pumping messages stalls input everywhere. The worker that saves later does not exist yet either.
            var saved = store.Save(settings); // writes the defaults on first run so the file can be edited
            if (saved != SaveResult.Saved) Log.Warn($"settings at startup: {saved}");
            if (settings.StartWithWindows)
            {
                try { Startup.Apply(true); } // keeps the Run entry pointing at this exe if it moved
                catch (Exception ex) { Log.Error(ex, "startup entry"); }
            }

            var (map, english, hebrew) = LayoutReader.Read();
            var enLexicon = new Lexicon(LoadWords(Lang.En, "en_50k.txt"));
            var heLexicon = new Lexicon(LoadWords(Lang.He, "he_50k.txt"));
            using var engine = new Engine(settings, store, map, english, hebrew, enLexicon, heLexicon,
                LoadModel(Lang.En, "en_model.txt"), LoadModel(Lang.He, "he_model.txt"));
            Log.Info("started");
            Application.Run(new TrayApp(engine, settings, store, showWindow: firstRun || args.Contains("--window"))); // the hooks go in on the loop's first idle tick
        }
        catch (Exception ex)
        {
            Log.Error(ex, "startup");
            Log.Flush();
            MessageBox.Show(ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Log.Info("closed");
            Log.Flush();
        }
    }

    private static WordList LoadWords(Lang lang, string resource)
    {
        using var reader = Open(resource);
        return WordList.Load(lang, reader);
    }

    private static WordModel LoadModel(Lang lang, string resource)
    {
        using var reader = Open(resource);
        return WordModel.Load(lang, reader);
    }

    private static StreamReader Open(string resource) => new(typeof(Program).Assembly.GetManifestResourceStream(resource)
        ?? throw new InvalidOperationException($"Missing embedded word list {resource}"), Encoding.UTF8);
}
