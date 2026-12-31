using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace LayoutFixer.App;

/// Draws the logo: one keyboard key that carries both letters. The tray, the window, the Store pictures and app.ico
/// (Joya-layoutfixer.exe --write-icon path [size]) all come from here.
internal static class TrayIcons
{
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

    private const string A = "M 50.7 146 L 74.6 65 L 85.7 65 L 109.6 146 M 59 120.2 L 101.3 120.2";
    private const string Alef = "M 140 88 L 198 172 M 196 88 C 200 112 190 124 176 130 M 142 172 C 138 146 148 134 162 126";
    private static readonly Color Ink = Hex(0x0E1726), Blue = Hex(0x1F7AFF);

    public static byte[] Png(int size)
    {
        using var bitmap = Draw(size, on: true);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// Colour while auto-fix is on, grey while it is off.
    public static Icon Create(bool on)
    {
        using var bitmap = Draw(SystemInformation.SmallIconSize.Width, on);
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var wrapper = Icon.FromHandle(handle);
            return (Icon)wrapper.Clone(); // owns its own copy, so the GDI handle can be released
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    /// An .ico file with one image per size.
    public static void WriteIcon(string path)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var images = sizes.Select(size =>
        {
            using var bitmap = Draw(size, on: true);
            using var image = new MemoryStream();
            if (size == 256) bitmap.Save(image, ImageFormat.Png);
            else WriteDib(bitmap, image);
            return image.ToArray();
        }).ToArray();

        using var file = new BinaryWriter(File.Create(path));
        file.Write((short)0);
        file.Write((short)1);
        file.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            file.Write((byte)sizes[i]); // 256 is written as 0
            file.Write((byte)sizes[i]);
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)32);
            file.Write(images[i].Length);
            file.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) file.Write(image);
    }

    /// A 32-bit bottom-up bitmap with an empty mask: many programs cannot read PNG images below 256 pixels.
    private static void WriteDib(Bitmap bitmap, Stream stream)
    {
        int size = bitmap.Width;
        var file = new BinaryWriter(stream);
        file.Write(40);
        file.Write(size);
        file.Write(size * 2); // colour rows plus mask rows
        file.Write((short)1);
        file.Write((short)32);
        for (int i = 0; i < 6; i++) file.Write(0);
        for (int y = size - 1; y >= 0; y--)
            for (int x = 0; x < size; x++) file.Write(bitmap.GetPixel(x, y).ToArgb());
        file.Write(new byte[(size + 31) / 32 * 4 * size]);
    }

    private static Bitmap Draw(int size, bool on)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(size / 256f, size / 256f);

        bool small = size <= 32; // every pixel counts: no margin, no inner frame, larger letters
        var face = small ? new RectangleF(0, 0, 256, 232) : new RectangleF(10, 8, 236, 222);
        using (var side = Rounded(small ? new RectangleF(0, 20, 256, 236) : new RectangleF(10, 14, 236, 234), 54))
        using (var shade = new SolidBrush(on ? Hex(small ? 0x8FA0B8 : 0xB9C4D3) : Hex(0x6E6E76)))
            g.FillPath(shade, side);
        using (var top = Rounded(face, 54))
        using (var fill = new LinearGradientBrush(new PointF(0, face.Top - 1), new PointF(0, face.Bottom + 1),
            on ? Color.White : Hex(0xC9C9D0), on ? Hex(small ? 0xF4F7FB : 0xE6EBF2) : Hex(0xA9A9B2)))
            g.FillPath(fill, top);
        if (!small)
        {
            using var inner = Rounded(new RectangleF(34, 22, 188, 176), 38);
            using var white = new SolidBrush(on ? Color.White : Hex(0xD6D6DC));
            using var edge = new Pen(on ? Hex(0xD5DDE8) : Hex(0xB4B4BC), 4);
            g.FillPath(white, inner);
            g.DrawPath(edge, inner);
        }
        else
        {
            g.TranslateTransform(128, 116);
            g.ScaleTransform(1.34f, 1.34f);
            g.TranslateTransform(-124.5f, -118.5f);
        }
        Line(g, A, on ? Ink : Hex(0x55555E), small ? 20 : 17.5f);
        Line(g, Alef, on ? Blue : Hex(0x55555E), small ? 20 : 18);
        return bitmap;
    }

    private static void Line(Graphics g, string data, Color color, float width)
    {
        using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var path = Parse(data);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// Absolute M, L and C commands separated by spaces.
    private static GraphicsPath Parse(string data)
    {
        var path = new GraphicsPath();
        var parts = data.Split(' ');
        var at = PointF.Empty;
        int i = 0;
        PointF Next() => new(float.Parse(parts[i++], CultureInfo.InvariantCulture), float.Parse(parts[i++], CultureInfo.InvariantCulture));
        while (i < parts.Length)
        {
            switch (parts[i++])
            {
                case "M": path.StartFigure(); at = Next(); break;
                case "L": { var to = Next(); path.AddLine(at, to); at = to; break; }
                case "C": { var a = Next(); var b = Next(); var to = Next(); path.AddBezier(at, a, b, to); at = to; break; }
            }
        }
        return path;
    }

    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
}
