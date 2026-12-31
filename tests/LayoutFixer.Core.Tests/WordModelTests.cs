using LayoutFixer.Core;
using Xunit.Abstractions;

namespace LayoutFixer.Core.Tests;

/// The shipped detector (word models) on real words and on whole sentences typed on the wrong layout.
public class WordModelTests(ITestOutputHelper output)
{
    private static readonly LayoutMap Map = LayoutMap.CreateStandard();
    private static readonly Lazy<(Lexicon En, Lexicon He, WordModel EnModel, WordModel HeModel)> Data = new(() =>
        (new Lexicon(Words(Lang.En, "en_50k.txt")), new Lexicon(Words(Lang.He, "he_50k.txt")), Model(Lang.En, "en_model.txt"), Model(Lang.He, "he_model.txt")));

    private static StreamReader Open(string file) => new(Path.Combine(AppContext.BaseDirectory, "data", file));
    private static WordList Words(Lang lang, string file) { using var r = Open(file); return WordList.Load(lang, r); }
    private static WordModel Model(Lang lang, string file) { using var r = Open(file); return WordModel.Load(lang, r); }

    private static Detector NewDetector()
    {
        var d = new Detector(Map, Data.Value.En, Data.Value.He, new LearnedWords(), 0, Data.Value.EnModel, Data.Value.HeModel);
        new Settings().ConfigureDetector(d);
        return d;
    }

    private static List<KeyStroke>? Keys(string word, Lang lang)
    {
        try { return Map.ToKeys(word, lang); }
        catch (ArgumentException) { return null; }
    }

    [Theory]
    [InlineData("הוא")] [InlineData("היא")] [InlineData("של")] [InlineData("יותר")] [InlineData("כדי")] [InlineData("אפשר")]
    [InlineData("סבבה")] [InlineData("וואטסאפ")] [InlineData("אוטומציה")] [InlineData("ברייטסייד")] [InlineData("פרומפט")] [InlineData("תודה,")]
    public void Hebrew_typed_on_the_English_layout_is_fixed(string word) =>
        Assert.True(NewDetector().Evaluate(Keys(word, Lang.He)!, Lang.En).Fix);

    [Theory]
    [InlineData("the")] [InlineData("and")] [InlineData("that")] [InlineData("have")] [InlineData("don't")] [InlineData("I'm")]
    [InlineData("github")] [InlineData("Claude")] [InlineData("create")] [InlineData("prompt")]
    public void English_typed_on_the_Hebrew_layout_is_fixed(string word) =>
        Assert.True(NewDetector().Evaluate(Keys(word, Lang.En)!, Lang.He).Fix);

    [Fact]
    public void Correctly_typed_words_are_left_alone()
    {
        var detector = NewDetector();
        var broken = new List<string>();
        int total = 0;
        foreach (var (lang, file) in new[] { (Lang.En, "en_50k.txt"), (Lang.He, "he_50k.txt"), (Lang.En, "test/en_rare.txt"), (Lang.He, "test/he_rare.txt") })
            foreach (var (word, _) in Words(lang, file).Entries)
                if (Keys(word, lang) is { } keys) { total++; if (detector.Evaluate(keys, lang).Fix) broken.Add(word); }
        output.WriteLine($"{broken.Count} of {total}: {string.Join(' ', broken.Take(60))}");
        Assert.True(broken.Count <= total * 0.0005, $"{broken.Count} of {total}: {string.Join(' ', broken.Take(30))}");
    }

    [Fact]
    public void Common_words_are_recognised()
    {
        var detector = NewDetector();
        foreach (var lang in new[] { Lang.En, Lang.He })
        {
            var words = Words(lang, lang == Lang.En ? "en_50k.txt" : "he_50k.txt").Entries.Take(5000).Where(e => e.Word.Length >= 3).ToList();
            int hit = words.Count(e => Keys(e.Word, lang) is { } keys && detector.Evaluate(keys, lang.Other()).Fix);
            output.WriteLine($"{lang}: {hit}/{words.Count}");
            Assert.True(hit >= words.Count * 0.9, $"{lang}: {hit}/{words.Count}");
        }
    }

    [Theory]
    [InlineData("גם אם אין לי זמן היום", Lang.He)]
    [InlineData("עם מי אתה מדבר עכשיו", Lang.He)]
    [InlineData("היי מה קורה אחי", Lang.He)]
    [InlineData("תשלח לי את הקובץ בבקשה", Lang.He)]
    [InlineData("בשנת 1990 נולדתי בחיפה", Lang.He)]       // the number goes along with the words around it
    [InlineData("יש לי 10, אולי 12, שקלים", Lang.He)]
    [InlineData("so what do you want from me", Lang.En)]
    [InlineData("please send me the file", Lang.En)]
    [InlineData("yessss that is soooo good", Lang.En)]
    public void A_sentence_started_on_the_wrong_layout_ends_up_right(string sentence, Lang lang) =>
        Assert.Equal(sentence, TypeSentence(sentence, lang, lang.Other()));

