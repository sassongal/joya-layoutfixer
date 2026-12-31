using System.ComponentModel;
using System.Runtime.InteropServices;
using LayoutFixer.App.Native;

namespace LayoutFixer.App;

/// WH_KEYBOARD_LL. The handler runs on the UI thread and must return within microseconds. Returns true to block the key.
internal sealed class KeyboardHook : IDisposable
{
    private static readonly int VkOffset = (int)Marshal.OffsetOf<Win32.KBDLLHOOKSTRUCT>(nameof(Win32.KBDLLHOOKSTRUCT.vkCode));
    private static readonly int FlagsOffset = (int)Marshal.OffsetOf<Win32.KBDLLHOOKSTRUCT>(nameof(Win32.KBDLLHOOKSTRUCT.flags));
    private static readonly int ExtraOffset = (int)Marshal.OffsetOf<Win32.KBDLLHOOKSTRUCT>(nameof(Win32.KBDLLHOOKSTRUCT.dwExtraInfo));

    private readonly Func<RawKey, bool> _handler;
    private readonly Win32.LowLevelProc _proc; // field keeps the delegate alive
    private IntPtr _hook;

    public KeyboardHook(Func<RawKey, bool> handler)
    {
        _handler = handler;
        _proc = Callback;
    }

    public uint LastEventTick { get; private set; }

    public void Install()
    {
        var hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _proc, Win32.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        _hook = hook;
        LastEventTick = (uint)Environment.TickCount;
    }

    /// Installs the new hook before removing the old one, so no key slips through unseen. If installing fails, the old hook stays.
    public void Reinstall()
    {
        var old = _hook;
        Install();
        if (old != IntPtr.Zero) Win32.UnhookWindowsHookEx(old);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        Win32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                LastEventTick = (uint)Environment.TickCount;
                int vk = Marshal.ReadInt32(lParam, VkOffset);
                uint flags = (uint)Marshal.ReadInt32(lParam, FlagsOffset);
                IntPtr extra = Marshal.ReadIntPtr(lParam, ExtraOffset);
                long message = wParam.ToInt64();
                var key = new RawKey(vk, message is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN, (flags & Win32.LLKHF_EXTENDED) != 0, extra);
                if (_handler(key)) return 1;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "keyboard hook");
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }
}
