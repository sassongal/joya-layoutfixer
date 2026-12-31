// End-to-end check of the running LayoutFixer: opens its own window, presses real keys, compares the text.
// Do not touch the keyboard while it runs (about 20 seconds). Usage: LiveTyping.exe results.txt
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char c, IntPtr hkl);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    [STAThread]
    private static void Main(string[] args)
    {
        var languages = InputLanguage.InstalledInputLanguages.Cast<InputLanguage>().ToList();
        var en = languages.First(l => l.Culture.TwoLetterISOLanguageName == "en");
        var he = languages.First(l => l.Culture.TwoLetterISOLanguageName == "he");
        (string Text, InputLanguage Start)[] cases =
        [
            ("שלום מה שלומך היום", en), ("גם אם אין לי זמן", en), ("הוא אמר שזה בסדר", en), ("תשלח לי את החשבונית בוואטסאפ", en),
            ("the meeting is tomorrow", he), ("please create a new file", he), ("so what do you want", he),
            ("זה נכתב נכון מההתחלה", he), ("this was typed correctly", en),
        ];

        using var form = new Form { Text = "LayoutFixer test", TopMost = true, Width = 520, Height = 120, StartPosition = FormStartPosition.CenterScreen };
        using var box = new TextBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 16) };
        using var password = new TextBox { Dock = DockStyle.Bottom, UseSystemPasswordChar = true };
        form.Controls.Add(box);
        form.Controls.Add(password);
        form.Shown += async (_, _) =>
        {
        Tap(0x7E, false); // F15, which no program uses. Windows hands over focus only after some input
        SetForegroundWindow(form.Handle);
        form.Activate();
        box.Focus();
        await Task.Delay(1200);

        var report = new StringBuilder();
        int passed = 0;
        foreach (var (text, start) in cases) await Run(box, text, text, start);
        password.Focus();
        await Task.Delay(900);
        await Run(password, "akuo", "akuo", en); // "שלום" on the English layout: a password must stay exactly as typed
        box.Focus();
        await Task.Delay(900);
        foreach (var (text, start) in new[] { ("שלום מה שלומך היום", en), ("שלום מה שלומך היום", he), ("Hello there my friend", en) })
        {
            if (!Control.IsKeyLocked(Keys.CapsLock)) Tap(0x14, false); // left on by mistake; the app has to turn it off
            await Run(box, text, text, start);
            if (Control.IsKeyLocked(Keys.CapsLock)) { report.AppendLine("FAIL  Caps Lock is still on"); Tap(0x14, false); }
        }
        report.AppendLine($"{passed} of {cases.Length + 4}");
        foreach (var app in args.Skip(1))
        {
            File.WriteAllText(args[0], report.ToString(), Encoding.UTF8);
            try { await OtherApps.Run(app, report, Tap, en.Handle, he.Handle); }
            catch (Exception ex) { report.AppendLine($"SKIP  {app}: {ex.Message}"); }
        }
        File.WriteAllText(args[0], report.ToString(), Encoding.UTF8);
        InputLanguage.CurrentInputLanguage = en;
        form.Close();

        async Task Run(TextBox field, string text, string expected, InputLanguage start)
        {
            field.Clear();
            Tap(0x25, false); // an arrow key: LayoutFixer forgets the previous sentence, as after a click
            InputLanguage.CurrentInputLanguage = start;
            await Task.Delay(300);
            var typed = text[0] >= 'א' ? he : en;
            foreach (char c in text + " ")
            {
                if (GetForegroundWindow() != form.Handle) { report.AppendLine("the test window lost focus"); return; }
                int key = VkKeyScanEx(c, typed.Handle);
                Tap(key & 0xFF, (key & 0x100) != 0);
                await Task.Delay(45);
            }
            await Task.Delay(400);
            string got = field.Text.TrimEnd();
            if (got == expected) passed++;
            report.AppendLine($"{(got == expected ? "PASS" : "FAIL")}  expected [{expected}]  got [{got}]");
        }
        };
        Application.Run(form);
    }

    internal static void Key(int vk, bool down) => keybd_event((byte)vk, 0, down ? 0u : 2u, UIntPtr.Zero);

    private static void Tap(int vk, bool shift)
    {
        if (shift) keybd_event(0xA0, 0, 0, UIntPtr.Zero);
        keybd_event((byte)vk, 0, 0, UIntPtr.Zero);
        keybd_event((byte)vk, 0, 2, UIntPtr.Zero);
        if (shift) keybd_event(0xA0, 0, 2, UIntPtr.Zero);
    }
}
