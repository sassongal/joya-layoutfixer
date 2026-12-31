namespace LayoutFixer.Core;

/// A physical key (Windows virtual-key code), whether Shift was held and whether Caps Lock was on.
public readonly record struct KeyStroke(int Vk, bool Shift, bool Caps = false);
