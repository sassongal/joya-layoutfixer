using System.Text;

namespace LayoutFixer.Core;

public readonly record struct KeyInput(int Vk, bool IsDown, bool Shift, bool Ctrl, bool Alt, bool Win, long TimeMs, bool Caps = false);

/// AutoFixAllowed already folds in: the user setting, excluded apps and elevated windows.
/// Careful: a terminal or code editor. Only Space fixes (Enter would change a command as it runs, Tab completes names), the
/// evidence must be stronger and nothing is fixed mid-word.
/// LearningAllowed false: an undo still works but adds nothing to LearnedWords (the field may be a password field).
/// Waiting: auto-fix is off only until the app knows that this is not a password field. A word typed meanwhile is fixed after that.
/// App: the program in front, for remembering which language is written there.
public readonly record struct TypingContext(Lang CurrentLang, bool AutoFixAllowed, bool MidWordEnabled, bool LearningAllowed = true,
    bool Careful = false, bool Waiting = false, string App = "");

public enum KeyAction { Pass, Block }

public enum LearnKind { NeverFix, ManualFix }

/// What a command teaches LearnedWords. It is applied (<see cref="TypingSession.ApplyLearning"/>) only once the app
/// has actually typed the command, so a dropped command (late, paused, focus moved) teaches nothing.
public sealed record LearnAction(LearnKind Kind, Lang Lang, string Core);

/// Delete Backspaces characters, type Text, switch to SwitchTo, then (if ReplayBlockedKey) send the key that was blocked.
/// Equality covers what is typed; <see cref="Learn"/> is a side effect and is compared separately.
public sealed record ReplaceCommand(int Backspaces, string Text, Lang SwitchTo, bool ReplayBlockedKey, LearnAction? Learn = null)
{
    /// What was on screen, for the activity list. Not part of equality.
    public string? Before { get; init; }

    /// Caps Lock is on and has to go off. Not part of equality.
    public bool CapsOff { get; init; }

    public bool Equals(ReplaceCommand? other) => other is not null && Backspaces == other.Backspaces && Text == other.Text
        && SwitchTo == other.SwitchTo && ReplayBlockedKey == other.ReplayBlockedKey;

    public override int GetHashCode() => HashCode.Combine(Backspaces, Text, SwitchTo, ReplayBlockedKey);
}

public readonly record struct KeyResult(KeyAction Action, ReplaceCommand? Command, bool ManualRequested)
{
    public static readonly KeyResult PassThrough = new(KeyAction.Pass, null, false);
    public static KeyResult Blocked(ReplaceCommand command) => new(KeyAction.Block, command, false);

    /// The user just corrected a missed word without our help. Apply with <see cref="TypingSession.ApplyLearning(LearnAction?)"/>, off the hook thread.
    public LearnAction? Learned { get; init; }

    /// What the word before the caret would be on the other layout, when both readings are likely and nothing shows which was meant.
    /// The manual hotkey turns the word into this.
    public string? Hint { get; init; }
}

/// Turns key events into decisions. Pure logic: the app executes the commands. Thread-safe (one lock, microseconds).
public sealed class TypingSession
{
    public const int MaxRecentWords = 20;
    public const long PasteGuardMs = 1200;
    public const long ManualExtendMs = 1500;
    /// Unsure words before a fixed one that are fixed with it ("גם אם אין לי").
    public const int MaxBackCorrected = 4;
    /// In the middle of a line that began on the right layout, an unsure word needs this much evidence to go along.
    private const double MidLineEvidence = 1.5;

    // How words lean on each other. Tuned on running text, see docs/DETECTION.md.
    private const double LanguageChange = 0.02;  // chance that the next word is in the other language
    private const double WordSays = 8;           // the most one word can say
    private const double MostTowardsFix = 4, MostAgainstFix = 1.5;

    // What was written in an app before says something about the first word of a new message there.
    private const double HabitLean = 2;          // as much as one unclear word that leans the other way
    private const double HabitWords = 3, MostHabit = 6;

    /// What the word and what came before it must show together before the other reading is offered. Lower, and people who type
    /// on the right layout are asked about "גם" and "עם" all the time.
    private const double HintEvidence = 2;

    /// How long after deleting a word typing the same keys on the other layout still counts as correcting it.
    private const long RetypeMs = 20_000;
    private const int MaxDeleted = 8;

