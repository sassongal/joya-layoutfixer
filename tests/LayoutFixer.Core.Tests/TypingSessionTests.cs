using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class TypingSessionTests
{
    private readonly LearnedWords _learned = new();
    private readonly TypingSession _session;
    private long _time = 10_000;

    public TypingSessionTests() => _session = new TypingSession(TestData.Map, TestData.Detector(_learned), _learned);

    private KeyResult Press(int vk, bool shift = false, bool ctrl = false, Lang layout = Lang.En, bool auto = true, bool mid = false)
    {
        _time += 40;
        var context = new TypingContext(layout, auto, mid);
        var result = _session.OnKey(new KeyInput(vk, true, shift, ctrl, false, false, _time), context);
        if (result.Command is { } command) _session.ApplyLearning(command); // as the app does once it typed the command
        _session.OnKey(new KeyInput(vk, false, shift, ctrl, false, false, _time + 10), context);
        return result;
    }

    /// Presses the physical keys spelled by <paramref name="keysAsEnglish"/> while <paramref name="layout"/> is active.
    private List<KeyResult> Type(string keysAsEnglish, Lang layout, bool auto = true, bool mid = false)
    {
        var results = new List<KeyResult>();
        foreach (var ch in keysAsEnglish)
        {
            if (ch == ' ') { results.Add(Press(Vk.Space, layout: layout, auto: auto, mid: mid)); continue; }
            var key = TestData.Keys(ch.ToString())[0];
            results.Add(Press(key.Vk, key.Shift, layout: layout, auto: auto, mid: mid));
        }
        return results;
    }

    [Fact]
    public void Fixes_a_wrong_layout_word_when_space_is_pressed()
    {
        var results = Type("capv ", Lang.En);
        Assert.All(results.Take(4), r => Assert.Equal(KeyAction.Pass, r.Action));
        Assert.Equal(KeyAction.Block, results[4].Action);
        Assert.Equal(new ReplaceCommand(4, "בשפה", Lang.He, true), results[4].Command);
    }

    [Fact]
    public void The_next_word_in_the_new_layout_is_left_alone()
    {
        Type("capv ", Lang.En);
        Assert.All(Type("vpufv ", Lang.He), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Correct_english_passes_through()
    {
        Assert.All(Type("hello world ", Lang.En), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Fixes_english_typed_on_the_hebrew_layout()
    {
        var results = Type("hello ", Lang.He);
        Assert.Equal(new ReplaceCommand(5, "hello", Lang.En, true), results[5].Command);
    }

    [Fact]
    public void An_undo_teaches_never_fix_only_once_the_app_applies_it()
    {
        Type("capv ", Lang.En);
        _time += 40;
        var undo = _session.OnKey(new KeyInput(Vk.Back, true, false, false, false, false, _time), new TypingContext(Lang.He, true, false));
        Assert.Equal(new LearnAction(LearnKind.NeverFix, Lang.En, "capv"), undo.Command!.Learn);
        Assert.False(_learned.IsNeverFix(Lang.En, "capv")); // dropped undos (late, paused, focus moved) teach nothing
        _session.ApplyLearning(undo.Command);
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.En, "capv")));
    }

    [Fact]
    public void Backspace_right_after_a_fix_undoes_it_and_learns()
    {
        Type("capv ", Lang.En);
        var undo = Press(Vk.Back, layout: Lang.He);
        Assert.Equal(KeyAction.Block, undo.Action);
        Assert.Equal(new ReplaceCommand(5, "capv ", Lang.En, false), undo.Command);
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.En, "capv")));
        // One undo may be a typo being corrected, so the word is still fixed; after the second it is left alone.
        Assert.Equal(KeyAction.Block, Type("capv ", Lang.En)[4].Action);
        Press(Vk.Back, layout: Lang.He);
        Assert.Equal(KeyAction.Pass, Type("capv ", Lang.En)[4].Action);
    }

    [Fact]
    public void Backspace_after_another_key_is_a_normal_backspace()
    {
        Type("capv ", Lang.En);
        Type("a", Lang.He);
        Assert.Equal(KeyResult.PassThrough, Press(Vk.Back, layout: Lang.He));
    }

    [Fact]
    public void A_borderline_word_is_fixed_together_with_the_next_word()
    {
        var results = Type("ct capv ", Lang.En);
        Assert.Equal(KeyAction.Pass, results[2].Action);
        Assert.Equal(new ReplaceCommand(7, "בא בשפה", Lang.He, true), results[7].Command);
    }

    [Fact]
    public void Enter_fixes_the_word_but_cannot_be_undone()
    {
        Type("capv", Lang.En);
        var enter = Press(Vk.Enter);
        Assert.Equal(new ReplaceCommand(4, "בשפה", Lang.He, true), enter.Command);
        Assert.Equal(KeyResult.PassThrough, Press(Vk.Back, layout: Lang.He));
    }

    [Fact]
    public void No_fix_right_after_a_paste()
    {
        Press(Vk.V, ctrl: true);
        Assert.Equal(KeyAction.Pass, Type("capv ", Lang.En)[4].Action);
        _time += 2_000;
        Assert.Equal(KeyAction.Block, Type("capv ", Lang.En)[4].Action);
    }

    [Fact]
    public void No_fix_when_auto_fix_is_not_allowed()
    {
        Assert.All(Type("capv ", Lang.En, auto: false), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Navigation_keys_start_a_new_word()
    {
        Type("cap", Lang.En);
        Press(Vk.Left);
        Assert.All(Type("v ", Lang.En), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Mid_word_fix_switches_after_an_impossible_start()
    {
        var results = Type("aku", Lang.En, mid: true);
        Assert.Equal(new ReplaceCommand(2, "שלו", Lang.He, false), results[2].Command);
        Assert.All(Type("o ", Lang.He, mid: true), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Backspace_right_after_a_mid_word_fix_undoes_it_and_the_word_stays_unfixed()
    {
        var results = Type("aku", Lang.En, mid: true);
        Assert.Equal(KeyAction.Block, results[2].Action);
        var undo = Press(Vk.Back, layout: Lang.He, mid: true);
        Assert.Equal(KeyAction.Block, undo.Action);
        Assert.Equal(new ReplaceCommand(3, "aku", Lang.En, false), undo.Command);
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.En, "aku")));
        Assert.All(Type("o ", Lang.En, mid: true), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Backspace_after_the_space_of_a_mid_word_fixed_word_undoes_the_whole_word()
    {
        Type("aku", Lang.En, mid: true);
        Assert.All(Type("o ", Lang.He, mid: true), r => Assert.Equal(KeyAction.Pass, r.Action));
        var undo = Press(Vk.Back, layout: Lang.He);
        Assert.Equal(new ReplaceCommand(5, "akuo ", Lang.En, false), undo.Command);
        Assert.Equal(KeyAction.Block, undo.Action);
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.En, "akuo")));
    }

    [Fact]
    public void Mid_word_undo_window_closes_with_the_next_key()
    {
        Type("aku", Lang.En, mid: true);
        Type("o", Lang.He, mid: true);
        Assert.Equal(KeyResult.PassThrough, Press(Vk.Back, layout: Lang.He, mid: true));
        Assert.False(_learned.IsNeverFix(Lang.En, "aku"));
    }

    [Fact]
    public void Backspacing_a_word_to_empty_starts_a_fresh_word()
    {
        Type("aku", Lang.En, mid: true);
        Type("o", Lang.He, mid: true);
        for (int i = 0; i < 4; i++) Press(Vk.Back, layout: Lang.He, mid: true);
        var results = Type("capv ", Lang.En);
        Assert.Equal(new ReplaceCommand(4, "בשפה", Lang.He, true), results[4].Command);
    }

    [Theory]
    [InlineData(Vk.LWin)]
    [InlineData(Vk.RWin)]
    [InlineData(Vk.LMenu)]
    [InlineData(Vk.RMenu)]
    [InlineData(Vk.Menu)]
    public void A_bare_alt_or_win_key_resets_the_word(int vk)
    {
        Type("capv", Lang.En);
        Press(vk);
        Assert.All(Type(" ", Lang.En), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void A_bare_shift_does_not_reset_the_word()
    {
        Type("capv", Lang.En);
        Press(Vk.Shift);
        Assert.Equal(KeyAction.Block, Type(" ", Lang.En)[0].Action);
    }

    [Fact]
    public void No_fix_when_the_user_switched_layout_by_hand_before_the_terminator()
    {
        Type("capv", Lang.En);
        Assert.Equal(KeyResult.PassThrough, Press(Vk.Space, layout: Lang.He));
    }

    [Fact]
    public void Backspace_inside_a_word_edits_it_before_the_fix()
    {
        Type("capvx", Lang.En);
        Press(Vk.Back);
        var space = Type(" ", Lang.En)[0];
        Assert.Equal(new ReplaceCommand(4, "בשפה", Lang.He, true), space.Command);
    }

    [Fact]
    public void Backspace_at_the_start_of_a_word_passes()
    {
        Assert.Equal(KeyResult.PassThrough, Press(Vk.Back));
    }

    [Fact]
    public void Switching_layout_mid_word_starts_a_new_word()
    {
        Type("ca", Lang.En);
        Assert.All(Type("pv ", Lang.He), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Theory]
    [InlineData(0x24, false)] // Home
    [InlineData(0x2E, false)] // Delete
    [InlineData(Vk.Escape, false)]
    [InlineData(0x41, true)] // Ctrl+A
    public void Cursor_and_shortcut_keys_reset_the_word(int vk, bool ctrl)
    {
        Type("ca", Lang.En);
        Press(vk, ctrl: ctrl);
        Assert.All(Type("pv ", Lang.En), r => Assert.Equal(KeyAction.Pass, r.Action));
    }

    [Fact]
    public void Backspace_after_a_second_space_is_a_normal_backspace()
    {
        Type("capv ", Lang.En);
        Press(Vk.Space, layout: Lang.He);
        Assert.Equal(KeyResult.PassThrough, Press(Vk.Back, layout: Lang.He));
    }

    [Fact]
    public void Undoing_a_fix_of_hebrew_layout_text_switches_back_to_hebrew_and_learns_it()
    {
        Type("hello ", Lang.He);
        string original = TestData.Map.Render(TestData.Keys("hello"), Lang.He);
        var undo = Press(Vk.Back, layout: Lang.En);
        Assert.Equal(new ReplaceCommand(6, original + " ", Lang.He, false), undo.Command);
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.He, TokenFilter.Core(original))));
    }
}
