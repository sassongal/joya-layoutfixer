namespace LayoutFixer.Core;

/// Fix: replace with <see cref="Replacement"/>. Borderline: dictionary evidence exists but the word was too short
/// or the margin too small. Used for back-correction when the next word confirms the language.
public sealed record Verdict(bool Fix, Lang Target, string Replacement, bool Borderline)
{
    public static readonly Verdict None = new(false, Lang.En, "", false);

    /// A number: it says nothing about the language, so the words around it decide.
    public bool Neutral { get; init; }

    /// Caps Lock was on by mistake: it goes off with the fix. The target may then be the layout the word was typed on.
    public bool CapsOff { get; init; }

    /// How much likelier the replacement is than the typed word (natural log). 0 when no <see cref="WordModel"/> judged it.
    public double Evidence { get; init; }
}

public sealed class Detector
{
    private readonly LayoutMap _map;
    private readonly Lexicon _en;
    private readonly Lexicon _he;
    private readonly LearnedWords _learned;

    // How much likelier (natural log) the other layout's reading must be. Measured on Hebrew and English text the lists
    // were not built from; see WordModelTests.
    private const double KnownWord = 5, TypedIsAWord = 7, ThreeLetters = 6, UnknownWord = 13, UnknownAcronym = 9;
    private const double WeakKnown = -2.5, WeakUnknown = 4; // worth remembering in case the next word confirms it
    private const double DefaultMargin = 0.5;
    private const double CarefulExtra = 3;
    private const double ApostropheFirst = 4, ApostropheLast = 2;
    private const double CapsExtra = 3; // capitals may be an acronym that is in no list

    private readonly WordModel? _enModel, _heModel;

    /// With word models (the app), <see cref="Evaluate"/> compares how likely the two readings are. Without them (tests
    /// with tiny word lists) it falls back to the dictionary rules.
    public Detector(LayoutMap map, Lexicon en, Lexicon he, LearnedWords learned, double margin, WordModel? enModel = null, WordModel? heModel = null)
    {
        _enModel = enModel;
        _heModel = heModel;
        _map = map;
        _en = en;
        _he = he;
        _learned = learned;
        Margin = margin;
    }

    public double Margin { get; set; }

    /// Added to <see cref="Margin"/> when the corrected word has 4 letters or fewer (short words are riskier).
    public double ShortWordExtraMargin { get; set; }

    /// Added to <see cref="Margin"/> when the two renderings differ in length: an edge key is a letter on one
    /// layout and punctuation on the other (ת ץ ף from , . ; or Hebrew-layout q/w).
    public double EdgeLetterExtraMargin { get; set; }

    /// Fewest keys before the mid-word check (<see cref="EvaluatePrefix"/>) may fire.
    public int MinPrefixKeys { get; set; } = 3;

    /// Is this a word in that language, the user's own words included?
    public bool IsWord(Lang lang, string core, LearnedWords? learned = null) => (lang == Lang.En ? _enModel : _heModel)?.Judge(core, learned ?? _learned).Known ?? For(lang).IsKnown(core);

    public Lexicon For(Lang lang) => lang == Lang.En ? _en : _he;

