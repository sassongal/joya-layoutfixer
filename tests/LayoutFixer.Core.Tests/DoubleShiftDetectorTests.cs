using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class DoubleShiftDetectorTests
{
    private readonly DoubleShiftDetector _detector = new();

    private bool Shift(bool down, long time, bool otherModifier = false) =>
        _detector.OnKey(Vk.LShift, down, otherModifier, time);

    [Fact]
    public void Two_quick_taps_trigger_on_the_second_release()
    {
        Assert.False(Shift(true, 0));
        Assert.False(Shift(false, 60));
        Assert.False(Shift(true, 200));
        Assert.True(Shift(false, 260));
    }

    [Fact]
    public void A_slow_second_tap_does_not_trigger()
    {
        Shift(true, 0);
        Shift(false, 60);
        Shift(true, 500);
        Assert.False(Shift(false, 560));
    }

    [Fact]
    public void A_key_between_the_taps_cancels()
    {
        Shift(true, 0);
        Shift(false, 60);
        _detector.OnKey(0x41, true, false, 100);
        Shift(true, 150);
        Assert.False(Shift(false, 200));
    }

    [Fact]
    public void Alt_shift_never_triggers()
    {
        Shift(true, 0, true);
        Shift(false, 60, true);
        Shift(true, 120, true);
        Assert.False(Shift(false, 180, true));
    }

    [Fact]
    public void Auto_repeat_during_the_first_tap_is_ignored()
    {
        Shift(true, 0);
        Shift(true, 30);
        Shift(true, 60);
        Shift(false, 90);
        Shift(true, 200);
        Assert.True(Shift(false, 250));
    }

    [Fact]
    public void Triggers_again_after_a_completed_double_tap()
    {
        Shift(true, 0); Shift(false, 50); Shift(true, 100);
        Assert.True(Shift(false, 150));
        Shift(true, 1000); Shift(false, 1050); Shift(true, 1100);
        Assert.True(Shift(false, 1150));
    }

    [Fact]
    public void Reset_between_the_taps_cancels()
    {
        Shift(true, 0);
        Shift(false, 60);
        _detector.Reset();
        Shift(true, 200);
        Assert.False(Shift(false, 260));
    }

    [Fact]
    public void A_long_first_press_is_not_a_tap()
    {
        Shift(true, 0);
        Shift(false, 500);
        Shift(true, 600);
        Assert.False(Shift(false, 660));
    }

    [Fact]
    public void A_long_second_press_is_not_a_tap()
    {
        Shift(true, 0);
        Shift(false, 60);
        Shift(true, 200);
        Assert.False(Shift(false, 700));
    }

    [Fact]
    public void Auto_repeat_does_not_restart_the_hold_timer()
    {
        Shift(true, 0);
        Shift(true, 30);
        Shift(true, 60);
        Shift(false, 100);
        Shift(true, 200);
        Assert.True(Shift(false, 260));
    }
}