    private sealed class WordRecord
    {
        public List<KeyStroke> Keys { get; } = new();
        public Lang Lang { get; set; }
        /// Layout the word was started on; differs from Lang after a mid-word fix.
        public Lang OriginalLang { get; set; }
        public string Separator { get; set; } = "";
        public Verdict Verdict { get; set; } = Verdict.None;
        public bool AutoFixed { get; set; }
        public bool MidWordFixed { get; set; }
        /// The user declined a fix for this word (undid it): no detection until the word ends.
        public bool NoAutoFix { get; set; }
        /// Would have been fixed, but the app did not know yet whether this is a password field.
        public bool Late { get; set; }
        public bool HasCaps => Keys.Exists(key => key.Caps);

        /// The screen now shows these keys as typed on <paramref name="lang"/> with Caps Lock off.
        public void Retype(Lang lang)
        {
            Lang = lang;
            for (int i = 0; i < Keys.Count; i++) Keys[i] = Keys[i] with { Caps = false };
        }
    }

    /// Separator is what the user typed after the word and is still on screen after Replacement (" " or "" mid-word).
    private sealed record LastAuto(string Original, string Replacement, Lang OriginalLang, string TypedCore, string Separator);

    private readonly object _lock = new();
    private readonly LayoutMap _map;
    private readonly Detector _detector;
    private readonly LearnedWords _learned;
    private readonly DoubleShiftDetector _doubleShift = new();
    private readonly List<WordRecord> _recent = new();
    private WordRecord _current = new();
    private LastAuto? _lastAuto;
    private long _pasteGuardUntil;
    private long _lastManualAt;
    private Lang? _lastManualTarget;
    /// How much the words so far suggest that the writer means the other language (natural log, 0: no idea).
    /// null: nothing typed yet on this line, so the habits of the app decide.
    private double? _lean;

    /// Per app: words written there lately, Hebrew minus English. In memory only.
    private readonly Dictionary<string, double> _habits = new(StringComparer.OrdinalIgnoreCase);
    private string _app = "";
    private Lang? _lastLang;
    /// The user switched the keyboard by hand since coming to this app: that says more than any habit.
    private bool _layoutChosen;

    /// Words the user deleted a moment ago, to recognise the same keys typed again on the other layout.
    private readonly List<(List<KeyStroke> Keys, Lang Lang, long At)> _deleted = new();
    private List<KeyStroke>? _deleting;

    public TypingSession(LayoutMap map, Detector detector, LearnedWords learned)
    {
        _map = map;
        _detector = detector;
        _learned = learned;
    }

    /// Written from the UI thread, read under _lock on the hook thread; int/enum writes are atomic.
    public ManualHotkey Hotkey { get; set; } = ManualHotkey.DoubleShift;

    /// Written from the UI thread, read under _lock on the hook thread; int/enum writes are atomic.
    public int DoubleShiftMaxGapMs
    {
        get => _doubleShift.MaxGapMs;
        set => _doubleShift.MaxGapMs = value;
    }

    /// True when <see cref="BuildManualCommand"/> has a word (or an auto-fix to undo) next to the caret. Every way a
    /// selection can come about (a click, navigation keys including Shift+arrows, Ctrl/Alt/Win combinations, a focus
    /// change) resets the session, so while this is true there is no selection and the app can skip Ctrl+C.
    public bool HasManualTarget
    {
        get
        {
            lock (_lock) return _lastAuto is not null || _current.Keys.Count > 0 || _recent.Count > 0;
        }
    }

    /// Call once the app has typed <paramref name="command"/>: applies what it teaches (if anything) to LearnedWords.
    /// Any thread; LearnedWords locks itself and raises Changed on this thread.
    public void ApplyLearning(ReplaceCommand command) => ApplyLearning(command.Learn);

    public void ApplyLearning(LearnAction? action)
    {
        switch (action)
        {
            case { Kind: LearnKind.NeverFix } never:
                _learned.RecordUndo(never.Lang, never.Core);
                break;
            case { Kind: LearnKind.ManualFix } manual:
                _learned.RecordManualFix(manual.Lang, manual.Core);
                break;
        }
    }

    /// Mouse click, focus change, password field: forget everything, including a half-finished double-Shift.
    public void Reset()
    {
        lock (_lock)
        {
            ResetCore();
            _doubleShift.Reset();
        }
    }

