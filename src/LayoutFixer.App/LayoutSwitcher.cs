using System.Diagnostics;
using System.Runtime.InteropServices;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

internal static class LayoutSwitcher
{
    public static Lang? Current()
    {
        uint thread = Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out _);
        return LayoutReader.LangOf(Win32.GetKeyboardLayout(thread));
    }

    /// Ask the focused window to switch, then wait until its thread really did (spec 7). Never simulates Alt+Shift.
    /// The target window and its thread are captured once, so a focus change during the wait cannot confuse the check.
    public static bool SwitchTo(Lang lang, IntPtr hkl, int timeoutMs = 300)
    {
        var target = FocusTarget();
        uint thread = target == IntPtr.Zero ? 0 : Win32.GetWindowThreadProcessId(target, out _);
        if (thread == 0)
        {
            Log.Warn("layout switch: no target window");
            return false;
        }
        if (LayoutReader.LangOf(Win32.GetKeyboardLayout(thread)) == lang) return true;
        if (!Win32.PostMessage(target, Win32.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl))
        {
            Log.Warn("layout switch: request could not be posted");
            return false;
        }
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < timeoutMs)
        {
            if (LayoutReader.LangOf(Win32.GetKeyboardLayout(thread)) == lang) return true;
            Thread.Sleep(5);
        }
        Log.Warn($"layout switch to {lang} not confirmed after {timeoutMs} ms");
        return false;
    }

    /// The window with keyboard focus in the foreground thread; else its active window; else the foreground window.
    private static IntPtr FocusTarget()
    {
        var info = new Win32.GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<Win32.GUITHREADINFO>() };
        if (Win32.GetGUIThreadInfo(0, ref info))
        {
            if (info.hwndFocus != IntPtr.Zero) return info.hwndFocus;
            if (info.hwndActive != IntPtr.Zero) return info.hwndActive;
        }
        return Win32.GetForegroundWindow();
    }
}
