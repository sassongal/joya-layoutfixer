namespace LayoutFixer.Core;

/// A physical key (Windows virtual-key code) and whether Shift was held.
public readonly record struct KeyStroke(int Vk, bool Shift);