    public KeyResult OnKey(KeyInput k, TypingContext ctx)
    {
        lock (_lock)
        {
            bool otherModifier = k.Ctrl || k.Alt || k.Win;
            if (Hotkey == ManualHotkey.DoubleShift && _doubleShift.OnKey(k.Vk, k.IsDown, otherModifier, k.TimeMs))
                return new KeyResult(KeyAction.Pass, null, true);
            // A bare Alt/Win press (menu, Start, shortcuts) means the text context is about to change. Shift, Ctrl and Caps Lock alone do not.
            if (k.IsDown && k.Vk is Vk.LMenu or Vk.RMenu or Vk.Menu or Vk.LWin or Vk.RWin) ResetCore();
            if (!k.IsDown) return KeyResult.PassThrough;
            NoteLayout(ctx); // the keys of the layout shortcut too: they still show the old layout
            if (Vk.IsModifier(k.Vk)) return KeyResult.PassThrough;
            if (Hotkey == ManualHotkey.Pause && k.Vk == Vk.Pause) return new KeyResult(KeyAction.Block, null, true);

            bool paste = (k.Ctrl && k.Vk == Vk.V) || (k.Shift && k.Vk == Vk.Insert);
            if (paste) _pasteGuardUntil = k.TimeMs + PasteGuardMs;
            if (otherModifier || paste)
            {
                if (k is { Ctrl: true, Alt: false, Win: false, Vk: Vk.Back } && ctx.LearningAllowed && LastWord() is { } deleted)
                    Remember(deleted.Keys, deleted.Lang, k.TimeMs);
                ResetCore();
                return KeyResult.PassThrough;
            }

            if (k.Vk == Vk.Back) return OnBackspace(ctx.LearningAllowed, k.TimeMs);
            _deleting = null;
            _lastAuto = null;

            if (k.Vk is Vk.Space or Vk.Enter or Vk.Tab) return OnTerminator(k, ctx);

            var stroke = new KeyStroke(k.Vk, k.Shift, k.Caps);
            if (!_map.IsPrintable(stroke))
            {
                ResetCore();
                return KeyResult.PassThrough;
            }
            var late = LateFix(ctx, k.TimeMs);
            var result = OnPrintable(stroke, k.TimeMs, late is null ? ctx : ctx with { CurrentLang = late.SwitchTo });
            return late is null ? result : KeyResult.Blocked(late); // the key itself is typed after the switch
        }
    }

    private WordRecord? LastWord() => _current.Keys.Count > 0 ? _current : _recent.Count > 0 ? _recent[^1] : null;

    /// Notices a new app, and a layout that changed without us.
    private void NoteLayout(TypingContext ctx)
    {
        if (ctx.App != _app)
        {
            _app = ctx.App;
            _layoutChosen = false;
        }
        else if (_lastLang is { } last && last != ctx.CurrentLang) _layoutChosen = true;
        _lastLang = ctx.CurrentLang;
    }

    /// The lean before the first word of a line.
    private double Habit(Lang active)
    {
        if (_layoutChosen || !_habits.TryGetValue(_app, out double words)) return 0;
        double other = active == Lang.En ? words : -words;
        return other >= HabitWords ? HabitLean : 0;
    }

    private void NoteHabit(WordRecord word, bool careful)
    {
        if (careful || word.Keys.Count < 2) return;
        bool clear = word.AutoFixed || (word.Verdict.Evidence < -WordSays / 2 && !word.Verdict.Borderline);
        if (clear) _habits[_app] = Math.Clamp(_habits.GetValueOrDefault(_app) + (word.Lang == Lang.He ? 1 : -1), -MostHabit, MostHabit);
    }

    /// Fixes words that ended before we knew that this is not a password field, once we do. Whatever key comes next, it goes out after the fix.
    private ReplaceCommand? LateFix(TypingContext ctx, long now)
    {
        if (!ctx.AutoFixAllowed || _current.Keys.Count > 0 || _recent.Count == 0 || now < _pasteGuardUntil) return null;
        var word = _recent[^1];
        bool late = false;
        for (int i = _recent.Count - 1; i >= 0 && !late && _recent[i] is { Separator: " ", Verdict.Borderline: true } r && r.Lang == ctx.CurrentLang
            && (r.Verdict.Neutral || r.Verdict.Target == word.Verdict.Target); i--) late = r.Late;
        if (!late || word.Verdict.Neutral) return null;
        foreach (var r in _recent) r.Late = false;
        _recent.RemoveAt(_recent.Count - 1);
        var command = BuildAutoFix(word, undoable: false);
        _recent.Add(word);
        _lean = -MostAgainstFix;
        return command with { Backspaces = command.Backspaces + 1, Text = command.Text + " " };
    }

