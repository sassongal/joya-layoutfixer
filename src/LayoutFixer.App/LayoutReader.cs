using System.Text;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

internal static class LayoutReader
{
    private static readonly int[] WordKeys =
    [
        .. Enumerable.Range(0x30, 10), // digits
        .. Enumerable.Range(0x41, 26), // letters
        .. Enumerable.Range(0xBA, 7),  // ; = , - . / `
        .. Enumerable.Range(0xDB, 4),  // [ \ ] '
    ];

    public static Lang? LangOf(IntPtr hkl) => ((long)hkl & 0x3FF) switch
    {
        0x09 => Lang.En,
        0x0D => Lang.He,
        _ => null,
    };

    /// Reads the installed English and Hebrew layouts. Throws when either is missing.
    public static (LayoutMap Map, IntPtr English, IntPtr Hebrew) Read()
    {
        int count = Win32.GetKeyboardLayoutList(0, null);
        var layouts = new IntPtr[count];
        Win32.GetKeyboardLayoutList(count, layouts);
        IntPtr english = layouts.FirstOrDefault(h => LangOf(h) == Lang.En);
        IntPtr hebrew = layouts.FirstOrDefault(h => LangOf(h) == Lang.He);
        if (english == IntPtr.Zero || hebrew == IntPtr.Zero)
            throw new InvalidOperationException("צריך גם מקלדת עברית וגם מקלדת אנגלית. הוסיפו אותן ב-Windows תחת הגדרות > זמן ושפה > שפה ואזור, והפעילו שוב.\n\n" +
                "Both an English and a Hebrew keyboard are needed. Add them in Windows Settings > Time & language > Language & region, then start the app again.");

        var map = new LayoutMap();
        var state = new byte[256];
        var buffer = new StringBuilder(8);
        var mapped = new int[2];
        foreach (var (lang, hkl) in new[] { (Lang.En, english), (Lang.He, hebrew) })
            foreach (var vk in WordKeys)
                foreach (var (shift, caps) in new[] { (false, false), (true, false), (false, true), (true, true) })
                {
                    state[0x14] = caps ? (byte)1 : (byte)0;
                    state[0x10] = shift ? (byte)0x80 : (byte)0;
                    buffer.Clear();
                    uint scan = Win32.MapVirtualKeyEx((uint)vk, 0, hkl);
                    int written = Win32.ToUnicodeEx((uint)vk, scan, state, buffer, buffer.Capacity, Win32.TOUNICODE_NO_STATE_CHANGE, hkl);
                    if (written == 1 && buffer.Length == 1 && !char.IsControl(buffer[0])) // a key that prints nothing may answer with an empty character
                    {
                        map.Add(lang, new KeyStroke(vk, shift, caps), buffer[0]);
                        if (!caps) mapped[(int)lang]++;
                    }
                }
        // Layout handles and counts only: never characters.
        Log.Info($"keyboard layouts installed: {count}; chosen en=0x{(long)english:X} he=0x{(long)hebrew:X}; " +
            $"keys mapped en={mapped[(int)Lang.En]} he={mapped[(int)Lang.He]} of {WordKeys.Length * 2} each");
        return (map, english, hebrew);
    }
}
