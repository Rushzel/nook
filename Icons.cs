using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// The tray drawing is carried over unchanged from Resolution Switch, Mouse Nudge and Mouse Battery.
static class Icons
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    const string ThemeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string Cup = "";
    public const string Mouse = "";
    public const string Power = "";

    static FontFamily iconFont;

    public static FontFamily IconFont()
    {
        if (iconFont == null)
            iconFont = FontFamily.Families.FirstOrDefault(f => f.Name == "Segoe Fluent Icons") ?? new FontFamily("Segoe MDL2 Assets");
        return iconFont;
    }

    public static bool TaskbarIsLight()
    {
        var setting = Registry.GetValue(ThemeKey, "SystemUsesLightTheme", 1);
        return !(setting is int) || (int)setting == 1;
    }

    public static Color TaskbarInk()
    {
        return TaskbarIsLight() ? Color.Black : Color.White;
    }

    public static Icon ToIcon(Bitmap bitmap)
    {
        using (bitmap) return Icon.FromHandle(bitmap.GetHicon());
    }

    public static Icon Replace(Icon old, Icon fresh)
    {
        if (old != null) DestroyIcon(old.Handle);
        return fresh;
    }

    public static Bitmap DrawGlyph(string glyph, int size, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var font = new Font(IconFont(), size, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(color))
        {
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.DrawString(glyph, font, brush, 0, 0, StringFormat.GenericTypographic);
        }
        return bitmap;
    }

    // The font's own cup, so line weight and colour match the display icon and the system icons; on only adds steam.
    // At 11/12 size its bottom lands on the same row as the display and battery icons, leaving room above for steam.
    public static Bitmap DrawCup(bool on, int size, Color colour)
    {
        var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var font = new Font(IconFont(), 16f * 11 / 12, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(colour))
        {
            // Whole pixels only: anti-aliasing greys the curved bottom so it looks dimmer than the straight top and sides.
            graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            graphics.ScaleTransform(size / 16f, size / 16f);
            graphics.DrawString(Cup, font, brush, 0, 1.4f, StringFormat.GenericTypographic);
            if (on)
            {
                // Whole-pixel wisps: anti-aliased curves this small turn grey and blurry next to the glyph's crisp lines.
                foreach (int x in new[] { 4, 8 }) graphics.FillRectangle(brush, x, 0, 1, 2);
            }
        }
        return bitmap;
    }

    // Draws text in whole pixels on a scratch canvas and returns where its ink landed.
    static Rectangle InkBox(Bitmap canvas, string text, Font font, Brush brush, PointF at)
    {
        using (var graphics = Graphics.FromImage(canvas))
        {
            graphics.Clear(Color.Transparent);
            graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            graphics.DrawString(text, font, brush, at, StringFormat.GenericTypographic);
        }
        int left = canvas.Width, top = canvas.Height, right = -1, bottom = -1;
        for (int y = 0; y < canvas.Height; y++)
            for (int x = 0; x < canvas.Width; x++)
                if (canvas.GetPixel(x, y).A > 0)
                {
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                }
        return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    // Segoe UI at 17/16 of the icon makes two digits fill the same 16 x 12 box with the same 1 px lines as the
    // cup and display glyphs; 100 doesn't fit at that size, so it shrinks until it does.
    public static Bitmap DrawLevel(int percent, int size, Color colour)
    {
        string text = percent < 0 ? "?" : percent.ToString();
        var bitmap = new Bitmap(size, size);
        using (var brush = new SolidBrush(colour))
        using (var canvas = new Bitmap(size * 3, size * 3))
        {
            var origin = new PointF(size, size);
            for (float em = size * 17f / 16; em >= 4; em -= 0.5f)
            {
                using (var font = new Font("Segoe UI", em, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    var ink = InkBox(canvas, text, font, brush, origin);
                    if (ink.Width > size || ink.Height > size) continue;
                    var shift = new PointF((size - ink.Width) / 2 - ink.X, (size - ink.Height) / 2 - ink.Y);
                    InkBox(bitmap, text, font, brush, new PointF(origin.X + shift.X, origin.Y + shift.Y));
                    break;
                }
            }
        }
        return bitmap;
    }

    // "Tucked in": a taskbar-like right-hand corner with a small square sitting in it, on a 16-unit grid
    // with 1-unit lines like the icon font, so it sits crisply beside the tray glyphs at 16 px.
    public static void PaintLogo(Graphics graphics, RectangleF box, Color colour)
    {
        float unit = box.Width / 16;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TranslateTransform(box.X, box.Y);
        graphics.ScaleTransform(unit, unit);
        using (var pen = new Pen(colour, 1))
        using (var corner = new GraphicsPath())
        using (var brush = new SolidBrush(colour))
        using (var square = Rounded(new RectangleF(7, 7, 5, 5), 1))
        {
            corner.AddLine(14.5f, 2, 14.5f, 11);
            corner.AddArc(7.5f, 7.5f, 7, 7, 0, 90);
            corner.AddLine(11, 14.5f, 2, 14.5f);
            graphics.DrawPath(pen, corner);
            graphics.FillPath(brush, square);
        }
        graphics.Restore(state);
    }

    public static Bitmap DrawLogo(int size, Color colour)
    {
        var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap)) PaintLogo(graphics, new RectangleF(0, 0, size, size), colour);
        return bitmap;
    }

    // The exe icon: the white mark on a dark tile, so it still shows in a light File Explorer or taskbar.
    public static Bitmap DrawTile(int size)
    {
        var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var tile = Rounded(new RectangleF(0, 0, size, size), size * 0.22f))
        using (var brush = new SolidBrush(Color.FromArgb(0x2b, 0x2b, 0x2b)))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillPath(brush, tile);
            float mark = size * 0.75f, inset = (size - mark) / 2 - size / 32f;
            PaintLogo(graphics, new RectangleF(inset, inset, mark, mark), Color.White);
        }
        return bitmap;
    }

    public static GraphicsPath Rounded(RectangleF box, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(box.X, box.Y, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
