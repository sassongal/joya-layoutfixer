using System.ComponentModel;
using System.Runtime.InteropServices;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

/// A key reaching the hook: physical, our own (SelfMarker) or a replayed user key (ReplayMarker).
internal readonly record struct RawKey(int Vk, bool IsDown, bool Extended, IntPtr ExtraInfo);

/// Bits for the modifier keys the user physically holds, tracked from the hook stream.
internal static class ModifierMask
{
    public const int LShift = 1 << 0, RShift = 1 << 1, LCtrl = 1 << 2, RCtrl = 1 << 3,
        LAlt = 1 << 4, RAlt = 1 << 5, LWin = 1 << 6, RWin = 1 << 7;

    public const int Shift = LShift | RShift, Ctrl = LCtrl | RCtrl, Alt = LAlt | RAlt, Win = LWin | RWin;

    private static readonly (int Vk, int Bit)[] Keys =
    [
        (Vk.LShift, LShift), (Vk.RShift, RShift), (Vk.LControl, LCtrl), (Vk.RControl, RCtrl),
        (Vk.LMenu, LAlt), (Vk.RMenu, RAlt), (Vk.LWin, LWin), (Vk.RWin, RWin),
    ];

    /// The bit for a modifier key, 0 for any other key. Generic codes (sent by some tools) count as the left key.
    public static int Of(int vk) => vk switch
    {
        Vk.LShift or Vk.Shift => LShift,
        Vk.RShift => RShift,
        Vk.LControl or Vk.Control => LCtrl,
        Vk.RControl => RCtrl,
        Vk.LMenu or Vk.Menu => LAlt,
        Vk.RMenu => RAlt,
        Vk.LWin => LWin,
        Vk.RWin => RWin,
        _ => 0,
    };

    /// Bits whose keys Windows currently reports as down.
    public static int AsyncDown()
    {
        int mask = 0;
        foreach (var (vk, bit) in Keys)
            if ((Win32.GetAsyncKeyState(vk) & 0x8000) != 0) mask |= bit;
        return mask;
    }
}

internal static class InputSender
{
    /// Our own keystrokes. The hook ignores them. We don't use LLKHF_INJECTED, which on-screen keyboards and voice typing also set.
    public static readonly IntPtr SelfMarker = new(0x4C465831);

    /// Tags in the high 16 bits of dwExtraInfo; the low 16 bits carry an index or id.
    private const long TagMask = ~0xFFFFL;
    private const long ReplayTag = 0x4C520000; // a held user key replayed through the session; low bits: replay index
    private const long ReleaseEndTag = 0x4C530000; // end marker of a release batch; low bits: release id

    /// A key-up of a reserved key code that the hook blocks, so no app ever sees it.
    private const int EndMarkerVk = 0xFC; // VK_NONAME

    private static readonly int[] ReleasableModifiers = [Vk.LShift, Vk.RShift, Vk.LControl, Vk.RControl];

    /// Marker for replayed user key number <paramref name="index"/> (the hook processes it as normal typing).
    public static IntPtr ReplayMarker(int index) => new(ReplayTag | (index & 0xFFFF));

    public static bool IsReplay(IntPtr extra, out int index)
    {
        long value = extra.ToInt64();
        index = (int)(value & 0xFFFF);
        return (value & TagMask) == ReplayTag;
    }

    public static bool IsReleaseEnd(IntPtr extra, out int id)
    {
        long value = extra.ToInt64();
        id = (int)(value & 0xFFFF);
        return (value & TagMask) == ReleaseEndTag;
    }