    /// Decide about a finished word that was typed while <paramref name="typedIn"/> was the active layout.
    /// <paramref name="careful"/>: a terminal or code editor, where most tokens are in no dictionary.
    /// <paramref name="lean"/>: how much the words before it suggest that the writer means the other language (natural log).
    public Verdict Evaluate(IReadOnlyList<KeyStroke> keys, Lang typedIn, bool careful = false, double lean = 0)
    {
        if (keys.Count == 0) return Verdict.None;
        if (keys.Any(key => key.Caps)) return careful ? Verdict.None : EvaluateCaps(keys, typedIn);
        var target = typedIn.Other();
        string typed = _map.Render(keys, typedIn);
        string alt = _map.Render(keys, target);
        if (IsNumber(typed) || IsNumber(alt)) return new Verdict(false, target, alt, true) { Neutral = true }; // "1990", "10ת" for "10,"
        if (typed == alt) return Verdict.None; // nothing to fix (e.g. ALL-CAPS Latin on the Hebrew layout)
        if (StartsWithPunctuationOverLetter(keys, typedIn, target)) return Verdict.None;
        string typedCore = TokenFilter.Core(typed);
        string altCore = TokenFilter.Core(alt);
        if (typedCore.Length == 0 || altCore.Length < 2) return Verdict.None;

        if (_learned.IsNeverFix(typedIn, typedCore)) return Verdict.None;
        // Code check on the English rendering: there '/' is the real slash key, not Hebrew-layout q.
        if (TokenFilter.LooksLikeCode(typedIn == Lang.En ? typed : alt)) return Verdict.None;
        if (_learned.IsAlwaysFix(typedIn, typedCore)) return new Verdict(true, target, alt, false);

        if (careful)
        {
            if (typedIn == Lang.En && (CodeApps.IsTerm(typedCore) || typed.AsSpan().IndexOfAny("()[]{}`\"?!:") >= 0)) return Verdict.None;
            if (typedIn == Lang.He && altCore == alt && CodeApps.IsTerm(altCore) && !(_heModel?.Judge(typedCore, _learned).Known ?? _he.IsKnown(typedCore)))
                return new Verdict(true, target, alt, false) { Evidence = KnownWord + CarefulExtra };
        }

        if (typedIn == Lang.He && !careful)
        {
            // The W key prints ׳ on the Hebrew layout. Hebrew words do not begin with it and few end with it; "was", "who" and "how" do.
            if (typed[0] is '\'' or '׳') lean += ApostropheFirst;
            else if (typed[^1] is '\'' or '׳') lean += ApostropheLast;
        }

        if (_enModel is not null && _heModel is not null)
            return Compare(typedCore, altCore, alt, typedIn == Lang.En ? _enModel : _heModel, target == Lang.En ? _enModel : _heModel, target, careful, lean);

        var source = For(typedIn);
        var destination = For(target);
        if (source.IsKnown(typedCore) || !destination.IsKnown(altCore)) return Verdict.None;

        bool longEnough = altCore.Length >= 3 || ShortWords.IsFixTarget(target, altCore);
        double required = Margin
            + (altCore.Length <= 4 ? ShortWordExtraMargin : 0)
            + (typedCore.Length != altCore.Length ? EdgeLetterExtraMargin : 0);
        bool clearMargin = destination.Score(altCore) - source.Score(typedCore) >= required;
        return longEnough && clearMargin
            ? new Verdict(true, target, alt, false)
            : new Verdict(false, target, alt, true);
    }

    /// Typed with Caps Lock on. Capitals are often meant, so only two clear cases count: "hELLO", which nobody types on purpose,
    /// and capitals that spell a Hebrew word ("AKUO"), whichever layout was on.
    private Verdict EvaluateCaps(IReadOnlyList<KeyStroke> keys, Lang typedIn)
    {
        if (_enModel is null || _heModel is null || !keys.All(key => key.Caps)) return Verdict.None;
        var plain = LayoutMap.WithoutCaps(keys);
        string english = _map.Render(plain, Lang.En), hebrew = _map.Render(plain, Lang.He);
        string englishCore = TokenFilter.Core(english), hebrewCore = TokenFilter.Core(hebrew);
        if (_learned.IsNeverFix(typedIn, TokenFilter.Core(_map.Render(keys, typedIn)))) return Verdict.None;

        if (keys[0].Shift)
            return typedIn == Lang.En && englishCore.Length >= 4 && !keys.Skip(1).Any(key => key.Shift) && _enModel.Judge(englishCore, _learned).Known
                ? new Verdict(true, Lang.En, english, false) { CapsOff = true } : Verdict.None;
        if (keys.Any(key => key.Shift) || hebrewCore.Length < 2 || !hebrewCore.All(char.IsLetter) || TokenFilter.LooksLikeCode(english)) return Verdict.None;

        var (hebrewP, known) = _heModel.Judge(hebrewCore, _learned);
        var (englishP, isEnglish) = _enModel.Judge(englishCore, _learned);
        double evidence = hebrewP - englishP;
        if (!known || evidence <= WeakKnown) return Verdict.None;
        bool fix = hebrewCore.Length >= 4 && evidence >= (isEnglish ? TypedIsAWord : KnownWord) + CapsExtra;
        return new Verdict(fix, Lang.He, hebrew, !fix) { Evidence = evidence, CapsOff = true };
    }

