// Watches the windows of installed Chrome apps and the mouse, and moves the bars. All of it runs on one thread of its own,
// which sleeps until the mouse moves, a window changes or a second has passed.
//
// How each window state is handled:
//   Max   (maximised)  the window keeps Chrome's maximised look but sits the bar's height above the screen. Windows is
//                      told it's a normal window at that spot, with the maximised style bit set by hand (Chrome refuses to
//                      move a truly maximised window).
//                      Once a window has had its title-bar style taken off and put back, as every full-screen video does,
//                      Windows snaps it back to the real maximised spot on any move, but only while it has the
//                      maximise-box style. So that style is off in Max (Chrome draws its own buttons).
//                      While the bar is being dragged or the Win key is down the window is handed back as a truly maximised
//                      one (it looks the same), so dragging, snapping and the buttons are Windows' own.
//   Small (not maximised)  left alone, with Chrome's normal bar. (Cutting the bar off with a window region only blanks it:
//                      Windows still draws an empty strip there, or thick borders with its frame drawing switched off.)
//   Full screen (F11 or a video)  left alone.
//
// How the bar comes in: over the page, or pushing the page down. Either way it is drawn by the cover (see Cover.cs).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

enum Mode { New, Max, Small }
enum Pace { Asleep, Soon, Frame }          // how soon to look again

class Win
{
    public IntPtr H;
    public string Id;
    public uint Thread, Process;
    public Mode Mode;
    public bool GaveUp;         // the window couldn't be shifted (a monitor was changing, say): left as it is, tried again shortly
    public int Refused; public long GaveUpAt;
    public N.WP Orig;           // the window's own (not maximised) placement, to go back to
    public Rectangle Work;      // work area of the screen it fills (Max)
    public int Border;          // invisible frame around a maximised window
    public int Off = 30;        // how far the window sits above the screen edge when hidden: frame + bar
    public int Miss;            // how far the page is from the screen edge, and since when
    public long MissAt = -1;
    public int OffDpi, Tries;   // the scale Off was measured at; corrections made since the last change
    public N.R Last;            // where this program last put it (Max)
    public N.R Seen;            // its rect at the previous check
    public double P, Goal, From, AnimAt;   // slide: 0 = hidden, 1 = shown
    public double DrawnAt; public int Drawn, LateMs;   // the slide's last picture, how many so far, time it was held up
    public bool Show;
    public long Dwell = -1, Leave = -1, MovedAt = -1, MaxAt = -1, HeldAt, SettleUntil, CheckedAt = -100000, VerifyAt = -1;
    public bool Iconic, Zoomed, FromMin, Full, Redo, Held, HeldByKey, WasDown, Dragged;   // Dragged: the mouse was down while it changed
    public N.R HeldRect;        // where Windows had it when it was handed over
    public Cover Cover;
    public bool Over;           // the cover is up: the bar slides over a still copy of the page
    public long CoverUntil, MoveAt, PlacedAt;
    public bool NoBar;          // the app shows no title bar of its own: nothing to hide
    public long QuietUntil = -1, WorkAt = -1;   // Windows' animations are off until then; its screen's size differs since then
    public int TooFar;          // a shift this far was refused
    public bool Above;          // another screen lies where the hidden bar would be
    public bool Clipped;        // so that part of the window is cut off for now
}

class Bars
{
    const uint MoveFlags = 0x0015;                 // NOSIZE | NOZORDER | NOACTIVATE
    const uint SizeFlags = 0x0014;                 // NOZORDER | NOACTIVATE
    const uint Later = 0x4000;                     // ASYNCWINDOWPOS: don't wait for Chrome
    const int WindowsMs = 280;                     // Windows' own maximise animation: let it finish first
    const int LeaveMs = 50;                        // mouse away before the bar hides
    const double LongestMs = 24;                   // the most a slide moves on between two pictures
    const int NearPx = 500;                        // this close to the top edge the mouse is followed frame by frame

    readonly Dictionary<IntPtr, Win> wins = new Dictionary<IntPtr, Win>();
    readonly Dictionary<IntPtr, long[]> notApps = new Dictionary<IntPtr, long[]>();   // first seen, look again at
    readonly Dictionary<int, int> barByDpi = new Dictionary<int, int>();      // maximised bar height, checked on screen
    readonly Dictionary<int, int> borderByDpi = new Dictionary<int, int>();   // maximised frame overhang, measured
    readonly Dictionary<uint, IntPtr[]> hooks = new Dictionary<uint, IntPtr[]>();   // per process: tells of its windows' changes
    readonly Queue<Action> todo = new Queue<Action>();
    readonly ManualResetEvent started = new ManualResetEvent(false);
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Action<string> log;
    readonly string testFile, appId;
    readonly Action quitTest;
    readonly Thread thread;
    readonly N.WinEvent changed;                   // kept here so it isn't collected while Windows calls it

    Prefs prefs;
    Sink sink;
    volatile bool quitting;
    bool listening, look, fake;                    // look: windows in front may have changed. fake: a test moves the mouse
    long judgedAt = -100000, pausedUntil, nextScan, awakeUntil, movedAt, erroredAt = -100000;
    N.PT lastCur;
    int quickFrames;