    /// One SendInput batch, all as our own input: <paramref name="keys"/>, then optionally a click re-injected where it
    /// happened, then optionally the end marker of release <paramref name="endId"/>. Returns false when Windows did not
    /// take the whole batch (nothing after the first refused event arrives). Never throws.
    public static bool Release(IReadOnlyList<RawKey> keys, MouseDown? click, int? endId)
    {
        var inputs = new List<Win32.INPUT>(keys.Count + 3);
        foreach (var k in keys) inputs.Add(Key(k.Vk, !k.IsDown, k.Extended, SelfMarker));
        if (click is { } down) AddClick(inputs, down);
        if (endId is { } id) inputs.Add(Key(EndMarkerVk, up: true, extended: false, new IntPtr(ReleaseEndTag | (id & 0xFFFF))));
        if (inputs.Count == 0) return true;
        return Win32.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Win32.INPUT>()) == inputs.Count;
    }

    /// Whether a press can be re-injected as the same button. With swapped buttons the mapping between the hook's
    /// message and SendInput's flag is not certain, so such presses are not re-injected.
    public static bool CanReinject(MouseDown down) =>
        ButtonFlag(down.Message) != 0 && Win32.GetSystemMetrics(Win32.SM_SWAPBUTTON) == 0;

    /// An absolute move to the press point (normalized to the virtual desktop), then the same button down.
    private static void AddClick(List<Win32.INPUT> inputs, MouseDown down)
    {
        int left = Win32.GetSystemMetrics(Win32.SM_XVIRTUALSCREEN), top = Win32.GetSystemMetrics(Win32.SM_YVIRTUALSCREEN);
        int width = Win32.GetSystemMetrics(Win32.SM_CXVIRTUALSCREEN), height = Win32.GetSystemMetrics(Win32.SM_CYVIRTUALSCREEN);
        inputs.Add(Mouse(Normalize(down.X - left, width), Normalize(down.Y - top, height), 0,
            Win32.MOUSEEVENTF_MOVE | Win32.MOUSEEVENTF_ABSOLUTE | Win32.MOUSEEVENTF_VIRTUALDESK));
        uint flag = ButtonFlag(down.Message);
        uint data = flag == Win32.MOUSEEVENTF_XDOWN ? (down.MouseData >> 16) & 0xFFFF : 0;
        inputs.Add(Mouse(0, 0, data, flag));
    }

    /// Pixel offset → 0..65535 so that Windows maps it back to the same pixel (the centre of the pixel's range).
    internal static int Normalize(int offset, int size)
    {
        if (size <= 0) return 0;
        long value = ((2L * offset + 1) * 65536) / (2L * size);
        return (int)Math.Clamp(value, 0, 65535);
    }

    private static uint ButtonFlag(int message) => message switch
    {
        Win32.WM_LBUTTONDOWN or Win32.WM_NCLBUTTONDOWN => Win32.MOUSEEVENTF_LEFTDOWN,
        Win32.WM_RBUTTONDOWN or Win32.WM_NCRBUTTONDOWN => Win32.MOUSEEVENTF_RIGHTDOWN,
        Win32.WM_MBUTTONDOWN or Win32.WM_NCMBUTTONDOWN => Win32.MOUSEEVENTF_MIDDLEDOWN,
        Win32.WM_XBUTTONDOWN or Win32.WM_NCXBUTTONDOWN => Win32.MOUSEEVENTF_XDOWN,
        _ => 0,
    };

    private static Win32.INPUT Mouse(int dx, int dy, uint data, uint flags) => new()
    {
        type = Win32.INPUT_MOUSE,
        u = new Win32.InputUnion
        {
            mi = new Win32.MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags, dwExtraInfo = SelfMarker },
        },
    };

    /// One SendInput batch: release Shift/Ctrl, N backspaces, the text as Unicode, then press again the released
    /// modifiers the user still physically holds (<paramref name="physicalMods"/> is read at the end of building the batch),
    /// then a press of Caps Lock when <paramref name="capsOff"/> (it is on), then <paramref name="trailing"/> (a blocked key, so it gets the user's modifiers, e.g. Shift+Enter).
    public static void Replace(int backspaces, string text, Func<int> physicalMods, RawKey? trailing = null, bool capsOff = false,
        bool completes = false)
    {
        var inputs = new List<Win32.INPUT>(4 + 2 * (backspaces + text.Length));
        var released = ReleaseHeldModifiers(inputs);
        // A field that completes words may have the rest of its suggestion selected. The first Backspace would only delete that, and a
        // letter would stay. A space takes the place of the selection, and goes away with the word.
        if (completes)
        {
            inputs.Add(Key(Vk.Space, up: false, extended: false, SelfMarker));
            inputs.Add(Key(Vk.Space, up: true, extended: false, SelfMarker));
            backspaces++;
        }
        for (int i = 0; i < backspaces; i++)
        {
            inputs.Add(Key(Vk.Back, up: false, extended: false, SelfMarker));
            inputs.Add(Key(Vk.Back, up: true, extended: false, SelfMarker));
        }
        foreach (char c in text)
        {
            inputs.Add(Unicode(c, up: false));
            inputs.Add(Unicode(c, up: true));
        }
        PressAgainStillHeld(inputs, released, physicalMods());
        if (capsOff)
        {
            inputs.Add(Key(Vk.Capital, up: false, extended: false, SelfMarker));
            inputs.Add(Key(Vk.Capital, up: true, extended: false, SelfMarker));
        }
        if (trailing is { } key) inputs.Add(Key(key.Vk, !key.IsDown, key.Extended, SelfMarker));
        Send(inputs);
    }

    public static void Chord(int modifier, int key, Func<int> physicalMods)
    {
        var inputs = new List<Win32.INPUT>(8);
        var released = ReleaseHeldModifiers(inputs);
        inputs.Add(Key(modifier, false, false, SelfMarker));
        inputs.Add(Key(key, false, false, SelfMarker));
        inputs.Add(Key(key, true, false, SelfMarker));
        inputs.Add(Key(modifier, true, false, SelfMarker));
        PressAgainStillHeld(inputs, released, physicalMods());
        Send(inputs);
    }

    public static void Replay(IReadOnlyList<RawKey> keys, IntPtr marker)
    {
        if (keys.Count == 0) return;
        var inputs = new List<Win32.INPUT>(keys.Count);
        foreach (var k in keys) inputs.Add(Key(k.Vk, !k.IsDown, k.Extended, marker));
        Send(inputs);
    }

    /// Adds key-ups for the Shift/Ctrl keys Windows reports as down and returns those keys.
    private static List<int> ReleaseHeldModifiers(List<Win32.INPUT> inputs)
    {
        var released = new List<int>(2);
        foreach (var vk in ReleasableModifiers)
            if ((Win32.GetAsyncKeyState(vk) & 0x8000) != 0)
            {
                inputs.Add(Key(vk, up: true, extended: vk == Vk.RControl, SelfMarker));
                released.Add(vk);
            }
        return released;
    }

    private static void PressAgainStillHeld(List<Win32.INPUT> inputs, List<int> released, int physicalMods)
    {
        foreach (var vk in released)
            if ((physicalMods & ModifierMask.Of(vk)) != 0)
                inputs.Add(Key(vk, up: false, extended: vk == Vk.RControl, SelfMarker));
    }

    private static Win32.INPUT Key(int vk, bool up, bool extended, IntPtr marker) => new()
    {
        type = Win32.INPUT_KEYBOARD,
        u = new Win32.InputUnion
        {
            ki = new Win32.KEYBDINPUT
            {
                wVk = (ushort)vk,
                wScan = (ushort)Win32.MapVirtualKey((uint)vk, Win32.MAPVK_VK_TO_VSC),
                dwFlags = (up ? Win32.KEYEVENTF_KEYUP : 0) | (extended ? Win32.KEYEVENTF_EXTENDEDKEY : 0),
                dwExtraInfo = marker,
            },
        },
    };

    private static Win32.INPUT Unicode(char c, bool up) => new()
    {
        type = Win32.INPUT_KEYBOARD,
        u = new Win32.InputUnion
        {
            ki = new Win32.KEYBDINPUT
            {
                wScan = c,
                dwFlags = Win32.KEYEVENTF_UNICODE | (up ? Win32.KEYEVENTF_KEYUP : 0),
                dwExtraInfo = SelfMarker,
            },
        },
    };

    private static void Send(List<Win32.INPUT> inputs)
    {
        uint sent = Win32.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Win32.INPUT>());
        if (sent != inputs.Count) throw new Win32Exception(Marshal.GetLastWin32Error(), "SendInput was blocked (elevated window?)");
    }
}
