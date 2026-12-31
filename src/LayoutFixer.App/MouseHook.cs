using System.ComponentModel;
using System.Runtime.InteropServices;
using LayoutFixer.App.Native;

namespace LayoutFixer.App;

/// A mouse button press reaching the hook: the button message, the point in physical screen coordinates (the app is
/// per-monitor DPI aware) and the raw mouseData (the high word names the X button).
internal readonly record struct MouseDown(int Message, int X, int Y, uint MouseData);

/// A mouse click may move the caret, so the stored word is no longer next to it. The handler runs on the UI thread
/// and returns true to block the press (it then re-injects it itself). Our own injected events (SelfMarker) are ignored.
internal sealed class MouseHook : IDisposable
{
    private static readonly int PtOffset = (int)Marshal.OffsetOf<Win32.MSLLHOOKSTRUCT>(nameof(Win32.MSLLHOOKSTRUCT.pt));
    private static readonly int DataOffset = (int)Marshal.OffsetOf<Win32.MSLLHOOKSTRUCT>(nameof(Win32.MSLLHOOKSTRUCT.mouseData));
    private static readonly int ExtraOffset = (int)Marshal.OffsetOf<Win32.MSLLHOOKSTRUCT>(nameof(Win32.MSLLHOOKSTRUCT.dwExtraInfo));

    private readonly Func<MouseDown, bool> _onButtonDown;
    private readonly Win32.LowLevelProc _proc;
    private IntPtr _hook;

    public MouseHook(Func<MouseDown, bool> onButtonDown)
    {
        _onButtonDown = onButtonDown;
        _proc = Callback;
    }

    public uint LastEventTick { get; private set; }

    public void Install()
    {
        var hook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _proc, Win32.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        _hook = hook;
        LastEventTick = (uint)Environment.TickCount;
    }

    /// Installs the new hook before removing the old one. If installing fails, the old hook stays.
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
                int message = (int)wParam.ToInt64();
                if (message is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN or Win32.WM_XBUTTONDOWN
                        or Win32.WM_NCLBUTTONDOWN or Win32.WM_NCRBUTTONDOWN or Win32.WM_NCMBUTTONDOWN or Win32.WM_NCXBUTTONDOWN
                    && Marshal.ReadIntPtr(lParam, ExtraOffset) != InputSender.SelfMarker)
                {
                    var down = new MouseDown(message, Marshal.ReadInt32(lParam, PtOffset), Marshal.ReadInt32(lParam, PtOffset + 4),
                        (uint)Marshal.ReadInt32(lParam, DataOffset));
                    if (_onButtonDown(down)) return 1;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "mouse hook");
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }
}
