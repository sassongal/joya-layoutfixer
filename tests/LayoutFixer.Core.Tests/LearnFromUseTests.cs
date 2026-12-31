namespace LayoutFixer.Core.Tests;

/// What the app takes from the way a person works: words typed before a field was checked, words corrected by hand, and the
/// language usually written in an app. A small screen and keyboard, with the real word lists.
public class LearnFromUseTests
{
    private static readonly LayoutMap Map = LayoutMap.CreateStandard();
    private readonly LearnedWords _learned = new();
    private readonly TypingSession _session;
    private Lang _lang = Lang.En;
    private string _screen = "", _app = "chat";
    private string? _hint;
    private bool _careful;
    private bool _allowed = true, _waiting, _learning = true;
    private long _time;

    public LearnFromUseTests()
    {
        StreamReader Open(string file) => new(Path.Combine(AppContext.BaseDirectory, "data", file));
        Lexicon Words(Lang lang, string file) { using var r = Open(file); return new Lexicon(WordList.Load(lang, r)); }
        WordModel Model(Lang lang, string file) { using var r = Open(file); return WordModel.Load(lang, r); }
        var detector = new Detector(Map, Words(Lang.En, "en_50k.txt"), Words(Lang.He, "he_50k.txt"), _learned, 0, Model(Lang.En, "en_model.txt"), Model(Lang.He, "he_model.txt"));
        new Settings().ConfigureDetector(detector);
        _session = new TypingSession(Map, detector, _learned);
    }

