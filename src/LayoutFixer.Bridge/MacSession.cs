using System.Text;
using LayoutFixer.Core;

namespace LayoutFixer.Bridge;

public enum MacAction
{
    /// Let the key through.
    Pass = 0,
    /// Type <see cref="MacSession.Edit"/>, then let the key through.
    EditThenKey = 1,
    /// Type <see cref="MacSession.Edit"/> and drop the key.
    EditInsteadOfKey = 2,
    /// The user tapped Shift twice: ask <see cref="MacSession.Manual"/>.
    Manual = 3,
}

public enum AppMode { Normal = 0, Careful = 1, Off = 2 }

[Flags]
public enum MacModifiers { None = 0, Shift = 1, Command = 2, Option = 4, Control = 8, CapsLock = 16 }

/// Everything the Mac app asks the engine, without any unsafe code, so it can be tested on every system. All calls come from
/// the app's main thread. The app types an edit and then calls <see cref="Applied"/>; only then is anything learned from it.
public sealed class MacSession
{
    private static readonly string[] ExcludedByDefault =
    [
        "com.apple.Passwords", "com.apple.keychainaccess", "com.1password.1password", "com.bitwarden.desktop",
        "org.keepassxc.keepassxc", "com.apple.ScreenSharing", "com.microsoft.rdc.macos",
    ];

    private readonly LayoutMap _map = new();
    private readonly SettingsStore _store;
    private readonly Settings _settings;
    private readonly Detector _detector;
    private readonly TypingSession _session;
    private readonly Activity _activity = new();
    private readonly object _saveLock = new();
    private Task _saving = Task.CompletedTask;
    private AppMode _mode;
    private string _app = "";

    public MacSession(string settingsFile, Func<string, TextReader> data)
    {
        _store = new SettingsStore(settingsFile);
        bool isNew = !File.Exists(settingsFile);
        _settings = _store.Load();
        if (isNew || _store.LastLoadCorrupt)
        {
            _settings.CarefulProcesses = [.. CodeApps.Mac];
            _settings.ExcludedProcesses = [.. ExcludedByDefault];
        }
        _settings.Upgrade();
        _store.Save(_settings);

        Lexicon Words(Lang lang, string file) { using var reader = data(file); return new Lexicon(WordList.Load(lang, reader)); }
        WordModel Model(Lang lang, string file) { using var reader = data(file); return WordModel.Load(lang, reader); }
        _detector = new Detector(_map, Words(Lang.En, "en_50k.txt"), Words(Lang.He, "he_50k.txt"), _settings.Learned, _settings.AutoFixMargin,
            Model(Lang.En, "en_model.txt"), Model(Lang.He, "he_model.txt"));
        _settings.ConfigureDetector(_detector);
        _session = new TypingSession(_map, _detector, _settings.Learned) { DoubleShiftMaxGapMs = _settings.DoubleShiftMaxGapMs };
        _settings.Learned.Changed += Save;
    }

    /// What to type for the last call that asked for an edit. Null after <see cref="Applied"/>.
    public ReplaceCommand? Edit { get; private set; }

    public Activity Activity => _activity;

    public bool Enabled
    {
        get => _settings.AutoFixEnabled;
        set { _settings.AutoFixEnabled = value; Save(); }
    }

    /// The characters the Mac really prints, read from its keyboard layouts. Add keys without Shift first.
    public void AddKey(Lang lang, int keyCode, MacModifiers mods, char ch) => _map.Add(lang, Stroke(keyCode, mods), ch);

    /// What this key prints on that layout, or 0. Used for keys pressed before the Mac has finished switching layouts.
    public char CharFor(Lang lang, int keyCode, bool shift) =>
        _map.TryGetChar(lang, new KeyStroke(MacKeys.ToVk(keyCode), shift), out char ch) ? ch : '\0';

    private static KeyStroke Stroke(int keyCode, MacModifiers mods) =>
        new(MacKeys.ToVk(keyCode), mods.HasFlag(MacModifiers.Shift), mods.HasFlag(MacModifiers.CapsLock));

    public void Reset()
    {
        _session.Reset();
        Edit = null;
    }

