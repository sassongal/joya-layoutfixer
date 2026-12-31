namespace LayoutFixer.Core;

/// Windows silently removes a low-level hook that once ran too slowly. Each hook is judged on its own last event
/// (never the newer of the two, which would let a busy mouse hook hide a dead keyboard hook).
public static class HookHealth
{
    public const int StaleMs = 2000;  // a hook this far behind the latest input, which it did not see, counts as dead
    public const int SeenMs = 50;     // a hook event this close to the latest input means the hook saw it
    public const int SettleMs = 250;  // input younger than this may still be on its way to the hooks

    /// All values are GetTickCount-style ticks (wrap-around safe). <paramref name="lastInput"/> comes from
    /// GetLastInputInfo, which does not say whether the input was a key or the mouse: when neither hook saw it, every
    /// hook that lags it by more than <see cref="StaleMs"/> is reported (reinstalling a healthy hook is harmless).
    public static (bool Keyboard, bool Mouse) Stale(uint lastInput, uint keyboardTick, uint mouseTick, uint now)
    {
        if (Lag(now, lastInput) < SettleMs) return (false, false);
        int keyboardLag = Lag(lastInput, keyboardTick), mouseLag = Lag(lastInput, mouseTick);
        if (keyboardLag <= SeenMs || mouseLag <= SeenMs) return (false, false);
        return (keyboardLag > StaleMs, mouseLag > StaleMs);
    }

    private static int Lag(uint later, uint earlier) => unchecked((int)(later - earlier));
}
