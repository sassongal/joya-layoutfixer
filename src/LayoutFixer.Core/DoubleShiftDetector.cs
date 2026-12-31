namespace LayoutFixer.Core;

public enum ManualHotkey { DoubleShift, Pause }

/// Shift tapped twice on its own (no other key between, no Ctrl/Alt/Win) within MaxGapMs.
public sealed class DoubleShiftDetector
{
    private enum State { Idle, FirstDown, FirstUp, SecondDown }

    private State _state;
    private long _firstUpAt;
    private long _downAt;

    public int MaxGapMs { get; set; } = 300;

    /// A tap is a short press: a Shift held longer than this is not part of a double tap.
    public int MaxHoldMs { get; set; } = 400;

    /// Mouse click or focus change: a Shift+click between the taps must not count.
    public void Reset() => _state = State.Idle;

    /// Returns true on the release that completes a double tap.
    public bool OnKey(int vk, bool isDown, bool otherModifierHeld, long nowMs)
    {
        if (!Vk.IsShift(vk))
        {
            if (isDown) _state = State.Idle;
            return false;
        }
        if (otherModifierHeld)
        {
            _state = State.Idle;
            return false;
        }

        switch (_state)
        {
            case State.Idle:
                if (isDown) { _state = State.FirstDown; _downAt = nowMs; }
                break;
            case State.FirstDown:
                if (!isDown)
                {
                    if (nowMs - _downAt > MaxHoldMs) _state = State.Idle;
                    else { _state = State.FirstUp; _firstUpAt = nowMs; }
                }
                break;
            case State.FirstUp:
                if (isDown)
                {
                    _state = nowMs - _firstUpAt <= MaxGapMs ? State.SecondDown : State.FirstDown;
                    _downAt = nowMs;
                }
                break;
            case State.SecondDown:
                if (!isDown)
                {
                    bool tap = nowMs - _downAt <= MaxHoldMs;
                    _state = State.Idle;
                    return tap;
                }
                break;
        }
        return false;
    }
}