    class Sink : NativeWindow
    {
        public Action Mouse, Woken;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF) Mouse();
            else if (m.Msg == 0x8000) Woken();
            base.WndProc(ref m);
        }
    }

    public Bars(Prefs prefs, Action<string> log, string testFile, string match, Action quitTest)
    {
        this.prefs = prefs; this.log = log; this.testFile = testFile; this.quitTest = quitTest;
        appId = match;                             // no test: every installed Chrome app
        changed = OnChange;
        thread = new Thread(Work);
        thread.IsBackground = true;
        thread.Priority = ThreadPriority.Highest;
        thread.SetApartmentState(ApartmentState.STA);   // for the app ID lookup
        thread.Start();
        started.WaitOne(5000);
    }

    long Now { get { return clock.ElapsedMilliseconds; } }

    // ---------------------------------------------------------------- the thread

    void Work()
    {
        Warm();
        sink = new Sink();
        sink.Mouse = delegate { Awake(300); Listen(false); };   // one movement is enough to know: from here the position is looked up
        sink.Woken = delegate { Awake(1500); };
        var p = new CreateParams(); p.Parent = new IntPtr(-3);  // a window for messages only
        sink.CreateHandle(p);
        Hook(0x0003, 0x0003, 0);                                // another window comes to the front
        Hook(0x0016, 0x0017, 0);                                // minimised, back from minimised
        started.Set();

        while (!quitting)
        {
            N.Pump();
            RunQueue();
            if (quitting) break;
            Pace pace;
            try { pace = Tick(); }
            catch (Exception ex)
            {
                if (Now - erroredAt > 10000) { erroredAt = Now; log("error " + ex.GetType().Name + ": " + ex.Message + " " + ex.StackTrace.Split('\n')[0].Trim()); }
                pace = Pace.Soon;
            }
            if (pace == Pace.Frame) Frame();
            else if (pace == Pace.Soon) N.Wait(15);
            else { Listen(true); N.Wait(listening ? 1000u : 15u); }
        }
    }

    // Gets the code ready to run now, or the first slide would wait for it.
    static void Warm()
    {
        foreach (var t in new[] { typeof(Bars), typeof(Cover), typeof(N) })
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!m.IsAbstract && (m.Attributes & MethodAttributes.PinvokeImpl) == 0) RuntimeHelpers.PrepareMethod(m.MethodHandle);
    }

    // One screen refresh. (With the screen off or locked the wait can return at once: don't spin then.)
    void Frame()
    {
        double t = clock.Elapsed.TotalMilliseconds;
        bool ok = N.DwmFlush() == 0;
        quickFrames = clock.Elapsed.TotalMilliseconds - t < 0.5 ? quickFrames + 1 : 0;
        if (!ok || quickFrames > 3) Thread.Sleep(8);
    }

    void Awake(int ms) { awakeUntil = Math.Max(awakeUntil, Now + ms); }

    // While asleep, Windows tells of any mouse movement or click.
    void Listen(bool on)
    {
        if (listening == on) return;
        var d = new N.RID[1];
        d[0].page = 1; d[0].usage = 2; d[0].flags = on ? 0x0100u : 0x0001u; d[0].target = on ? sink.Handle : IntPtr.Zero;
        if (N.RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(N.RID)))) listening = on;
    }

    IntPtr Hook(uint first, uint last, uint process) { return N.SetWinEventHook(first, last, IntPtr.Zero, changed, process, 0, 2); }

    void OnChange(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0) return;        // windows only
        Awake(400);
        look = true;
        if (ev == 0x8002 || ev == 0x0003) nextScan = Math.Min(nextScan, Now + 30);   // perhaps a new one
    }

    // Follows the processes that have app windows.
    void Follow(uint process)
    {
        if (hooks.ContainsKey(process)) return;
        var old = new List<uint>();
        foreach (var k in hooks.Keys) { bool used = false; foreach (var w in wins.Values) if (w.Process == k) used = true; if (!used) old.Add(k); }
        foreach (var k in old) { foreach (var h in hooks[k]) N.UnhookWinEvent(h); hooks.Remove(k); }
        hooks[process] = new[] { Hook(0x8001, 0x8004, process), Hook(0x800B, 0x800B, process) };   // destroyed, shown, hidden, reordered; moved
    }

    // Runs something on the watching thread and waits for it, but not for ever: Windows may be shutting down.
    void Do(Action a)
    {
        if (Thread.CurrentThread == thread) { a(); return; }
        var done = new ManualResetEvent(false);
        lock (todo) todo.Enqueue(delegate { try { a(); } finally { done.Set(); } });
        Wake();
        done.WaitOne(3000);
    }

    void RunQueue()
    {
        while (true)
        {
            Action a;
            lock (todo) { if (todo.Count == 0) return; a = todo.Dequeue(); }
            try { a(); }
            catch (Exception ex) { log("error " + ex.GetType().Name + ": " + ex.Message); }
        }
    }

    public void Wake() { var s = sink; if (s != null) N.PostMessage(s.Handle, 0x8000, IntPtr.Zero, IntPtr.Zero); }

    // Gives every window back its normal Chrome look and state.
    // pauseMs: how long to leave them alone after that (Windows is shutting down: Chrome saves their places now).
    public void ReleaseAll(int pauseMs) { Do(delegate { pausedUntil = Now + pauseMs; foreach (var w in wins.Values) Release(w); wins.Clear(); }); }

    public void Stop() { Do(delegate { foreach (var w in wins.Values) Release(w); wins.Clear(); Listen(false); quitting = true; }); }

    public void Apply(Prefs p)
    {
        Do(delegate
        {
            prefs = p;
            var drop = new List<IntPtr>();
            foreach (var w in wins.Values) if (!p.Enabled || p.Off.Contains(w.Id)) { Release(w); drop.Add(w.H); }
            foreach (var h in drop) wins.Remove(h);
            notApps.Clear();
            nextScan = 0;
            Awake(1500);
        });
    }

    // ---------------------------------------------------------------- finding the windows

    void Scan()
    {
        N.EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!wins.ContainsKey(h) && N.IsWindowVisible(h) && N.Class(h) == "Chrome_WidgetWin_1" && N.GetWindow(h, 4) == IntPtr.Zero)
            {
                string id = IdOf(h);
                if (id != null)
                {
                    var w = new Win(); w.H = h; w.Id = id; w.Zoomed = N.IsZoomed(h);
                    w.Thread = N.GetWindowThreadProcessId(h, out w.Process);
                    N.R cut;
                    if (w.Zoomed && N.GetWindowRgnBox(h, out cut) != 0) N.SetWindowRgn(h, IntPtr.Zero, true);   // left by a copy of this program that was killed
                    wins[h] = w;
                    Follow(w.Process);
                    Awake(1000);
                    log("found " + h + " " + id);
                }
            }
            return true;
        }, IntPtr.Zero);
        if (notApps.Count > 50)
        {
            var gone = new List<IntPtr>();
            foreach (var h in notApps.Keys) if (!N.IsWindow(h)) gone.Add(h);
            foreach (var h in gone) notApps.Remove(h);
        }
    }

    // The app's ID, or null if the window isn't an app's or the user wants its bar left alone. Chrome sets a window's ID
    // just after creating it, which takes a while when the PC has only just started. So a "no" is asked again: all the
    // time at first, every 5 s after that.
    string IdOf(IntPtr h)
    {
        long now = Now; long[] no;
        if (notApps.TryGetValue(h, out no) && now < no[1]) return null;
        string id = N.Aumid(h);
        // "Chrome._crx_..." for installed apps; Beta and Dev builds have their own first word.
        bool yes = testFile == null ? id.StartsWith("Chrome") && id.Contains("._crx_") : id.Contains(appId);
        if (yes && !prefs.Off.Contains(id)) { notApps.Remove(h); return id; }
        if (no == null) notApps[h] = no = new[] { now, 0L };
        no[1] = yes || now - no[0] > 3000 ? now + 5000 : now;
        return null;
    }

    // ---------------------------------------------------------------- looking at everything once

    // Where the mouse is and whether its main button or the Win key is down. Tests write that into a file instead.
    bool Input(out N.PT cur, out bool down, out bool win)
    {
        N.GetCursorPos(out cur);
        down = (N.GetAsyncKeyState(N.GetSystemMetrics(23) != 0 ? 2 : 1) & 0x8000) != 0;
        win = ((N.GetAsyncKeyState(0x5B) | N.GetAsyncKeyState(0x5C)) & 0x8000) != 0;
        if (testFile == null) return true;
        string s;
        try { s = File.ReadAllText(testFile).Trim(); } catch (IOException) { return false; }
        if (s == "quit") { quitTest(); return false; }
        fake = s != "mouse";
        if (!fake) return true;
        var a = s.Split(',');
        if (a.Length < 2 || !int.TryParse(a[0], out cur.X) || !int.TryParse(a[1], out cur.Y)) return false;
        down = s.Contains("down"); win = s.Contains("win");
        return true;
    }

    Pace Tick()
    {
        long now = Now;
        N.PT cur; bool down, win;
        if (!Input(out cur, out down, out win)) return Pace.Soon;
        if (cur.X != lastCur.X || cur.Y != lastCur.Y) { lastCur = cur; movedAt = now; Awake(300); }
        if (!prefs.Enabled || now < pausedUntil) return testFile == null ? Pace.Asleep : Pace.Soon;
        if (now >= nextScan) { Scan(); nextScan = now + 400; }

        IntPtr front = N.GetForegroundWindow();
        var pace = now < awakeUntil || testFile != null ? Pace.Soon : Pace.Asleep;
        List<Win> dead = null;
        foreach (var w in wins.Values)
        {
            if (!N.IsWindow(w.H)) { if (dead == null) dead = new List<Win>(); dead.Add(w); continue; }
            var p = Look(w, cur, down, win, front, now);
            if (p > pace) pace = p;
            if (w.Above || w.Clipped) Clip(w, StillHidden(w, now));
        }
        look = false;
        if (dead != null) foreach (var w in dead) { if (w.Cover != null) w.Cover.Dispose(); wins.Remove(w.H); }
        return pace;
    }

    Pace Look(Win w, N.PT cur, bool down, bool win, IntPtr front, long now)
    {
        if (N.IsIconic(w.H))
        {
            if (!w.Iconic) { w.Iconic = true; Minimised(w); }
            return Pace.Asleep;
        }
        if (w.Iconic) { w.Iconic = false; w.FromMin = true; w.CheckedAt = -100000; }
        if (w.QuietUntil >= 0 && now >= w.QuietUntil) { w.QuietUntil = -1; N.Animate(w.H, true); }
        if (!N.IsWindowVisible(w.H)) { Uncover(w); return Pace.Asleep; }
        if (now < w.SettleUntil) return Pace.Soon;

        N.R r; N.GetWindowRect(w.H, out r);
        bool zoomed = N.IsZoomed(w.H);
        bool close = w.Mode == Mode.Max && cur.X >= w.Work.Left && cur.X < w.Work.Right && cur.Y >= w.Work.Top && cur.Y < w.Work.Top + NearPx;

        // Most looks near the bar only follow the mouse and move the bar. The full check comes every 40 ms.
        if (w.Mode == Mode.Max && zoomed && !down && !win && !w.WasDown && !w.Held && !w.FromMin && !w.Redo && w.VerifyAt < 0
            && w.MovedAt < 0 && now - w.CheckedAt < 40 && Ours(w, r))
        {
            Hover(w, cur, r, false, now);
            w.Seen = w.Last;
        }
        else if (close || w.Show || w.Over || w.P != w.Goal || w.Dwell >= 0 || w.FromMin || w.Redo || w.Held || w.MaxAt >= 0 || w.MovedAt >= 0
            || w.WasDown != down || win || zoomed != w.Zoomed || now - w.CheckedAt >= 150 || !N.Same(r, w.Seen) || (w.VerifyAt >= 0 && now >= w.VerifyAt))
        {
            w.CheckedAt = now;
            Step(w, cur, r, zoomed, down, win, front, now);
            w.Zoomed = N.IsZoomed(w.H);
            N.GetWindowRect(w.H, out w.Seen);
        }

        if (w.P != w.Goal || w.Dwell >= 0 || (w.Held && w.Over) || (close && (now - movedAt < 250 || fake))) return Pace.Frame;
        if ((w.Above && !w.Clipped && w.Mode == Mode.Max && now < w.SettleUntil + 400) || w.Show || w.Over || w.Held || w.MaxAt >= 0 || w.VerifyAt >= 0 || w.Redo || w.FromMin || w.Leave >= 0 || w.MovedAt >= 0 || w.MissAt >= 0 || w.WasDown
            || now < w.SettleUntil || w.QuietUntil >= 0 || w.WorkAt >= 0 || (w.GaveUp && !w.NoBar && zoomed && w.Refused <= 5) || (w.Mode == Mode.Max && front == w.H)) return Pace.Soon;
        return Pace.Asleep;
    }

    // Its rect is one this program gave it. Under a cover a move may not have been carried out yet.
    bool Ours(Win w, N.R r)
    {
        if (N.Same(r, w.Last)) return true;
        if (!w.Over || r.L != w.Last.L || r.Rt != w.Last.Rt || r.B - r.T != w.Last.B - w.Last.T) return false;
        return r.T == w.Work.Top - w.Off || r.T == w.Work.Top - w.Border;
    }

    // The usable part and the whole of its screen. (A test can make the usable part shorter.)
    void Screen(Win w, out Rectangle work, out Rectangle full)
    {
        N.ScreenOf(w.H, out work, out full);
        if (testFile != null && File.Exists(testFile + ".short")) work.Height -= 48;
    }

    // ---------------------------------------------------------------- one window, one full check

    void Step(Win w, N.PT cur, N.R r, bool zoomed, bool down, bool win, IntPtr front, long now)
    {
        Rectangle work, full;
        Screen(w, out work, out full);
        if (work.Width <= 0) return;               // its screen has just gone
        bool fromMin = w.FromMin, first = down && !w.WasDown;
        w.WasDown = down;

        // Full screen (F11 or a video): the window covers exactly the screen. Leave it alone, and never
        // touch it while Chrome switches (Chrome saves the window's state then and restores it on exit).
        if (r.L == full.Left && r.T == full.Top && r.Rt == full.Right && r.B == full.Bottom)
        {
            if (!w.Full) { w.Full = true; log("full screen " + w.H + " from " + w.Mode); }
            Uncover(w);
            Clip(w, false);
            if (w.Held) { w.Held = false; N.Animate(w.H, true); }
            w.MovedAt = -1; w.P = 0; w.Goal = 0; w.Show = false; w.Dwell = -1; w.Leave = -1;
            return;
        }
        if (w.Full)
        {
            w.Full = false;
            log("left full screen " + w.H + " " + N.S(r) + (zoomed ? " max" : ""));
            // Chrome comes back truly maximised, bar showing: hide it again once Chrome has finished switching.
            if (w.Mode == Mode.Max) { w.Redo = true; w.Tries = 0; w.SettleUntil = now + 60; return; }
        }
        if (w.Redo) { w.Redo = false; EnterFull(w, now, true); return; }

        int top = N.ContentTop(w.H);
        // No page to see: the window is covered, or just back from the taskbar and not in its place yet.
        if (top == int.MinValue && (w.Mode != Mode.Max || fromMin)) return;
        w.FromMin = false;

        switch (w.Mode)
        {
            case Mode.Max:
                bool onBar = cur.X >= w.Work.Left && cur.X < w.Work.Right && cur.Y >= w.Work.Top - 1
                    && cur.Y < w.Work.Top + w.Off - w.Border + 2 && IsUnder(w, cur);
                if (w.Held)
                {
                    if (now - w.HeldAt > 60) N.Animate(w.H, true);
                    bool still = zoomed && N.Same(r, w.HeldRect);
                    if (!still) { Uncover(w); w.Dragged = true; }        // dragged out or snapped: show the real thing
                    else if (w.Over) Place(w, now);
                    if (down || win) return;                             // Windows has it: wait for the button or key to go up
                    if (still && !w.HeldByKey && !w.Dragged && onBar && now - w.HeldAt < N.GetDoubleClickTime()) return;   // a second click may follow
                    w.Held = false;
                    N.Animate(w.H, true);
                    log("let go " + w.H + " " + N.S(r) + (zoomed ? " max" : ""));
                    w.Tries = 0;
                    if (still && !w.Dragged) EnterFull(w, now, !w.Over || !w.HeldByKey || w.Show);   // only pressed
                    else { w.Mode = Mode.Small; Reset(w); }              // dragged out, snapped, or maximised again somewhere
                    return;
                }
                bool pressed = false;
                if (first && w.Show && onBar)
                {
                    Flush(w);
                    int hit = N.HitTest(w.H, cur);
                    pressed = hit == 2;
                    if (!pressed && testFile != null) log("press at " + cur.X + "," + cur.Y + " hit " + hit + " p " + w.P.ToString("0.00"));
                }
                if (zoomed && (pressed || (win && (fake || front == w.H)))) { HandBack(w, !pressed, now); return; }
                if (fromMin && !zoomed && Math.Abs(r.T - (w.Work.Top - w.Off)) <= 1)
                {
                    // Back from the taskbar at the shifted spot: give it its maximised look again.
                    N.MaxBox(w.H, false);
                    N.MaxFlag(w.H, true);
                    Refresh(w);
                    N.GetWindowRect(w.H, out w.Last);
                    log("back from minimised " + w.H);
                    return;
                }
                if (!zoomed)
                {
                    Uncover(w);
                    if (down) { w.Dragged = true; return; }   // being dragged: act once it's dropped
                    log("restore " + w.H + " " + N.S(r) + (w.Dragged ? " (dragged)" : ""));
                    GoSmall(w, cur, now);
                    return;
                }
                if (!Ours(w, r))
                {
                    // Windows maximised it again somewhere (another screen, Win+arrow): redo it once it settles.
                    Uncover(w);
                    if (!Settled(w, r, now) || down) return;
                    log("moved while max " + N.S(w.Last) + " => " + N.S(r));
                    EnterFull(w, now, true);
                    return;
                }
                w.MovedAt = -1;
                // The taskbar grew, shrank or moved, or the screen changed, and Windows left the window as it was.
                if (work == w.Work) w.WorkAt = -1;
                else if (w.WorkAt < 0) w.WorkAt = now;
                else if (now - w.WorkAt >= 400 && !down && w.P == w.Goal)
                {
                    log("screen changed " + w.Work + " => " + work);
                    EnterFull(w, now, w.Show);
                    return;
                }
                // The page should start exactly at the screen edge. It doesn't if the bar was measured wrong, or when Chrome
                // puts a second bar under the title bar (an app showing another address), or takes it away again. Both
                // bars are then hidden and come in together. Looked at all the time, and acted on once it has held still.
                if ((w.VerifyAt < 0 || now >= w.VerifyAt) && w.P == w.Goal && !down && top != int.MinValue && N.Same(r, w.Last))
                {
                    w.VerifyAt = -1;
                    int miss = top - r.T - w.Off, dpi = N.GetDpiForWindow(w.H), off = w.Off + miss, barNow = off - w.Border;
                    if (miss == 0)
                    {
                        w.Tries = 0; w.MissAt = -1;
                        if (barNow <= 46 * dpi / 96) barByDpi[dpi] = barNow;    // the title bar alone
                    }
                    else if (barNow >= 8 * dpi / 96 && (w.Tries >= 4 || (w.TooFar > 0 && off >= w.TooFar) || barNow < 20 * dpi / 96 || barNow > 120 * dpi / 96)) w.MissAt = -1;
                    else if (w.MissAt < 0 || w.Miss != miss) { w.Miss = miss; w.MissAt = now; }
                    else if (barNow < 8 * dpi / 96)
                    {
                        // The app took its title bar away itself: give the window back. (Not at once: the bar is also gone
                        // for a moment while Chrome goes to full screen.)
                        if (now - w.MissAt < 700) break;
                        log("no title bar " + w.H);
                        Release(w);
                        w.Mode = Mode.Small; w.GaveUp = true; w.NoBar = true; w.Refused = 0; w.GaveUpAt = now;
                        Reset(w);
                        return;
                    }
                    else if (now - w.MissAt >= 150)
                    {
                        w.Tries++; w.MissAt = -1;
                        log("page " + miss + " px off, moving to " + off);
                        w.Off = off; w.OffDpi = dpi;
                        EnterFull(w, now, w.Show);
                        return;
                    }
                }
                break;

            default:   // New or Small
                if (!zoomed) { w.GaveUp = false; w.NoBar = false; w.Refused = 0; w.MaxAt = -1; }
                if (zoomed)
                {
                    if (down || (w.GaveUp && (w.Refused > 5 || now - w.GaveUpAt < 1500))) return;
                    // Maximised (button, double-click, Win+Up, dropped at the top, or already so).
                    // Windows' animation plays with the bar in view, then the bar slides away.
                    if (w.MaxAt < 0) w.MaxAt = now;
                    if (w.Mode == Mode.Small && now - w.MaxAt < WindowsMs) return;
                    w.MaxAt = -1;
                    w.Tries = 0;
                    // No title bar to hide (the app draws its own, "window controls overlay"): the page starts at the top.
                    // Measured from the window's own top: one left shifted by a copy that was killed has its bar off screen.
                    if (top - r.T - BorderFor(N.GetDpiForWindow(w.H)) < 8 * N.GetDpiForWindow(w.H) / 96)
                    {
                        if (!w.NoBar) log("no title bar " + w.H);
                        w.GaveUp = true; w.NoBar = true; w.Refused = 0; w.GaveUpAt = now;
                        return;
                    }
                    // Now it's truly maximised and still: its frame and bar can be measured exactly.
                    int dpiNow = N.GetDpiForWindow(w.H), border = work.Left - r.L, height = top - work.Top;
                    if (border > 0 && border <= 24 && r.T == work.Top - border) borderByDpi[dpiNow] = border;
                    if (height >= 20 * dpiNow / 96 && height <= 46 * dpiNow / 96) barByDpi[dpiNow] = height;
                    EnterFull(w, now, true);
                    return;
                }
                if (w.Mode == Mode.New && r.Rt - r.L >= work.Width && r.B - r.T >= work.Height)
                {
                    EnterFull(w, now, false);   // left filling the screen by an earlier run
                    return;
                }
                if (w.Mode == Mode.New) { w.Mode = Mode.Small; log("small " + w.H); }
                return;
        }

        Hover(w, cur, r, down, now);
    }

    bool Settled(Win w, N.R r, long now)
    {
        if (w.MovedAt < 0 || !N.Same(r, w.Seen)) { w.MovedAt = now; return false; }
        if (now - w.MovedAt < 200) return false;
        w.MovedAt = -1;
        return true;
    }

    void Reset(Win w)
    {
        w.Dragged = false; w.Held = false; w.P = 0; w.Goal = 0; w.Show = false; w.Dwell = -1; w.Leave = -1; w.MovedAt = -1; w.VerifyAt = -1; w.MissAt = -1;
    }

    // ---------------------------------------------------------------- the bar

    // Slides the bar in while the mouse is at the top edge, and out again when it leaves.
    void Hover(Win w, N.PT cur, N.R r, bool down, long now)
    {
        int bar = w.Off - w.Border, edge = w.Work.Top;
        bool inX = cur.X >= w.Work.Left && cur.X < w.Work.Right;
        bool onIt = inX && cur.Y >= edge - 2 && cur.Y < edge + bar, menu = false;
        if (!w.Show)
        {
            bool hit = !down && inX && cur.Y >= edge && cur.Y < edge + 4 && IsUnder(w, cur);
            if (!hit) w.Dwell = -1;
            else if (w.Dwell < 0) w.Dwell = now;
            if (w.Dwell >= 0 && now - w.Dwell >= prefs.WaitMs) { w.Show = true; w.Dwell = -1; w.Leave = -1; }
        }
        else
        {
            menu = !onIt && MenuOpen(w);
            bool keep = down || onIt || menu || (inX && cur.Y >= edge && cur.Y < edge + bar + 16);
            if (keep) w.Leave = -1;
            else if (w.Leave < 0) w.Leave = now;
            else if (now - w.Leave >= LeaveMs) { w.Show = false; w.Leave = -1; }
        }

        double goal = w.Show ? 1 : 0;
        if (goal != w.Goal && (!down || w.Over))
        {
            if (!w.Over) CoverUp(w);
            w.Goal = goal; w.From = w.P; w.AnimAt = w.DrawnAt = clock.Elapsed.TotalMilliseconds;
            w.Drawn = 0; w.LateMs = 0;
        }
        if (w.Over)
        {
            // The real window is where the mouse needs it: down while the mouse is on the bar or in its menu, up as soon as
            // the mouse is back on the page. Never while a button is held.
            // (Pushing, the page under the mouse is the moved one, so the window stays down for as long as the bar is out.)
            if (!down) Under(w, w.Cover.Push ? w.Show : w.Show && (onIt || menu), now);
            Place(w, now);
        }
        else if (down) return;
        Slide(w, r, now);
    }

    // Where the bar should be right now. Turned around halfway, it takes as much less time as there's less to go.
    void Slide(Win w, N.R r, long now)
    {
        if (w.P != w.Goal)
        {
            double full = w.Goal > w.From ? prefs.SlideMs : prefs.SlideMs * 0.875, at = clock.Elapsed.TotalMilliseconds;
            // Held up (the PC is busy): carry on from where it was. Catching up would look like a jump.
            double late = at - w.DrawnAt - LongestMs;
            if (late > 0) { w.AnimAt += late; w.LateMs += (int)late; }
            w.DrawnAt = at; w.Drawn++;
            double t = (at - w.AnimAt) / (full * Math.Max(0.4, Math.Abs(w.Goal - w.From)));
            w.P = t >= 1 ? w.Goal : w.From + (w.Goal - w.From) * (1 - Math.Pow(1 - t, 1.7));   // quick start, soft landing, no crawl over the last pixel
            if (w.P == w.Goal) Judge(w);
        }
        if (w.Over)
        {
            w.Cover.Bar(w.P);
            // All the way out, and the real window back in its place (Chrome may need a moment): the cover can go.
            if (w.P == 0 && w.Goal == 0 && now >= w.CoverUntil && (r.T == w.Last.T || now - w.MoveAt > 1000)) { w.Last = r; Uncover(w); }
            // Pushed all the way down and the real window there too: the real thing looks the same.
            if (w.Cover.Push && w.P == 1 && w.Goal == 1 && r.T == w.Last.T && w.Last.T == w.Work.Top - w.Border) { w.Last = r; Uncover(w); }
            return;
        }
        int y = w.Work.Top - w.Off + (int)Math.Round((w.Off - w.Border) * w.P);
        if (y != r.T) { N.SetWindowPos(w.H, IntPtr.Zero, r.L, y, 0, 0, MoveFlags); N.GetWindowRect(w.H, out r); }
        w.Last = r;
    }

    // A line in the log for a slide that can't have looked right, so that a report can be traced.
    void Judge(Win w)
    {
        int lifted = w.Cover == null ? 0 : w.Cover.Lifted;
        if (w.Over && lifted == 0 && w.LateMs < 150) return;
        if (w.Cover != null) w.Cover.Lifted = 0;
        if (Now - judgedAt < 5000) return;
        judgedAt = Now;
        log("slide: " + w.Drawn + " pictures" + (w.Over ? "" : ", no cover") + (lifted > 0 ? ", cover had slipped behind" : "") + (w.LateMs > 0 ? ", held up " + w.LateMs + " ms" : ""));
    }

    // Hidden, the bar sits above the screen edge. With another screen there it would show on that one, so it is cut off
    // the window; the cut is taken away whenever the bar itself is wanted.
    void Clip(Win w, bool on)
    {
        if (w.Clipped == on) return;
        N.R r; N.GetWindowRect(w.H, out r);
        IntPtr rgn = on ? N.CreateRectRgn(0, w.Off, r.Rt - r.L, r.B - r.T) : IntPtr.Zero;
        if (N.SetWindowRgn(w.H, rgn, true) != 0) w.Clipped = on;      // Windows owns the region from here on
        else if (on) N.DeleteObject(rgn);
    }

    // Maximised, its bar hidden and nothing going on. (The cut is only made then: Chrome and Windows are thrown off by
    // one that's there while the window changes.)
    bool StillHidden(Win w, long now)
    {
        if (!w.Above || w.Mode != Mode.Max || w.Over || w.Held || w.Full || w.Iconic || w.P != 0 || w.Goal != 0 || w.VerifyAt >= 0 || now < w.SettleUntil + 300) return false;
        N.R r; N.GetWindowRect(w.H, out r);
        return N.IsZoomed(w.H) && N.Same(r, w.Last) && r.T == w.Work.Top - w.Off;
    }

    // A cover that doesn't work is thrown away and made anew, now and again at the next slide.
    bool Prepare(Win w)
    {
        for (int i = 0; i < 2; i++)
        {
            if (w.Cover == null) w.Cover = new Cover(w.H);
            if (w.Cover.Ready(w.Work, w.Border, w.Off, w.OffDpi)) return true;
            w.Cover.Dispose(); w.Cover = null;
        }
        return false;
    }

    bool CoverUp(Win w)
    {
        Clip(w, false);
        if (!Prepare(w)) return false;
        w.Cover.Push = !prefs.Over;
        w.Cover.Open(w.P);
        w.Over = true;
        w.PlacedAt = Now;
        return true;
    }

    void Uncover(Win w)
    {
        if (!w.Over) return;
        w.Over = false;
        w.Cover.Close();
    }

    void Place(Win w, long now)
    {
        bool full = look || now - w.PlacedAt > 60;
        if (full) w.PlacedAt = now;
        w.Cover.Place(full);
    }

    // Moves the real window under its cover, without waiting for Chrome.
    void Under(Win w, bool shown, long now)
    {
        int d = w.Work.Top - (shown ? w.Border : w.Off) - w.Last.T;
        if (d == 0) return;
        N.SetWindowPos(w.H, IntPtr.Zero, w.Last.L, w.Last.T + d, 0, 0, MoveFlags | Later);
        w.Last.T += d; w.Last.B += d;
        w.MoveAt = now;
    }

    // Waits for a move Chrome hasn't carried out yet, before the window is changed in another way.
    void Flush(Win w)
    {
        if (!w.Over) return;
        for (int i = 0; i < 60; i++)
        {
            N.R r; N.GetWindowRect(w.H, out r);
            if (r.T == w.Last.T) return;
            Thread.Sleep(2);
        }
    }

    bool IsUnder(Win w, N.PT cur)
    {
        if (fake) return true;
        // Probe just inside the page: the hidden bar itself can't be hit-tested.
        var p = cur; p.Y = w.Work.Top + 6;
        return N.GetAncestor(N.WindowFromPoint(p), 2) == w.H;
    }

    // One of the window's own menus, bubbles or dialogs is open. (Its tooltips are click-through and don't count.)
    bool MenuOpen(Win w)
    {
        bool open = false;
        N.EnumThreadWindows(w.Thread, delegate(IntPtr h, IntPtr l)
        {
            if (h == w.H || !N.IsWindowVisible(h) || N.GetAncestor(h, 3) != w.H || (N.ExStyle(h) & 0x20) != 0) return true;
            N.R r; N.GetWindowRect(h, out r);
            if (r.Rt - r.L < 40 || r.B - r.T < 30 || N.Cloaked(h)) return true;
            open = true;
            return false;
        }, IntPtr.Zero);
        return open;
    }

    // ---------------------------------------------------------------- the window's states

    N.R HiddenRect(Win w)
    {
        return new N.R(w.Work.Left - w.Border, w.Work.Top - w.Off, w.Work.Right + w.Border, w.Work.Bottom + w.Border);
    }

    static Rectangle MainWork() { Rectangle work, full; N.ScreenOf(IntPtr.Zero, out work, out full); return work; }

    // Placement rectangles are relative to the primary screen's work area.
    static N.R ToWorkspace(N.R r)
    {
        var o = MainWork();
        r.L -= o.Left; r.Rt -= o.Left; r.T -= o.Top; r.B -= o.Top;
        return r;
    }

    // Minimised while shifted: make Windows bring it back to the shifted spot instead of re-maximising it
    // (which showed the bar for a moment and made the window jump).
    void Minimised(Win w)
    {
        Uncover(w);
        Clip(w, false);
        w.P = 0; w.Goal = 0; w.Show = false; w.Dwell = -1; w.Leave = -1;
        if (w.Held) { w.Held = false; N.Animate(w.H, true); }
        if (w.Mode != Mode.Max) return;
        var p = new N.WP(); p.len = Marshal.SizeOf(typeof(N.WP));
        N.GetWindowPlacement(w.H, ref p);
        p.flags &= ~2;   // not "restore to maximised"
        p.normal = ToWorkspace(HiddenRect(w));
        p.show = 7;      // stays minimised
        N.SetWindowPlacement(w.H, ref p);
        w.Last = HiddenRect(w);
        log("minimised " + w.H);
    }

    // Makes Chrome lay itself out again, as maximised once the style bit is set. Its frame then matches a truly
    // maximised window exactly, including the frame's width of empty rows above the bar.
    static void Refresh(Win w) { N.SetWindowPos(w.H, IntPtr.Zero, 0, 0, 0, 0, 0x0437); }

    int BorderFor(int dpi)
    {
        int b;
        if (borderByDpi.TryGetValue(dpi, out b)) return b;
        return N.GetSystemMetricsForDpi(32, dpi) + N.GetSystemMetricsForDpi(92, dpi);
    }

    int BarFor(int dpi)
    {
        int b;
        return barByDpi.TryGetValue(dpi, out b) ? b : (int)Math.Round(26 * dpi / 96.0);
    }

    // Keeps the smaller size to go back to fully on the screen the window is on now (it may have been dragged over,
    // or be too tall for it).
    static N.R OnScreen(N.R n, Rectangle work)
    {
        var o = MainWork();
        int w = n.Rt - n.L, h = n.B - n.T;
        if (w >= work.Width - 20 && h >= work.Height - 20) { w = work.Width * 8 / 10; h = work.Height * 2 / 3; }
        else if (Rectangle.Inflate(work, 12, 12).Contains(new Rectangle(n.L + o.Left, n.T + o.Top, w, h))) return n;
        w = Math.Min(w, work.Width * 9 / 10); h = Math.Min(h, work.Height * 9 / 10);
        n.L = work.Left + (work.Width - w) / 2 - o.Left; n.Rt = n.L + w;
        n.T = work.Top + (work.Height - h) / 2 - o.Top; n.B = n.T + h;
        return n;
    }

    // Makes it a truly maximised window again, for Windows to drag, snap or restore.
    void HandBack(Win w, bool byKey, long now)
    {
        w.QuietUntil = -1;
        Flush(w);
        Clip(w, false);
        if (byKey && !w.Over) CoverUp(w);                                // nothing is seen to move while the Win key is down
        if (w.Over) w.Cover.Page(w.Work.Height - (w.Off - w.Border));    // truly maximised, the page is that much shorter
        N.Animate(w.H, false);
        N.MaxFlag(w.H, false);
        N.MaxBox(w.H, true);
        var p = w.Orig; p.show = 3; p.flags = 2;
        N.SetWindowPlacement(w.H, ref p);
        N.GetWindowRect(w.H, out w.HeldRect);
        w.Last = w.HeldRect;
        w.Held = true;
        w.HeldByKey = byKey;
        w.HeldAt = now;
        w.Dragged = false;
        log("handed to Windows " + w.H + (byKey ? " (key)" : ""));
    }

    // Maximised: shift the window up so its bar is above the screen edge (shown: leave the bar in view).
    void EnterFull(Win w, long now, bool shown)
    {
        Rectangle work, full;
        Screen(w, out work, out full);
        if (work.Width <= 0) return;
        int dpi = N.GetDpiForWindow(w.H);
        if (work != w.Work) Uncover(w);
        Flush(w);
        if (w.Mode != Mode.Max)
        {
            var p = new N.WP(); p.len = Marshal.SizeOf(typeof(N.WP));
            N.GetWindowPlacement(w.H, ref p);
            w.Orig = p;
            w.OffDpi = 0;
        }
        w.Orig.normal = OnScreen(w.Orig.normal, work);
        Clip(w, false);                        // the window may change size
        w.Work = work;
        w.Border = BorderFor(dpi);
        if (w.OffDpi != dpi) { w.Off = BarFor(dpi) + w.Border; w.OffDpi = dpi; }
        w.Above = work.Top - w.Off < full.Top
            && N.AnyScreen(new N.R(full.Left, full.Top - (w.Off - (work.Top - full.Top)), full.Right, full.Top));
        if (testFile != null && File.Exists(testFile + ".above")) w.Above = true;

        // Make it a normal window at the shifted spot, then set the maximised style bit by hand and let Chrome
        // lay itself out.
        // Windows would animate the change, which shows as a quarter second of wobble in the page and its copy.
        N.Animate(w.H, false);
        w.QuietUntil = now + 70;
        var target = HiddenRect(w);
        if (shown) { target.T += w.Off - w.Border; target.B += w.Off - w.Border; }
        N.MaxFlag(w.H, false);
        N.MaxBox(w.H, false);
        var q = w.Orig; q.flags = 0;
        q.show = N.GetForegroundWindow() == w.H ? 1 : 4;
        q.normal = ToWorkspace(target);
        N.SetWindowPlacement(w.H, ref q);
        // NOSENDCHANGING: a window as tall as a whole portrait screen, plus its hidden bars, is taller than Windows
        // would otherwise allow.
        N.SetWindowPos(w.H, IntPtr.Zero, target.L, target.T, target.Rt - target.L, target.B - target.T, SizeFlags | 0x0400);
        N.MaxFlag(w.H, true);
        Refresh(w);

        N.R r; N.GetWindowRect(w.H, out r);
        if (!N.Same(r, target))
        {
            // A plain maximised window with its bar is better than fighting over it.
            log("shift refused: " + N.S(r) + ", wanted " + N.S(target));
            if (w.Off > BarFor(dpi) + w.Border) w.TooFar = w.Off;   // these bars stay in view from now on
            Uncover(w);
            N.MaxFlag(w.H, false);
            N.MaxBox(w.H, true);
            var o = w.Orig; o.show = 3; o.flags = 2;
            N.SetWindowPlacement(w.H, ref o);
            w.Mode = Mode.Small; w.GaveUp = true; w.GaveUpAt = now; w.Refused++;
            Reset(w);
            return;
        }
        w.Last = r;
        w.GaveUp = false; w.NoBar = false; w.Refused = 0; w.WorkAt = -1;
        w.Mode = Mode.Max;
        Reset(w);
        if (shown) { w.P = 1; w.Goal = 1; w.Show = true; }
        w.VerifyAt = now + 80;
        w.SettleUntil = now + 60;
        if (w.Over) w.Cover.Ready(w.Work, w.Border, w.Off, w.OffDpi); else Prepare(w);
        if (w.Over) { w.Cover.Page(w.Work.Height); w.Cover.Bar(w.P); w.CoverUntil = now + 150; }   // Chrome is laying its page out again underneath
        log("max " + w.H + " " + N.S(r) + " bar " + (w.Off - w.Border) + (shown ? " shown" : ""));
    }

    // Back to its own smaller size: from the restore button or a drag.
    void GoSmall(Win w, N.PT c, long now)
    {
        Clip(w, false);
        w.QuietUntil = -1;
        N.MaxFlag(w.H, false);
        N.MaxBox(w.H, true);
        var p = w.Orig;
        if (!w.Dragged)
        {
            // Truly maximised for an instant, unseen, so that Windows animates it down to its smaller size.
            N.Animate(w.H, false);
            p.flags = 2; p.show = 3;
            N.SetWindowPlacement(w.H, ref p);
            N.DwmFlush();
            N.Animate(w.H, true);
        }
        p.flags = 0; p.show = 1;
        if (w.Dragged)
        {
            // Dropped somewhere after a drag: keep its size, centred under the mouse.
            w.Dragged = false;
            Rectangle work = N.WorkAt(c);
            int ww = p.normal.Rt - p.normal.L, hh = p.normal.B - p.normal.T;
            var n = new N.R();
            n.L = Math.Max(work.Left, Math.Min(work.Right - ww, c.X - ww / 2));
            n.T = Math.Max(work.Top, Math.Min(work.Bottom - hh, c.Y - 10));
            n.Rt = n.L + ww; n.B = n.T + hh;
            p.normal = ToWorkspace(n);
        }
        N.SetWindowPlacement(w.H, ref p);
        w.Mode = Mode.Small;
        Reset(w);
        w.SettleUntil = now + 60;
        log("small " + w.H);
    }

    // Gives a window back its normal Chrome look and state.
    void Release(Win w)
    {
        if (N.IsWindow(w.H)) { Clip(w, false); if (w.QuietUntil >= 0) N.Animate(w.H, true); }
        w.QuietUntil = -1;
        if (N.IsWindow(w.H) && w.Mode == Mode.Max)
        {
            Flush(w);
            N.Animate(w.H, w.Over ? false : true);
            N.MaxFlag(w.H, false);
            N.MaxBox(w.H, true);
            var p = w.Orig; p.show = N.IsIconic(w.H) ? 7 : 3; p.flags = 2;
            N.SetWindowPlacement(w.H, ref p);
            N.Animate(w.H, true);
        }
        Uncover(w);
        if (w.Cover != null) { w.Cover.Dispose(); w.Cover = null; }
    }
}
