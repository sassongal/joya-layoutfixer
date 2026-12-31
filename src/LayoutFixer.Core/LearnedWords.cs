using System.Text.Json.Serialization;

namespace LayoutFixer.Core;

/// What the user taught the app. Keys look like "en:capv" or "he:בשפה" and are stored as typed (before conversion).
/// All access goes through SyncRoot. Serialize only while holding SyncRoot (SettingsStore does).
/// Changed is raised on the calling thread (the keyboard hook): handlers must only post work and must not throw or block.
public sealed class LearnedWords
{
    [JsonIgnore] public object SyncRoot { get; } = new();

    private HashSet<string> _neverFix = new(StringComparer.Ordinal);
    private HashSet<string> _alwaysFix = new(StringComparer.Ordinal);
    private Dictionary<string, int> _manualFixCounts = new(StringComparer.Ordinal);

    public HashSet<string> NeverFix { get => _neverFix; set => _neverFix = value ?? new(StringComparer.Ordinal); }
    public HashSet<string> AlwaysFix { get => _alwaysFix; set => _alwaysFix = value ?? new(StringComparer.Ordinal); }
    public Dictionary<string, int> ManualFixCounts { get => _manualFixCounts; set => _manualFixCounts = value ?? new(StringComparer.Ordinal); }

    /// Times the user undid a fix. One undo may just be Backspace pressed to correct a typo; the second one is a decision.
    private Dictionary<string, int> _undoCounts = new(StringComparer.Ordinal);
    public Dictionary<string, int> UndoCounts { get => _undoCounts; set => _undoCounts = value ?? new(StringComparer.Ordinal); }

    /// Words from a text the user chose to teach the app ("he:ברייטסייד"). They exist, as far as this user is concerned.
    private HashSet<string> _myWords = new(StringComparer.Ordinal);
    public HashSet<string> MyWords { get => _myWords; set => _myWords = value ?? new(StringComparer.Ordinal); }

    public event Action? Changed;

    public static string Key(Lang lang, string core) => (lang == Lang.En ? "en:" : "he:") + WordList.Normalize(lang, core);

    public bool IsNeverFix(Lang lang, string core)
    {
        lock (SyncRoot) return NeverFix.Contains(Key(lang, core));
    }

    /// True when some never-fix entry of this language starts with <paramref name="prefix"/>, or the prefix starts with
    /// that entry. A declined mid-word fix stores the prefix (always 3+ letters); it must keep blocking while that word
    /// grows. Shorter entries come from whole short words and must not block every longer prefix.
    /// Linear scan: the set is small.
    public bool IsNeverFixPrefix(Lang lang, string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return false;
        var key = Key(lang, prefix);
        const int minGrowingEntry = 3 + 3; // "en:"/"he:" + 3 letters
        lock (SyncRoot)
        {
            foreach (var entry in NeverFix)
                if (entry.StartsWith(key, StringComparison.Ordinal)
                    || (entry.Length >= minGrowingEntry && key.StartsWith(entry, StringComparison.Ordinal))) return true;
            return false;
        }
    }

    public bool IsAlwaysFix(Lang lang, string core)
    {
        lock (SyncRoot) return AlwaysFix.Contains(Key(lang, core));
    }

    /// <paramref name="word"/> is normalized already.
    public bool IsMine(Lang lang, string word)
    {
        lock (SyncRoot) return MyWords.Count > 0 && MyWords.Contains((lang == Lang.En ? "en:" : "he:") + word);
    }

    public void AddMyWords(IEnumerable<string> keys)
    {
        lock (SyncRoot) MyWords.UnionWith(keys);
        Changed?.Invoke();
    }

    public void ForgetMyWords()
    {
        lock (SyncRoot) MyWords.Clear();
        Changed?.Invoke();
    }

    /// The user undid an automatic fix of this word. The second time it goes to never-fix.
    public void RecordUndo(Lang lang, string core)
    {
        if (string.IsNullOrWhiteSpace(core)) return;
        bool decided;
        lock (SyncRoot)
        {
            var key = Key(lang, core);
            int count = UndoCounts.GetValueOrDefault(key) + 1;
            decided = count >= 2 || AlwaysFix.Contains(key);
            if (decided) UndoCounts.Remove(key);
            else UndoCounts[key] = count;
        }
        if (decided) AddNeverFix(lang, core);
        else Changed?.Invoke();
    }

    public void AddNeverFix(Lang lang, string core)
    {
        if (string.IsNullOrWhiteSpace(core)) return;
        bool changed;
        lock (SyncRoot)
        {
            var key = Key(lang, core);
            bool added = NeverFix.Add(key);
            bool unpromoted = AlwaysFix.Remove(key);
            bool uncounted = ManualFixCounts.Remove(key);
            changed = added || unpromoted || uncounted;
        }
        if (changed) Changed?.Invoke();
    }

    /// Drops everything remembered about a stored key ("he:...").
    public void Forget(string key)
    {
        lock (SyncRoot)
        {
            NeverFix.Remove(key);
            AlwaysFix.Remove(key);
            UndoCounts.Remove(key);
            ManualFixCounts.Remove(key);
            MyWords.Remove(key);
        }
        Changed?.Invoke();
    }

    /// Returns true when this manual fix promoted the word to always-fix (second time).
    public bool RecordManualFix(Lang lang, string core)
    {
        if (string.IsNullOrWhiteSpace(core)) return false;
        bool promoted;
        lock (SyncRoot)
        {
            var key = Key(lang, core);
            NeverFix.Remove(key);
            int count = ManualFixCounts.GetValueOrDefault(key) + 1;
            ManualFixCounts[key] = count;
            promoted = count >= 2 && AlwaysFix.Add(key);
        }
        Changed?.Invoke();
        return promoted;
    }
}
