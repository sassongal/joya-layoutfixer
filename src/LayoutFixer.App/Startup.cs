using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LayoutFixer.App;

/// "Start with Windows". Installed from the Store, Windows owns that switch, so its settings page is opened instead;
/// otherwise the per-user Run key is used.
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = Program.AppName, OldValueName = "LayoutFixer";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetCurrentPackageFullName(ref int length, char[]? name);

    public static bool IsPackaged { get; } = PackageLength() > 0;

    private static int PackageLength()
    {
        int length = 0;
        GetCurrentPackageFullName(ref length, null); // stays 0 when the process has no package
        return length;
    }

    public static void Apply(bool enabled)
    {
        if (IsPackaged) return;
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue(OldValueName, throwOnMissingValue: false);
        if (enabled)
        {
            if (Environment.ProcessPath is { } path) key.SetValue(ValueName, $"\"{path}\"");
        }
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// The user pressed the switch.
    public static void Change(bool enabled)
    {
        if (IsPackaged) Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true });
        else Apply(enabled);
    }
}
