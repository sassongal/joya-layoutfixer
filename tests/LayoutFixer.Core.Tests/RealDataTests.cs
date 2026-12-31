using Xunit.Abstractions;
using System.Diagnostics;
using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class RealDataTests
{
    private static readonly Lazy<Lexicon> En = new(() => LoadLexicon(Lang.En, "en_50k.txt"));
    private static readonly Lazy<Lexicon> He = new(() => LoadLexicon(Lang.He, "he_50k.txt"));
    private static readonly LayoutMap Map = LayoutMap.CreateStandard();
    private static readonly double[] Margins = [0.0, 0.5, 1.0, 1.5, 2.0];
    private static readonly double[] ShortExtras = [0.0, 1.0, 1.5, 2.0];
    private static readonly double[] EdgeExtras = [0.0, 1.0];
    private static readonly char[] Puncts = [',', '.', ';'];
    private readonly ITestOutputHelper _output;

    public RealDataTests(ITestOutputHelper output) => _output = output;

    private static string DataPath(params string[] parts) => Path.Combine([AppContext.BaseDirectory, "data", .. parts]);

    private static Lexicon LoadLexicon(Lang lang, string file)
    {
        using var reader = new StreamReader(DataPath(file));
        return new Lexicon(WordList.Load(lang, reader));
    }

    /// Real words ranked 50,001-100,000: not in our dictionary, so they test what happens with names, slang and rare words.
    private static List<(string Word, Lang Lang)> RareWords(Lang lang, string file)
    {
        using var reader = new StreamReader(DataPath("test", file));
        return WordList.Load(lang, reader).Entries.Select(e => (e.Word, lang)).ToList();
    }

    private static Detector DefaultDetector()
    {
        var detector = new Detector(Map, En.Value, He.Value, new LearnedWords(), 0);
        new Settings().ConfigureDetector(detector);
        return detector;
    }

    private static Detector MakeDetector(double margin, double shortExtra = 0, double edgeExtra = 0, int minPrefix = 3) =>
        new(Map, En.Value, He.Value, new LearnedWords(), margin)
        {
            ShortWordExtraMargin = shortExtra,
            EdgeLetterExtraMargin = edgeExtra,
            MinPrefixKeys = minPrefix,
        };

    private static bool TryKeys(string word, Lang lang, out List<KeyStroke> keys)
    {
        try { keys = Map.ToKeys(word, lang); return true; }
        catch (ArgumentException) { keys = new(); return false; }
    }

    [Fact]
    public void Correctly_typed_dictionary_words_are_never_fixed()
    {
        var detector = DefaultDetector();
        var failures = new List<string>();
        foreach (var (lexicon, lang) in new[] { (En.Value, Lang.En), (He.Value, Lang.He) })
            foreach (var (word, _) in lexicon.Words.Entries)
                if (TryKeys(word, lang, out var keys) && detector.Evaluate(keys, lang).Fix)
                    failures.Add($"{lang}:{word}");
        Assert.True(failures.Count == 0, $"{failures.Count} false fixes: {string.Join(", ", failures.Take(30))}");
    }

    private sealed record Sample(string Word, Lang Lang, List<KeyStroke> Plain, List<KeyStroke>?[] Punct);

    private sealed class Row
    {
        public double M, S, E;
        public int PlainEn, PlainHe, PlainEnN, PlainHeN;
        public int PunctEn, PunctHe, PunctEnN, PunctHeN;
        public int RecEnOnHe, RecEnOnHeN, RecHeOnEn, RecHeOnEnN;
        public double PlainRate => (double)(PlainEn + PlainHe) / (PlainEnN + PlainHeN);
        public double PunctRate => (double)(PunctEn + PunctHe) / (PunctEnN + PunctHeN);
        public double RecallEnOnHe => (double)RecEnOnHe / RecEnOnHeN;
        public double RecallHeOnEn => (double)RecHeOnEn / RecHeOnEnN;
        public double MeanRecall => (RecallEnOnHe + RecallHeOnEn) / 2;
        public bool Meets => PlainRate <= 0.001 && PunctRate <= 0.001;
    }

    [Fact]
    public void Calibration_report()
    {
        var rare = new List<Sample>();
        foreach (var (word, lang) in RareWords(Lang.En, "en_rare.txt").Concat(RareWords(Lang.He, "he_rare.txt")))
        {
            if (!TryKeys(word, lang, out var plain)) continue;
            var punct = new List<KeyStroke>?[Puncts.Length];
            for (int i = 0; i < Puncts.Length; i++)
                punct[i] = TryKeys(word + Puncts[i], lang, out var pk) ? pk : null;
            rare.Add(new Sample(word, lang, plain, punct));
        }
        var common = new List<(string Word, Lang Lang, List<KeyStroke> Keys)>();
        foreach (var (lexicon, lang) in new[] { (En.Value, Lang.En), (He.Value, Lang.He) })
            foreach (var e in lexicon.Words.Entries.Take(10_000))
                if (TryKeys(e.Word, lang, out var keys)) common.Add((e.Word, lang, keys));

        _output.WriteLine($"rare plain: En {rare.Count(r => r.Lang == Lang.En)}, He {rare.Count(r => r.Lang == Lang.He)}; " +
                          $"common: En {common.Count(c => c.Lang == Lang.En)}, He {common.Count(c => c.Lang == Lang.He)}");

        var rows = new List<Row>();
        var sw = Stopwatch.StartNew();
        foreach (var m in Margins)
        foreach (var s in ShortExtras)
        foreach (var e in EdgeExtras)
        {
            var d = MakeDetector(m, s, e);
            var row = new Row { M = m, S = s, E = e };
            foreach (var r in rare)
            {
                row.PlainHeN += r.Lang == Lang.He ? 1 : 0;
                row.PlainEnN += r.Lang == Lang.En ? 1 : 0;
                if (d.Evaluate(r.Plain, r.Lang).Fix) { if (r.Lang == Lang.En) row.PlainEn++; else row.PlainHe++; }
                foreach (var pk in r.Punct)
                {
                    if (pk == null) continue;
                    if (r.Lang == Lang.En) row.PunctEnN++; else row.PunctHeN++;
                    if (d.Evaluate(pk, r.Lang).Fix) { if (r.Lang == Lang.En) row.PunctEn++; else row.PunctHe++; }
                }
            }
            foreach (var (word, lang, keys) in common)
            {
                var v = d.Evaluate(keys, lang.Other());
                bool ok = v.Fix && TokenFilter.Core(v.Replacement) == word;
                if (lang == Lang.En) { row.RecEnOnHeN++; if (ok) row.RecEnOnHe++; }
                else { row.RecHeOnEnN++; if (ok) row.RecHeOnEn++; }
            }
            rows.Add(row);
            _output.WriteLine($"CFG m={m:F1} s={s:F1} e={e:F1} | plainFF En {row.PlainEn}/{row.PlainEnN} He {row.PlainHe}/{row.PlainHeN} ({row.PlainRate:P3}) " +
                              $"| punctFF En {row.PunctEn}/{row.PunctEnN} He {row.PunctHe}/{row.PunctHeN} ({row.PunctRate:P3}) " +
                              $"| recall EnOnHe {row.RecallEnOnHe:P1} HeOnEn {row.RecallHeOnEn:P1} mean {row.MeanRecall:P1}");
        }
        _output.WriteLine($"GRID TIME {sw.Elapsed.TotalSeconds:F1}s for {rows.Count} configs");

        var meeting = rows.Where(r => r.Meets).OrderByDescending(r => r.MeanRecall).ToList();
        _output.WriteLine($"configs meeting both <=0.1%: {meeting.Count}");
        _output.WriteLine("TOP 10:");
        foreach (var r in meeting.Take(10)) _output.WriteLine(Fmt(r));
        var marginOnly = rows.Where(r => r.S == 0 && r.E == 0).ToList();
        var bestMarginOnly = marginOnly.Where(r => r.Meets).OrderByDescending(r => r.MeanRecall).FirstOrDefault();
        _output.WriteLine("BEST MARGIN-ONLY meeting both: " + (bestMarginOnly == null ? "none" : Fmt(bestMarginOnly)));
        _output.WriteLine("MARGIN-ONLY rows (s=0,e=0):");
        foreach (var r in marginOnly) _output.WriteLine(Fmt(r));

        // sample false fixes for the top config (or lowest-rate one if none meets the target)
        var top = meeting.FirstOrDefault() ?? rows.OrderBy(r => r.PlainRate + r.PunctRate).First();
        var td = MakeDetector(top.M, top.S, top.E);
        var plainFF = new List<string>();
        var punctFF = new List<string>();
        foreach (var r in rare)
        {
            var v = td.Evaluate(r.Plain, r.Lang);
            if (v.Fix) plainFF.Add($"{r.Lang}:{r.Word}->{v.Replacement}");
            for (int i = 0; i < Puncts.Length; i++)
            {
                if (r.Punct[i] == null) continue;
                var pv = td.Evaluate(r.Punct[i]!, r.Lang);
                if (pv.Fix) punctFF.Add($"{r.Lang}:{r.Word}{Puncts[i]}->{pv.Replacement}");
            }
        }
        _output.WriteLine($"TOP CONFIG {Fmt(top)}");
        _output.WriteLine($"PLAIN FALSE FIXES ({plainFF.Count}): " + string.Join(" | ", plainFF.Take(40)));
        _output.WriteLine($"PUNCT FALSE FIXES ({punctFF.Count}): " + string.Join(" | ", punctFF.Take(40)));

        // mid-word
                foreach (int minPrefix in new[] { 3, 4, 5 })
        {
            var pd = MakeDetector(0, 0, 0, minPrefix);
            foreach (var (label, set) in new[] { ("rare", rare.Select(r => (r.Word, r.Lang, r.Plain)).ToList()),
                                                 ("common", common.Select(c => (c.Word, c.Lang, c.Keys)).ToList()) })
            {
                foreach (var lang in new[] { Lang.En, Lang.He })
                {
                    int prefixes = 0, fires = 0, wordsFired = 0, words = 0;
                    var firedSamples = new List<string>();
                    foreach (var (word, wl, keys) in set)
                    {
                        if (wl != lang) continue;
                        words++;
                        bool fired = false;
                        for (int n = minPrefix; n <= Math.Min(WordList.MaxPrefixLength, keys.Count); n++)
                        {
                            prefixes++;
                            if (pd.EvaluatePrefix(keys.Take(n).ToList(), lang).Fix)
                            {
                                fires++;
                                if (!fired && firedSamples.Count < 8) firedSamples.Add(word[..Math.Min(n, word.Length)] + "(" + word + ")");
                                fired = true;
                            }
                        }
                        if (fired) wordsFired++;
                    }
                    _output.WriteLine($"MID minPrefix={minPrefix} correct-{label} {lang}: prefix fires {fires}/{prefixes}, words with a fire {wordsFired}/{words}" +
                                      (firedSamples.Count > 0 ? " e.g. " + string.Join(", ", firedSamples) : ""));
                }
            }
            foreach (var lang in new[] { Lang.En, Lang.He })
            {
                int words = 0, hit = 0;
                foreach (var (word, wl, keys) in common)
                {
                    if (wl != lang) continue;
                    words++;
                    for (int n = minPrefix; n <= Math.Min(WordList.MaxPrefixLength, keys.Count); n++)
                        if (pd.EvaluatePrefix(keys.Take(n).ToList(), lang.Other()).Fix) { hit++; break; }
                }
                _output.WriteLine($"MID minPrefix={minPrefix} recall {lang}-word-on-{lang.Other()}-layout: {hit}/{words} ({(double)hit / words:P1})");
            }
        }

        var def = new Settings();
        var defRow = rows.Single(r => r.M == def.AutoFixMargin && r.S == def.ShortWordExtraMargin && r.E == def.EdgeLetterExtraMargin);
        _output.WriteLine("DEFAULT CONFIG:" + Fmt(defRow));
        Assert.True(defRow.PlainRate <= 0.001, $"default plain false-fix rate {defRow.PlainRate:P3}");
        Assert.True(defRow.PunctRate <= 0.001, $"default punctuated false-fix rate {defRow.PunctRate:P3}");
        Assert.True(defRow.MeanRecall >= 0.85, $"default mean recall {defRow.MeanRecall:P1}");
    }

    private static string Fmt(Row r) =>
        $"  m={r.M:F1} s={r.S:F1} e={r.E:F1} | plainFF En {r.PlainEn}/{r.PlainEnN} ({(double)r.PlainEn / r.PlainEnN:P3}) He {r.PlainHe}/{r.PlainHeN} ({(double)r.PlainHe / r.PlainHeN:P3}) " +
        $"| punctFF En {r.PunctEn}/{r.PunctEnN} ({(double)r.PunctEn / r.PunctEnN:P3}) He {r.PunctHe}/{r.PunctHeN} ({(double)r.PunctHe / r.PunctHeN:P3}) " +
        $"| recall EnOnHe {r.RecallEnOnHe:P1} HeOnEn {r.RecallHeOnEn:P1} mean {r.MeanRecall:P1} | combined plain {r.PlainRate:P3} punct {r.PunctRate:P3}";

    [Fact]
    public void Evaluating_a_word_takes_microseconds()
    {
        var detector = DefaultDetector();
        var samples = He.Value.Words.Entries.Take(5_000).Select(e => Map.ToKeys(e.Word, Lang.He)).ToList();
        foreach (var keys in samples) detector.Evaluate(keys, Lang.En); // warm-up
        var stopwatch = Stopwatch.StartNew();
        foreach (var keys in samples) detector.Evaluate(keys, Lang.En);
        double averageUs = stopwatch.Elapsed.TotalMicroseconds / samples.Count;
        _output.WriteLine($"average {averageUs:F1} µs per word");
        Assert.True(averageUs < 100, $"average {averageUs:F1} µs per word");
    }
}
