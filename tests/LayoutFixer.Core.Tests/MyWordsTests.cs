namespace LayoutFixer.Core.Tests;

/// Learning words from a text the user picked, with the real word lists.
public sealed class MyWordsTests : IDisposable
{
    private static readonly LayoutMap Map = LayoutMap.CreateStandard();
    private readonly string _folder = Directory.CreateTempSubdirectory("joya-words").FullName;
    private readonly LearnedWords _learned = new();
    private readonly Detector _detector;

    public MyWordsTests()
    {
        StreamReader Open(string file) => new(Path.Combine(AppContext.BaseDirectory, "data", file));
        Lexicon Words(Lang lang, string file) { using var r = Open(file); return new Lexicon(WordList.Load(lang, r)); }
        WordModel Model(Lang lang, string file) { using var r = Open(file); return WordModel.Load(lang, r); }
        _detector = new Detector(Map, Words(Lang.En, "en_50k.txt"), Words(Lang.He, "he_50k.txt"), _learned, 0, Model(Lang.En, "en_model.txt"), Model(Lang.He, "he_model.txt"));
        new Settings().ConfigureDetector(_detector);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private IReadOnlyList<string> Learn(string text) => MyWords.Learn(text, Map, _detector, _learned);
    private bool IsFixed(string word, Lang lang) => _detector.Evaluate(Map.ToKeys(word, lang), lang.Other()).Fix;

    [Fact]
    public void Words_that_repeat_are_learned_and_then_fixed()
    {
        Assert.False(IsFixed("גרבלונק", Lang.He));
        Assert.Equal(["גרבלונק", "quorblix"], Learn("פגישה עם גרבלונק היום. גרבלונק אישר!\nהחוזה עם Quorblix נחתם, quorblix שילמו. אולי טעותת הקלדה\nשוב גרבלונק"));
        Assert.True(IsFixed("גרבלונק", Lang.He));
        Assert.True(IsFixed("בגרבלונק", Lang.He)); // with a prefix
        Assert.True(IsFixed("quorblix", Lang.En));
    }

    [Fact]
    public void A_list_needs_each_word_only_once() => Assert.Equal(["quorblix", "גרבלונק"], Learn("Quorblix\r\nגרבלונק\r\n").Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("שלום שלום היום היום hello hello")]                         // known already
    [InlineData("https://a.co/zzzq https://a.co/zzzq x1y2z3 x1y2z3 fooBarz fooBarz a@zzzq.com a@zzzq.com")]
    [InlineData("akuo akuo יקךךם יקךךם")]                                   // text that was typed on the wrong layout
    [InlineData("")]
    public void Nothing_to_learn(string text)
    {
        Assert.Empty(Learn(text));
        Assert.Empty(_learned.MyWords);
    }

    [Fact]
    public void A_chat_export_teaches_names_but_not_its_dates()
    {
        string chat = string.Join('\n', Enumerable.Range(1, 5).Select(i => $"[{i}.12.2026, 19:0{i}:11] זרובינסקי: \u200Fמה קורה"));
        Assert.Equal(["זרובינסקי"], Learn(chat));
    }

    [Fact]
    public void They_are_saved_and_can_be_forgotten()
    {
        Learn("גרבלונק\nQuorblix");
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"));
        store.Save(new Settings { Learned = _learned });
        Assert.Equal(["en:quorblix", "he:גרבלונק"], store.Load().Learned.MyWords.Order(StringComparer.Ordinal));
        _learned.Forget("en:quorblix");
        Assert.False(_detector.IsWord(Lang.En, "quorblix"));
        _learned.ForgetMyWords();
        Assert.False(IsFixed("גרבלונק", Lang.He));
    }

    [Fact]
    public void There_is_a_limit()
    {
        const string letters = "בגדהוזחט";
        var words = Enumerable.Range(0, 6000).Select(i => "קצ" + string.Concat(Enumerable.Range(0, 5).Select(d => letters[(i >> (3 * d)) & 7])) + "קצ");
        Assert.InRange(Learn(string.Join('\n', words)).Count, 1, MyWords.Most);
        Assert.InRange(_learned.MyWords.Count, 1, MyWords.Most);
    }
}
