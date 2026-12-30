// Draws the sliding bar, so that it moves cleanly: either over a still page, or pushing the page down with it.
//
// The bar belongs to Chrome's window, so showing it means moving that window down, page and all. While the bar is out,
// this see-through, click-through window lies exactly over the page and shows two live copies that Windows itself draws
// from Chrome's window: the page, standing still where it was, and the bar, sliding over it with a soft shadow. The real
// window moves underneath, unseen, so the mouse always meets the real bar and the real page.
//
// Windows takes a copy's new place but doesn't redraw the screen for it: over a page where nothing moves, the bar would
// stay unseen. So after every change the cover grows or shrinks by one empty row below the page, which does redraw it.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

class Cover : NativeWindow
{
    const uint Still = 0x0013;             // NOSIZE | NOMOVE | NOACTIVATE
    static readonly IntPtr OnTop = new IntPtr(-1), NotOnTop = new IntPtr(-2);

    static NativeWindow shadeSource;       // a small soft gradient, never seen itself, only its copies

    readonly IntPtr window;
    IntPtr page, bar, shade;
    Rectangle at;
    int border, off, dpi, rows;
    int barY = int.MinValue, barLight;
    bool on, ready, longer;

    public Cover(IntPtr window) { this.window = window; }

    public bool Shown { get { return on; } }

    // How often it had slipped behind its own window and was lifted again.
    public int Lifted;

    // The page's copy moves down with the bar instead of standing still.
    public bool Push;

    // Gets everything ready while nothing is moving, so the first slide starts as fast as the others.
    public bool Ready(Rectangle work, int border, int off, int dpi)
    {
        if (Handle == IntPtr.Zero)
        {
            var p = new CreateParams();
            p.Caption = "Chrome App Bar";
            p.X = work.X; p.Y = work.Y; p.Width = work.Width; p.Height = work.Height;
            p.Style = unchecked((int)0x80000000);   // WS_POPUP
            // LAYERED + TRANSPARENT: clicks fall through. TOOLWINDOW, NOACTIVATE: no taskbar button, never focused.
            // NOREDIRECTIONBITMAP: see-through wherever it shows no copy.
            p.ExStyle = 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000 | 0x00200000;
            CreateHandle(p);
            N.SetLayeredWindowAttributes(Handle, 0, 255, 2);
            N.Animate(Handle, false);
            ready = N.DwmRegisterThumbnail(Handle, window, out page) == 0 && N.DwmRegisterThumbnail(Handle, window, out bar) == 0;
            if (Shade()) N.DwmRegisterThumbnail(Handle, shadeSource.Handle, out shade);
            at = work;
        }
        if (at != work)
        {
            at = work;
            N.SetWindowPos(Handle, IntPtr.Zero, at.X, at.Y, at.Width, at.Height, 0x0014);
        }
        if (this.off != off || this.border != border) barY = int.MinValue;
        this.border = border; this.off = off; this.dpi = dpi;
        return ready;
    }

