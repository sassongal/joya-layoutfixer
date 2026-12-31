using Microsoft.Win32;

namespace LayoutFixer.App;

/// "Start with Windows" through the per-user Run key.
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = Program.AppName, OldValueName = "LayoutFixer";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue(OldValueName, throwOnMissingValue: false);
        if (enabled)
        {
            if (Environment.ProcessPath is { } path) key.SetValue(ValueName, $"\"{path}\"");
        }
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
