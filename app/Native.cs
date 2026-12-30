// The Windows functions Chrome App Bar uses, and small helpers around them.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

static class N
{
    public delegate bool EP(IntPtr h, IntPtr l);
    public delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; public R(int l, int t, int r, int b) { L = l; T = t; Rt = r; B = b; } }
    [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SZ { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct WP { public int len, flags, show, minx, miny, maxx, maxy; public R normal; }
    [StructLayout(LayoutKind.Sequential)] public struct PK { public Guid f; public int p; }
    [StructLayout(LayoutKind.Sequential)] public struct PV { public short vt, a, b, c; public IntPtr p; public IntPtr p2; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public PT p; }
    [StructLayout(LayoutKind.Sequential)] public struct RID { public ushort page, usage; public uint flags; public IntPtr target; }
    [StructLayout(LayoutKind.Sequential)] struct MI { public int size; public R full, work; public uint flags; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct TP { public uint flags; public R dst, src; public byte opacity; public int visible, clientOnly; }
    [StructLayout(LayoutKind.Sequential)] public struct BF { public byte op, fl, alpha, fmt; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPS { int GetCount(out uint c); int GetAt(uint i, out PK k); [PreserveSig] int GetValue(ref PK k, out PV v); }

    // windows
    [DllImport("user32")] public static extern bool EnumWindows(EP e, IntPtr l);
    [DllImport("user32")] public static extern bool EnumChildWindows(IntPtr p, EP e, IntPtr l);
    [DllImport("user32")] public static extern bool EnumThreadWindows(uint thread, EP e, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport("user32")] public static extern bool GetWindowPlacement(IntPtr h, ref WP p);
    [DllImport("user32")] public static extern bool SetWindowPlacement(IntPtr h, ref WP p);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(PT p);
    [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr result);

    // screens
    [DllImport("user32")] static extern IntPtr MonitorFromRect(ref R r, uint f);
    [DllImport("user32")] public static extern int GetWindowRgnBox(IntPtr h, out R r);
    [DllImport("user32")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("gdi32")] public static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("user32")] public static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern int GetSystemMetricsForDpi(int i, int dpi);
    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(PT p, uint f);
    [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr m, ref MI i);

    // mouse, keys, messages
    [DllImport("user32")] public static extern bool GetCursorPos(out PT p);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern int GetDoubleClickTime();
    [DllImport("user32")] public static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent cb, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr handles, uint ms, uint mask, uint flags);

    // the compositor
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out R v, int s);
    [DllImport("dwmapi")] public static extern int DwmRegisterThumbnail(IntPtr dst, IntPtr src, out IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmUpdateThumbnailProperties(IntPtr id, ref TP p);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, uint key, ref BF bf, uint flags);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr d);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr d, IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr d);

    [StructLayout(LayoutKind.Sequential)] struct TH { public uint version, control, state; }
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] static extern bool SetProcessInformation(IntPtr p, int what, ref TH v, int size);
    [DllImport("kernel32")] static extern bool SetProcessInformation(IntPtr p, int what, ref uint v, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);

    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPS ps);
    [DllImport("ole32")] static extern int PropVariantClear(ref PV v);

    public static bool Same(R a, R b) { return a.L == b.L && a.T == b.T && a.Rt == b.Rt && a.B == b.B; }
    public static string S(R r) { return r.L + "," + r.T + "->" + r.Rt + "," + r.B; }
    public static string Class(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }
    public static long ExStyle(IntPtr h) { return GetLong(h, -20).ToInt64(); }
    public static bool Cloaked(IntPtr h) { int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0; }

    // The part of a window that can be seen. Its rectangle has an invisible edge of some 8 pixels, and a maximised window's
    // edge lies on the screen next to it: taken for real, it looks as if something lay in front of the app there.
    public static R Seen(IntPtr h)
    {
        R r;
        if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);
        if (IsZoomed(h))
        {
            Rectangle work, full; ScreenOf(h, out work, out full);
            r.L = Math.Max(r.L, full.Left); r.T = Math.Max(r.T, full.Top); r.Rt = Math.Min(r.Rt, full.Right); r.B = Math.Min(r.B, full.Bottom);
        }
        return r;
    }

    // The usable part and the whole of the screen a window is on (or of the main screen).
    public static void ScreenOf(IntPtr h, out Rectangle work, out Rectangle full)
    {
        var i = new MI(); i.size = Marshal.SizeOf(typeof(MI));
        GetMonitorInfo(h == IntPtr.Zero ? MonitorFromPoint(new PT(), 1) : MonitorFromWindow(h, 2), ref i);
        work = Rectangle.FromLTRB(i.work.L, i.work.T, i.work.Rt, i.work.B); full = Rectangle.FromLTRB(i.full.L, i.full.T, i.full.Rt, i.full.B);
    }
    public static Rectangle WorkAt(PT p)
    {
        var i = new MI(); i.size = Marshal.SizeOf(typeof(MI)); GetMonitorInfo(MonitorFromPoint(p, 2), ref i);
        return Rectangle.FromLTRB(i.work.L, i.work.T, i.work.Rt, i.work.B);
    }

    // There is a screen in this piece of the desktop.
    public static bool AnyScreen(R r) { return MonitorFromRect(ref r, 0) != IntPtr.Zero; }

    // Handles whatever messages are waiting for this thread.
    public static void Pump() { MSG m; while (PeekMessage(out m, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessage(ref m); } }

    // Sleeps until a message arrives or the time is up.
    public static void Wait(uint ms) { MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, ms, 0x04FF, 4); }

    // What the window says is under a point: 2 = the part of its bar that drags it, others = its buttons, the page...
    public static int HitTest(IntPtr h, PT p)
    {
        IntPtr res;
        var at = new IntPtr((p.Y << 16) | (p.X & 0xFFFF));
        return SendMessageTimeout(h, 0x84, IntPtr.Zero, at, 2, 100, out res) == IntPtr.Zero ? -1 : (int)res.ToInt64();
    }

    // A slide has a few milliseconds per picture, also while the PC is busy starting up. So: never slowed down to save
    // power, and memory kept like any normal program's (Windows gives those it starts at sign-in less).
    public static void StayQuick()
    {
        var t = new TH(); t.version = 1; t.control = 5; t.state = 0;      // execution speed, timer
        uint normal = 5;
        try { SetProcessInformation(GetCurrentProcess(), 4, ref t, 12); SetProcessInformation(GetCurrentProcess(), 0, ref normal, 4); }
        catch (EntryPointNotFoundException) { }
    }

    // The size of an icon by the clock, in real pixels. 0 = the taskbar isn't there yet.
    public static int TrayIconSize()
    {
        IntPtr bar = FindWindow("Shell_TrayWnd", null);
        return bar == IntPtr.Zero ? 0 : GetSystemMetricsForDpi(49, GetDpiForWindow(bar));
    }

    // Off: no maximise / restore animation for this window.
    public static void Animate(IntPtr h, bool on) { int v = on ? 0 : 1; DwmSetWindowAttribute(h, 3, ref v, 4); }

    // Sets or clears WS_MAXIMIZE without letting Windows move the window.
    public static void MaxFlag(IntPtr h, bool on)
    {
        long s = GetLong(h, -16).ToInt64();
        SetLong(h, -16, new IntPtr(on ? (s | 0x01000000L) : (s & ~0x01000000L)));
    }

    // WS_MAXIMIZEBOX. Off: Windows never moves the window back to its own maximised spot.
    public static void MaxBox(IntPtr h, bool on)
    {
        long s = GetLong(h, -16).ToInt64(), n = on ? (s | 0x10000L) : (s & ~0x10000L);
        if (n != s) SetLong(h, -16, new IntPtr(n));
    }

    // The ID Windows groups a window under on the taskbar. Chrome gives every installed app its own.
    public static string Aumid(IntPtr h)
    {
        var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
        IPS ps;
        if (SHGetPropertyStoreForWindow(h, ref iid, out ps) != 0) return "";
        try
        {
            var k = new PK(); k.f = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); k.p = 5;
            PV v;
            if (ps.GetValue(ref k, out v) != 0) return "";
            string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "";
            PropVariantClear(ref v);
            return s ?? "";
        }
        finally { Marshal.ReleaseComObject(ps); }
    }

    // Top of the web page inside the window, or int.MinValue if it can't be found.
    public static int ContentTop(IntPtr h)
    {
        int top = int.MinValue;
        EnumChildWindows(h, delegate(IntPtr c, IntPtr l)
        {
            if (IsWindowVisible(c) && Class(c) == "Chrome_RenderWidgetHostHWND")
            {
                R r; GetWindowRect(c, out r);
                if (r.Rt - r.L > 100) { top = r.T; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return top;
    }
}