    // Covers the page with its own copy: nothing changes to the eye.
    public void Open(double p)
    {
        if (on) return;
        rows = at.Height;
        barY = int.MinValue;
        Bar(p);
        Page(at.Height);
        Place(true);
        N.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Still | 0x0004 | 0x0040);
        on = true;
    }

    public void Close()
    {
        if (!on) return;
        on = false;
        N.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Still | 0x0004 | 0x0080);
    }

    // The page's copy, from its top down. Fewer rows while the window is truly maximised and so a little shorter.
    public void Page(int count)
    {
        rows = count;
        PlacePage();
        Redraw();
    }

    void PlacePage()
    {
        int down = Push ? Math.Max(0, barY) : 0;
        Copy(page, new N.R(0, down, at.Width, down + rows), new N.R(border, off, border + at.Width, off + rows), 255, true);
    }

    // The bar's copy: 0 = above the edge, 1 = all of it. It comes in softly, its shadow with it.
    public void Bar(double p)
    {
        int height = off - border, y = (int)Math.Round(height * p);
        byte light = Push ? (byte)255 : (byte)Math.Round(255 * Math.Min(1, p / 0.7));
        if (y == barY && light == barLight) return;
        barY = y; barLight = light;
        if (Push) PlacePage();
        Copy(bar, new N.R(0, y - height, at.Width, y), new N.R(border, border, border + at.Width, off), light, p > 0);
        int depth = 14 * dpi / 96;
        if (shade != IntPtr.Zero) Copy(shade, new N.R(0, y, at.Width, y + depth), new N.R(0, 0, 64, 16), (byte)Math.Round(light * p), p > 0 && !Push);
        Redraw();
    }

    void Redraw()
    {
        longer = !longer;
        N.SetWindowPos(Handle, IntPtr.Zero, 0, 0, at.Width, at.Height + (longer ? 1 : 0), 0x0016);   // NOMOVE | NOZORDER | NOACTIVATE
    }

    // If Windows no longer draws the copies (its compositor was restarted, say), this cover has to be made anew.
    void Copy(IntPtr id, N.R dst, N.R src, byte opacity, bool visible)
    {
        var t = new N.TP();
        t.flags = 0x1F; t.dst = dst; t.src = src; t.opacity = opacity; t.visible = visible ? 1 : 0;
        if (N.DwmUpdateThumbnailProperties(id, ref t) != 0 && id != shade) ready = false;
    }

    // Right above its window. While no other window lies in front of that one it goes above everything instead: a click
    // that brings the window to the front would otherwise lift it over its own cover for a moment.
    // Where it really is gets looked up every time, never remembered: while the PC starts up or is busy it can end up
    // behind its own window, and the page would then jump instead of slide for as long as the program runs.
    public void Place(bool look)
    {
        bool topmost = (N.ExStyle(Handle) & 0x8) != 0;
        if (look)
        {
            bool free = true, over = false;
            int guard = 0;
            for (IntPtr h = N.GetWindow(window, 3); h != IntPtr.Zero && guard < 3000; h = N.GetWindow(h, 3), guard++)
                if (h == Handle) over = true;
                else if (free && InFront(h)) free = false;
            if (on && !over) Lifted++;
            if (free)
            {
                if (topmost && over) return;
                // Told twice: Windows ignores "on top" for a window it already thinks is there.
                if (topmost) N.SetWindowPos(Handle, NotOnTop, 0, 0, 0, 0, Still);
                N.SetWindowPos(Handle, OnTop, 0, 0, 0, 0, Still);
                if ((N.ExStyle(Handle) & 0x8) != 0) return;
                topmost = false;
            }
            if (topmost) { N.SetWindowPos(Handle, NotOnTop, 0, 0, 0, 0, Still); topmost = false; }
        }
        if (topmost) return;
        IntPtr above = N.GetWindow(window, 3);
        if (above != Handle) N.SetWindowPos(Handle, above, 0, 0, 0, 0, Still);
    }

    bool InFront(IntPtr h)
    {
        if (!N.IsWindowVisible(h) || N.IsIconic(h) || (N.ExStyle(h) & 0x20) != 0) return false;   // click-through overlays don't count
        N.R r; N.GetWindowRect(h, out r);
        return r.L < at.Right && r.Rt > at.Left && r.T < at.Bottom && r.B > at.Top && r.Rt > r.L && r.B > r.T && !N.Cloaked(h);
    }

    static bool Shade()
    {
        if (shadeSource != null) return true;
        try
        {
            var p = new CreateParams();
            p.Style = unchecked((int)0x80000000);
            p.ExStyle = 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000;
            p.X = p.Y = 0; p.Width = 64; p.Height = 16;
            var w = new NativeWindow();
            w.CreateHandle(p);
            int yes = 1;
            N.DwmSetWindowAttribute(w.Handle, 13, ref yes, 4);   // cloaked: Windows draws it, but never on a screen
            using (var b = new Bitmap(64, 16, PixelFormat.Format32bppPArgb))
            {
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 64; x++) b.SetPixel(x, y, Color.FromArgb((int)(140 * Math.Pow(1 - y / 16.0, 2.2)), 0, 0, 0));
                IntPtr dc = N.CreateCompatibleDC(IntPtr.Zero), bits = b.GetHbitmap(Color.FromArgb(0)), old = N.SelectObject(dc, bits);
                var pos = new N.PT(); var size = new N.SZ(); size.W = 64; size.H = 16; var zero = new N.PT();
                var blend = new N.BF(); blend.alpha = 255; blend.fmt = 1;
                N.UpdateLayeredWindow(w.Handle, IntPtr.Zero, ref pos, ref size, dc, ref zero, 0, ref blend, 2);
                N.SelectObject(dc, old); N.DeleteObject(bits); N.DeleteDC(dc);
            }
            N.SetWindowPos(w.Handle, IntPtr.Zero, 0, 0, 0, 0, Still | 0x0004 | 0x0040);
            shadeSource = w;
            return true;
        }
        catch (Exception) { return false; }
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        if (page != IntPtr.Zero) N.DwmUnregisterThumbnail(page);
        if (bar != IntPtr.Zero) N.DwmUnregisterThumbnail(bar);
        if (shade != IntPtr.Zero) N.DwmUnregisterThumbnail(shade);
        page = bar = shade = IntPtr.Zero;
        on = false; ready = false;
        DestroyHandle();
    }
}
