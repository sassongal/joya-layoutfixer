namespace LayoutFixer.Core;

/// Learns names, slang and terms from a text the user picked. The text itself is not kept, only the words the lists lack.
public static class MyWords
{
    public const int Most = 3000;
    private const int Longest = 20;

    /// Adds the words and returns them, the most frequent first. A word has to appear twice, so that typing mistakes stay out,
    /// unless the text is a list with one word per line.
    public static IReadOnlyList<string> Learn(string text, LayoutMap map, Detector detector, LearnedWords learned)
    {
        var counts = new Dictionary<(Lang Lang, string Word), int>();
        bool isList = true;
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            isList &= tokens.Length <= 1;
            foreach (var token in tokens)
                if (Word(token) is { } word) counts[word] = counts.GetValueOrDefault(word) + 1;
        }

        int room;
        lock (learned.SyncRoot) room = Most - learned.MyWords.Count;
        var known = new LearnedWords { MyWords = [.. learned.MyWords] };
        var added = new List<string>();
        // Short words first among equals: once "ברייטסייד" is known, "בברייטסייד" needs no entry of its own.
        foreach (var ((lang, word), count) in counts.OrderByDescending(e => e.Value).ThenBy(e => e.Key.Word.Length).ThenBy(e => e.Key.Word, StringComparer.Ordinal))
        {
            if (added.Count >= room || (count < 2 && !isList)) break;
            if (detector.IsWord(lang, word, known) || !IsSafe(lang, word, map, detector)) continue;
            known.MyWords.Add(LearnedWords.Key(lang, word));
            added.Add(word);
        }
        if (added.Count > 0) learned.AddMyWords(known.MyWords);
        return added;
    }

    /// The word a token holds, or null: numbers, addresses, code and mixed scripts are not words.
    private static (Lang, string)? Word(string token)
    {
        string core = TokenFilter.Core(token.Replace("\u200E", "").Replace("\u200F", ""));
        if (core.Length is < 3 or > Longest) return null;
        var lang = TextLanguage.Guess(core);
        string word = WordList.Normalize(lang, lang == Lang.He ? core.Replace("\"", "").Replace("״", "").Replace("'", "").Replace("׳", "") : core);
        return word.Length >= 3 && WordList.IsValid(lang, word) && !TokenFilter.LooksLikeCode(core) ? (lang, word) : null;
    }

    /// Not when the same keys spell a word in the other language: knowing this one would start changing that one.
    /// That also keeps out text that was itself typed on the wrong layout.
    private static bool IsSafe(Lang lang, string word, LayoutMap map, Detector detector)
    {
        foreach (char c in word)
            if (!map.TryGetKey(lang, c, out _)) return false;
        string other = TokenFilter.Core(map.ConvertText(word, lang, lang.Other()));
        return other.Length < 2 || !detector.IsWord(lang.Other(), other);
    }
}
