using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

internal static class TestData
{
    public static readonly LayoutMap Map = LayoutMap.CreateStandard();

    public static Lexicon En() => new(WordList.FromWords(Lang.En,
        "hello", "world", "yes", "the", "and", "api", "git", "what", "to", "do", "ok", "in", "is", "it", "no", "hi"));

    public static Lexicon He() => new(WordList.FromWords(Lang.He,
        "שלום", "שפה", "הפוכה", "את", "לא", "של", "כן", "גם", "בא", "מה", "בית", "אם", "טוב"));

    /// Margin defaults to -infinity: tiny test lists make trigram scores meaningless, so unit tests check the dictionary rules.
    public static Detector Detector(LearnedWords? learned = null, double margin = double.NegativeInfinity) =>
        new(Map, En(), He(), learned ?? new LearnedWords(), margin);

    /// The physical keys a user presses to type <paramref name="keysAsEnglish"/> on a US keyboard.
    public static List<KeyStroke> Keys(string keysAsEnglish) => Map.ToKeys(keysAsEnglish, Lang.En);
}
