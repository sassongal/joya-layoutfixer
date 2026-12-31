using System.Globalization;

namespace LayoutFixer.Core;

/// How likely a string is to be a word somebody typed in one language: word frequency when the word is known, letter
/// patterns when it is not. The detector compares this number for the two readings of the same keys, so a very common
/// word ("the", "הוא") wins even when the other reading happens to be in a dictionary too.
public sealed class WordModel
{
    private const double UnknownWordPenalty = 3;   // log cost of "a word we have never seen"
    private const double PrefixPenalty = 2.5;      // log cost of a stripped Hebrew prefix or English suffix
    private const double ContractionPenalty = 1.5;
    private const double StretchPenalty = 2;       // log cost of "soooo" instead of "so"
    private const long MyWordEnglish = 6000, MyWordHebrew = 1500; // the count of a fairly common word, as in tools/build-model-lists.py
    private const double JunkPenalty = 6;          // a part between hyphens with no letters in it

    private static readonly HashSet<string> Contractions = new(StringComparer.Ordinal) { "t", "s", "m", "re", "ve", "ll", "d" };

    /// 1-2 letter words that exist (they protect correct typing), on top of <see cref="ShortWords"/>.
    private static readonly HashSet<string> ShortEnglish = Set(ShortWords.English,
        "mr dr ms st re pm tv al ed id er de vs co ex uk eu la hr pc ai qa ui ux db cv ad ah um yo ya hm bc fb ip os gb mb km kg cm mm cc bb");
    private static readonly HashSet<string> ShortHebrew = Set(ShortWords.Hebrew,
        "תל מס סל כה עת דו בד נע דה דב דן סך דל כד סן סם צו חד צר חל גז מת שש פס גל רז דת גג פג קח שב שר נח נד זז זע חש חף טס טר לח לט מד מץ מק נט נץ סב סד סט סע פז פן פק פר צג צם קד קץ רד רה רז רך רם רן רס רף שח שט שי שק תם תף תק תר בר בז בל בם גד גס גץ דק הא הב הו הי וו זן חב חק טו טף יה יו כס כת לץ נק עף ער צי");

    /// 2-letter words an automatic fix may produce. Everything else that short waits for the next word to confirm it.
    private static readonly HashSet<string> FixEnglish = Set(ShortWords.EnglishFixTargets, "");
    private static readonly HashSet<string> FixHebrew = Set(ShortWords.HebrewFixTargets,
        "בא בי בך בן בת כך מן קל רב רע שר תן דף יד לב אי פי קו עץ קר חם שש");

    private readonly Lang _lang;
    private readonly Dictionary<string, long> _frequency = new(StringComparer.Ordinal);
    private readonly TrigramModel _letters;
    private readonly double _total;

    public WordModel(Lang lang, IEnumerable<(string Word, long Freq)> entries)
    {
        _lang = lang;
        foreach (var (raw, freq) in entries)
        {
            string word = WordList.Normalize(lang, raw);
            if (IsWord(word)) _frequency.TryAdd(word, freq);
        }
        foreach (var freq in _frequency.Values) _total += freq;
        _letters = TrigramModel.Train(_frequency.Select(e => (e.Key, e.Value)));
    }

    public int Count => _frequency.Count;