    [Theory]
    [InlineData("דייייי כבר עם זה", Lang.He)]
    [InlineData("ברוווווור לגמרי", Lang.He)]
    [InlineData("הבית יקר מאוד", Lang.He)]
    [InlineData("we were 10, maybe 12, people", Lang.En)]
    public void A_sentence_typed_on_the_right_layout_is_left_alone(string sentence, Lang lang) =>
        Assert.Equal(sentence, TypeSentence(sentence, lang, lang));

    private static string TypeSentence(string sentence, Lang lang, Lang active)
    {
        var session = new TypingSession(Map, NewDetector(), new LearnedWords());
        string screen = "";
        long time = 0;
        foreach (var word in sentence.Split(' '))
        {
            foreach (var key in Map.ToKeys(word, lang))
            {
                session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, time += 60), new TypingContext(active, true, false));
                screen += Map.Render([key], active);
            }
            var result = session.OnKey(new KeyInput(Vk.Space, true, false, false, false, false, time += 60), new TypingContext(active, true, false));
            if (result.Command is { } fix)
            {
                screen = screen[..^fix.Backspaces] + fix.Text;
                active = fix.SwitchTo;
            }
            screen += " ";
        }
        return screen.TrimEnd();
    }

    [Theory]
    [InlineData("git status akuo ", "git status שלום ")]          // a Hebrew word after a command
    [InlineData("npm run build ", "npm run build ")]
    [InlineData("cd src ls tm fn kt ", "cd src ls tm fn kt ")]    // short tokens never fire alone
    public void Careful_mode_fixes_words_and_leaves_commands(string typed, string expected) => Assert.Equal(expected, TypeCarefully(typed, Lang.En));

    [Theory]
    [InlineData("git status ")] [InlineData("npm install ")] [InlineData("cd src ")] [InlineData("claude ")]
    public void Commands_typed_on_the_Hebrew_layout_are_fixed_in_careful_mode(string typed) => Assert.Equal(typed, TypeCarefully(typed, Lang.He));

    [Theory]
    [InlineData(Vk.Enter)] [InlineData(Vk.Tab)]
    public void Careful_mode_never_fixes_on_Enter_or_Tab(int terminator)
    {
        var session = new TypingSession(Map, NewDetector(), new LearnedWords());
        var context = new TypingContext(Lang.En, true, true, false, Careful: true);
        long time = 0;
        foreach (var key in Map.ToKeys("akuo", Lang.En)) session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, time += 60), context);
        Assert.Null(session.OnKey(new KeyInput(terminator, true, false, false, false, false, time += 60), context).Command);
    }

    /// Presses the physical keys that spell <paramref name="keys"/> in English while <paramref name="active"/> is on.
    private static string TypeCarefully(string keys, Lang active)
    {
        var session = new TypingSession(Map, NewDetector(), new LearnedWords());
        string screen = "";
        long time = 0;
        foreach (char c in keys)
        {
            var context = new TypingContext(active, true, true, false, Careful: true);
            if (c == ' ')
            {
                if (session.OnKey(new KeyInput(Vk.Space, true, false, false, false, false, time += 60), context).Command is { } fix)
                {
                    screen = screen[..^fix.Backspaces] + fix.Text;
                    active = fix.SwitchTo;
                }
                screen += " ";
                continue;
            }
            var key = Map.ToKeys(c.ToString(), Lang.En)[0];
            session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, time += 60), context);
            screen += Map.Render([key], active);
        }
        return screen;
    }

    /// Set LAYOUTFIXER_CODE to a folder: every token of its source files must survive careful mode.
    [Fact]
    public void Real_source_code_is_left_alone_in_careful_mode()
    {
        if (Environment.GetEnvironmentVariable("LAYOUTFIXER_CODE") is not { Length: > 0 } folder) return;
        var detector = NewDetector();
        var tokens = Directory.EnumerateFiles(folder, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => f.EndsWith(".ts") || f.EndsWith(".py") || f.EndsWith(".js") || f.EndsWith(".sh") || f.EndsWith(".cs")).Take(4000)
            .SelectMany(f => { try { return File.ReadAllText(f).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); } catch (IOException) { return []; } })
            .Where(t => t.All(char.IsAscii) && t.Length < 40).GroupBy(t => t).ToList();
        long total = tokens.Sum(t => (long)t.Count());
        var broken = tokens.Where(t => Keys(t.Key, Lang.En) is { } keys && detector.Evaluate(keys, Lang.En, careful: true).Fix).OrderByDescending(t => t.Count()).ToList();
        output.WriteLine($"{broken.Sum(t => t.Count())} of {total} tokens, {broken.Count} of {tokens.Count} distinct: {string.Join(' ', broken.Take(60).Select(t => t.Key))}");
        Assert.True(broken.Sum(t => t.Count()) <= total * 0.0002);
    }

    [Fact]
    public void One_undo_does_not_block_a_word_for_good_but_two_do()
    {
        var learned = new LearnedWords();
        learned.RecordUndo(Lang.He, "ברקשאק");
        Assert.False(learned.IsNeverFix(Lang.He, "ברקשאק"));
        learned.RecordUndo(Lang.He, "ברקשאק");
        Assert.True(learned.IsNeverFix(Lang.He, "ברקשאק"));
    }
}
