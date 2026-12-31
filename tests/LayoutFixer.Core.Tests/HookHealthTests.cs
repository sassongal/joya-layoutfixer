using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class HookHealthTests
{
    [Fact]
    public void Hooks_that_saw_the_latest_input_are_healthy()
    {
        Assert.Equal((false, false), HookHealth.Stale(lastInput: 10_000, keyboardTick: 10_000, mouseTick: 10_000, now: 12_000));
    }

    [Fact]
    public void Mouse_use_alone_does_not_make_an_idle_keyboard_hook_stale()
    {
        Assert.Equal((false, false), HookHealth.Stale(lastInput: 10_000, keyboardTick: 1_000, mouseTick: 10_005, now: 12_000));
    }

    [Fact]
    public void A_dead_keyboard_hook_is_found_even_while_the_mouse_hook_is_busy()
    {
        // The mouse hook saw a move at 9 000; the key at 10 000 reached neither hook. Taking the newer of the two
        // hook times would hide this.
        var stale = HookHealth.Stale(lastInput: 10_000, keyboardTick: 5_000, mouseTick: 9_000, now: 10_500);
        Assert.True(stale.Keyboard);
        Assert.False(stale.Mouse); // it lags by less than the limit
    }

    [Fact]
    public void Input_that_no_hook_saw_marks_every_hook_that_lags_far_behind()
    {
        Assert.Equal((true, true), HookHealth.Stale(lastInput: 10_000, keyboardTick: 5_000, mouseTick: 6_000, now: 10_500));
    }

    [Fact]
    public void Input_that_just_arrived_is_given_time_to_reach_the_hooks()
    {
        Assert.Equal((false, false), HookHealth.Stale(lastInput: 10_000, keyboardTick: 5_000, mouseTick: 5_000, now: 10_100));
    }

    [Fact]
    public void Tick_wrap_around_is_handled()
    {
        uint before = uint.MaxValue - 1_000;
        Assert.Equal((false, false), HookHealth.Stale(lastInput: 500, keyboardTick: 500, mouseTick: before, now: 2_000));
        Assert.True(HookHealth.Stale(lastInput: 2_000, keyboardTick: before, mouseTick: 1_500, now: 2_500).Keyboard);
    }
}