    /// Presses the keys that print <paramref name="keys"/> on the English layout. \b is Backspace, \n is Enter, | is the user switching the layout.
    private void Press(string keys)
    {
        foreach (char c in keys)
        {
            if (c == '|')
            {
                _session.OnKey(new KeyInput(Vk.LMenu, true, true, false, true, false, _time += 60), new TypingContext(_lang, _allowed, false, _learning, Waiting: _waiting, App: _app));
                _lang = _lang.Other();
                continue;
            }
            var key = c switch { ' ' => new KeyStroke(Vk.Space, false), '\b' => new(Vk.Back, false), '\n' => new(Vk.Enter, false), _ => Map.ToKeys(c.ToString(), Lang.En)[0] };
            var result = _session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, _time += 60),
                new TypingContext(_lang, _allowed, false, _learning, _careful, Waiting: _waiting, App: _app));
            _session.ApplyLearning(result.Learned);
            _hint = result.Hint;
            if (result.Command is { } fix)
            {
                Assert.EndsWith(fix.Before + (_screen.EndsWith(' ') ? " " : ""), _screen);
                _screen = _screen[..^fix.Backspaces] + fix.Text;
                _lang = fix.SwitchTo;
                if (!fix.ReplayBlockedKey) continue;
            }
            _screen = c switch { ' ' => _screen + " ", '\n' => _screen + "\n", '\b' => _screen[..^1], _ => _screen + Map.Render([key], _lang) };
        }
    }

    private void Wait() => (_allowed, _waiting) = (false, true);
    private void Answer(bool password) => (_allowed, _waiting) = (!password, false);

    [Theory]
    [InlineData("akuo ", "nv akunl ", "שלום מה שלומך ")]
    [InlineData("akuo nv ", "akunl ", "שלום מה שלומך ")]
    [InlineData("akuo ", "\n", "שלום \n")]            // a message of one word, sent
    [InlineData("akuo ", " ", "שלום  ")]
    [InlineData("hello ", "there ", "hello there ")]  // it was right
    [InlineData("akuo", " ", "שלום ")]                // the answer came in the middle of the word
    public void A_word_typed_before_the_field_was_checked_is_fixed_afterwards(string before, string after, string expected)
    {
        Wait();
        Press(before);
        Assert.Equal(before, _screen);
        Answer(password: false);
        Press(after);
        Assert.Equal(expected, _screen);
    }

    [Fact]
    public void It_stays_when_the_field_turns_out_to_hold_a_password()
    {
        Wait();
        Press("akuo ");
        Answer(password: true);
        Press("nv akunl ");
        Assert.Equal("akuo nv akunl ", _screen);
    }

    [Fact]
    public void It_stays_when_the_user_already_took_care_of_it()
    {
        Wait();
        Press("akuo \b\b\b\b\b|akuo ");
        Answer(password: false);
        Press("nv ");
        Assert.Equal("שלום מה ", _screen);
    }

    // "zugbr" is no word on either layout, so nothing fixes it by itself.
    [Fact]
    public void Retyping_a_missed_word_twice_on_the_other_layout_teaches_it()
    {
        for (int i = 0; i < 2; i++)
        {
            _screen = "";
            _lang = Lang.En;
            Press("zugbr \b\b\b\b\b\b|zugbr ");
            Assert.Equal("זוענר ", _screen);
            Press("\n");
        }
        _screen = "";
        _lang = Lang.En;
        Press("zugbr ");
        Assert.Equal("זוענר ", _screen);
        Assert.Contains("en:zugbr", _learned.AlwaysFix);
    }

    [Theory]
    [InlineData("zugbr\b\b\b\b\b|zugbs ")]             // another word
    [InlineData("zugbr\b\b\b\b\bzugbr ")]              // the same layout
    [InlineData("go\b\b|go ")]                         // "go" is a word: teaching it would break English
    public void Other_corrections_teach_nothing(string keys)
    {
        Press(keys);
        Assert.Empty(_learned.ManualFixCounts);
    }

    [Fact]
    public void Nothing_is_learned_where_learning_is_off()
    {
        _learning = false;
        Press("zugbr\b\b\b\b\b|zugbr ");
        Assert.Empty(_learned.ManualFixCounts);
    }

    [Fact]
    public void Deleting_the_space_continues_the_word()
    {
        _lang = Lang.He;
        Press("hel \blo ");
        Assert.Equal("hello ", _screen);
    }

    [Fact]
    public void In_an_app_where_Hebrew_is_written_an_unclear_word_is_Hebrew()
    {
        Press("thi ");
        Assert.Equal("thi ", _screen);              // nothing known yet
        _lang = Lang.He;
        Press("\nakuo nv akunl kjcr jhpv \n");      // Hebrew, on the right layout
        ComeFromAnotherApp(Lang.En);
        Press("thi ");
        Assert.Equal("אין ", _screen);
    }

    [Fact]
    public void But_not_after_the_user_chose_the_layout()
    {
        _lang = Lang.He;
        Press("akuo nv akunl kjcr jhpv \n");
        ComeFromAnotherApp(Lang.He);
        Press("|thi ");
        Assert.Equal("thi ", _screen);
    }

    [Fact]
    public void And_not_in_another_app()
    {
        _lang = Lang.He;
        Press("akuo nv akunl kjcr jhpv \n");
        _app = "mail";
        _lang = Lang.En;
        _session.Reset();
        _screen = "";
        Press("thi ");
        Assert.Equal("thi ", _screen);
    }

    private void ComeFromAnotherApp(Lang layout)
    {
        string app = _app;
        _session.Reset();
        _app = "other";
        _lang = layout;
        Press("\n");
        _app = app;
        _session.Reset();
        _screen = "";
    }

    [Theory]
    [InlineData("thi ", Lang.En, "אין")]
    [InlineData("re ", Lang.En, "רק")]
    [InlineData("so ", Lang.He, "so")]
    [InlineData("hello ", Lang.En, null)]
    [InlineData("do ", Lang.En, null)]        // "גם" is as likely, but asking about every "do" would only annoy
    [InlineData("the thi ", Lang.En, null)]   // in an English sentence it is a slip
    [InlineData("akuo ", Lang.En, null)]      // fixed, nothing to ask
    [InlineData("thi", Lang.En, null)]        // still being typed
    public void An_unclear_word_is_offered(string keys, Lang layout, string? expected)
    {
        _lang = layout;
        Press(keys);
        Assert.Equal(expected, _hint);
    }

    [Fact]
    public void Nothing_is_offered_in_a_terminal_or_while_the_field_is_unknown_or_after_the_user_switched()
    {
        _careful = true;
        Press("thi ");
        Assert.Null(_hint);
        (_careful, _app) = (false, "other");
        Wait();
        Press("\nthi ");
        Assert.Null(_hint);
        Answer(password: false);
        Press("\n||thi ");
        Assert.Null(_hint);
    }

    [Theory]
    [InlineData("was ")]
    [InlineData("what ")]
    [InlineData("want ")]
    public void English_words_with_w_are_found_on_the_Hebrew_layout(string word)
    {
        _lang = Lang.He;
        Press(word);
        Assert.Equal(word, _screen);
    }
}
