// The same check inside real programs: Windows Terminal, Cursor and Chrome. Each opens its own new window and closes it.
// Names: terminal, console, cursor, browser, addressbar, word, excel, whatsapp, and editor:<kind> for the kinds in tests/editors.html.
// Word and Excel run as new copies with an empty document that is thrown away. In WhatsApp only the search box is used, so no chat
// sees anything.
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
        dynamic? office = null, document = null;
        if (which is "word" or "excel")
        {
            office = Activator.CreateInstance(System.Type.GetTypeFromProgID(which == "word" ? "Word.Application" : "Excel.Application") ?? throw new Exception("not installed"));
            office!.Visible = true;
            document = which == "word" ? office.Documents.Add() : office.Workbooks.Add();
            (which == "word" ? office.ActiveWindow : office).Caption = marker;
            tap(0x7E, false);
            SetForegroundWindow(new IntPtr((int)(which == "word" ? office.ActiveWindow : office).Hwnd));
        }
        else if (which == "whatsapp")
        {
            marker = "WhatsApp";
            Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App") { UseShellExecute = true });
        }
        else if (inTerminal) { }
        else if (which == "cursor")
            Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\cursor\Cursor.exe"), $"--new-window \"{output}\"") { UseShellExecute = true });
        else
        {
            string page = Path.Combine(folder, "page.html"), address = new Uri(page).ToString();
            if (which.StartsWith("editor:"))
                File.WriteAllText(page, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "editors.html")).Replace("KIND", which[7..]).Replace("MARKER", marker));
            else File.WriteAllText(page, $"<!doctype html><meta charset=utf-8><title>{marker}</title><textarea id=t autofocus oninput=\"document.title='{marker}|'+t.value\"></textarea><script>onfocus=()=>t.focus()</script>");
            // a profile of its own: no history, no extensions, nothing of the person whose computer this is
            Process.Start(new ProcessStartInfo("chrome.exe", $"--no-first-run --no-default-browser-check --user-data-dir=\"{folder}\\chrome\" --new-window \"{address}\"") { UseShellExecute = true });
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
            if (office is not null) CloseOffice();
            else if (which != "whatsapp" && FindWindow(null, marker) is var behind && behind != IntPtr.Zero) PostMessage(behind, 0x10, IntPtr.Zero, IntPtr.Zero);
            return;
        }
        await Task.Delay(which == "cursor" ? 6000 : 2500);
        if (which == "whatsapp") 
        {
            Chord(0x46); await Task.Delay(1500); // Ctrl+F: the search box
            var field = await Task.Run(() => System.Windows.Automation.AutomationElement.FocusedElement.Current);
            if (GetForegroundWindow() != window || !new[] { "Search", "חיפוש", "חפש" }.Any(field.Name.Contains)) // never into a chat
            {
                report.AppendLine($"SKIP  whatsapp: the search box does not have the focus ({field.ControlType.ProgrammaticName})");
                return;
            }
        }

        if (which == "addressbar") { await AddressBar(); PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero); return; }
        var cases = inTerminal || which == "cursor" ? CodeCases : TextCases;
        var got = new List<string>();
        foreach (var test in cases)
        {
            if (which == "excel") { tap(0x1B, false); await Task.Delay(200); } // leaves the cell as it was
            else if (!inTerminal) { Chord(0x41); tap(0x2E, false); await Task.Delay(200); } // select all, delete
            PostMessage(window, 0x50, IntPtr.Zero, test.HebrewLayout ? he : en); // WM_INPUTLANGCHANGEREQUEST
            await Task.Delay(500);
            if (which != "console" && ((long)GetKeyboardLayout(GetWindowThreadProcessId(window, out _)) & 0x3FF) != (test.HebrewLayout ? 0x0D : 0x09)) report.AppendLine($"note  {which}: the layout did not change");
            if (!await Type(test.Keys)) { report.AppendLine($"STOP  {which}: the window lost focus to [{Title()}]"); break; }
            await Task.Delay(500);
            if (inTerminal) tap(0x0D, false);
            else if (which == "word") got.Add(((string)document!.Content.Text).Trim('\r'));
            else if (which == "excel") { tap(0x0D, false); await Task.Delay(300); got.Add((string?)document!.ActiveSheet.Range["A1"].Text ?? ""); document.ActiveSheet.Range["A1"].ClearContents(); document.ActiveSheet.Range["A1"].Select(); }
            else if (which == "whatsapp") { Clipboard.Clear(); Chord(0x41); await Task.Delay(100); Chord(0x43); await Task.Delay(300); got.Add(Clipboard.GetText()); }
            else if (which != "cursor") { string title = Title(); int bar = title.IndexOf('|'); got.Add(bar < 0 ? title : title[(bar + 1)..].Split(" - Google Chrome")[0].TrimEnd('|')); }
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
        if (which == "whatsapp") { Chord(0x41); tap(0x2E, false); tap(0x1B, false); return; } // it stays open, as it may have been
        if (office is not null) { CloseOffice(); return; }
        if (Title().Contains(marker)) PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE, only our own window
        await Task.Delay(1000);

        // The address bar completes what is typed from the history and selects the rest, so the first Backspace of a fix deletes the
        // selection instead of a letter.
        async Task AddressBar()
        {
            var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            server.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    using var client = await server.AcceptTcpClientAsync();
                    _ = await client.GetStream().ReadAsync(new byte[4096]);
                    await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {marker.Length + 15}\r\nContent-Type: text/html\r\nConnection: close\r\n\r\n<title>{marker}</title>"));
                }
            });
            PostMessage(window, 0x50, IntPtr.Zero, en);
            for (int i = 0; i < 2; i++) // visited by typing, or it is not completed
            {
                Chord(0x4C); await Task.Delay(300);
                await Type($"akuo.localhost:{((System.Net.IPEndPoint)server.LocalEndpoint).Port}/"); tap(0x0D, false);
                await Task.Delay(2500);
            }
            string completed = await Bar("akuo");
            report.AppendLine($"note  the address bar completes [akuo] to [{completed}]");
            Report("a word it completes", "שלום", await Bar("akuo "));
            Report("a sentence", "שלום מה שלומך", await Bar("akuo nv akunl "));
            Report("English", "weather in haifa", await Bar("weather in haifa "));
            server.Stop();
        }

        async Task<string> Bar(string keys)
        {
            tap(0x1B, false); await Task.Delay(200);
            PostMessage(window, 0x50, IntPtr.Zero, en); await Task.Delay(400);
            Chord(0x4C); await Task.Delay(500);
            await Type(keys); await Task.Delay(500);
            Clipboard.Clear();
            Chord(0x41); await Task.Delay(100); Chord(0x43); await Task.Delay(300);
            return Clipboard.GetText();
        }

        void CloseOffice()
        {
            tap(0x1B, false); // Excel answers nothing while a cell is being edited
            Thread.Sleep(500);
            if (which == "word") { document!.Close(0); office!.Quit(0); }
            else { document!.Close(false); office!.Quit(); }
        }

        // Office puts a capital at the start of a sentence.
        void Report(string what, string expected, string text) =>
            report.AppendLine($"{(string.Equals(text.TrimEnd(), expected.TrimEnd(), office is null ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL")}  {which}, {what}: expected [{expected.TrimEnd()}] got [{text.TrimEnd()}]");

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
