namespace LayoutFixer.Core;

/// One language's dictionary knowledge: known words (with Hebrew prefixes and simple English suffixes), prefixes, shape score.
public sealed class Lexicon
{
    public Lexicon(WordList words)
    {
        Words = words;
        Model = TrigramModel.Train(words.Entries);
    }

    public WordList Words { get; }
    public TrigramModel Model { get; }
    public Lang Lang => Words.Lang;

    public bool IsKnown(string core)
    {
        var word = WordList.Normalize(Lang, core);
        if (word.Length == 0) return false;
        if (Lang == Lang.En)
        {
            if (word.Length <= 2) return ShortWords.English.Contains(word);
            if (Words.Contains(word)) return true;
            foreach (var stem in EnglishStems(word))
                if (stem.Length >= 3 && Words.IsCommon(stem)) return true;
            return false;
        }
        foreach (var candidate in HebrewMorphology.Candidates(word))
            if (Words.Contains(candidate)) return true;
        return false;
    }

    /// Could this be the start of any word in the list (used to decide "impossible in this language")?
    /// Lenient: Hebrew prefixes are stripped, and input longer than WordList.MaxPrefixLength is unknown, so it counts as possible.
    public bool IsPossiblePrefix(string prefix)
    {
        var p = WordList.Normalize(Lang, prefix);
        if (p.Length > WordList.MaxPrefixLength) return true;
        return MatchesPrefix(p, Words.IsPrefix);
    }

    /// Is this the start of a common word (top 20k)? Used to decide "clearly the other language".
    /// Strict: no prefix stripping, because the list already holds prefixed surface forms.
    public bool IsCommonPrefix(string prefix) => Words.IsCommonPrefix(WordList.Normalize(Lang, prefix));

    /// Shape score. A word that is itself in the list does not get credit for its own trigrams (leave-one-out),
    /// otherwise a listed converted word would be compared unfairly against an unlisted typed word.
    public double Score(string core)
    {
        var w = WordList.Normalize(Lang, core);
        return Words.TryGetFrequency(w, out var f) ? Model.Score(w, Math.Log(1 + f)) : Model.Score(w);
    }

    private bool MatchesPrefix(string prefix, Func<string, bool> test)
    {
        var p = WordList.Normalize(Lang, prefix);
        if (Lang == Lang.En) return test(p);
        foreach (var candidate in HebrewMorphology.Candidates(p))
            if (test(candidate)) return true;
        return false;
    }

    internal static IEnumerable<string> EnglishStems(string word)
    {
        if (word.EndsWith("'s")) yield return word[..^2];
        if (word.EndsWith('s')) yield return word[..^1];
        if (word.EndsWith("es")) yield return word[..^2];
        if (word.EndsWith("ed")) { yield return word[..^2]; yield return word[..^1]; }
        if (word.EndsWith("ing")) { yield return word[..^3]; yield return word[..^3] + "e"; }
    }
}
