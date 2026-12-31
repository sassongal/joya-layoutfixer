using LayoutFixer.Core;

namespace LayoutFixer.Bridge;

/// Mac key codes (kVK_*) to the Windows key codes that LayoutFixer.Core works with. Both name physical keys, so this is a table.
public static class MacKeys
{
    /// Not a key that prints, edits or modifies: arrows, Home, F1... TypingSession forgets the current word on it.
    public const int Other = 0x07;

    private static readonly Dictionary<int, int> Table = Build();

    public static int ToVk(int keyCode) => Table.GetValueOrDefault(keyCode, Other);

    private static Dictionary<int, int> Build()
    {
        var table = new Dictionary<int, int>
        {
            [24] = 0xBB, [27] = 0xBD, [30] = 0xDD, [33] = 0xDB, [39] = 0xDE, [41] = 0xBA, [42] = 0xDC, [43] = 0xBC, [44] = 0xBF,
            [47] = 0xBE, [50] = 0xC0, [10] = 0xE2, // 10: the extra key next to left Shift on European keyboards
            [36] = Vk.Enter, [76] = Vk.Enter, [48] = Vk.Tab, [49] = Vk.Space, [51] = Vk.Back, [53] = Vk.Escape,
            [56] = Vk.LShift, [60] = Vk.RShift, [57] = Vk.Capital, [58] = Vk.LMenu, [61] = Vk.RMenu,
            // Command does what Ctrl does on Windows (copy, paste, shortcuts); Control takes the place of the Windows key.
            [55] = Vk.LControl, [54] = Vk.RControl, [59] = Vk.LWin, [62] = Vk.RWin,
        };
        int[] letters = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6]; // a..z
        for (int i = 0; i < letters.Length; i++) table[letters[i]] = 0x41 + i;
        int[] digits = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25]; // 0..9
        for (int i = 0; i < digits.Length; i++) table[digits[i]] = 0x30 + i;
        return table;
    }
}
