namespace LayoutFixer.Core;

public static class Vk
{
    public const int Back = 0x08, Tab = 0x09, Enter = 0x0D, Shift = 0x10, Control = 0x11, Menu = 0x12,
        Pause = 0x13, Capital = 0x14, Escape = 0x1B, Space = 0x20, Left = 0x25, Insert = 0x2D,
        C = 0x43, V = 0x56, LWin = 0x5B, RWin = 0x5C,
        LShift = 0xA0, RShift = 0xA1, LControl = 0xA2, RControl = 0xA3, LMenu = 0xA4, RMenu = 0xA5;

    public static bool IsShift(int vk) => vk is Shift or LShift or RShift;

    public static bool IsModifier(int vk) => vk is Shift or LShift or RShift or Control or LControl or RControl
        or Menu or LMenu or RMenu or LWin or RWin or Capital;
}
