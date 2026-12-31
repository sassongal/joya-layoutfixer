namespace LayoutFixer.Core;

/// Character trigram model: how much a string "looks like" the language. Used only as a margin and tie-breaker,
/// never as the sole reason to fix (spec 5.2: a fix needs dictionary evidence).
public sealed class TrigramModel
{
    private const double K = 0.1;
    private readonly Dictionary<string, double> _trigrams;
    private readonly Dictionary<string, double> _bigrams;
    private readonly int _alphabet;

    private TrigramModel(Dictionary<string, double> trigrams, Dictionary<string, double> bigrams, int alphabet)
    {
        _trigrams = trigrams;
        _bigrams = bigrams;
        _alphabet = alphabet;
    }

    public static TrigramModel Train(IEnumerable<(string Word, long Freq)> entries)
    {
        var trigrams = new Dictionary<string, double>(StringComparer.Ordinal);
        var bigrams = new Dictionary<string, double>(StringComparer.Ordinal);
        var chars = new HashSet<char>();
        foreach (var (word, freq) in entries)
        {
            double weight = Math.Log(1 + freq);
            string padded = "^^" + word + "$";
            foreach (var c in word) chars.Add(c);
            for (int i = 2; i < padded.Length; i++)
            {
                Add(trigrams, padded.Substring(i - 2, 3), weight);
                Add(bigrams, padded.Substring(i - 2, 2), weight);
            }
        }
        return new TrigramModel(trigrams, bigrams, chars.Count + 1);
    }

    /// Average log-probability per character. Higher means more like the language. Callers must not pass an empty string.
    /// With selfWeight > 0 (leave-one-out), the word's own contribution (selfWeight per occurrence of each
    /// trigram and bigram) is subtracted from the trained counts, clamped at 0.
    public double Score(string word, double selfWeight = 0)
    {
        if (word.Length == 0) return double.NegativeInfinity;
        string padded = "^^" + word + "$";
        Dictionary<string, int>? ownTri = null, ownBi = null;
        if (selfWeight > 0)
        {
            ownTri = new(StringComparer.Ordinal);
            ownBi = new(StringComparer.Ordinal);
            for (int i = 2; i < padded.Length; i++)
            {
                var t = padded.Substring(i - 2, 3);
                var b = padded.Substring(i - 2, 2);
                ownTri[t] = ownTri.GetValueOrDefault(t) + 1;
                ownBi[b] = ownBi.GetValueOrDefault(b) + 1;
            }
        }
        double sum = 0;
        for (int i = 2; i < padded.Length; i++)
        {
            var t = padded.Substring(i - 2, 3);
            var b = padded.Substring(i - 2, 2);
            _trigrams.TryGetValue(t, out var tri);
            _bigrams.TryGetValue(b, out var bi);
            if (ownTri is not null)
            {
                tri = Math.Max(0, tri - selfWeight * ownTri[t]);
                bi = Math.Max(0, bi - selfWeight * ownBi![b]);
            }
            sum += Math.Log((tri + K) / (bi + K * _alphabet));
        }
        return sum / (padded.Length - 2);
    }

    private static void Add(Dictionary<string, double> counts, string key, double weight) =>
        counts[key] = counts.TryGetValue(key, out var current) ? current + weight : weight;
}