    public MacAction Key(int keyCode, bool isDown, MacModifiers mods, Lang lang, bool paused, long timeMs)
    {
        Edit = null;
        if (_mode == AppMode.Off) paused = true;
        bool careful = _mode == AppMode.Careful;
        var input = new KeyInput(MacKeys.ToVk(keyCode), isDown, mods.HasFlag(MacModifiers.Shift), mods.HasFlag(MacModifiers.Command),
            mods.HasFlag(MacModifiers.Option), mods.HasFlag(MacModifiers.Control), timeMs, mods.HasFlag(MacModifiers.CapsLock));
        var context = new TypingContext(lang, _settings.AutoFixEnabled && !paused,
            _settings.MidWordFix, LearningAllowed: !careful, careful, App: _app);
        var result = _session.OnKey(input, context);
        _session.ApplyLearning(result.Learned);
        if (result.ManualRequested) return MacAction.Manual;
        if (result.Command is null) return MacAction.Pass;
        Edit = result.Command;
        return result.Command.ReplayBlockedKey ? MacAction.EditThenKey : MacAction.EditInsteadOfKey;
    }

    /// Convert the last word (or undo the last fix). False when there is none; the app then tries the selected text.
    public bool Manual(long timeMs)
    {
        Edit = _session.HasManualTarget ? _session.BuildManualCommand(timeMs, learn: _mode == AppMode.Normal) : null;
        return Edit is not null;
    }

    /// The selected text as if typed on the other layout. Typing it replaces the selection, so there is nothing to delete.
    public bool ConvertSelection(string text)
    {
        Edit = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var from = TextLanguage.Guess(text);
        string converted = _map.ConvertText(text, from, from.Other());
        if (converted == text) return false;
        Edit = new ReplaceCommand(0, converted, from.Other(), ReplayBlockedKey: false);
        return true;
    }

    /// The app typed <see cref="Edit"/>.
    public void Applied()
    {
        if (Edit is not { } edit) return;
        Edit = null;
        _session.ApplyLearning(edit);
        if (edit.Learn is { Kind: LearnKind.NeverFix }) _activity.AddUndo();
        else _activity.AddFix(_mode == AppMode.Normal ? edit.Before : null, edit.Text);
    }

    /// The app did not type <see cref="Edit"/> (hidden input in a terminal): forget the word.
    public void Declined() => Reset();

    /// The app in front, by bundle id. Exclusion wins when an app is in both lists.
    public AppMode SetApp(string bundleId)
    {
        _session.Reset();
        Edit = null;
        _app = bundleId;
        return _mode = Contains(_settings.ExcludedProcesses, bundleId) ? AppMode.Off
            : Contains(_settings.CarefulProcesses, bundleId) ? AppMode.Careful : AppMode.Normal;
    }

    public void SetAppMode(string bundleId, AppMode mode)
    {
        Remove(_settings.ExcludedProcesses, bundleId);
        Remove(_settings.CarefulProcesses, bundleId);
        if (mode == AppMode.Off) _settings.ExcludedProcesses.Add(bundleId);
        if (mode == AppMode.Careful) _settings.CarefulProcesses.Add(bundleId);
        SetApp(bundleId);
        Save();
    }

    /// Learns the words of a text the user picked and returns how many were new. Any thread.
    public int Learn(string text) => MyWords.Learn(text, _map, _detector, _settings.Learned).Count;

    public int MyWordCount
    {
        get { lock (_settings.Learned.SyncRoot) return _settings.Learned.MyWords.Count; }
    }

    public void ForgetMyWords() => _settings.Learned.ForgetMyWords();

    /// Waits for a save that is still running. Call before quitting.
    public void Flush()
    {
        lock (_saveLock) _saving.Wait(2000);
    }

    private void Save()
    {
        lock (_saveLock) _saving = _saving.ContinueWith(_ => _store.Save(_settings), TaskScheduler.Default);
    }

    private static bool Contains(List<string> apps, string id) => apps.Contains(id, StringComparer.OrdinalIgnoreCase);
    private static void Remove(List<string> apps, string id) => apps.RemoveAll(a => a.Equals(id, StringComparison.OrdinalIgnoreCase));
}
