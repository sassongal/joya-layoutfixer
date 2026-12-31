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
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, uint operation);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? type, string title);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException); // end, instead of waiting in a dialog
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
        InputLanguage.CurrentInputLanguage = en; // before any key: a change of layout after one looks like the user's own choice
        Tap(0x7E, false); // F15, which no program uses. Windows hands over focus only after some input
        SetForegroundWindow(form.Handle);
        form.Activate();
        box.Focus();
        await Task.Delay(1200);

        var report = new StringBuilder();
        int passed = 0;
        await Offer(); // first, while the app has seen no language in this window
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
        await Run(box, "שלום מה קורה", "שלום מה קורה", en, focusAgain: true);
        report.AppendLine($"{passed} of {cases.Length + 6}");
        foreach (var app in args.Skip(1))
        {
            File.WriteAllText(args[0], report.ToString(), Encoding.UTF8);
            try { await OtherApps.Run(app, report, Tap, en.Handle, he.Handle); }
            catch (Exception ex) { report.AppendLine($"SKIP  {app}: {ex.Message}"); }
        }
        File.WriteAllText(args[0], report.ToString(), Encoding.UTF8);
        InputLanguage.CurrentInputLanguage = en;
        form.Close();

        // "thi" may be a slip in English or "אין": the app does not decide, it offers. Two Shift taps accept.
        async Task Offer()
        {
            InputLanguage.CurrentInputLanguage = en;
            await Task.Delay(300);
            foreach (char c in "thi ") { Tap(VkKeyScanEx(c, en.Handle) & 0xFF, false); await Task.Delay(45); }
            await Task.Delay(900);
            var bubble = FindWindow(null, "Joya-layoutfixer hint");
            GetWindowRect(bubble, out var area);
            var line = box.RectangleToScreen(box.ClientRectangle);
            bool shown = IsWindowVisible(bubble), near = area.Top >= line.Top && area.Top < line.Bottom + 60 && area.Right > line.Left && area.Left < line.Right;
            using (var picture = new Bitmap(form.Width + 100, form.Height + 60))
            using (var g = Graphics.FromImage(picture))
            {
                IntPtr screen = GetDC(IntPtr.Zero), copy = g.GetHdc();
                BitBlt(copy, 0, 0, picture.Width, picture.Height, screen, form.Left - 100, form.Top, 0x40CC0020); // with see-through windows
                g.ReleaseHdc(copy);
                _ = ReleaseDC(IntPtr.Zero, screen);
                int dark = 0; // the background of the bubble, really on screen and not under another window
                for (int x = Math.Max(0, area.Left - form.Left + 100); x < Math.Min(picture.Width, area.Right - form.Left + 100); x++)
                    for (int y = Math.Max(0, area.Top - form.Top); y < Math.Min(picture.Height, area.Bottom - form.Top); y++)
                        if (picture.GetPixel(x, y).GetBrightness() < 0.25) dark++;
                shown &= dark > (area.Right - area.Left) * (area.Bottom - area.Top) / 2;
                picture.Save(Path.ChangeExtension(args[0], ".png"));
            }
            for (int i = 0; i < 2; i++) { Tap(0xA0, false); await Task.Delay(80); }
            await Task.Delay(500);
            bool ok = shown && near && GetForegroundWindow() == form.Handle && box.Text == "אין " && !IsWindowVisible(bubble);
            if (ok) passed++;
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  the bubble: shown {shown}, next to the text {near}, after two Shift taps [{box.Text}], gone {!IsWindowVisible(bubble)}, at {area.Left - form.Left},{area.Top - form.Top} size {area.Right - area.Left}x{area.Bottom - area.Top}");
        }

        async Task Run(TextBox field, string text, string expected, InputLanguage start, bool focusAgain = false)
        {
            field.Clear();
            if (focusAgain) password.Focus();
            Tap(0x25, false); // an arrow key: LayoutFixer forgets the previous sentence, as after a click
            InputLanguage.CurrentInputLanguage = start;
            await Task.Delay(300);
            if (focusAgain) field.Focus(); // and typing starts at once, before anything can know which field this is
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
