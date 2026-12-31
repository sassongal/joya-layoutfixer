using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Accessibility;
using LayoutFixer.App.Native;
using LayoutFixer.Core;

namespace LayoutFixer.App;

/// A small bubble under the text cursor: "עם?  Shift twice". It never takes the focus, a click or a key; the manual hotkey
/// answers it. It has a thread of its own, because asking a program where its cursor is can take long.
internal sealed class HintBubble : IDisposable
{
    public const string Title = "Joya-layoutfixer hint"; // the typing test looks for it
    private const int DelayMs = 250;  // people who type on never see it
    private const int ShownMs = 3000;

    private Bubble? _form; // set by its own thread; until then there is nothing to show
    private int _request;  // odd: a bubble is wanted. Every change replaces the one before it

    /// Starts the thread. Showing never waits for it.
    public void Start()
    {
        var thread = new Thread(() =>
        {
            try
            {
                SetThreadDpiAwarenessContext(new IntPtr(-4)); // per monitor: positions are real pixels on every screen
                var form = new Bubble();
                _ = form.Handle;
                Volatile.Write(ref _form, form);
                Application.Run();
            }
            catch (Exception ex) { Log.Error(ex, "hint"); }
        }) { IsBackground = true, Name = "LayoutFixer hint" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// Hook thread: returns at once.
    public void Show(string word, string hotkey)
    {
        int request = _request = (_request | 1) + 2;
        Post(form => form.Offer(word, hotkey, () => Volatile.Read(ref _request) == request));
    }

    /// Hook thread, for every key: does nothing when nothing is shown.
    public void Hide()
    {
        if ((_request & 1) == 0) return;
        Volatile.Write(ref _request, _request + 1);
        Post(form => form.Visible = false);
    }

    public void Dispose()
    {
        Post(_ => Application.ExitThread());
        _form = null;
    }

    private void Post(Action<Bubble> action)
    {
        var form = Volatile.Read(ref _form);
        form?.BeginInvoke(() => { try { action(form); } catch (Exception ex) { Log.Error(ex, "hint"); } });
    }

    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    private sealed class Bubble : Form
    {
        private readonly System.Windows.Forms.Timer _timer = new();
        private string _word = "", _hotkey = "";
        private Func<bool> _wanted = () => false;

        public Bubble()
        {
            Text = Title;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(0x0D, 0x17, 0x26);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Opacity = 0.97; // a layered window: together with "transparent" every click goes through it
            _timer.Tick += (_, _) => Tick();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                const int topmost = 0x8, transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x8000000;
                var p = base.CreateParams;
                p.ExStyle |= topmost | transparent | toolWindow | layered | noActivate;
                return p;
            }
        }

        public void Offer(string word, string hotkey, Func<bool> wanted)
        {
            (_word, _hotkey, _wanted) = (word, hotkey, wanted);
            Visible = false;
            _timer.Interval = DelayMs;
            _timer.Start();
        }

        private void Tick()
        {
            _timer.Stop();
            if (Visible || !_wanted())
            {
                Visible = false;
                return;
            }
            if (Caret() is not { } caret || !_wanted()) return; // a program that does not say where its cursor is
            float scale = GetDpiForWindow(Win32.GetForegroundWindow()) / 96f;
            using var word = WordFont(scale);
            using var small = SmallFont(scale);
            using var g = CreateGraphics();
            int width = (int)(g.MeasureString(_word + "?", word).Width + g.MeasureString(_hotkey, small).Width + 26 * scale), height = (int)(34 * scale);
            var screen = Screen.FromPoint(new Point(caret.Left, caret.Bottom)).WorkingArea;
            int left = Math.Clamp(caret.Left - width / 2, screen.Left, Math.Max(screen.Left, screen.Right - width));
            int top = caret.Bottom + (int)(6 * scale) is var below && below + height <= screen.Bottom ? below : caret.Top - height - (int)(6 * scale);
            Bounds = new Rectangle(left, top, width, height);
            using (var shape = Rounded(new Rectangle(0, 0, width, height), (int)(9 * scale))) Region = new Region(shape);
            AccessibleName = _word + "?";
            Visible = true;
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // above other windows that stay on top; no move, size or focus
            Invalidate();
            _timer.Interval = ShownMs;
            _timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float scale = GetDpiForWindow(Handle) / 96f;
            using var word = WordFont(scale);
            using var small = SmallFont(scale);
            using var grey = new SolidBrush(Color.FromArgb(0xA9, 0xB4, 0xCC));
            var center = new StringFormat { LineAlignment = StringAlignment.Center };
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float width = e.Graphics.MeasureString(_word + "?", word).Width;
            // The word is closest to where reading starts.
            bool right = UiText.IsHebrew;
            // The question mark goes where the offered word ends, whatever the language of the app.
            var inWord = new StringFormat(center) { FormatFlags = _word.Any(c => c is >= 'א' and <= 'ת') ? StringFormatFlags.DirectionRightToLeft : 0 };
            center.FormatFlags = right ? StringFormatFlags.DirectionRightToLeft : 0;
            var wordArea = new RectangleF(right ? Width - 10 * scale - width : 10 * scale, 0, width + 2, Height);
            var hintArea = right ? new RectangleF(0, 0, Width - width - 14 * scale, Height) : new RectangleF(width + 14 * scale, 0, Width, Height);
            e.Graphics.DrawString(_word + "?", word, Brushes.White, wordArea, inWord);
            e.Graphics.DrawString(_hotkey, small, grey, hintArea, center);
        }

        private static Font WordFont(float scale) => new("Segoe UI Semibold", 16 * scale, GraphicsUnit.Pixel);
        private static Font SmallFont(float scale) => new("Segoe UI", 12.5f * scale, GraphicsUnit.Pixel);

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// Where the text cursor is, in screen pixels.
        private static Rectangle? Caret()
        {
            var info = new Win32.GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<Win32.GUITHREADINFO>() };
            if (!Win32.GetGUIThreadInfo(0, ref info)) return null;
            if (info.hwndCaret != IntPtr.Zero && info.rcCaret.bottom > info.rcCaret.top)
            {
                var corner = new Win32.POINT { x = info.rcCaret.left, y = info.rcCaret.top };
                if (ClientToScreen(info.hwndCaret, ref corner)) return new Rectangle(corner.x, corner.y, 1, info.rcCaret.bottom - info.rcCaret.top);
            }
            if (info.hwndFocus == IntPtr.Zero) return null;
            const uint caret = 0xFFFFFFF8;
            var iid = Win32.IID_IAccessible;
            if (Win32.AccessibleObjectFromWindow(info.hwndFocus, caret, ref iid, out IAccessible accessible) != 0 || accessible is null) return null;
            try
            {
                accessible.accLocation(out int left, out int top, out int width, out int height, Win32.CHILDID_SELF);
                return height > 0 ? new Rectangle(left, top, Math.Max(1, width), height) : null;
            }
            catch (Exception ex) when (ex is COMException or NotImplementedException or ArgumentException) { return null; }
            finally { Marshal.ReleaseComObject(accessible); }
        }

        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Win32.POINT point);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    }
}
