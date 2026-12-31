using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace LayoutFixer.App;

/// Draws the logo directions. The tray, the window and app.ico (Joya-layoutfixer.exe --write-icon path logo) come from here.
internal static class TrayIcons
{
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

    private sealed record Line(string Path, Color Color, float Width);

    /// Tile: top and bottom colour. SmallScale: how much the drawing grows where every pixel counts (32 px and below).
    private sealed record Mark(Color Top, Color Bottom, float SmallScale, Line[] Lines);

    private static readonly Dictionary<string, Mark> Marks = new()
    {
        ["keycap"] = new(Hex(0xFFFFFF), Hex(0xE6EBF2), 1.22f,
        [
            new("M 48 150 L 74 62 L 86 62 L 112 150 M 57 122 L 103 122", Hex(0x0E1726), 19),
            new("M 142 72 L 206 162 M 198 72 C 202 98 192 112 176 118 M 144 162 C 140 134 150 120 164 113", Hex(0x1F7AFF), 19),
        ]),
        ["cursor"] = new(Hex(0x0FB5A2), Hex(0x0B5C74), 1.18f,
        [
            new("M 112 62 L 180 62", Hex(0xFFD166), 28),
            new("M 146 62 L 146 146 C 146 200 70 200 70 146", Color.White, 28),
        ]),
        ["check"] = new(Hex(0x141B34), Hex(0x141B34), 1.18f,
        [
            new("M 40 140 C 50 114.7 60 114.7 70 140 C 80 165.3 90 165.3 100 140", Hex(0xFF6B5E), 28),
            new("M 100 140 L 132 178 L 212 78", Hex(0x4BE3A0), 28),
        ]),
    };

    public static byte[] Png(string name, int size)
    {
        using var bitmap = Draw(name, size, on: true);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// Colour while auto-fix is on, grey while it is off.
    public static Icon Create(string name, bool on)
    {
        using var bitmap = Draw(name, SystemInformation.SmallIconSize.Width, on);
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
    public static void WriteIcon(string path, string name)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var images = sizes.Select(size =>
        {
            using var bitmap = Draw(name, size, on: true);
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

    private static Bitmap Draw(string name, int size, bool on)
    {
        var mark = Marks.GetValueOrDefault(name) ?? Marks["check"];
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(size / 256f, size / 256f);

        bool small = size <= 32;
        float edge = small ? 0 : 8, side = 256 - 2 * edge, d = 116;
        using (var tile = new GraphicsPath())
        {
            tile.AddArc(edge, edge, d, d, 180, 90);
            tile.AddArc(edge + side - d, edge, d, d, 270, 90);
            tile.AddArc(edge + side - d, edge + side - d, d, d, 0, 90);
            tile.AddArc(edge, edge + side - d, d, d, 90, 90);
            tile.CloseFigure();
            using var fill = new LinearGradientBrush(new PointF(0, -1), new PointF(0, 257),
                on ? mark.Top : Hex(0x7C7C85), on ? mark.Bottom : Hex(0x5A5A63));
            g.FillPath(fill, tile);
        }
        if (small)
        {
            g.TranslateTransform(128, 128);
            g.ScaleTransform(mark.SmallScale, mark.SmallScale);
            g.TranslateTransform(-128, -128);
        }
        foreach (var line in mark.Lines)
        {
            using var pen = new Pen(on ? line.Color : Hex(0xE4E4EA), line.Width)
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var path = Parse(line.Path);
            g.DrawPath(pen, path);
        }
        return bitmap;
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