    /// Digits, with at most one punctuation mark after them.
    private static bool IsNumber(string word)
    {
        int digits = word.TakeWhile(char.IsAsciiDigit).Count();
        return digits > 0 && (digits == word.Length || (digits == word.Length - 1 && ".,:;?!".Contains(word[^1])));
    }

    private Verdict Compare(string typedCore, string altCore, string alt, WordModel source, WordModel destination, Lang target, bool careful, double lean)
    {
        Verdict Weak(double evidence) => new(false, target, alt, true) { Evidence = evidence };

        var (typedP, typedKnown) = source.Judge(typedCore, _learned);
        var (altP, altKnown) = destination.Judge(altCore, _learned);
        double evidence = altP - typedP;
        if (altCore.Length == 2 && (careful || !WordModel.IsShortFixTarget(target, altCore)))
            return WordModel.IsShortWord(target, altCore) && evidence > WeakKnown ? Weak(evidence) : Verdict.None with { Evidence = evidence };

        double strictness = Margin - DefaultMargin; // the user's setting, relative to its default
        bool acronym = target == Lang.He && altCore.Length >= 4 && altCore[^2] is '"' or '״';
        double required = altKnown
            ? Math.Max(typedKnown ? TypedIsAWord : KnownWord, altCore.Length <= 3 ? ThreeLetters : 0)
            : acronym ? UnknownAcronym : altCore.Length >= 5 ? UnknownWord : double.PositiveInfinity;
        if (careful) required = altKnown ? required + CarefulExtra : double.PositiveInfinity;
        if (evidence + lean >= required + strictness) return new Verdict(true, target, alt, false) { Evidence = evidence };
        return evidence > (altKnown ? WeakKnown : WeakUnknown) ? Weak(evidence) : Verdict.None with { Evidence = evidence };
    }

    /// A word cannot start with punctuation. If the first printing key is a letter as typed but punctuation on the
    /// other layout (Hebrew-layout q/w give / and ', and , . ; give ת ץ ף the other way round), the other rendering
    /// cannot be a word start. Compared key by key because <see cref="LayoutMap.Render"/> skips keys that print
    /// nothing, so rendering positions do not line up with key positions. Deliberate leading punctuation, such as
    /// "(", is skipped over.
    private bool StartsWithPunctuationOverLetter(IReadOnlyList<KeyStroke> keys, Lang typedIn, Lang target)
    {
        foreach (var key in keys)
        {
            string t = _map.Render([key], typedIn);
            string a = _map.Render([key], target);
            if (a.Length == 0) continue;
            if (char.IsLetter(a[0])) return false;
            if (t.Length > 0 && char.IsLetter(t[0])) return true;
        }
        return false;
    }

    /// Mid-word check (spec 5.5): 3–6 letters that cannot start any word in the active language
    /// but do start a common word in the other one.
    public Verdict EvaluatePrefix(IReadOnlyList<KeyStroke> keys, Lang typedIn)
    {
        if (keys.Count < MinPrefixKeys || keys.Count > WordList.MaxPrefixLength) return Verdict.None;
        var target = typedIn.Other();
        string typed = _map.Render(keys, typedIn);
        string alt = _map.Render(keys, target);
        if (typed == alt) return Verdict.None;
        if (_learned.IsNeverFixPrefix(typedIn, typed)) return Verdict.None;
        if (typed.Length != keys.Count || alt.Length != keys.Count) return Verdict.None;
        if (!typed.All(char.IsLetter) || !alt.All(char.IsLetter)) return Verdict.None;
        if (TokenFilter.LooksLikeCode(typedIn == Lang.En ? typed : alt)) return Verdict.None;
        if (For(typedIn).IsPossiblePrefix(typed) || !For(target).IsCommonPrefix(alt)) return Verdict.None;
        return new Verdict(true, target, alt, false);
    }
}
