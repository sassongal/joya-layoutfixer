using Xunit.Abstractions;

namespace LayoutFixer.Core.Tests;

/// Words typed while Caps Lock is on by mistake, with the real word lists.
public class CapsLockTests(ITestOutputHelper output)
{
    private static readonly LayoutMap Map = LayoutMap.CreateStandard();
    private static readonly Lazy<Detector> Shared = new(() => NewDetector(new LearnedWords()));

    private static Detector NewDetector(LearnedWords learned)
    {
        StreamReader Open(string file) => new(Path.Combine(AppContext.BaseDirectory, "data", file));
        Lexicon Words(Lang lang, string file) { using var r = Open(file); return new Lexicon(WordList.Load(lang, r)); }
        WordModel Model(Lang lang, string file) { using var r = Open(file); return WordModel.Load(lang, r); }
        var d = new Detector(Map, Words(Lang.En, "en_50k.txt"), Words(Lang.He, "he_50k.txt"), learned, 0, Model(Lang.En, "en_model.txt"), Model(Lang.He, "he_model.txt"));
        new Settings().ConfigureDetector(d);
        return d;
    }

    /// Presses the keys that spell <paramref name="keys"/> on the English layout (a capital means Shift) until Caps Lock goes off.
    private static string Type(string keys, Lang active, out Lang layout, bool careful = false)
    {
        var session = new TypingSession(Map, Shared.Value, new LearnedWords());
        string screen = "";
        bool caps = true;
        long time = 0;
        foreach (char c in keys)
        {
            var context = new TypingContext(active, true, true, true, careful);
            var key = c == ' ' ? new KeyStroke(Vk.Space, false) : Map.ToKeys(c.ToString(), Lang.En)[0];
            if (session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, time += 60, caps), context).Command is { } fix)
            {
                screen = screen[..^fix.Backspaces] + fix.Text;
                active = fix.SwitchTo;
                if (fix.CapsOff) caps = false;
            }
            screen += c == ' ' ? " " : Map.Render([key with { Caps = caps }], active);
        }
        layout = active;
        return screen;
    }

    [Theory]
    [InlineData("akuo nv akunl ", Lang.En, "שלום מה שלומך ", Lang.He)]
    [InlineData("akuo nv akunl ", Lang.He, "שלום מה שלומך ", Lang.He)]   // the Hebrew layout prints capitals too
    [InlineData("nv akunl ", Lang.En, "מה שלומך ", Lang.He)]              // a short word goes along with the next
    [InlineData("Hello there ", Lang.En, "Hello there ", Lang.En)]        // was "hELLO"
    public void Caps_lock_left_on_is_fixed_and_turned_off(string keys, Lang active, string expected, Lang layout)
    {
        Assert.Equal(expected, Type(keys, active, out var after));
        Assert.Equal(layout, after);
    }

    [Theory]
    [InlineData("nasa html usa iphone nato covid ", Lang.En)]
    [InlineData("nasa html usa iphone nato covid ", Lang.He)]
    [InlineData("this is very important ", Lang.En)]
    [InlineData("select from where order by ", Lang.En)]
    public void Capitals_that_were_meant_stay(string keys, Lang active) => Assert.Equal(keys.ToUpperInvariant(), Type(keys, active, out _));

    [Fact]
    public void Careful_mode_leaves_capitals_alone() => Assert.Equal("AKUO ", Type("akuo ", Lang.En, out _, careful: true));

    [Fact]
    public void Two_shift_taps_turn_capitals_into_Hebrew()
    {
        var session = new TypingSession(Map, Shared.Value, new LearnedWords());
        foreach (var key in Map.ToKeys("zzz", Lang.En)) session.OnKey(new KeyInput(key.Vk, true, false, false, false, false, 0, Caps: true), new TypingContext(Lang.En, true, false));
        var command = session.BuildManualCommand(100)!;
        Assert.Equal((3, "זזז", Lang.He, true), (command.Backspaces, command.Text, command.SwitchTo, command.CapsOff));
    }

    [Fact]
    public void Undoing_it_twice_teaches_the_app_to_leave_it()
    {
        var learned = new LearnedWords();
        learned.RecordUndo(Lang.En, "AKUO");
        learned.RecordUndo(Lang.En, "AKUO");
        var keys = Map.ToKeys("akuo", Lang.En).Select(key => key with { Caps = true }).ToList();
        Assert.False(NewDetector(learned).Evaluate(keys, Lang.En).Fix);
        Assert.True(Shared.Value.Evaluate(keys, Lang.En).Fix);
    }

    [Fact]
    public void Hardly_any_English_word_in_capitals_is_changed_and_most_Hebrew_words_are_found()
    {
        using var english = new StreamReader(Path.Combine(AppContext.BaseDirectory, "data", "en_50k.txt"));
        using var hebrew = new StreamReader(Path.Combine(AppContext.BaseDirectory, "data", "he_50k.txt"));
        bool Fixed(string word, Lang lang)
        {
            try { return Shared.Value.Evaluate([.. Map.ToKeys(word, lang).Select(key => key with { Caps = true })], Lang.En).Fix; }
            catch (ArgumentException) { return false; }
        }
        var wrong = WordList.Load(Lang.En, english).Entries.Where(e => Fixed(e.Word, Lang.En)).Select(e => e.Word).ToList();
        var words = WordList.Load(Lang.He, hebrew).Entries.Take(5000).Where(e => e.Word.Length >= 4).ToList();
        int found = words.Count(e => Fixed(e.Word, Lang.He));
        output.WriteLine($"wrong {wrong.Count}: {string.Join(' ', wrong)}; found {found}/{words.Count}");
        Assert.True(wrong.Count <= 5, string.Join(' ', wrong));
        Assert.True(found >= words.Count * 0.85, $"{found}/{words.Count}");
    }
}
