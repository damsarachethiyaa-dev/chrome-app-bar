// The settings window. Every change is saved and used at once.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// The picture in the settings moves just like the real thing.
class SlideEase : EasingFunctionBase
{
    protected override double EaseInCore(double t) { return Prefs.Ease(t); }
    protected override Freezable CreateInstanceCore() { return new SlideEase(); }
}

class SettingsWindow
{
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

    // CALM is how long a switch takes to turn, SOFT its movement; both are filled in below.
    const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Chrome App Bar' SizeToContent='WidthAndHeight' ResizeMode='CanMinimize' WindowStartupLocation='CenterScreen'
        Background='#0A0A0A' UseLayoutRounding='True' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.FontSize='13.5' TextElement.Foreground='White'>
  <Window.Resources>
    <CubicEase x:Key='Soft' EasingMode='EaseInOut'/>
    <Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
      <Rectangle Stroke='White' StrokeThickness='1.5' RadiusX='8' RadiusY='8' Margin='-4'/></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='CheckBox'>
      <Setter Property='Foreground' Value='White'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
        <DockPanel Background='Transparent'>
          <Grid DockPanel.Dock='Right' Width='40' Height='22' VerticalAlignment='Center' Margin='14,0,0,0'>
            <Border CornerRadius='11' Background='#2C2C2C'/><Border x:Name='Lit' CornerRadius='11' Background='White' Opacity='0'/>
            <Grid Width='16' Height='16' HorizontalAlignment='Left' Margin='3,0,0,0'><Grid.RenderTransform><TranslateTransform x:Name='KnobX'/></Grid.RenderTransform>
              <Ellipse Fill='#9A9A9A'/><Ellipse x:Name='Dark' Fill='Black' Opacity='0'/></Grid>
          </Grid>
          <ContentPresenter x:Name='Text' VerticalAlignment='Center'/>
        </DockPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Trigger.EnterActions><BeginStoryboard><Storyboard>
              <DoubleAnimation Storyboard.TargetName='KnobX' Storyboard.TargetProperty='X' To='18' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
              <DoubleAnimation Storyboard.TargetName='Lit' Storyboard.TargetProperty='Opacity' To='1' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
              <DoubleAnimation Storyboard.TargetName='Dark' Storyboard.TargetProperty='Opacity' To='1' Duration='CALM' EasingFunction='{StaticResource Soft}'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
            <Trigger.ExitActions><BeginStoryboard><Storyboard>
              <DoubleAnimation Storyboard.TargetName='KnobX' Storyboard.TargetProperty='X' To='0' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
              <DoubleAnimation Storyboard.TargetName='Lit' Storyboard.TargetProperty='Opacity' To='0' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
              <DoubleAnimation Storyboard.TargetName='Dark' Storyboard.TargetProperty='Opacity' To='0' Duration='CALM' EasingFunction='{StaticResource Soft}'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='RadioButton'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Grid Background='Transparent'>
          <TextBlock x:Name='Light' Text='{TemplateBinding Content}' Foreground='#A5A5A5' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          <TextBlock x:Name='Black' Text='{TemplateBinding Content}' Foreground='Black' HorizontalAlignment='Center' VerticalAlignment='Center' Opacity='0'/></Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Light' Property='Foreground' Value='White'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Trigger.EnterActions><BeginStoryboard><Storyboard>
              <DoubleAnimation Storyboard.TargetName='Black' Storyboard.TargetProperty='Opacity' To='1' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
              <DoubleAnimation Storyboard.TargetName='Light' Storyboard.TargetProperty='Opacity' To='0' Duration='CALM' EasingFunction='{StaticResource Soft}'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
            <Trigger.ExitActions><BeginStoryboard><Storyboard>
              <DoubleAnimation Storyboard.TargetName='Black' Storyboard.TargetProperty='Opacity' To='0' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
              <DoubleAnimation Storyboard.TargetName='Light' Storyboard.TargetProperty='Opacity' To='1' Duration='CALM' EasingFunction='{StaticResource Soft}'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Side' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'>
      <Border Background='Transparent' Height='24'><Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}'/></Border></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='Slider'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='IsMoveToPointEnabled' Value='True'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
        <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource Side}' Background='White' Command='Slider.DecreaseLarge'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource Side}' Background='#2C2C2C' Command='Slider.IncreaseLarge'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Ellipse x:Name='Dot' Width='16' Height='16' Fill='White' Margin='0,4' RenderTransformOrigin='0.5,0.5'><Ellipse.RenderTransform><ScaleTransform x:Name='Grow'/></Ellipse.RenderTransform></Ellipse>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='Grow' Storyboard.TargetProperty='ScaleX' To='1.2' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
                <DoubleAnimation Storyboard.TargetName='Grow' Storyboard.TargetProperty='ScaleY' To='1.2' Duration='CALM' EasingFunction='{StaticResource Soft}'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='Grow' Storyboard.TargetProperty='ScaleX' To='1' Duration='CALM' EasingFunction='{StaticResource Soft}'/>
                <DoubleAnimation Storyboard.TargetName='Grow' Storyboard.TargetProperty='ScaleY' To='1' Duration='CALM' EasingFunction='{StaticResource Soft}'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='2' Background='#4A4A4A' Margin='6,0,0,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
    </ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='Note' TargetType='TextBlock'><Setter Property='Foreground' Value='#949494'/><Setter Property='FontSize' Value='12'/><Setter Property='TextWrapping' Value='Wrap'/></Style>
    <Style x:Key='Glyph' TargetType='TextBlock'><Setter Property='FontFamily' Value='Segoe Fluent Icons, Segoe MDL2 Assets'/><Setter Property='FontSize' Value='8'/><Setter Property='Foreground' Value='#DDDDDD'/>
      <Setter Property='VerticalAlignment' Value='Center'/><Setter Property='Margin' Value='14,0,0,0'/></Style>
    <Style x:Key='Shape' TargetType='Border'><Setter Property='CornerRadius' Value='7'/><Setter Property='Background' Value='#1B1B1B'/></Style>
  </Window.Resources>
  <ScrollViewer x:Name='Whole' VerticalScrollBarVisibility='Auto' Focusable='False'>
  <Grid x:Name='Body' Margin='24,14,24,22' Width='712'><Grid.RenderTransform><TranslateTransform x:Name='BodyY'/></Grid.RenderTransform>
    <Grid.ColumnDefinitions><ColumnDefinition Width='384'/><ColumnDefinition Width='28'/><ColumnDefinition Width='300'/></Grid.ColumnDefinitions>

    <StackPanel>
      <Border Height='222' CornerRadius='12' BorderBrush='#242424' BorderThickness='1' Background='#000000'>
        <Grid x:Name='Scene' Background='Transparent'>
          <Grid Margin='14'><Grid.RenderTransform><TranslateTransform x:Name='PageY'/></Grid.RenderTransform>
            <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='124'/></Grid.ColumnDefinitions>
            <Grid.RowDefinitions><RowDefinition/><RowDefinition/><RowDefinition/></Grid.RowDefinitions>
            <Border Grid.RowSpan='3' Style='{StaticResource Shape}'/>
            <Border Grid.Column='1' Margin='12,0,0,8' Style='{StaticResource Shape}'/><Border Grid.Column='1' Grid.Row='1' Margin='12,4,0,4' Style='{StaticResource Shape}'/><Border Grid.Column='1' Grid.Row='2' Margin='12,8,0,0' Style='{StaticResource Shape}'/>
          </Grid>
          <Border x:Name='MiniBar' Height='28' VerticalAlignment='Top' Background='#262626' Opacity='0'>
            <Border.RenderTransform><TranslateTransform x:Name='BarY' Y='-28'/></Border.RenderTransform>
            <DockPanel Margin='13,0'>
              <StackPanel DockPanel.Dock='Right' Orientation='Horizontal'><TextBlock Style='{StaticResource Glyph}' Text='&#xE921;'/><TextBlock Style='{StaticResource Glyph}' Text='&#xE923;'/><TextBlock Style='{StaticResource Glyph}' Text='&#xE8BB;'/></StackPanel>
              <Image x:Name='MiniIcon' Width='16' Height='16' Margin='0,0,8,0' Visibility='Collapsed'/>
              <TextBlock x:Name='MiniName' Text='Your app' FontSize='11.5' VerticalAlignment='Center' Foreground='#E6E6E6' TextTrimming='CharacterEllipsis'/></DockPanel></Border>
        </Grid>
      </Border>
      <TextBlock x:Name='Hint' Style='{StaticResource Note}' Margin='2,9,0,0' Text='Move the mouse to the top edge of the picture to try it.'/>
      <CheckBox x:Name='Hide' Margin='0,18,0,0'><TextBlock Text='Hide the top bar' FontSize='15'/></CheckBox>
      <Rectangle Height='1' Fill='#1D1D1D' Margin='0,18'/>
      <StackPanel x:Name='Options'>
        <Border Background='#1A1A1A' CornerRadius='10' Padding='3' Height='42'><Grid>
          <Border x:Name='Pill' Width='189' HorizontalAlignment='Left' CornerRadius='8' Background='White'><Border.RenderTransform><TranslateTransform x:Name='PillX'/></Border.RenderTransform></Border>
          <UniformGrid Columns='2'><RadioButton x:Name='Over' Content='Slides over the page'/><RadioButton x:Name='Push' Content='Pushes the page down'/></UniformGrid></Grid></Border>
        <DockPanel Margin='0,20,0,0'><TextBlock x:Name='SlideText' DockPanel.Dock='Right' Foreground='#949494'/><TextBlock Text='Slide time'/></DockPanel>
        <Slider x:Name='Slide' Margin='0,3,0,0' Minimum='80' Maximum='600' SmallChange='10' LargeChange='40' TickFrequency='10' IsSnapToTickEnabled='True' AutomationProperties.Name='Slide time'/>
        <DockPanel Margin='0,12,0,0'><TextBlock x:Name='WaitText' DockPanel.Dock='Right' Foreground='#949494'/><TextBlock Text='Wait at the edge before it comes'/></DockPanel>
        <Slider x:Name='Wait' Margin='0,3,0,0' Minimum='0' Maximum='500' SmallChange='10' LargeChange='50' TickFrequency='10' IsSnapToTickEnabled='True' AutomationProperties.Name='Wait at the edge'/>
      </StackPanel>
    </StackPanel>

    <DockPanel Grid.Column='2' LastChildFill='True'>
      <StackPanel DockPanel.Dock='Top'><TextBlock Text='Your apps' FontSize='15'/>
        <TextBlock x:Name='AppsNote' Style='{StaticResource Note}' Margin='0,3,0,8' Text='Turn one off to keep its bar.'/></StackPanel>
      <StackPanel DockPanel.Dock='Bottom'>
        <Rectangle Height='1' Fill='#1D1D1D' Margin='0,10,0,16'/>
        <CheckBox x:Name='Start' Content='Start when I sign in'/>
        <TextBlock x:Name='Foot' Style='{StaticResource Note}' Margin='0,16,0,0'/></StackPanel>
      <Grid><ScrollViewer VerticalScrollBarVisibility='Auto' Focusable='False' Height='336' VerticalAlignment='Top'><StackPanel x:Name='Apps'/></ScrollViewer></Grid>
    </DockPanel>
  </Grid>
  </ScrollViewer>