    private void Remember(List<KeyStroke> keys, Lang lang, long now)
    {
        _deleted.Add(([.. keys], lang, now));
        if (_deleted.Count > MaxDeleted) _deleted.RemoveAt(0);
    }

    /// The same keys as a word that was deleted a moment ago, now on the other layout: we missed that one.
    private LearnAction? Retyped(WordRecord word, long now)
    {
        int at = word.AutoFixed ? -1 : _deleted.FindIndex(d => d.Lang != word.Lang && now - d.At <= RetypeMs && d.Keys.SequenceEqual(word.Keys));
        if (at < 0) return null;
        var missed = _deleted[at];
        _deleted.RemoveAt(at);
        string core = TokenFilter.Core(_map.Render(missed.Keys, missed.Lang));
        return word.HasCaps ? null : Teachable(core, missed.Lang);
    }

    /// A word of the language it was typed in is never taught: it would be changed when it is meant.
    private LearnAction? Teachable(string core, Lang lang) =>
        core.Length >= 2 && !_detector.For(lang).IsKnown(core) ? new LearnAction(LearnKind.ManualFix, lang, core) : null;

    private KeyResult OnPrintable(KeyStroke stroke, long now, TypingContext ctx)
    {
        if (_current.Keys.Count > 0 && _current.Lang != ctx.CurrentLang) ResetCore();
        if (_current.Keys.Count == 0) _current.Lang = _current.OriginalLang = ctx.CurrentLang;
        _current.Keys.Add(stroke);

        if (!ctx.MidWordEnabled || stroke.Caps || ctx.Careful || !ctx.AutoFixAllowed || _current.MidWordFixed || _current.NoAutoFix || now < _pasteGuardUntil)
            return KeyResult.PassThrough;
        var verdict = _detector.EvaluatePrefix(_current.Keys, _current.Lang);
        if (!verdict.Fix) return KeyResult.PassThrough;

        var originalLang = _current.Lang;
        int onScreen = _map.Render(_current.Keys.Take(_current.Keys.Count - 1), originalLang).Length;
        string original = _map.Render(_current.Keys, originalLang);
        _current.OriginalLang = originalLang;
        _current.Lang = verdict.Target;
        _current.MidWordFixed = true;
        _current.AutoFixed = true;
        // Undo window: only the very next key (OnKey clears _lastAuto for every non-Backspace key).
        _lastAuto = new LastAuto(original, verdict.Replacement, originalLang, TokenFilter.Core(original), "");
        return KeyResult.Blocked(new ReplaceCommand(onScreen, verdict.Replacement, verdict.Target, false));
    }

