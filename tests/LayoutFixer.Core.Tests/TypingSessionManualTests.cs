using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class TypingSessionManualTests
{
    private readonly LearnedWords _learned = new();
    private readonly TypingSession _session;
    private long _time = 10_000;

    public TypingSessionManualTests() => _session = new TypingSession(TestData.Map, TestData.Detector(_learned), _learned);

    private KeyResult Press(int vk, bool shift = false, Lang layout = Lang.En, bool auto = false)
    {
        _time += 40;
        var context = new TypingContext(layout, auto, false);
        var result = _session.OnKey(new KeyInput(vk, true, shift, false, false, false, _time), context);
        _session.OnKey(new KeyInput(vk, false, shift, false, false, false, _time + 10), context);
        return result;
    }

    /// The hotkey as the app runs it: build the command and, once it is typed, apply what it teaches.
    private ReplaceCommand? Manual(long nowMs, bool learn = true)
    {
        var command = _session.BuildManualCommand(nowMs, learn);
        if (command is not null) _session.ApplyLearning(command);
        return command;
    }

    private void Type(string keysAsEnglish, Lang layout, bool auto = false)
    {
        foreach (var ch in keysAsEnglish)
        {
            if (ch == ' ') { Press(Vk.Space, layout: layout, auto: auto); continue; }
            var key = TestData.Keys(ch.ToString())[0];
            Press(key.Vk, key.Shift, layout, auto);
        }
    }

    [Fact]
    public void Has_no_manual_target_before_typing()
    {
        Assert.False(_session.HasManualTarget);
    }

    [Fact]
    public void The_word_being_typed_and_the_last_words_are_manual_targets()
    {
        Type("ye", Lang.He);
        Assert.True(_session.HasManualTarget);
        Type("s nv ", Lang.He);
        Assert.True(_session.HasManualTarget);
    }

    [Fact]
    public void An_auto_fix_that_can_be_undone_is_a_manual_target()
    {
        Type("capv ", Lang.En, auto: true);
        Assert.True(_session.HasManualTarget);
    }

    [Fact]
    public void A_reset_a_shift_arrow_or_a_ctrl_combination_leaves_no_manual_target()
    {
        // These are the ways a selection can come about; after them the hotkey must look at the selection instead.
        Type("yes", Lang.He);
        _session.Reset();
        Assert.False(_session.HasManualTarget);

        Type("yes", Lang.He);
        Press(Vk.Left, shift: true, layout: Lang.He);
        Assert.False(_session.HasManualTarget);

        Type("yes", Lang.He);
        _time += 40;
        _session.OnKey(new KeyInput(0x41 /* A */, true, false, true, false, false, _time), new TypingContext(Lang.He, false, false));
        Assert.False(_session.HasManualTarget);
    }

    [Fact]
    public void Converts_the_word_being_typed()
    {
        Type("yes", Lang.He);
        Assert.Equal(new ReplaceCommand(3, "yes", Lang.En, false), Manual(_time));
    }

    [Fact]
    public void Converts_the_last_word_with_its_space_and_a_second_press_converts_the_phrase()
    {
        Type("akuo nv ", Lang.En);
        Assert.Equal(new ReplaceCommand(3, "מה ", Lang.He, false), Manual(_time));
        Assert.Equal(new ReplaceCommand(8, "שלום מה ", Lang.He, false), Manual(_time + 500));
    }

    [Fact]
    public void A_late_second_press_converts_the_last_word_again()
    {
        Type("akuo nv ", Lang.En);
        Manual(_time);
        Assert.Equal(new ReplaceCommand(3, "nv ", Lang.En, false), Manual(_time + 2_000));
    }

    [Fact]
    public void Manual_right_after_an_auto_fix_undoes_it()
    {
        Type("capv ", Lang.En, auto: true);
        Assert.Equal(new ReplaceCommand(5, "capv ", Lang.En, false), Manual(_time));
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.En, "capv")));
    }

    [Fact]
    public void Fixing_an_unknown_word_by_hand_twice_teaches_always_fix()
    {
        Type("vbm ", Lang.En);
        Manual(_time);
        _time += 5_000;
        Type("vbm ", Lang.En);
        Manual(_time);
        Assert.True(_learned.IsAlwaysFix(Lang.En, "vbm"));
    }

    [Fact]
    public void Converting_a_real_word_by_hand_teaches_nothing()
    {
        Type("hello ", Lang.En);
        Manual(_time);
        _time += 5_000;
        Type("hello ", Lang.En);
        Manual(_time);
        Assert.False(_learned.IsAlwaysFix(Lang.En, "hello"));
    }

    [Fact]
    public void A_manual_fix_without_learning_converts_but_leaves_learned_words_untouched()
    {
        int changes = 0;
        _learned.Changed += () => changes++;
        Type("vbm ", Lang.En);
        Assert.NotNull(Manual(_time, learn: false));
        _time += 5_000;
        Type("vbm ", Lang.En);
        Assert.NotNull(Manual(_time, learn: false));
        Assert.False(_learned.IsAlwaysFix(Lang.En, "vbm"));
        Assert.Empty(_learned.ManualFixCounts);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void A_manual_undo_without_learning_undoes_but_learns_no_never_fix()
    {
        Type("capv ", Lang.En, auto: true);
        Assert.Equal(new ReplaceCommand(5, "capv ", Lang.En, false), Manual(_time, learn: false));
        Assert.False(_learned.IsNeverFix(Lang.En, "capv"));
    }

    [Fact]
    public void A_backspace_undo_without_learning_undoes_but_learns_no_never_fix()
    {
        Type("capv ", Lang.En, auto: true);
        var context = new TypingContext(Lang.He, true, false, LearningAllowed: false);
        var undo = _session.OnKey(new KeyInput(Vk.Back, true, false, false, false, false, _time += 40), context);
        Assert.Equal(new ReplaceCommand(5, "capv ", Lang.En, false), undo.Command);
        Assert.False(_learned.IsNeverFix(Lang.En, "capv"));
    }

    [Fact]
    public void A_manual_fix_or_undo_teaches_only_once_the_app_applies_it()
    {
        // The app applies the learning only after the conversion was typed; a dropped one teaches nothing.
        Type("vbm ", Lang.En);
        var fix = _session.BuildManualCommand(_time);
        Assert.Equal(new LearnAction(LearnKind.ManualFix, Lang.En, "vbm"), fix!.Learn);
        Assert.Empty(_learned.ManualFixCounts);
        _session.ApplyLearning(fix);
        Assert.Single(_learned.ManualFixCounts);

        _session.Reset();
        Type("capv ", Lang.En, auto: true);
        var undo = _session.BuildManualCommand(_time);
        Assert.Equal(new LearnAction(LearnKind.NeverFix, Lang.En, "capv"), undo!.Learn);
        Assert.False(_learned.IsNeverFix(Lang.En, "capv"));
        _session.ApplyLearning(undo);
        Assert.True(_learned.UndoCounts.ContainsKey(LearnedWords.Key(Lang.En, "capv")));
    }

    [Fact]
    public void Nothing_to_convert_returns_null() => Assert.Null(Manual(_time));

    [Fact]
    public void Double_shift_requests_a_manual_fix()
    {
        var context = new TypingContext(Lang.En, true, false);
        _session.OnKey(new KeyInput(Vk.LShift, true, true, false, false, false, 100), context);
        _session.OnKey(new KeyInput(Vk.LShift, false, false, false, false, false, 150), context);
        _session.OnKey(new KeyInput(Vk.LShift, true, true, false, false, false, 250), context);
        var result = _session.OnKey(new KeyInput(Vk.LShift, false, false, false, false, false, 300), context);
        Assert.True(result.ManualRequested);
        Assert.Equal(KeyAction.Pass, result.Action);
    }

    [Fact]
    public void Pause_requests_a_manual_fix_when_configured()
    {
        _session.Hotkey = ManualHotkey.Pause;
        var result = Press(Vk.Pause);
        Assert.Equal(KeyAction.Block, result.Action);
        Assert.True(result.ManualRequested);
    }

    [Fact]
    public void A_word_converted_by_hand_while_typing_is_not_auto_fixed_back()
    {
        Type("hel", Lang.En, auto: true);
        Assert.Equal(new ReplaceCommand(3, "יקך", Lang.He, false), Manual(_time));
        Type("lo", Lang.He, auto: true);
        var space = Press(Vk.Space, layout: Lang.He, auto: true);
        Assert.Equal(KeyResult.PassThrough, space);
    }
}
