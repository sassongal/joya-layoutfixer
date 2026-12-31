namespace LayoutFixer.Core;

/// Hand-checked short words. Words of 1–2 letters are only trusted from these lists.
public static class ShortWords
{
    /// The only 1–2 letter English words treated as real words (the 50k list has a lot of 2-letter noise).
    public static readonly HashSet<string> English = new(StringComparer.Ordinal)
    {
        "a", "i", "am", "an", "as", "at", "be", "by", "do", "go", "he", "hi", "if", "in", "is", "it",
        "me", "my", "no", "of", "oh", "ok", "on", "or", "so", "to", "up", "us", "we",
    };

    /// 2-letter English words that may be produced by an automatic fix.
    public static readonly HashSet<string> EnglishFixTargets = new(English.Where(w => w.Length == 2), StringComparer.Ordinal);

    /// 2-letter Hebrew words that may be produced by an automatic fix.
    public static readonly HashSet<string> HebrewFixTargets = new(StringComparer.Ordinal)
    {
        "לא", "של", "כן", "גם", "את", "זה", "מה", "יש", "אם", "על", "אז", "די", "עם", "לי", "לך", "לו",
        "לה", "הם", "הן", "כל", "אל", "רק", "פה", "שם", "אך", "בו", "בה", "מי", "כי", "או", "אף", "עד", "זו",
    };

    /// The only 1–2 letter Hebrew words treated as real words (the 50k list has a lot of 2-letter subtitle noise).
    /// Superset of HebrewFixTargets.
    public static readonly HashSet<string> Hebrew = new(HebrewFixTargets.Concat(new[]
    {
        "בא", "בי", "בך", "אב", "אח", "אי", "אש", "בן", "בת", "גב", "גן", "גר", "דג", "דם", "דף", "הר", "זר", "חג",
        "חי", "חם", "חן", "חץ", "טל", "יד", "ים", "כך", "כף", "לב", "מן", "מר", "נא", "נו", "נס", "נר", "סף", "עט",
        "עז", "עץ", "פח", "פי", "צד", "צל", "קו", "קל", "קם", "קר", "רב", "רע", "רץ", "שד", "שר", "תא", "תה", "תו", "תן",
    }), StringComparer.Ordinal);

    public static bool IsFixTarget(Lang lang, string core) =>
        lang == Lang.En ? EnglishFixTargets.Contains(core.ToLowerInvariant()) : HebrewFixTargets.Contains(core);
}