    /// Reads "word count" lines.
    public static WordModel Load(Lang lang, TextReader reader)
    {
        var entries = new List<(string, long)>();
        while (reader.ReadLine() is { } line)
        {
            int space = line.LastIndexOf(' ');
            if (space > 0 && long.TryParse(line.AsSpan(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var freq))
                entries.Add((line[..space], freq));
        }
        return new WordModel(lang, entries);
    }

    public static bool IsShortWord(Lang lang, string core) =>
        lang == Lang.En ? ShortEnglish.Contains(core.ToLowerInvariant()) : ShortHebrew.Contains(core);

    public static bool IsShortFixTarget(Lang lang, string core) =>
        lang == Lang.En ? FixEnglish.Contains(core.ToLowerInvariant()) : FixHebrew.Contains(core);

    /// Natural-log probability of <paramref name="core"/> (hyphenated words: of all parts) and whether every part is known.
    /// <paramref name="mine"/>: the user's own words count as known too.
    public (double LogProbability, bool Known) Judge(string core, LearnedWords? mine = null)
    {
        double sum = 0;
        bool known = true;
        int parts = 0;
        foreach (var raw in core.Split('-', '–'))
        {
            string part = TokenFilter.Core(raw);
            if (part.Length == 0) { sum -= JunkPenalty; continue; }
            var (p, k) = JudgePart(part, mine);
            sum += p;
            known &= k;
            parts++;
        }
        return (sum, known && parts > 0);
    }

    private (double, bool) JudgePart(string part, LearnedWords? mine)
    {
        if (!IsStretched(part)) return JudgeWord(part, mine);
        // "דייייי", "soooo": judged as the word it stretches, with one or two of the repeated letter.
        var (one, oneKnown) = JudgeWord(Squeeze(part, 1), mine);
        var (two, twoKnown) = JudgeWord(Squeeze(part, 2), mine);
        return oneKnown == twoKnown ? (Math.Max(one, two) - StretchPenalty, oneKnown) : ((oneKnown ? one : two) - StretchPenalty, true);
    }

    private static bool IsStretched(string word)
    {
        for (int i = 2; i < word.Length; i++)
            if (word[i] == word[i - 1] && word[i] == word[i - 2]) return true;
        return false;
    }

    /// Cuts every run of three or more equal letters down to <paramref name="keep"/>.
    private static string Squeeze(string word, int keep)
    {
        var result = new System.Text.StringBuilder(word.Length);
        for (int i = 0; i < word.Length;)
        {
            int run = 1;
            while (i + run < word.Length && word[i + run] == word[i]) run++;
            result.Append(word[i], run >= 3 ? keep : run);
            i += run;
        }
        return result.ToString();
    }

    private (double, bool) JudgeWord(string part, LearnedWords? mine)
    {
        bool acronym = false;
        string word;
        if (_lang == Lang.En) word = part.ToLowerInvariant().Replace('’', '\'');
        else
        {
            // צה"ל, ג'ירפה: the lists hold these without the marks
            word = part.Replace("\"", "").Replace("״", "").Replace("'", "").Replace("׳", "");
            acronym = word.Length != part.Length;
        }
        if (word.Length == 0) return (0, false);
        if (word.Length <= 2)
            return IsShortWord(_lang, word) ? (LogFrequency(Math.Max(_frequency.GetValueOrDefault(word), 50)), true) : (-13 - 2 * word.Length, false);

        double best = double.NegativeInfinity;
        if (_lang == Lang.En && word.IndexOf('\'') is > 0 and var mark && Contractions.Contains(word[(mark + 1)..]))
        {
            string stem = word[..mark]; // don't, I'm, we're
            if (stem.Length <= 2 ? IsShortWord(Lang.En, stem) : _frequency.ContainsKey(stem))
                return (LogFrequency(Math.Max(_frequency.GetValueOrDefault(stem), 50)) - ContractionPenalty, true);
        }
        bool first = true;
        foreach (var candidate in _lang == Lang.En ? Lexicon.EnglishStems(word).Prepend(word) : HebrewMorphology.Candidates(word))
        {
            if ((first || candidate.Length >= 3) && TryGetFrequency(candidate, mine, out var freq))
                best = Math.Max(best, LogFrequency(freq) - (first ? 0 : PrefixPenalty));
            first = false;
        }
        bool known = !double.IsNegativeInfinity(best);
        double letters = _letters.Score(word) * (word.Length + 1) - UnknownWordPenalty;
        // The letters of an acronym follow no pattern, so the letter model must not punish it.
        if (acronym && word.Length <= 5) letters = Math.Max(letters, -3.2 * word.Length - 2);
        return (Math.Max(best, letters), known);
    }

    private bool TryGetFrequency(string word, LearnedWords? mine, out long frequency)
    {
        if (_frequency.TryGetValue(word, out frequency)) return true;
        frequency = _lang == Lang.En ? MyWordEnglish : MyWordHebrew;
        return mine is not null && mine.IsMine(_lang, word);
    }

    private double LogFrequency(long freq) => Math.Log(freq / _total);

    private bool IsWord(string word) => word.Length <= 2
        ? IsShortWord(_lang, word)
        : WordList.IsValid(_lang, word);

    private static HashSet<string> Set(IEnumerable<string> words, string more) =>
        new(words.Concat(more.Split(' ', StringSplitOptions.RemoveEmptyEntries)), StringComparer.Ordinal);
}
