// The user's settings, the list of installed Chrome apps, and starting with Windows. Shared with the installer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;

class Prefs
{
    public const string ChangedEvent = "ChromeAppBar.Settings";

    public bool Enabled = true;          // hide the bar at all
    public bool Over = true;             // it slides over the page; off: it pushes the page down
    public int SlideMs = 240;            // how long it takes to slide in (out is a little quicker)
    public int WaitMs = 10;              // how long the mouse rests at the edge before it comes
    public readonly HashSet<string> Off = new HashSet<string>(StringComparer.Ordinal);   // apps that keep their bar (their IDs)

    public const int MinSlide = 80, MaxSlide = 600, MaxWait = 500;

    public static string DataFolder
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Chrome App Bar"); }
    }
    public static string File1 { get { return Path.Combine(DataFolder, "settings.txt"); } }

    public static Prefs Load(string path)
    {
        var p = new Prefs();
        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch (IOException) { return p; }
        catch (UnauthorizedAccessException) { return p; }
        foreach (var line in lines)
        {
            int i = line.IndexOf('=');
            if (i < 1) continue;
            string key = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
            int n;
            bool number = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            if (key == "enabled") p.Enabled = v != "no";
            else if (key == "bar") p.Over = v != "push";
            else if (key == "slide" && number) p.SlideMs = Math.Max(MinSlide, Math.Min(MaxSlide, n));
            else if (key == "wait" && number) p.WaitMs = Math.Max(0, Math.Min(MaxWait, n));
            else if (key == "off" && v.Length > 0) p.Off.Add(v);
        }
        return p;
    }

    public void Save(string path)
    {
        var s = new StringBuilder();
        s.AppendLine("enabled=" + (Enabled ? "yes" : "no"));
        s.AppendLine("bar=" + (Over ? "over" : "push"));
        s.AppendLine("slide=" + SlideMs.ToString(CultureInfo.InvariantCulture));
        s.AppendLine("wait=" + WaitMs.ToString(CultureInfo.InvariantCulture));
        foreach (var id in Off.OrderBy(x => x, StringComparer.Ordinal)) s.AppendLine("off=" + id);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".new";
        File.WriteAllText(temp, s.ToString());
        if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
    }

    // Tells the running program that the settings changed.
    public static void Announce()
    {
        try { using (var e = EventWaitHandle.OpenExisting(ChangedEvent)) e.Set(); }
        catch (WaitHandleCannotBeOpenedException) { }
        catch (UnauthorizedAccessException) { }
    }
}

// An app added with Chrome's "Install page as app".
class ChromeApp
{
    public string Name, Id, Icon;

    // Chrome keeps a shortcut for each one in the Start menu. The shortcut carries the same ID as the app's windows.
    public static List<ChromeApp> All()
    {
        var list = new List<ChromeApp>();
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Chrome Apps");
        if (!Directory.Exists(dir)) return list;
        object shell = null, files = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            files = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic folder = ((dynamic)shell).NameSpace(dir);
            foreach (var path in Directory.GetFiles(dir, "*.lnk"))
            {
                try
                {
                    string id = folder.ParseName(Path.GetFileName(path)).ExtendedProperty("System.AppUserModel.ID") as string;
                    if (string.IsNullOrEmpty(id)) continue;
                    var a = new ChromeApp();
                    a.Name = Path.GetFileNameWithoutExtension(path);
                    a.Id = id;
                    string icon = ((dynamic)files).CreateShortcut(path).IconLocation as string ?? "";
                    int comma = icon.LastIndexOf(',');
                    a.Icon = comma > 0 ? icon.Substring(0, comma) : icon;
                    list.Add(a);
                }
                catch (Exception ex) { if (!Expected(ex)) throw; }   // one broken shortcut doesn't hide the others
            }
        }
        catch (Exception ex) { if (!Expected(ex)) throw; }
        finally
        {
            if (shell != null) Marshal.FinalReleaseComObject(shell);
            if (files != null) Marshal.FinalReleaseComObject(files);
        }
        return list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static bool Expected(Exception ex)
    {
        return ex is COMException || ex is IOException || ex is UnauthorizedAccessException || ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;
    }
}

// Starting with Windows. A task that runs at sign-in starts within a second or two; the Startup folder is last in
// Windows' queue and took 46 to 90 seconds here, with the bar in view all that time.
static class Startup
{
    const string Name = "Chrome App Bar";
    static string Link { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Name + ".lnk"); } }

    public static bool IsOn() { return TaskExists() || File.Exists(Link); }

    public static void Set(bool on, string exe)
    {
        if (!on) { RemoveTask(); RemoveLink(); return; }
        if (AddTask(exe)) RemoveLink();
        else AddLink(exe);             // tasks not allowed on this PC: the slower way still works
    }

    static dynamic Root()
    {
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        s.Connect();
        return s.GetFolder("\\");
    }

    static bool Expected(Exception ex)
    {
        return ex is COMException || ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException
            || ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;
    }

    public static bool TaskExists()
    {
        try { return Root().GetTask(Name) != null; }
        catch (Exception ex) { if (!Expected(ex)) throw; return false; }
    }

    static bool AddTask(string exe)
    {
        try
        {
            var me = WindowsIdentity.GetCurrent();
            // No time limit, runs on battery, normal priority (a task's default is below normal), and is started again
            // if it ever crashes.
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>"
                + "<Task version=\"1.3\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"
                + "<RegistrationInfo><Description>Hides the top bar of installed Chrome apps. Starts when you sign in.</Description></RegistrationInfo>"
                + "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(me.Name) + "</UserId></LogonTrigger></Triggers>"
                + "<Principals><Principal id=\"Me\"><UserId>" + me.User.Value + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>"
                + "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"
                + "<AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable>"
                + "<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>"
                + "<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden>"
                + "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority>"
                + "<RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure></Settings>"
                + "<Actions Context=\"Me\"><Exec><Command>" + SecurityElement.Escape("\"" + exe + "\"") + "</Command>"
                + "<WorkingDirectory>" + SecurityElement.Escape(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions></Task>";
            Root().RegisterTask(Name, xml, 6, null, null, 3, null);   // create or update, as this user, when signed in
            return true;
        }
        catch (Exception ex) { if (!Expected(ex)) throw; return false; }
    }

    static void RemoveTask()
    {
        try { Root().DeleteTask(Name, 0); }
        catch (Exception ex) { if (!Expected(ex)) throw; }   // there was none
    }

    static void RemoveLink()
    {
        try { if (File.Exists(Link)) File.Delete(Link); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static void AddLink(string exe)
    {
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try
        {
            dynamic link = ((dynamic)shell).CreateShortcut(Link);
            link.TargetPath = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe);
            link.Description = "Hides the top bar of installed Chrome apps";
            link.Save();
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}
