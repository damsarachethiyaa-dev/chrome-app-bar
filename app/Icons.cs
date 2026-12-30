// Gives a window its icon in full quality. Shared with the installer.
using System;
using System.Reflection;
using System.Runtime.InteropServices;

static class WindowIcon
{
    [DllImport("user32")] static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32")] static extern int GetSystemMetricsForDpi(int i, int dpi);
    [DllImport("user32")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32", EntryPoint = "LoadImageW")] static extern IntPtr LoadImage(IntPtr module, IntPtr name, uint type, int w, int h, uint flags);

    // The taskbar shows a window's big icon at 24 pixels (more with larger text), but gets one of 32 by default and
    // shrinks it, which blurs it. This one is exactly twice the size shown, so it stays sharp.
    public static void Set(IntPtr window)
    {
        IntPtr exe = Marshal.GetHINSTANCE(Assembly.GetExecutingAssembly().GetModules()[0]);
        int dpi = GetDpiForWindow(window), small = GetSystemMetricsForDpi(49, dpi), big = 2 * (24 * dpi / 96);
        IntPtr b = LoadImage(exe, new IntPtr(32512), 1, big, big, 0), s = LoadImage(exe, new IntPtr(32512), 1, small, small, 0);
        if (b != IntPtr.Zero) SendMessage(window, 0x80, new IntPtr(1), b);
        if (s != IntPtr.Zero) SendMessage(window, 0x80, IntPtr.Zero, s);
    }
}
