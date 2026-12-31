using System.Globalization;

namespace LayoutFixer.Core;

/// A frequency-ordered word list for one language, with prefix sets for the mid-word check.
public sealed class WordList
{
    public const int MaxPrefixLength = 6;

    private readonly Dictionary<string, long> _frequency = new(StringComparer.Ordinal);
    private readonly HashSet<string> _prefixes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _commonPrefixes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _common = new(StringComparer.Ordinal);
    private readonly List<(string Word, long Freq)> _entries = new();

    public WordList(Lang lang, IEnumerable<(string Word, long Freq)> entries, int commonTopN = 20_000)
    {
        Lang = lang;
        foreach (var (raw, freq) in entries)
        {
            var word = Normalize(lang, raw);
            if (!IsValid(lang, word) || _frequency.ContainsKey(word)) continue;
            bool common = _entries.Count < commonTopN;
            _frequency[word] = freq;
            _entries.Add((word, freq));
            if (common) _common.Add(word);
            for (int len = 1; len <= Math.Min(MaxPrefixLength, word.Length); len++)
            {
                var prefix = word[..len];
                _prefixes.Add(prefix);
                if (common) _commonPrefixes.Add(prefix);
            }
        }
    }

    public Lang Lang { get; }
    public int Count => _entries.Count;
    public IReadOnlyList<(string Word, long Freq)> Entries => _entries;

    public bool Contains(string word) => _frequency.ContainsKey(word);
    /// True if the word is among the first commonTopN valid words.
    public bool IsCommon(string word) => _common.Contains(word);
    public bool TryGetFrequency(string word, out long freq) => _frequency.TryGetValue(word, out freq);
    /// Only prefixes of length 1..MaxPrefixLength are stored; longer input always returns false.
    public bool IsPrefix(string prefix) => _prefixes.Contains(prefix);
    /// Only prefixes of length 1..MaxPrefixLength are stored; longer input always returns false.
    public bool IsCommonPrefix(string prefix) => _commonPrefixes.Contains(prefix);

    /// Reads FrequencyWords lines: "word count".
    public static WordList Load(Lang lang, TextReader reader, int commonTopN = 20_000)
    {
        var entries = new List<(string, long)>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            line = line.TrimEnd();
            int space = line.LastIndexOf(' ');
            if (space > 0 && long.TryParse(line.AsSpan(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var freq))
                entries.Add((line[..space], freq));
        }
        return new WordList(lang, entries, commonTopN);
    }

    /// For tests: the first word is the most frequent.
    public static WordList FromWords(Lang lang, params string[] words) =>
        new(lang, words.Select((w, i) => (w, (long)(words.Length - i) * 100)));

    public static string Normalize(Lang lang, string word) =>
        lang == Lang.En ? word.Trim().ToLowerInvariant() : word.Trim();

    public static bool IsValid(Lang lang, string word)
    {
        if (word.Length == 0) return false;
        if (lang == Lang.En)
        {
            foreach (var c in word)
                if (c is not (>= 'a' and <= 'z') && c != '\'') return false;
            if (word[0] == '\'' || word[^1] == '\'') return false;
            return word.Length >= 3 || ShortWords.English.Contains(word);
        }
        for (int i = 0; i < word.Length; i++)
        {
            char c = word[i];
            if (c is < 'א' or > 'ת') return false;
            if (i < word.Length - 1 && HebrewMorphology.IsFinalLetter(c)) return false;
        }
        return word.Length >= 3 || ShortWords.Hebrew.Contains(word);
    }
}
