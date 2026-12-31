using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "layoutfixer-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void A_missing_file_gives_defaults()
    {
        var settings = new SettingsStore(FilePath).Load();
        Assert.True(settings.AutoFixEnabled);
        Assert.False(settings.MidWordFix);
        Assert.Equal(ManualHotkey.DoubleShift, settings.Hotkey);
        Assert.Contains("WindowsTerminal.exe", settings.CarefulProcesses);
        Assert.DoesNotContain("WindowsTerminal.exe", settings.ExcludedProcesses);
        Assert.Equal(0.5, settings.AutoFixMargin);
        Assert.Equal(1.5, settings.ShortWordExtraMargin);
        Assert.Equal(0.0, settings.EdgeLetterExtraMargin);
        Assert.Equal(4, settings.MidWordMinKeys);
    }

    [Fact]
    public void ConfigureDetector_copies_the_detection_settings()
    {
        var settings = new Settings
        {
            AutoFixMargin = 2.0, ShortWordExtraMargin = 0.5, EdgeLetterExtraMargin = 1.0, MidWordMinKeys = 5,
        };
        var detector = TestData.Detector();
        settings.ConfigureDetector(detector);
        Assert.Equal(2.0, detector.Margin);
        Assert.Equal(0.5, detector.ShortWordExtraMargin);
        Assert.Equal(1.0, detector.EdgeLetterExtraMargin);
        Assert.Equal(5, detector.MinPrefixKeys);
    }

    [Fact]
    public void Round_trips_learned_hebrew_words_as_readable_utf8()
    {
        var store = new SettingsStore(FilePath);
        var settings = new Settings { Hotkey = ManualHotkey.Pause };
        settings.Learned.AddNeverFix(Lang.He, "בשפה");
        store.Save(settings);

        Assert.Contains("בשפה", File.ReadAllText(FilePath));
        var loaded = store.Load();
        Assert.True(loaded.Learned.IsNeverFix(Lang.He, "בשפה"));
        Assert.Equal(ManualHotkey.Pause, loaded.Hotkey);
    }

    [Fact]
    public void A_corrupt_file_is_kept_aside_and_defaults_are_used()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        var store = new SettingsStore(FilePath);
        var settings = store.Load();
        Assert.True(settings.AutoFixEnabled);
        Assert.True(File.Exists(FilePath + ".bad"));
        Assert.True(store.LastLoadCorrupt);
    }

    [Fact]
    public void Upgrade_moves_terminals_out_of_the_exclusions_once()
    {
        var settings = new Settings { ExcludedProcesses = ["cmd.exe", "Code.exe", "KeePass.exe"] };
        settings.Upgrade();
        Assert.Equal(["KeePass.exe"], settings.ExcludedProcesses);
        settings.ExcludedProcesses.Add("cmd.exe"); // the user's own choice afterwards
        settings.Upgrade();
        Assert.Contains("cmd.exe", settings.ExcludedProcesses);
    }

    [Fact]
    public void Defaults_treat_the_common_terminals_carefully()
    {
        var excluded = new Settings().CarefulProcesses;
        foreach (var name in new[] { "mintty.exe", "putty.exe", "kitty.exe", "alacritty.exe", "wezterm-gui.exe", "OpenConsole.exe" })
            Assert.Contains(name, excluded);
    }

    [Fact]
    public void A_hand_edited_file_may_have_comments_and_trailing_commas()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """
            {
              // my changes
              "AutoFixMargin": 1.25,
              "ExcludedProcesses": [ "a.exe", "b.exe", ],
            }
            """);
        var store = new SettingsStore(FilePath);
        var settings = store.Load();
        Assert.False(store.LastLoadCorrupt);
        Assert.Equal(1.25, settings.AutoFixMargin);
        Assert.Equal(["a.exe", "b.exe"], settings.ExcludedProcesses);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{ "Learned": null }""")]
    [InlineData("""{ "ExcludedProcesses": null }""")]
    public void A_null_document_or_collection_counts_as_corrupt(string json)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, json);
        var store = new SettingsStore(FilePath);
        var settings = store.Load();
        Assert.True(store.LastLoadCorrupt);
        Assert.True(File.Exists(FilePath + ".bad"));
        Assert.NotNull(settings.Learned);
        Assert.NotEmpty(settings.ExcludedProcesses);
    }

    [Fact]
    public void An_unreadable_file_gives_defaults_and_is_never_overwritten()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "AutoFixEnabled": false }""");
        var store = new SettingsStore(FilePath);
        Settings settings;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            settings = store.Load();
        Assert.False(store.LastLoadCorrupt);
        Assert.False(File.Exists(FilePath + ".bad"));

        Assert.Equal(SaveResult.SkippedLoadFailed, store.Save(settings));
        Assert.Equal("""{ "AutoFixEnabled": false }""", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Saving_keeps_edits_made_on_disk_except_for_the_fields_the_app_owns()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new Settings());
        var settings = store.Load();

        // The user edits the file by hand...
        var onDisk = new Settings
        {
            ExcludedProcesses = ["x.exe"], AutoFixMargin = 2.0, Hotkey = ManualHotkey.Pause, DoubleShiftMaxGapMs = 400,
            ShortWordExtraMargin = 0.25, EdgeLetterExtraMargin = 0.75, MidWordMinKeys = 6,
            AutoFixEnabled = false, MidWordFix = true, StartWithWindows = true,
        };
        onDisk.Learned.AddNeverFix(Lang.En, "fromdisk");
        var editor = new SettingsStore(FilePath);
        editor.Load();
        editor.Save(onDisk);
        // ...while the app changes its own fields.
        settings.MidWordFix = false;
        settings.Learned.AddNeverFix(Lang.En, "capv");

        Assert.Equal(SaveResult.SavedWithEdits, store.Save(settings));

        // The user's edits now apply in memory too.
        Assert.Equal(["x.exe"], settings.ExcludedProcesses);
        Assert.Equal(2.0, settings.AutoFixMargin);
        var saved = new SettingsStore(FilePath).Load();
        Assert.Equal(["x.exe"], saved.ExcludedProcesses);
        Assert.Equal(2.0, saved.AutoFixMargin);
        Assert.Equal(ManualHotkey.Pause, saved.Hotkey);
        Assert.Equal(400, saved.DoubleShiftMaxGapMs);
        Assert.Equal(0.25, saved.ShortWordExtraMargin);
        Assert.Equal(0.75, saved.EdgeLetterExtraMargin);
        Assert.Equal(6, saved.MidWordMinKeys);
        // App-owned fields come from memory.
        Assert.True(saved.AutoFixEnabled);
        Assert.False(saved.MidWordFix);
        Assert.False(saved.StartWithWindows);
        Assert.True(saved.Learned.IsNeverFix(Lang.En, "capv"));
        Assert.False(saved.Learned.IsNeverFix(Lang.En, "fromdisk"));

        Assert.Equal(SaveResult.Saved, store.Save(settings)); // our own write is not an edit
    }

    [Fact]
    public void A_broken_edit_on_disk_is_not_overwritten_and_is_merged_once_fixed()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new Settings());
        var settings = store.Load();
        settings.MidWordFix = true;

        File.WriteAllText(FilePath, """{ "AutoFixMargin": 3.0, """);
        Assert.Equal(SaveResult.SkippedInvalidEdit, store.Save(settings));
        Assert.Equal("""{ "AutoFixMargin": 3.0, """, File.ReadAllText(FilePath));

        File.WriteAllText(FilePath, """{ "AutoFixMargin": 3.0 }""");
        Assert.Equal(SaveResult.SavedWithEdits, store.Save(settings));
        var saved = new SettingsStore(FilePath).Load();
        Assert.Equal(3.0, saved.AutoFixMargin);
        Assert.True(saved.MidWordFix);
    }

    [Fact]
    public void A_file_deleted_after_loading_is_written_again()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new Settings());
        var settings = store.Load();
        File.Delete(FilePath);
        Assert.Equal(SaveResult.Saved, store.Save(settings));
        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public async Task Saving_while_the_hook_thread_records_fixes_does_not_throw()
    {
        var store = new SettingsStore(FilePath);
        var settings = new Settings();

        var writer = Task.Run(() =>
        {
            for (int i = 0; i < 10_000; i++)
                settings.Learned.RecordManualFix(Lang.En, "word" + i);
        });
        var saver = Task.Run(() =>
        {
            for (int i = 0; i < 50; i++) store.Save(settings);
        });

        await Task.WhenAll(writer, saver);
        store.Save(settings);
        Assert.Equal(10_000, store.Load().Learned.ManualFixCounts.Count);
    }
}
