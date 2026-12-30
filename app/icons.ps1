# Draws the icons: a window whose top bar has lifted off, with an arrow pointing the way it goes.
#   icon.ico         the program's: white on a black tile (taskbar, Start menu, installer)
#   tray-white.ico   by the clock, for a dark taskbar
#   tray-black.ico   by the clock, for a light one
# Every size is drawn by itself with its edges on whole pixels, so none of them is ever a shrunk picture.
param([string]$Preview)
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO; using System.Runtime.InteropServices;
public static class Draw
{
    static GraphicsPath Round(float x, float y, float w, float h, float top, float bottom)
    {
        var p = new GraphicsPath();
        Corner(p, x, y, top, 180); Corner(p, x + w - 2 * top, y, top, 270);
        Corner(p, x + w - 2 * bottom, y + h - 2 * bottom, bottom, 0); Corner(p, x, y + h - 2 * bottom, bottom, 90);
        p.CloseFigure(); return p;
    }
    static void Corner(GraphicsPath p, float x, float y, float r, float a) { if (r < 0.05f) { p.AddLine(x, y, x, y); } else p.AddArc(x, y, 2 * r, 2 * r, a, 90); }

    // The window in a box of n pixels, its corner at x, y.
    static void Glyph(Graphics g, float x, float y, int n, Color c)
    {
        float k = n / 14f;
        int bar = Math.Max(2, (int)Math.Round(3 * k)), gap = Math.Max(1, (int)Math.Round(1.6 * k)), body = n - bar - gap;
        using (var b = new SolidBrush(c))
        {
            using (var p = Round(x, y, n, bar, bar / 2f, bar / 2f)) g.FillPath(b, p);
            using (var p = Round(x, y + bar + gap, n, body, Math.Min(1.2f * k, body / 2f), Math.Min(2.9f * k, body / 2f)))
            {
                float mid = x + n / 2f, w = 2.7f * k, h = 2.7f * k, cy = y + bar + gap + body / 2f;
                using (var arrow = new GraphicsPath())
                using (var pen = new Pen(Color.Black, Math.Max(1.25f, 1.55f * k)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    arrow.AddLines(new[] { new PointF(mid - w, cy + h / 2), new PointF(mid, cy - h / 2), new PointF(mid + w, cy + h / 2) });
                    g.FillPath(b, p);
                    g.CompositingMode = CompositingMode.SourceCopy;       // cut out, whatever is behind shows through
                    cut = arrow.Clone() as GraphicsPath; cutPen = pen.Clone() as Pen;
                }
            }
        }
        g.CompositingMode = CompositingMode.SourceOver;
    }
    static GraphicsPath cut; static Pen cutPen;

    static Bitmap Canvas(int s, Action<Graphics> draw)
    {
        var b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; draw(g); }
        return b;
    }

    // The arrow is taken out of the window by its own softness, pixel by pixel.
    static Bitmap Mark(int s, float x, float y, int n, Color c)
    {
        var b = Canvas(s, g => Glyph(g, x, y, n, c));
        using (var m = Canvas(s, g => g.DrawPath(cutPen, cut)))
            for (int j = 0; j < s; j++) for (int i = 0; i < s; i++) { int a = m.GetPixel(i, j).A; if (a > 0) { var q = b.GetPixel(i, j); b.SetPixel(i, j, Color.FromArgb(q.A * (255 - a) / 255, c)); } }
        return b;
    }

    public static Bitmap Tray(int s, bool white)
    {
        int edge = (int)Math.Round(s / 16.0), n = s - 2 * edge;
        return Mark(s, edge, edge, n, white ? Color.White : Color.FromArgb(20, 20, 20));
    }

    public static Bitmap Tile(int s)
    {
        int n = (int)Math.Round(s * (s <= 40 ? 0.66 : 0.6)); if ((s - n) % 2 != 0) n++;
        return Canvas(s, g =>
        {
            float line = Math.Max(1, (float)Math.Round(s / 48.0)), r = s * 0.225f;
            using (var p = Round(0, 0, s, s, r, r)) using (var b = new SolidBrush(Color.FromArgb(78, 78, 78))) g.FillPath(b, p);
            using (var p = Round(line, line, s - 2 * line, s - 2 * line, r - line, r - line))
            using (var b = new LinearGradientBrush(new PointF(0, -1), new PointF(0, s + 1), Color.FromArgb(30, 30, 30), Color.Black)) g.FillPath(b, p);
            using (var m = Mark(s, (s - n) / 2f, (s - n) / 2f, n, Color.White)) { g.InterpolationMode = InterpolationMode.NearestNeighbor; g.DrawImage(m, new Rectangle(0, 0, s, s)); }
        });
    }

    public static void Save(string path, int[] sizes, Func<int, Bitmap> make)
    {
        var data = new List<byte[]>();
        foreach (int s in sizes) using (var bmp = make(s))
        {
            var ms = new MemoryStream();
            if (s > 96) bmp.Save(ms, ImageFormat.Png);
            else
            {   // plain 32-bit bitmaps, which every part of Windows reads
                var w = new BinaryWriter(ms); w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); w.Write(new byte[24]);
                for (int y = s - 1; y >= 0; y--) for (int x = 0; x < s; x++) { var c = bmp.GetPixel(x, y); w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A); }
                w.Write(new byte[(s + 31) / 32 * 4 * s]);
            }
            data.Add(ms.ToArray());
        }
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) { w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(data[i].Length); w.Write(at); at += data[i].Length; }
            foreach (var d in data) w.Write(d);
        }
    }
    public static void All(string folder)
    {
        Save(Path.Combine(folder, "icon.ico"), new[] { 16, 20, 24, 28, 30, 32, 36, 40, 48, 60, 64, 72, 96, 128, 256 }, Tile);
        var small = new[] { 16, 20, 24, 28, 32, 36, 40, 48 };
        Save(Path.Combine(folder, "tray-white.ico"), small, s => Tray(s, true));
        Save(Path.Combine(folder, "tray-black.ico"), small, s => Tray(s, false));
    }
    // Real sizes, and the small ones enlarged to check their pixels.
    public static void Sheet(string path)
    {
        var b = new Bitmap(1240, 560);
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.FromArgb(28, 28, 28)); g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(Tile(256), 10, 10, 256, 256); int x = 290; foreach (int s in new[] { 96, 64, 48, 32, 24, 16 }) { g.DrawImage(Tile(s), x, 20, s, s); x += s + 16; }
            x = 290; foreach (int s in new[] { 40, 32, 24, 20, 16 }) { g.DrawImage(Tray(s, true), x, 160, s, s); x += s + 16; }
            g.FillRectangle(Brushes.WhiteSmoke, 660, 10, 570, 256); x = 680; foreach (int s in new[] { 96, 64, 48, 32, 24, 16 }) { g.DrawImage(Tile(s), x, 20, s, s); x += s + 16; }
            x = 680; foreach (int s in new[] { 40, 32, 24, 20, 16 }) { g.DrawImage(Tray(s, false), x, 160, s, s); x += s + 16; }
            g.DrawImage(Tray(16, true), 10, 290, 256, 256); g.DrawImage(Tray(20, true), 280, 290, 240, 240); g.DrawImage(Tile(24), 540, 290, 240, 240); g.DrawImage(Tile(32), 800, 290, 256, 256);
        }
        b.Save(path);
    }
}
'@
[Draw]::All($PSScriptRoot)
if ($Preview) { [Draw]::Sheet($Preview) }
