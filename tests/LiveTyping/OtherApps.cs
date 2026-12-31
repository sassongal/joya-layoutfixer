// The same check inside real programs: Windows Terminal, Cursor and Chrome. Each opens its own new window and closes it.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class OtherApps
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? type, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char c, IntPtr hkl);

    private sealed record Case(string What, string Keys, bool HebrewLayout, string Expected, bool Enter = false);

    private static readonly Case[] CodeCases =
    [
        new("Hebrew after a command", "git status akuo nv akunl ", false, "git status שלום מה שלומך "),
        new("commands on the Hebrew layout", "git status ", true, "git status "),
        new("plain commands", "npm run build cd src argv ", false, "npm run build cd src argv "),
        new("no space before Enter", "akuo", false, "akuo"),
    ];
    private static readonly Case[] TextCases =
    [
        new("Hebrew sentence", "akuo nv akunl vhuo ", false, "שלום מה שלומך היום "),
        new("English sentence", "the meeting is tomorrow ", true, "the meeting is tomorrow "),
        new("correct English", "this was typed correctly ", false, "this was typed correctly "),
    ];

    public static async Task Run(string which, StringBuilder report, Action<int, bool> tap, IntPtr en, IntPtr he)
    {
        bool inTerminal = which is "terminal" or "console";
        string folder = Directory.CreateTempSubdirectory("joya-live").FullName;
        string marker = "JoyaLive" + Environment.ProcessId, output = Path.Combine(folder, marker + ".txt"), script = Path.Combine(folder, "read.ps1");
        File.WriteAllText(output, "");
        AllowSetForegroundWindow(uint.MaxValue); // an already running program may bring its new window to the front
        if (inTerminal)
        {
            File.WriteAllText(script, $$"""
                $host.UI.RawUI.WindowTitle = '{{marker}}'
                1..{{CodeCases.Length}} | ForEach-Object { $t = Read-Host; [IO.File]::AppendAllText('{{output}}', $t + "`n") }
                $p = Read-Host 'password' -AsSecureString
                [IO.File]::AppendAllText('{{output}}', [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($p)) + "`n")
                """);
            string shell = $"powershell -NoProfile -ExecutionPolicy Bypass -File \"{script}\"";
            Process.Start(which == "console" ? new ProcessStartInfo("conhost.exe", shell) : new ProcessStartInfo("wt.exe", $"-w new --title {marker} --suppressApplicationTitle {shell}") { UseShellExecute = true });
        }
        else if (which == "cursor")
            Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\cursor\Cursor.exe"), $"--new-window \"{output}\"") { UseShellExecute = true });
        else
        {
            string page = Path.Combine(folder, "page.html");
            File.WriteAllText(page, $"<!doctype html><meta charset=utf-8><title>{marker}</title><textarea id=t autofocus oninput=\"document.title='{marker}|'+t.value\"></textarea><script>onfocus=()=>t.focus()</script>");
            Process.Start(new ProcessStartInfo("chrome.exe", $"--new-window \"{new Uri(page)}\"") { UseShellExecute = true });
        }

        IntPtr window = IntPtr.Zero;
        for (int i = 0; i < 80 && window == IntPtr.Zero; i++)
        {
            await Task.Delay(250);
            if (Title().Contains(marker)) window = GetForegroundWindow();
            else if (i % 8 == 7 && FindWindow(null, marker) is var found && found != IntPtr.Zero) { tap(0x7E, false); SetForegroundWindow(found); }
        }
        if (window == IntPtr.Zero) 
        {
            report.AppendLine($"SKIP  {which}: its window did not come to the front");
            if (FindWindow(null, marker) is var behind && behind != IntPtr.Zero) PostMessage(behind, 0x10, IntPtr.Zero, IntPtr.Zero);
            return;
        }
        await Task.Delay(which == "cursor" ? 6000 : 2500);

        var cases = which == "browser" ? TextCases : CodeCases;
        var got = new List<string>();
        foreach (var test in cases)
        {
            if (!inTerminal) { Chord(0x41); tap(0x2E, false); await Task.Delay(200); } // select all, delete
            PostMessage(window, 0x50, IntPtr.Zero, test.HebrewLayout ? he : en); // WM_INPUTLANGCHANGEREQUEST
            await Task.Delay(500);
            if (which != "console" && ((long)GetKeyboardLayout(GetWindowThreadProcessId(window, out _)) & 0x3FF) != (test.HebrewLayout ? 0x0D : 0x09)) report.AppendLine($"note  {which}: the layout did not change");
            if (!await Type(test.Keys)) { report.AppendLine($"STOP  {which}: the window lost focus"); break; }
            await Task.Delay(500);
            if (inTerminal) tap(0x0D, false);
            else if (which == "browser") { string title = Title(); int bar = title.IndexOf('|'); got.Add(bar < 0 ? title : title[(bar + 1)..].Split(" - Google Chrome")[0]); }
            else { Chord(0x53); await Task.Delay(900); got.Add(File.ReadAllText(output)); }
            await Task.Delay(300);
        }
        if (inTerminal)
        {
            PostMessage(window, 0x50, IntPtr.Zero, en);
            await Task.Delay(400);
            await Type("akuo nv akunl"); // a passphrase with spaces, every word of which looks like Hebrew
            tap(0x0D, false);
            await Task.Delay(900);
            got.AddRange(File.ReadAllText(output).Split('\n'));
        }
        for (int i = 0; i < cases.Length; i++) Report(cases[i].What, cases[i].Expected, i < got.Count ? got[i] : "(nothing)");
        if (inTerminal) Report("hidden passphrase with spaces", "akuo nv akunl", got.Count > cases.Length ? got[cases.Length] : "(nothing)");
        if (Title().Contains(marker)) PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE, only our own window
        await Task.Delay(1000);

        void Report(string what, string expected, string text) =>
            report.AppendLine($"{(text.TrimEnd() == expected.TrimEnd() ? "PASS" : "FAIL")}  {which}, {what}: expected [{expected.TrimEnd()}] got [{text.TrimEnd()}]");

        string Title()
        {
            var text = new StringBuilder(512);
            GetWindowText(GetForegroundWindow(), text, 512);
            return text.ToString();
        }

        void Chord(int vk) { Program.Key(0xA2, true); tap(vk, false); Program.Key(0xA2, false); }

        async Task<bool> Type(string keys)
        {
            foreach (char c in keys)
            {
                if (GetForegroundWindow() != window) return false;
                int key = VkKeyScanEx(c, en);
                tap(key & 0xFF, (key & 0x100) != 0);
                await Task.Delay(60);
            }
            return true;
        }
    }
}
