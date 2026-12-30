// Chrome App Bar: a Zen-style auto-hiding top bar for Chrome app windows (anything added with "Install page as app").
// Move the mouse to the top edge and the bar slides in over the page; move away and it slides out.
//   (no arguments)  the program itself, with its icon by the clock
//   --settings      the settings window
//   --settings-test <settings file>   the same with settings of its own, for tests
//   --test <mouse file> <part of an app ID> [settings file]   a separate copy for tests; the file says where the mouse is
// Build: build.ps1 (the C# compiler that ships with Windows).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Chrome App Bar")]
[assembly: AssemblyProduct("Chrome App Bar")]
[assembly: AssemblyDescription("Auto-hides the top bar in installed Chrome apps")]
[assembly: AssemblyCompany("Chrome App Bar")]
[assembly: AssemblyCopyright("Chethiya")]
[assembly: AssemblyVersion("2.7.0.0")]
[assembly: AssemblyFileVersion("2.7.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

class App : ApplicationContext
{
    readonly Bars bars;
    readonly NotifyIcon tray;
    readonly ToolStripMenuItem hide;
    readonly SynchronizationContext ui;
    readonly string logFile, prefsFile;
    readonly object logGate = new object();
    readonly System.Windows.Forms.Timer look;
    Prefs prefs;
    bool quitting;
    string iconNow;

    public App(string testFile, string match, string prefsFile)
    {
        this.prefsFile = prefsFile;
        logFile = testFile != null ? testFile + ".log" : Path.Combine(Prefs.DataFolder, "log.txt");
        try { Directory.CreateDirectory(Path.GetDirectoryName(logFile)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Log("start " + Assembly.GetExecutingAssembly().GetName().Version);
        prefs = Prefs.Load(prefsFile);

        using (new Control()) { }                          // makes the message context the lines below post to
        ui = SynchronizationContext.Current;

        if (testFile == null)
        {
            var menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenu();
            menu.ForeColor = Color.White;
            hide = new ToolStripMenuItem("Hide the top bar");
            hide.Click += delegate { prefs.Enabled = !prefs.Enabled; Save(); Reload(); };
            var settings = new ToolStripMenuItem("Settings");
            settings.Click += delegate { OpenSettings(); };
            var exit = new ToolStripMenuItem("Exit");
            exit.Click += delegate { Quit(); };
            menu.Items.Add(hide); menu.Items.Add(settings); menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(exit);
            menu.Opening += delegate { hide.Checked = prefs.Enabled; };
            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            ShowIcon();
            tray.Text = "Chrome App Bar";
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenSettings(); };
            tray.Visible = true;
            // At sign-in this program is up before the taskbar is, and the taskbar's size and colour can change later.
            look = new System.Windows.Forms.Timer();
            look.Interval = 3000;
            look.Tick += delegate { ShowIcon(); if (N.TrayIconSize() != 0) look.Interval = 60000; };
            look.Start();
            SystemEvents.UserPreferenceChanged += delegate { ui.Post(delegate { ShowIcon(); }, null); };
        }

        bars = new Bars(prefs, Log, testFile, match, delegate { ui.Post(delegate { Quit(); }, null); });

        // Windows are put back as they were when this program stops for any reason.
        SystemEvents.SessionEnding += delegate { Log("Windows is closing"); bars.ReleaseAll(60000); };
        SystemEvents.DisplaySettingsChanged += delegate { bars.Wake(); if (tray != null) ui.Post(delegate { ShowIcon(); }, null); };
        Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e) { Log("error " + e.Exception.GetType().Name + ": " + e.Exception.Message); };
        AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { Log("stopped by " + e.ExceptionObject.GetType().Name); bars.ReleaseAll(60000); };

        if (testFile == null)
        {
            // The installer asks a running copy to close this way, so it can put the windows back first.
            Listen("ChromeAppBar.Quit", Quit);
            Listen(Prefs.ChangedEvent, Reload);
        }
        else Listen(Prefs.ChangedEvent + "." + match, Reload);
    }

    void Listen(string name, Action then)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        var t = new Thread(delegate() { while (signal.WaitOne()) ui.Post(delegate { then(); }, null); });
        t.IsBackground = true;
        t.Start();
    }

    void Reload() { prefs = Prefs.Load(prefsFile); bars.Apply(prefs); }

    void Save()
    {
        try { prefs.Save(prefsFile); }
        catch (IOException ex) { Log("settings not saved: " + ex.Message); }
        catch (UnauthorizedAccessException ex) { Log("settings not saved: " + ex.Message); }
    }

    static void OpenSettings()
    {
        using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--settings") { UseShellExecute = false })) { }
    }

    // The icon by the clock: the one drawn for exactly this size, white on a dark taskbar and black on a light one.
    void ShowIcon()
    {
        int size = N.TrayIconSize();
        if (size <= 0) size = SystemInformation.SmallIconSize.Width;
        object light = null;
        try { light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0); }
        catch (IOException) { }
        catch (System.Security.SecurityException) { }
        string name = light is int && (int)light != 0 ? "tray-black.ico" : "tray-white.ico", now = name + size;
        if (now == iconNow) return;
        iconNow = now;
        var old = tray.Icon;
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) tray.Icon = new Icon(s, size, size);
        if (old != null) old.Dispose();
    }

    void Log(string m)
    {
        lock (logGate)
        {
            try
            {
                var f = new FileInfo(logFile);
                if (f.Exists && f.Length > 400 * 1024) { File.Delete(logFile + ".old"); File.Move(logFile, logFile + ".old"); }
                File.AppendAllText(logFile, DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + "  " + m + "\r\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    void Quit()
    {
        if (quitting) return;
        quitting = true;
        bars.Stop();
        if (tray != null) { look.Stop(); tray.Visible = false; }
        Log("exit");
        ExitThread();
    }
}

// The icon's menu, black like the rest.
class DarkMenu : ToolStripProfessionalRenderer
{
    class Colours : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(20, 20, 20), Line = Color.FromArgb(48, 48, 48), Hover = Color.FromArgb(44, 44, 44);
        public override Color ToolStripDropDownBackground { get { return Back; } }
        public override Color ImageMarginGradientBegin { get { return Back; } }
        public override Color ImageMarginGradientMiddle { get { return Back; } }
        public override Color ImageMarginGradientEnd { get { return Back; } }
        public override Color MenuBorder { get { return Line; } }
        public override Color MenuItemBorder { get { return Hover; } }
        public override Color MenuItemSelected { get { return Hover; } }
        public override Color SeparatorDark { get { return Line; } }
        public override Color SeparatorLight { get { return Line; } }
    }
    public DarkMenu() : base(new Colours()) { }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f, k = r.Height / 16f;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var pen = new Pen(Color.White, 1.6f * k))
            e.Graphics.DrawLines(pen, new[] { new PointF(x - 4 * k, y), new PointF(x - 1 * k, y + 3 * k), new PointF(x + 4.5f * k, y - 3.5f * k) });
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--settings-test") { Prefs.TestFile = args[1]; Settings(null); return; }
        if (args.Length > 0 && args[0] == "--settings") { Settings(args.Length > 1 ? args[1] : null); return; }
        string test = args.Length >= 3 && args[0] == "--test" ? args[1] : null;
        bool first;
        using (var m = new Mutex(true, test == null ? "ChromeAppBar" : "ChromeAppBar.Test." + args[2], out first))
        {
            if (!first) { if (test == null) Settings(null); return; }   // already running: opened from the Start menu for its settings
            N.SetProcessDpiAwarenessContext(new IntPtr(-4));
            N.StayQuick();
            // A little ahead of the programs that all start at sign-in. It sleeps nearly all the time.
            try { using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.AboveNormal; }
            catch (System.ComponentModel.Win32Exception) { }
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.Run(new App(test, test == null ? null : args[2], args.Length > 3 ? args[3] : Prefs.File1));
        }
    }

    // On its own, so the running program never loads the parts of .NET that only windows need.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Settings(string shot) { SettingsWindow.Run(shot); }
}
