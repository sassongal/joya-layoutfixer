namespace LayoutFixer.Core;

public static class HebrewMorphology
{
    private const string FinalLetters = "ךםןףץ";

    public static bool IsFinalLetter(char c) => FinalLetters.IndexOf(c) >= 0;

    private static readonly HashSet<string> LegalPrefixes = new(StringComparer.Ordinal)
    {
        "ו", "ה", "ב", "כ", "ל", "מ", "ש",
        "וה", "וב", "וכ", "ול", "ומ", "וש", "שה", "שב", "שכ", "של", "שמ", "מה", "כש",
        "וכש", "ושה", "ושב", "ושכ", "ושל", "ומה",
    };

    /// The word itself, then the word with a legal leading prefix removed (1 to 3 letters, from an explicit set:
    /// single ו ה ב כ ל מ ש, two-letter combinations such as וה שב מה כש, three-letter ones such as וכש ושל ומה),
    /// as long as at least two letters remain. "ובבית" gives ובבית, בבית, בית ("ובב" is not a legal prefix).
    public static IEnumerable<string> Candidates(string word)
    {
        yield return word;
        for (int len = 1; len <= 3; len++)
        {
            if (word.Length - len < 2) yield break;
            if (LegalPrefixes.Contains(word[..len])) yield return word[len..];
        }
    }
}