    private KeyResult OnTerminator(KeyInput k, TypingContext ctx)
    {
        bool isSpace = k.Vk == Vk.Space;
        if (_current.Keys.Count == 0)
        {
            var late = LateFix(ctx, k.TimeMs);
            if (isSpace && _recent.Count > 0) _recent[^1].Separator += " ";
            else if (!isSpace) ResetCore();
            return late is null ? KeyResult.PassThrough : KeyResult.Blocked(late);
        }

        var word = _current;
        _current = new WordRecord();
        ReplaceCommand? command = null;
        string? hint = null;
        // word.Lang != CurrentLang: the user switched layout by hand and took control.
        bool waiting = ctx.Waiting && !ctx.AutoFixAllowed && !ctx.Careful;
        if (!word.MidWordFixed && !word.NoAutoFix && (ctx.AutoFixAllowed || waiting) && (isSpace || !ctx.Careful) && k.TimeMs >= _pasteGuardUntil
            && word.Lang == ctx.CurrentLang)
        {
            double lean = _lean ?? Habit(word.Lang);
            word.Verdict = _detector.Evaluate(word.Keys, word.Lang, ctx.Careful, ctx.Careful ? 0 : lean);
            if (word.Verdict.Fix && waiting)
            {
                word.Late = true;
                word.Verdict = word.Verdict with { Fix = false, Borderline = true };
            }
            if (word.Verdict.Fix || !(word.Verdict.Neutral || word.Verdict.CapsOff)) _lean = word.Verdict.Fix ? -MostAgainstFix : NextLean(lean, word.Verdict.Evidence);
            if (word.Verdict.Fix) command = BuildAutoFix(word, undoable: isSpace);
            else if (isSpace && !waiting && !ctx.Careful && !_layoutChosen && lean >= 0
                && word.Verdict is { Borderline: true, Neutral: false, CapsOff: false } && word.Verdict.Evidence + lean >= HintEvidence) hint = TokenFilter.Core(word.Verdict.Replacement);
        }
        else if (word.MidWordFixed && isSpace && !word.NoAutoFix)
        {
            // Everything after the fix point was typed on the target layout, so the screen shows Render(keys, target) + " ".
            string original = _map.Render(word.Keys, word.OriginalLang);
            _lastAuto = new LastAuto(original, _map.Render(word.Keys, word.Lang), word.OriginalLang, TokenFilter.Core(original), " ");
        }

        NoteHabit(word, ctx.Careful);
        var learned = ctx.LearningAllowed ? Retyped(word, k.TimeMs) : null;
        if (isSpace)
        {
            word.Separator = " ";
            _recent.Add(word);
            if (_recent.Count > MaxRecentWords) _recent.RemoveAt(0);
        }
        else
        {
            _recent.Clear();
            _lastManualTarget = null;
            _lean = null;
        }
        return command is null ? KeyResult.PassThrough with { Learned = learned, Hint = hint } : KeyResult.Blocked(command);
    }

    /// What the next word should expect, after a word that said <paramref name="evidence"/>.
    private static double NextLean(double lean, double evidence)
    {
        double odds = Math.Exp(lean + Math.Clamp(evidence, -WordSays, WordSays));
        double next = (odds * (1 - LanguageChange) + LanguageChange) / (odds * LanguageChange + 1 - LanguageChange);
        return Math.Clamp(Math.Log(next), -MostAgainstFix, MostTowardsFix);
    }

    private ReplaceCommand BuildAutoFix(WordRecord word, bool undoable)
    {
        var verdict = word.Verdict;
        string original = _map.Render(word.Keys, word.Lang);
        string oldText = original;
        string newText = verdict.Replacement;

        int first = _recent.Count;
        while (first > 0 && _recent.Count - first < MaxBackCorrected && _recent[first - 1] is { Verdict.Borderline: true, Separator: " " } candidate
            && candidate.Verdict.Target == verdict.Target && (candidate.Lang != verdict.Target || candidate.Verdict.CapsOff)) first--;
        if (first > 0)
        {
            // Something before the run was typed on purpose on this layout, so only words that lean the other way follow.
            int start = _recent.Count;
            while (start > first && (_recent[start - 1].Verdict.Neutral || _recent[start - 1].Verdict.Evidence >= MidLineEvidence)) start--;
            first = start;
        }
        while (first < _recent.Count && _recent[first].Verdict.Neutral) first++; // a number alone is no reason to go further back
        for (int i = _recent.Count - 1; i >= first; i--)
        {
            var previous = _recent[i];
            oldText = _map.Render(previous.Keys, previous.Lang) + " " + oldText;
            newText = previous.Verdict.Replacement + " " + newText;
            previous.Retype(verdict.Target);
            previous.AutoFixed = true;
        }

        // For a back-corrected pair only the second word is learned: the borderline first word never fires alone.
        _lastAuto = undoable ? new LastAuto(oldText, newText, word.Lang, TokenFilter.Core(original), " ") : null;
        word.Retype(verdict.Target);
        word.AutoFixed = true;
        _lastLang = verdict.Target;
        _layoutChosen = false;
        return new ReplaceCommand(oldText.Length, newText, verdict.Target, ReplayBlockedKey: true) { Before = oldText, CapsOff = verdict.CapsOff };
    }