</Window>";

    const double MiniHeight = 28;

    readonly Window window;
    readonly CheckBox hide, start;
    readonly RadioButton over, push;
    readonly Slider slide, wait;
    readonly TextBlock slideText, waitText, foot;
    readonly TranslateTransform pageY, barY, pillX;
    readonly FrameworkElement scene, miniBar, options;
    readonly DispatcherTimer dwell = new DispatcherTimer(), demo = new DispatcherTimer(), saving = new DispatcherTimer();
    readonly Dictionary<string, CheckBox> boxes = new Dictionary<string, CheckBox>();
    readonly List<Action> onScale = new List<Action>();      // what to do when the window comes to a screen with another scale
    readonly bool moving = SystemParameters.ClientAreaAnimation;
    readonly FileSystemWatcher watcher;
    Prefs prefs = Prefs.Load(Prefs.File1);
    bool ready, barOut;
    DateTime touched;

    T Find<T>(string name) { return (T)window.FindName(name); }

    SettingsWindow()
    {
        window = (Window)XamlReader.Parse(Xaml.Replace("CALM", moving ? "0:0:0.32" : "0:0:0"));
        window.MaxHeight = SystemParameters.WorkArea.Height;     // small screens and large text: it scrolls
        window.MaxWidth = SystemParameters.WorkArea.Width;
        hide = Find<CheckBox>("Hide"); start = Find<CheckBox>("Start"); over = Find<RadioButton>("Over"); push = Find<RadioButton>("Push");
        slide = Find<Slider>("Slide"); wait = Find<Slider>("Wait"); slideText = Find<TextBlock>("SlideText"); waitText = Find<TextBlock>("WaitText"); foot = Find<TextBlock>("Foot");
        pageY = Find<TranslateTransform>("PageY"); barY = Find<TranslateTransform>("BarY"); pillX = Find<TranslateTransform>("PillX");
        scene = Find<FrameworkElement>("Scene"); miniBar = Find<FrameworkElement>("MiniBar"); options = Find<FrameworkElement>("Options");
        scene.SizeChanged += delegate { scene.Clip = new RectangleGeometry(new Rect(scene.RenderSize), 11, 11); };
        AutomationProperties.SetName(hide, "Hide the top bar");

        start.IsChecked = Startup.IsOn();
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        foot.Text = "Version " + v.Major + "." + v.Minor + ". Small windows and full screen are left as they are.";
        Show(prefs, false);

        saving.Interval = TimeSpan.FromMilliseconds(150);
        saving.Tick += delegate { saving.Stop(); Save(); };
        demo.Tick += delegate { demo.Stop(); if (!scene.IsMouseOver && prefs.Enabled) Bar(false); };
        dwell.Tick += delegate { dwell.Stop(); Bar(true); };

        // (Checked and Unchecked, not Click: a screen reader turns a switch without clicking it.)
        RoutedEventHandler hidden = delegate { if (!ready) return; prefs.Enabled = hide.IsChecked == true; Changed(false); Dim(true); };
        hide.Checked += hidden; hide.Unchecked += hidden;
        over.Checked += delegate { if (!ready) return; prefs.Over = true; Pill(true); Changed(true); };
        push.Checked += delegate { if (!ready) return; prefs.Over = false; Pill(true); Changed(true); };
        slide.ValueChanged += delegate { if (!ready) return; prefs.SlideMs = (int)slide.Value; Changed(true); };
        wait.ValueChanged += delegate { if (!ready) return; prefs.WaitMs = (int)wait.Value; Changed(false); };
        RoutedEventHandler started = delegate
        {
            if (!ready) return;
            ready = false;
            try { Startup.Set(start.IsChecked == true, System.Reflection.Assembly.GetExecutingAssembly().Location); }
            catch (Exception ex) { foot.Text = "Couldn't change that: " + ex.Message; }
            start.IsChecked = Startup.IsOn();
            ready = true;
        };
        start.Checked += started; start.Unchecked += started;
        scene.MouseMove += delegate(object o, MouseEventArgs e)
        {
            if (!prefs.Enabled) return;
            double y = e.GetPosition(scene).Y;
            if (!barOut && y < 6) { if (!dwell.IsEnabled) { dwell.Interval = TimeSpan.FromMilliseconds(Math.Max(1, prefs.WaitMs)); dwell.Start(); } }
            else { dwell.Stop(); if (barOut && y > 42) Bar(false); }
        };
        scene.MouseLeave += delegate { dwell.Stop(); if (barOut && prefs.Enabled) Bar(false); };
        window.SourceInitialized += delegate
        {
            IntPtr h = new WindowInteropHelper(window).Handle;
            int yes = 1, black = 0x0A0A0A;
            DwmSetWindowAttribute(h, 20, ref yes, 4);      // dark title bar
            DwmSetWindowAttribute(h, 35, ref black, 4);    // the same black as the window (Windows 11)
            WindowIcon.Set(h);
        };
        window.DpiChanged += delegate { WindowIcon.Set(new WindowInteropHelper(window).Handle); foreach (var a in onScale) a(); };
        window.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) window.Close(); };
        window.Closing += delegate { if (saving.IsEnabled) { saving.Stop(); Save(); } };
        window.Loaded += delegate
        {
            FillApps();
            Rise(Find<FrameworkElement>("Body"), Find<TranslateTransform>("BodyY"), 0);
        };

        // The settings can change behind this window's back: from the icon's menu, say.
        try
        {
            string file = Prefs.File1;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            watcher = new FileSystemWatcher(Path.GetDirectoryName(file), Path.GetFileName(file) + "*");
            FileSystemEventHandler look = delegate { window.Dispatcher.BeginInvoke(new Action(Refresh), DispatcherPriority.Background); };
            watcher.Changed += look; watcher.Created += look; watcher.Renamed += delegate(object o, RenamedEventArgs e) { look(o, e); };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw; }
        window.Activated += delegate { Refresh(); };
        ready = true;
    }

    // Takes over what the settings file says now, unless something is being changed here.
    void Refresh()
    {
        if (saving.IsEnabled || Mouse.Captured != null || (DateTime.UtcNow - touched).TotalMilliseconds < 700) return;
        var now = Prefs.Load(Prefs.File1);
        if (now.Same(prefs)) return;
        prefs = now;
        ready = false;
        Show(prefs, true);
        ready = true;
    }

    void Show(Prefs p, bool animate)
    {
        hide.IsChecked = p.Enabled; over.IsChecked = p.Over; push.IsChecked = !p.Over; slide.Value = p.SlideMs; wait.Value = p.WaitMs;
        foreach (var b in boxes) b.Value.IsChecked = !p.Off.Contains(b.Key);
        Labels(); Pill(animate); Dim(animate);
    }

    // ---------------------------------------------------------------- movement

    static DoubleAnimation To(double v, double ms) { return new DoubleAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } }; }

    void Pill(bool animate) { pillX.BeginAnimation(TranslateTransform.XProperty, To(prefs.Over ? 0 : 189, animate && moving ? 320 : 0)); }

    // With the bar left alone the rest has nothing to do, and the picture shows the bar where it always is.
    void Dim(bool animate)
    {
        options.IsEnabled = prefs.Enabled;
        options.BeginAnimation(UIElement.OpacityProperty, To(prefs.Enabled ? 1 : 0.35, animate && moving ? 320 : 0));
        Find<TextBlock>("Hint").Text = prefs.Enabled ? "Move the mouse to the top edge of the picture to try it." : "Off: every app keeps its bar.";
        demo.Stop(); dwell.Stop();
        Bar(!prefs.Enabled);
    }

    // Comes up softly into its place.
    void Rise(UIElement e, TranslateTransform y, int after)
    {
        if (!moving) return;
        var start = TimeSpan.FromMilliseconds(after); var time = TimeSpan.FromMilliseconds(420);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.Opacity = 0; y.Y = 8;
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time) { BeginTime = start, EasingFunction = ease });
        y.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, time) { BeginTime = start, EasingFunction = ease });
    }

    // The same movement as the real one.
    void Bar(bool show)
    {
        barOut = show;
        var time = TimeSpan.FromMilliseconds(show ? prefs.SlideMs : prefs.SlideMs * 0.875);
        Func<double, DoubleAnimation> to = v => new DoubleAnimation(v, time) { EasingFunction = new SlideEase { EasingMode = EasingMode.EaseIn } };
        barY.BeginAnimation(TranslateTransform.YProperty, to(show ? 0 : -MiniHeight));
        miniBar.BeginAnimation(UIElement.OpacityProperty, to(show ? 1 : 0));
        pageY.BeginAnimation(TranslateTransform.YProperty, to(show && (!prefs.Over || !prefs.Enabled) ? MiniHeight : 0));
    }

    // ---------------------------------------------------------------- the apps

    class Row { public ChromeApp App; public List<BitmapFrame> Icons = new List<BitmapFrame>(); }

    // Looked up beside the window, which is there at once; the apps come in when they're found.
    void FillApps()
    {
        var t = new Thread(delegate()
        {
            var rows = new List<Row>();
            foreach (var a in ChromeApp.All())
            {
                var r = new Row(); r.App = a;
                try
                {
                    if (File.Exists(a.Icon))
                        foreach (var f in BitmapDecoder.Create(new Uri(a.Icon), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames) { f.Freeze(); r.Icons.Add(f); }
                }
                catch (Exception) { r.Icons.Clear(); }            // an icon that can't be read: the name is enough
                rows.Add(r);
            }
            window.Dispatcher.BeginInvoke(new Action(delegate { Add(rows); }));
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    // The picture made for exactly this many real pixels, or else the next larger one: an icon is never blown up, and only
    // shrunk (carefully) when its size is missing.
    void Sharp(Image i, List<BitmapFrame> icons)
    {
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        Action pick = delegate
        {
            double px = i.Width * VisualTreeHelper.GetDpi(window).PixelsPerDip;
            BitmapFrame best = null;
            foreach (var f in icons)
                if (best == null || (best.PixelWidth < px - 0.5 ? f.PixelWidth > best.PixelWidth : f.PixelWidth >= px - 0.5 && f.PixelWidth < best.PixelWidth)) best = f;
            i.Source = best;
        };
        pick();
        onScale.Add(pick);
    }

    // "Crunchyroll - Watch Popular Anime" is Crunchyroll.
    static string Short(string name) { int i = name.IndexOf(" - ", StringComparison.Ordinal); return i > 2 ? name.Substring(0, i) : name; }

    void Add(List<Row> rows)
    {
        var list = Find<Panel>("Apps");
        if (rows.Count == 0) Find<TextBlock>("AppsNote").Text = "None yet. In Chrome: menu, Cast, save and share, Install page as app.";
        Row shown = null;
        int n = 0;
        foreach (var r in rows)
        {
            if (r.Icons.Count > 0 && (shown == null || r.App.Name == "YouTube")) shown = r;
            var line = new DockPanel();
            var plate = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 14, 0) };
            if (r.Icons.Count > 0)
            {
                var i = new Image { Width = 32, Height = 32, Clip = new RectangleGeometry(new Rect(0, 0, 32, 32), 7, 7) };
                Sharp(i, r.Icons);
                plate.Children.Add(i);
            }
            line.Children.Add(plate);
            line.Children.Add(new TextBlock { Text = Short(r.App.Name), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            string id = r.App.Id;
            bool on = !prefs.Off.Contains(id);
            var box = new CheckBox { Content = line, IsChecked = on, Height = 48, Margin = new Thickness(0, 0, rows.Count > 7 ? 8 : 0, 0), RenderTransform = new TranslateTransform() };
            line.Opacity = on ? 1 : 0.45;
            if (r.App.Name != Short(r.App.Name)) box.ToolTip = r.App.Name;
            AutomationProperties.SetName(box, r.App.Name);
            RoutedEventHandler fade = delegate { line.BeginAnimation(UIElement.OpacityProperty, To(box.IsChecked == true ? 1 : 0.45, moving ? 320 : 0)); };
            box.Checked += fade; box.Unchecked += fade;
            RoutedEventHandler set = delegate { if (!ready) return; if (box.IsChecked == true) prefs.Off.Remove(id); else prefs.Off.Add(id); Changed(false); };
            box.Checked += set; box.Unchecked += set;
            boxes[id] = box;
            list.Children.Add(box);
            Rise(box, (TranslateTransform)box.RenderTransform, 40 * Math.Min(n++, 8));
        }
        if (shown == null) return;
        var mini = Find<Image>("MiniIcon");
        Sharp(mini, shown.Icons);
        mini.Visibility = Visibility.Visible;
        Find<TextBlock>("MiniName").Text = Short(shown.App.Name);
    }

    // ---------------------------------------------------------------- changes

    void Labels()
    {
        slideText.Text = (prefs.SlideMs / 1000.0).ToString("0.00") + " s";
        waitText.Text = prefs.WaitMs == 0 ? "None" : (prefs.WaitMs / 1000.0).ToString("0.00") + " s";
    }

    void Changed(bool show)
    {
        touched = DateTime.UtcNow;
        Labels();
        saving.Stop(); saving.Start();
        if (!show) return;
        Bar(true);
        demo.Stop(); demo.Interval = TimeSpan.FromMilliseconds(prefs.SlideMs + 600); demo.Start();
    }

    void Save()
    {
        try { prefs.Save(Prefs.File1); Prefs.Announce(); }
        catch (IOException ex) { foot.Text = "Couldn't save: " + ex.Message; }
        catch (UnauthorizedAccessException ex) { foot.Text = "Couldn't save: " + ex.Message; }
    }

    public static void Run(string shot)
    {
        bool first, test = shot != null || Prefs.TestFile != null;
        using (var m = new Mutex(true, "ChromeAppBar.SettingsWindow" + (test ? ".Test" : ""), out first))
        using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "ChromeAppBar.ShowSettings" + (test ? ".Test" : "")))
        {
            if (!first) { show.Set(); return; }           // already open: bring that one forward
            var app = new Application();
            var s = new SettingsWindow();
            var t = new Thread(delegate() { while (show.WaitOne()) app.Dispatcher.BeginInvoke(new Action(delegate { s.window.WindowState = WindowState.Normal; s.window.Activate(); })); });
            t.IsBackground = true;
            t.Start();
            if (shot != null) s.window.ContentRendered += delegate { s.Shoot(shot); };
            app.Run(s.window);
        }
    }

    // For checking how it looks: a picture of the window with the bar out, then it closes.
    void Shoot(string file)
    {
        window.ShowActivated = false;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
        Bar(true);
        t.Tick += delegate
        {
            t.Stop();
            var c = Find<FrameworkElement>("Body");
            var v = new DrawingVisual();
            double w = c.ActualWidth + 48, h = c.ActualHeight + 44;
            using (var d = v.RenderOpen()) { d.DrawRectangle(window.Background, null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(c) { Stretch = Stretch.None }, null, new Rect(24, 22, c.ActualWidth, c.ActualHeight)); }
            var b = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32);
            b.Render(v);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
            using (var f = File.Create(file)) e.Save(f);
            window.Close();
        };
        t.Start();
    }
}
