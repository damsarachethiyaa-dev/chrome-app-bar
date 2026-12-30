// Chrome App Bar Setup - installs, updates and removes Chrome App Bar for the current Windows user (no admin).
// The program itself is packed inside this file. Built by build.ps1.
//   (no arguments)        the install / update window
//   /silent               install or update with the defaults, then start the program
//   /uninstall [/silent]  remove it (the "Installed apps" entry runs this)
// Starting at sign-in is handled by Startup in Prefs.cs, the same code the program's settings use.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("Chrome App Bar Setup")]
[assembly: AssemblyProduct("Chrome App Bar")]
[assembly: AssemblyDescription("Installs Chrome App Bar")]
[assembly: AssemblyCompany("Chrome App Bar")]
[assembly: AssemblyCopyright("Chethiya")]
[assembly: AssemblyVersion("2.5.0.0")]
[assembly: AssemblyFileVersion("2.5.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace ChromeAppBarSetup
{
    static class Install
    {
        public const string Name = "Chrome App Bar";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ChromeAppBar";

        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public static readonly string AppExe = Path.Combine(Folder, Name + ".exe");
        static readonly string Uninstaller = Path.Combine(Folder, "Uninstall.exe");
        static readonly string StartMenuLink = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
        static readonly string DataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);

        public static string InstalledVersion
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                    return key == null ? null : key.GetValue("DisplayVersion") as string;
            }
        }

        public static string Version
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
        }

        public static bool StartsWithWindows { get { return Startup.IsOn() || InstalledVersion == null; } }

        // Asks every running copy to close (it puts the Chrome windows back as they were first), then makes sure.
        static void CloseApp()
        {
            try
            {
                using (var quit = EventWaitHandle.OpenExisting("ChromeAppBar.Quit"))
                    for (int i = 0; i < 4; i++) quit.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
            int session;
            using (var me = Process.GetCurrentProcess()) session = me.SessionId;
            foreach (var name in new[] { Name, "ChromeAppBar", "YouTubeAutoHide" })
                foreach (var p in Process.GetProcessesByName(name))
                    using (p)
                    {
                        try
                        {
                            if (p.SessionId != session) continue;          // another user's, signed in at the same time
                            if (p.WaitForExit(2000)) continue;
                            p.CloseMainWindow();                           // the settings window
                            if (!p.WaitForExit(2000)) { p.Kill(); p.WaitForExit(3000); }
                        }
                        catch (InvalidOperationException) { }      // already gone
                        catch (System.ComponentModel.Win32Exception) { }
                    }
        }

        // Writes a file, trying again for a moment while Windows or a virus scanner still holds the old one.
        static void Put(Stream from, string to)
        {
            for (int i = 0; ; i++)
            {
                try { using (var file = File.Create(to)) { from.Position = 0; from.CopyTo(file); } return; }
                catch (IOException) { if (i >= 10) throw; }
                catch (UnauthorizedAccessException) { if (i >= 10) throw; }
                Thread.Sleep(300);
            }
        }

        // Null if this PC can run it. It needs Windows 10 (1703 or later) or 11.
        public static string Unsupported()
        {
            var v = Environment.OSVersion.Version;
            return v.Major >= 10 && v.Build >= 15063 ? null : "Chrome App Bar needs Windows 10 (version 1703 or later) or Windows 11.";
        }

        public static void Run(bool startWithWindows, Action<string> say)
        {
            var no = Unsupported();
            if (no != null) throw new InvalidOperationException(no);
            say("Closing Chrome App Bar…");
            CloseApp();

            say("Copying files…");
            Directory.CreateDirectory(Folder);
            using (var packed = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.exe"))
                Put(packed, AppExe);
            var self = Assembly.GetExecutingAssembly().Location;
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(Uninstaller), StringComparison.OrdinalIgnoreCase))
                using (var me = File.OpenRead(self)) Put(me, Uninstaller);

            say("Adding shortcuts…");
            Shortcut(StartMenuLink);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);      // Windows keeps old icons otherwise
            Startup.Set(startWithWindows, AppExe);

            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", Name);
                key.SetValue("DisplayVersion", Version);
                key.SetValue("DisplayIcon", AppExe);
                key.SetValue("Publisher", Name);
                key.SetValue("InstallLocation", Folder);
                key.SetValue("UninstallString", "\"" + Uninstaller + "\" /uninstall");
                key.SetValue("QuietUninstallString", "\"" + Uninstaller + "\" /uninstall /silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", (int)(new FileInfo(AppExe).Length / 1024 + 1), RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            }

            say("Starting Chrome App Bar…");
            Process.Start(new ProcessStartInfo(AppExe) { UseShellExecute = true, WorkingDirectory = Folder });
        }

        public static void Remove(Action<string> say)
        {
            say("Closing Chrome App Bar…");
            CloseApp();
            say("Removing…");
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            Delete(StartMenuLink);
            Startup.Set(false, AppExe);
            DeleteFolder(DataFolder);
            // the uninstaller runs from the folder it deletes: everything but itself goes now, the rest just after
            var self = Assembly.GetExecutingAssembly().Location;
            foreach (var f in Directory.Exists(Folder) ? Directory.GetFiles(Folder) : new string[0])
                if (!string.Equals(f, self, StringComparison.OrdinalIgnoreCase)) Delete(f);
            if (!self.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) DeleteFolder(Folder);
        }

        // Started from a temporary copy so the install folder (and the uninstaller in it) can be deleted.
        public static bool RemoveFromTemp(string[] args)
        {
            var self = Assembly.GetExecutingAssembly().Location;
            if (!self.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) return false;
            var temp = Path.Combine(Path.GetTempPath(), "ChromeAppBar-uninstall.exe");
            File.Copy(self, temp, true);
            Process.Start(new ProcessStartInfo(temp, string.Join(" ", args) + " /cleanup") { UseShellExecute = false });
            return true;
        }

        public static void FinishCleanup()
        {
            for (var i = 0; i < 20 && Directory.Exists(Folder); i++)
            {
                DeleteFolder(Folder);
                if (Directory.Exists(Folder)) Thread.Sleep(250);
            }
        }

        [System.Runtime.InteropServices.DllImport("shell32")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);

        static void Shortcut(string path)
        {
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try
            {
                dynamic link = ((dynamic)shell).CreateShortcut(path);
                link.TargetPath = AppExe;
                link.WorkingDirectory = Folder;
                link.IconLocation = AppExe + ",0";
                link.Description = "Auto-hides the top bar in installed Chrome apps";
                link.Save();
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }

        static void Delete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void DeleteFolder(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public class SetupWindow
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Chrome App Bar Setup' Width='440' SizeToContent='Height' WindowStyle='None' AllowsTransparency='True'
        Background='Transparent' ResizeMode='NoResize' WindowStartupLocation='CenterScreen'
        TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.Foreground='White'>
  <Window.Resources>
    <Style TargetType='CheckBox'>
      <Setter Property='Foreground' Value='White'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='CheckBox'>
            <StackPanel Orientation='Horizontal' Background='Transparent'>
              <Border x:Name='Box' Width='18' Height='18' CornerRadius='5' BorderBrush='#66FFFFFF' BorderThickness='1.5' Background='Transparent'>
                <Path x:Name='Tick' Data='M0,4 L3.5,7.5 L10,0' Stroke='Black' StrokeThickness='2' Visibility='Hidden'
                      HorizontalAlignment='Center' VerticalAlignment='Center' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
              </Border>
              <ContentPresenter Margin='12,0,0,0' VerticalAlignment='Center'/>
            </StackPanel>
            <ControlTemplate.Triggers>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='Box' Property='Background' Value='White'/>
                <Setter TargetName='Box' Property='BorderBrush' Value='White'/>
                <Setter TargetName='Tick' Property='Visibility' Value='Visible'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='Main' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='B' Background='White' CornerRadius='10' Padding='24,10'>
              <ContentPresenter HorizontalAlignment='Center' TextElement.Foreground='Black' TextElement.FontWeight='SemiBold'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#E6E6E6'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter TargetName='B' Property='Opacity' Value='0.4'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='Quiet' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='B' Background='Transparent' CornerRadius='10' Padding='16,10'>
              <ContentPresenter HorizontalAlignment='Center' TextElement.Foreground='#BBBBBB'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#1FFFFFFF'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>
  <Border x:Name='Frame' Background='#FA0B0B0D' BorderBrush='#33FFFFFF' BorderThickness='1' CornerRadius='18' Padding='28,26,28,22' Margin='12'>
    <Border.Effect><DropShadowEffect BlurRadius='24' ShadowDepth='4' Opacity='0.5'/></Border.Effect>
    <StackPanel>
      <DockPanel>
        <Image x:Name='Logo' Width='52' Height='52' DockPanel.Dock='Left'/>
        <Button x:Name='CloseX' DockPanel.Dock='Right' Style='{StaticResource Quiet}' Padding='0' VerticalAlignment='Top' Content='✕' FontSize='12'/>
        <StackPanel Margin='16,2,0,0' VerticalAlignment='Center'>
          <TextBlock Text='Chrome App Bar' FontSize='20' FontWeight='SemiBold'/>
          <TextBlock x:Name='Sub' Margin='0,2,0,0' FontSize='12.5' Foreground='#999999' TextTrimming='CharacterEllipsis'/>
        </StackPanel>
      </DockPanel>
      <TextBlock x:Name='About' Margin='2,22,0,0' FontSize='13' Foreground='#DDDDDD' TextWrapping='Wrap'
                 Text='Hides the top bar of apps you add with Chrome&apos;s &quot;Install page as app&quot;. Move the mouse to the top edge to bring it back.'/>
      <StackPanel x:Name='Options' Margin='2,20,0,0'>
        <CheckBox x:Name='Startup' Content='Start when I sign in'/>
      </StackPanel>
      <TextBlock x:Name='Status' Margin='2,20,0,0' FontSize='12.5' Foreground='#BBBBBB' TextWrapping='Wrap' MinHeight='18'/>
      <DockPanel Margin='0,18,0,0'>
        <Button x:Name='Other' DockPanel.Dock='Left' Style='{StaticResource Quiet}' Padding='0'/>
        <Button x:Name='Go' DockPanel.Dock='Right' Style='{StaticResource Main}' IsDefault='True'/>
        <Button x:Name='Cancel' DockPanel.Dock='Right' Style='{StaticResource Quiet}' Margin='0,0,8,0' Content='Cancel' IsCancel='True'/>
        <Border/>
      </DockPanel>
    </StackPanel>
  </Border>
</Window>";

        readonly Window window;
        readonly CheckBox startup;
        readonly TextBlock sub, status, about;
        readonly Button go, cancel, other;
        readonly FrameworkElement options;
        bool removing, done;

        T Find<T>(string name) { return (T)window.FindName(name); }

        public SetupWindow(bool uninstall)
        {
            window = (Window)XamlReader.Parse(Xaml);
            startup = Find<CheckBox>("Startup");
            sub = Find<TextBlock>("Sub");
            status = Find<TextBlock>("Status");
            about = Find<TextBlock>("About");
            go = Find<Button>("Go");
            cancel = Find<Button>("Cancel");
            other = Find<Button>("Other");
            options = Find<FrameworkElement>("Options");
            var logo = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico");
            Find<Image>("Logo").Source = new IconBitmapDecoder(logo, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                .Frames.OrderByDescending(f => f.PixelWidth).First();

            window.SourceInitialized += (o, e) => WindowIcon.Set(new System.Windows.Interop.WindowInteropHelper(window).Handle);
            window.MouseLeftButtonDown += (o, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
            Find<Button>("CloseX").Click += (o, e) => window.Close();
            cancel.Click += (o, e) => window.Close();
            other.Click += (o, e) => ShowRemove();
            go.Click += (o, e) => { if (done) window.Close(); else if (removing) DoRemove(); else DoInstall(); };

            if (uninstall) ShowRemove(); else ShowInstall();
        }

        public void Show() { new Application().Run(window); }

        void ShowInstall()
        {
            var installed = Install.InstalledVersion;
            sub.Text = installed == null ? "Version " + Install.Version
                : installed == Install.Version ? "Version " + Install.Version + " is installed  ·  reinstall it"
                : "Update from " + installed + " to " + Install.Version;
            startup.IsChecked = Install.StartsWithWindows;
            go.Content = installed == null ? "Install" : "Update";
            other.Content = installed == null ? "" : "Uninstall";
            other.Visibility = installed == null ? Visibility.Collapsed : Visibility.Visible;
            status.Text = installed == null ? "Installs for you only, in " + Install.Folder + ". No admin needed." : "";
            var no = Install.Unsupported();
            if (no != null) { status.Text = no; go.IsEnabled = false; }
        }

        void ShowRemove()
        {
            removing = true;
            sub.Text = "Remove from this PC";
            options.Visibility = Visibility.Collapsed;
            about.Visibility = Visibility.Collapsed;
            other.Visibility = Visibility.Collapsed;
            go.Content = "Uninstall";
            status.Text = "Your Chrome apps get their normal top bar back, and the program, its shortcuts and settings are removed.";
        }

        void Busy()
        {
            go.IsEnabled = false;
            cancel.Visibility = Visibility.Collapsed;
            other.Visibility = Visibility.Collapsed;
            startup.IsEnabled = false;
        }

        void Finish(string text)
        {
            status.Text = text;
            done = true;
            go.Content = "Done";
            go.IsEnabled = true;
        }

        void Say(string text)
        {
            status.Text = text;
            // let the window draw the message before the next step
            window.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
        }

        void DoInstall()
        {
            Busy();
            try
            {
                Install.Run(startup.IsChecked == true, Say);
                Finish("Installed and running. Its icon is by the taskbar clock: click it for the settings."
                    + (ChromeApp.All().Count > 0 ? "" : " No Chrome apps yet: in Chrome, install a page as an app."));
            }
            catch (Exception ex) { Finish("Couldn't finish: " + ex.Message); }
        }

        void DoRemove()
        {
            Busy();
            try
            {
                Install.Remove(Say);
                Finish("Chrome App Bar has been removed.");
                window.Closed += (o, e) =>
                {
                    var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
                    if (!args.Contains("/cleanup")) Install.RemoveFromTemp(new[] { "/uninstall", "/silent" });
                };
            }
            catch (Exception ex) { Finish("Couldn't finish: " + ex.Message); }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            var silent = args.Contains("/silent", StringComparer.OrdinalIgnoreCase);
            var uninstall = args.Contains("/uninstall", StringComparer.OrdinalIgnoreCase);
            var cleanup = args.Contains("/cleanup", StringComparer.OrdinalIgnoreCase);

            if (cleanup) { Install.FinishCleanup(); return 0; }   // the temporary copy: wait for the folder to free up
            if (silent)
            {
                // no window to show an error in: the exit code says it failed
                try
                {
                    if (uninstall)
                    {
                        Install.Remove(s => { });
                        Install.RemoveFromTemp(new[] { "/uninstall", "/silent" });
                    }
                    else Install.Run(Install.StartsWithWindows, s => { });
                    return 0;
                }
                catch (Exception) { return 1; }
            }
            new SetupWindow(uninstall).Show();
            return 0;
        }
    }
}