    /// Called by the app after the manual hotkey when there was no selected text to convert.
    /// <paramref name="learn"/> false: convert or undo as usual, but add nothing to LearnedWords
    /// (the app passes false unless the field is known not to be a password field).
    public ReplaceCommand? BuildManualCommand(long nowMs, bool learn = true)
    {
        lock (_lock)
        {
            if (TakeUndo(learn) is { } undo) return undo;
            bool extend = _lastManualTarget is not null && nowMs - _lastManualAt <= ManualExtendMs;
            _lastManualAt = nowMs;
            return extend ? ExtendManual(_lastManualTarget!.Value) : ManualLastWord(learn);
        }
    }

    private ReplaceCommand? ManualLastWord(bool learn)
    {
        bool isCurrent = _current.Keys.Count > 0;
        var word = isCurrent ? _current : _recent.Count > 0 ? _recent[^1] : null;
        if (word is null) return null;

        string separator = isCurrent ? "" : word.Separator;
        string old = _map.Render(word.Keys, word.Lang);
        bool caps = word.HasCaps;
        var target = caps ? Lang.He : word.Lang.Other(); // capitals mean Caps Lock was on by mistake, on either layout
        string converted = _map.Render(LayoutMap.WithoutCaps(word.Keys), target);

        string core = TokenFilter.Core(old);
        var teach = learn && !caps && !word.AutoFixed ? Teachable(core, word.Lang) : null;

        word.Retype(target);
        if (isCurrent) word.NoAutoFix = true; // the user chose this layout for the word: never flip it back
        _lastManualTarget = target;
        return new ReplaceCommand(old.Length + separator.Length, converted + separator, target, false, teach) { CapsOff = caps };
    }

    private ReplaceCommand? ExtendManual(Lang target)
    {
        var words = new List<WordRecord>(_recent);
        if (_current.Keys.Count > 0) words.Add(_current);
        var oldText = new StringBuilder();
        var newText = new StringBuilder();
        bool caps = false;
        foreach (var word in words)
        {
            caps |= word.HasCaps;
            string separator = ReferenceEquals(word, _current) ? "" : word.Separator;
            oldText.Append(_map.Render(word.Keys, word.Lang)).Append(separator);
            word.Retype(target);
            newText.Append(_map.Render(word.Keys, target)).Append(separator);
        }
        if (oldText.ToString() == newText.ToString()) return null;
        return new ReplaceCommand(oldText.Length, newText.ToString(), target, false) { CapsOff = caps };
    }

    private KeyResult OnBackspace(bool learn, long now)
    {
        if (TakeUndo(learn) is { } undo) return KeyResult.Blocked(undo);
        if (_current.Keys.Count > 0)
        {
            _deleting ??= [.. _current.Keys];
            _current.Keys.RemoveAt(_current.Keys.Count - 1);
            if (_current.Keys.Count > 0) return KeyResult.PassThrough;
            if (learn) Remember(_deleting, _current.Lang, now);
            _deleting = null;
            _current = new WordRecord();
        }
        else if (_recent.Count > 0 && _recent[^1].Separator is { Length: > 0 } separator)
        {
            // The space after the last word: the caret is back at its end.
            if (separator.Length > 1) _recent[^1].Separator = separator[1..];
            else
            {
                _current = _recent[^1];
                _recent.RemoveAt(_recent.Count - 1);
                _current.Separator = "";
                _current.Late = false;
                _current.NoAutoFix |= _current.AutoFixed;
            }
        }
        else ResetCore();
        return KeyResult.PassThrough;
    }

    /// Screen shows Replacement + Separator. Put back Original + Separator and (when learning) remember never to fix the
    /// word, once the app applies the command's learning.
    private ReplaceCommand? TakeUndo(bool learn)
    {
        if (_lastAuto is not { } last) return null;
        var teach = learn ? new LearnAction(LearnKind.NeverFix, last.OriginalLang, last.TypedCore) : null;
        if (last.Separator.Length == 0)
        {
            // Mid-word: the user keeps typing this word on the original layout, so keep it and stop detecting.
            _current.Lang = last.OriginalLang;
            _current.MidWordFixed = false;
            _current.AutoFixed = false;
            _current.NoAutoFix = true;
            _lastAuto = null;
        }
        else ResetCore();
        return new ReplaceCommand(last.Replacement.Length + last.Separator.Length, last.Original + last.Separator,
            last.OriginalLang, false, teach);
    }

    private void ResetCore()
    {
        _current = new WordRecord();
        _recent.Clear();
        _lastAuto = null;
        _lastManualTarget = null;
        _lean = null;
        _deleting = null;
    }
}
