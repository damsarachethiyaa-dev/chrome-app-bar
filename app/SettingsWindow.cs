// The settings window. Every change is saved and used at once.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class SettingsWindow
{
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

    const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Chrome App Bar' Width='460' SizeToContent='Height' ResizeMode='CanMinimize' WindowStartupLocation='CenterScreen'
        Background='#0A0A0A' UseLayoutRounding='True' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.FontSize='13.5' TextElement.Foreground='White'>
  <Window.Resources>
    <Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
      <Rectangle Stroke='White' StrokeThickness='1.5' RadiusX='8' RadiusY='8' Margin='-3'/></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='CheckBox'>
      <Setter Property='Foreground' Value='White'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
        <DockPanel Background='Transparent'>
          <Border x:Name='Track' DockPanel.Dock='Right' Width='38' Height='21' CornerRadius='10.5' Background='#333333' VerticalAlignment='Center' Margin='14,0,0,0'>
            <Ellipse x:Name='Knob' Width='15' Height='15' Fill='#AAAAAA' HorizontalAlignment='Left' Margin='3,0,0,0'><Ellipse.RenderTransform><TranslateTransform/></Ellipse.RenderTransform></Ellipse>
          </Border>
          <ContentPresenter VerticalAlignment='Center'/>
        </DockPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='Track' Property='Background' Value='White'/><Setter TargetName='Knob' Property='Fill' Value='Black'/>
            <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='17' Duration='0:0:0.2'><DoubleAnimation.EasingFunction><QuinticEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions>
            <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='0:0:0.2'><DoubleAnimation.EasingFunction><QuinticEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.ExitActions>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='RadioButton'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Border x:Name='B' CornerRadius='7' Padding='0,8' Background='Transparent'><ContentPresenter x:Name='C' HorizontalAlignment='Center' TextElement.Foreground='#BBBBBB'/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='C' Property='TextElement.Foreground' Value='White'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='B' Property='Background' Value='White'/><Setter TargetName='C' Property='TextElement.Foreground' Value='Black'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Side' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'>
      <Border Background='Transparent' Height='22'><Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}'/></Border></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='Slider'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='IsMoveToPointEnabled' Value='True'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
        <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource Side}' Background='White' Command='Slider.DecreaseLarge'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource Side}' Background='#333333' Command='Slider.IncreaseLarge'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='18' Height='18' Fill='White' Stroke='#0A0A0A' StrokeThickness='3'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='2' Background='#4A4A4A' Margin='4,0,0,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
    </ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='Card' TargetType='Border'><Setter Property='Background' Value='#121212'/><Setter Property='BorderBrush' Value='#232323'/><Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='12'/><Setter Property='Padding' Value='16,13'/><Setter Property='Margin' Value='0,10,0,0'/></Style>
    <Style x:Key='Note' TargetType='TextBlock'><Setter Property='Foreground' Value='#9A9A9A'/><Setter Property='FontSize' Value='12'/><Setter Property='TextWrapping' Value='Wrap'/></Style>
  </Window.Resources>
  <ScrollViewer x:Name='Whole' VerticalScrollBarVisibility='Auto' Focusable='False'>
  <StackPanel x:Name='Body' Margin='20,16,20,18'>
    <Border x:Name='Stage' Height='138' CornerRadius='12' BorderBrush='#2A2A2A' BorderThickness='1' Background='#000000'>
      <Grid x:Name='Scene' Background='Transparent'>
        <Grid x:Name='Page'><Grid.RenderTransform><TranslateTransform x:Name='PageY'/></Grid.RenderTransform>
          <Border Height='26' VerticalAlignment='Top' Background='#0F0F0F'>
            <DockPanel Margin='14,0'><Ellipse Width='9' Height='9' Fill='#F50A0A' VerticalAlignment='Center'/><Rectangle Width='150' Height='9' RadiusX='4.5' RadiusY='4.5' Fill='#2A2A2A' HorizontalAlignment='Center'/></DockPanel></Border>
          <Border Margin='14,38,150,14' CornerRadius='7' Background='#1C1C1C'><Path Data='M0,0 L15,9 L0,18 Z' Fill='#6A6A6A' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
          <StackPanel Width='120' Margin='0,38,14,0' HorizontalAlignment='Right'>
            <Rectangle Height='22' RadiusX='5' RadiusY='5' Fill='#1C1C1C'/><Rectangle Height='22' Margin='0,8,0,0' RadiusX='5' RadiusY='5' Fill='#1C1C1C'/><Rectangle Height='22' Margin='0,8,0,0' RadiusX='5' RadiusY='5' Fill='#1C1C1C'/></StackPanel>
        </Grid>
        <Border x:Name='MiniBar' Height='22' VerticalAlignment='Top' Background='#2B2B2B' Opacity='0'>
          <Border.RenderTransform><TranslateTransform x:Name='BarY' Y='-22'/></Border.RenderTransform>
          <Border.Effect><DropShadowEffect BlurRadius='12' ShadowDepth='2' Direction='270' Opacity='0.6'/></Border.Effect>
          <DockPanel Margin='12,0'>
            <TextBlock DockPanel.Dock='Right' Text='&#x2013;   &#x2750;   &#x2715;' FontSize='10' VerticalAlignment='Center' Foreground='#DDDDDD'/>
            <TextBlock Text='&#x2190;   &#x21BB;   YouTube' FontSize='10' VerticalAlignment='Center' Foreground='#DDDDDD'/></DockPanel></Border>
      </Grid>
    </Border>
    <TextBlock Style='{StaticResource Note}' Margin='2,7,0,0' Text='Try it here: move the mouse to the top edge of the picture.'/>

    <Border Style='{StaticResource Card}' Margin='0,14,0,0'><CheckBox x:Name='Hide' Content='Hide the top bar'/></Border>

    <Border Style='{StaticResource Card}'><StackPanel>
      <Border Background='#1C1C1C' CornerRadius='9' Padding='2'><UniformGrid Columns='2'>
        <RadioButton x:Name='Over' Content='Slides over the page'/><RadioButton x:Name='Push' Content='Pushes the page down'/></UniformGrid></Border>
      <DockPanel Margin='0,16,0,0'><TextBlock x:Name='SlideText' DockPanel.Dock='Right' Foreground='#9A9A9A'/><TextBlock Text='Slide time'/></DockPanel>
      <Slider x:Name='Slide' Margin='0,4,0,0' Minimum='80' Maximum='600' SmallChange='20' LargeChange='40' TickFrequency='20' IsSnapToTickEnabled='True' AutomationProperties.Name='Slide time'/>
      <DockPanel Margin='0,10,0,0'><TextBlock x:Name='WaitText' DockPanel.Dock='Right' Foreground='#9A9A9A'/><TextBlock Text='Wait at the edge before it comes'/></DockPanel>
      <Slider x:Name='Wait' Margin='0,4,0,0' Minimum='0' Maximum='500' SmallChange='10' LargeChange='50' TickFrequency='10' IsSnapToTickEnabled='True' AutomationProperties.Name='Wait at the edge'/>
    </StackPanel></Border>

    <Border Style='{StaticResource Card}'><StackPanel>
      <TextBlock Text='Your apps'/>
      <TextBlock x:Name='AppsNote' Style='{StaticResource Note}' Margin='0,2,0,0' Text='Turn one off to keep its bar.'/>
      <ScrollViewer MaxHeight='190' VerticalScrollBarVisibility='Auto'><StackPanel x:Name='Apps' Margin='0,6,0,0'/></ScrollViewer>
    </StackPanel></Border>

    <Border Style='{StaticResource Card}'><CheckBox x:Name='Start' Content='Start when I sign in'/></Border>
    <TextBlock x:Name='Foot' Style='{StaticResource Note}' Margin='2,12,0,0'/>
  </StackPanel>
  </ScrollViewer>
</Window>";

    readonly Window window;
    readonly CheckBox hide, start;
    readonly RadioButton over, push;
    readonly Slider slide, wait;
    readonly TextBlock slideText, waitText, foot;
    readonly TranslateTransform pageY, barY;
    readonly FrameworkElement scene, miniBar;
    readonly DispatcherTimer dwell = new DispatcherTimer(), demo = new DispatcherTimer(), saving = new DispatcherTimer();
    readonly Prefs prefs = Prefs.Load(Prefs.File1);
    readonly bool ready;
    bool barOut;

    T Find<T>(string name) { return (T)window.FindName(name); }

    SettingsWindow()
    {
        window = (Window)XamlReader.Parse(Xaml);
        window.MaxHeight = SystemParameters.WorkArea.Height;     // small screens and large text: it scrolls
        hide = Find<CheckBox>("Hide"); start = Find<CheckBox>("Start"); over = Find<RadioButton>("Over"); push = Find<RadioButton>("Push");
        slide = Find<Slider>("Slide"); wait = Find<Slider>("Wait"); slideText = Find<TextBlock>("SlideText"); waitText = Find<TextBlock>("WaitText"); foot = Find<TextBlock>("Foot");
        pageY = Find<TranslateTransform>("PageY"); barY = Find<TranslateTransform>("BarY"); scene = Find<FrameworkElement>("Scene"); miniBar = Find<FrameworkElement>("MiniBar");
        scene.SizeChanged += delegate { scene.Clip = new RectangleGeometry(new Rect(scene.RenderSize), 11, 11); };

        hide.IsChecked = prefs.Enabled; over.IsChecked = prefs.Over; push.IsChecked = !prefs.Over; slide.Value = prefs.SlideMs; wait.Value = prefs.WaitMs;
        start.IsChecked = Startup.IsOn();
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        foot.Text = "Version " + v.Major + "." + v.Minor + "  ·  Small windows and full screen are left as they are.";
        FillApps();
        Labels();

        saving.Interval = TimeSpan.FromMilliseconds(150);
        saving.Tick += delegate { saving.Stop(); Save(); };
        demo.Tick += delegate { demo.Stop(); if (!scene.IsMouseOver) Bar(false); };
        dwell.Tick += delegate { dwell.Stop(); Bar(true); };

        hide.Click += delegate { prefs.Enabled = hide.IsChecked == true; Changed(false); };
        over.Checked += delegate { prefs.Over = true; Changed(true); };
        push.Checked += delegate { prefs.Over = false; Changed(true); };
        slide.ValueChanged += delegate { prefs.SlideMs = (int)slide.Value; Changed(true); };
        wait.ValueChanged += delegate { prefs.WaitMs = (int)wait.Value; Changed(false); };
        start.Click += delegate
        {
            try { Startup.Set(start.IsChecked == true, System.Reflection.Assembly.GetExecutingAssembly().Location); }
            catch (Exception ex) { foot.Text = "Couldn't change that: " + ex.Message; }
            start.IsChecked = Startup.IsOn();
        };
        scene.MouseMove += delegate(object o, MouseEventArgs e)
        {
            double y = e.GetPosition(scene).Y;
            if (!barOut && y < 6) { if (!dwell.IsEnabled) { dwell.Interval = TimeSpan.FromMilliseconds(Math.Max(1, prefs.WaitMs)); dwell.Start(); } }
            else { dwell.Stop(); if (barOut && y > 34) Bar(false); }
        };
        scene.MouseLeave += delegate { dwell.Stop(); if (barOut) Bar(false); };
        window.SourceInitialized += delegate
        {
            int yes = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref yes, 4);   // dark title bar
            WindowIcon.Set(new WindowInteropHelper(window).Handle);
        };
        // The icon's menu can switch it on and off too.
        window.Activated += delegate { if (saving.IsEnabled) return; prefs.Enabled = Prefs.Load(Prefs.File1).Enabled; hide.IsChecked = prefs.Enabled; };
        window.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) window.Close(); };
        window.Closing += delegate { if (saving.IsEnabled) { saving.Stop(); Save(); } };
        window.Loaded += delegate { if (SystemParameters.ClientAreaAnimation) Find<FrameworkElement>("Body").BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))); };
        ready = true;
    }

    void FillApps()
    {
        var list = Find<Panel>("Apps");
        List<ChromeApp> all = ChromeApp.All();
        if (all.Count == 0) Find<TextBlock>("AppsNote").Text = "None yet. In Chrome: menu, Cast, save and share, Install page as app.";
        foreach (var a in all)
        {
            var row = new DockPanel();
            if (File.Exists(a.Icon))
            {
                try
                {
                    var i = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 12, 0) };
                    BitmapFrame best = null;
                    foreach (var f in BitmapDecoder.Create(new Uri(a.Icon), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames)
                        if (best == null || (f.PixelWidth > best.PixelWidth && best.PixelWidth < 48)) best = f;
                    i.Source = best;
                    row.Children.Add(i);
                }
                catch (Exception) { }                 // an icon that can't be read: the name is enough
            }
            row.Children.Add(new TextBlock { Text = a.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var box = new CheckBox { Content = row, IsChecked = !prefs.Off.Contains(a.Id), Margin = new Thickness(0, 7, 4, 7) };
            System.Windows.Automation.AutomationProperties.SetName(box, a.Name);
            string id = a.Id;
            box.Click += delegate { if (box.IsChecked == true) prefs.Off.Remove(id); else prefs.Off.Add(id); Changed(false); };
            list.Children.Add(box);
        }
    }

    void Labels()
    {
        slideText.Text = (prefs.SlideMs / 1000.0).ToString("0.00") + " s";
        waitText.Text = prefs.WaitMs == 0 ? "None" : (prefs.WaitMs / 1000.0).ToString("0.00") + " s";
    }

    void Changed(bool show)
    {
        if (!ready) return;
        Labels();
        saving.Stop(); saving.Start();
        if (!show) return;
        Bar(true);
        demo.Stop(); demo.Interval = TimeSpan.FromMilliseconds(prefs.SlideMs + 500); demo.Start();
    }

    void Save()
    {
        try { prefs.Save(Prefs.File1); Prefs.Announce(); }
        catch (IOException ex) { foot.Text = "Couldn't save: " + ex.Message; }
        catch (UnauthorizedAccessException ex) { foot.Text = "Couldn't save: " + ex.Message; }
    }

    // The same movement as the real one.
    void Bar(bool show)
    {
        barOut = show;
        var time = TimeSpan.FromMilliseconds(show ? prefs.SlideMs : prefs.SlideMs * 0.875);
        Func<double, DoubleAnimation> to = v => new DoubleAnimation(v, time) { EasingFunction = new PowerEase { Power = 1.7, EasingMode = EasingMode.EaseOut } };
        barY.BeginAnimation(TranslateTransform.YProperty, to(show ? 0 : -22));
        miniBar.BeginAnimation(UIElement.OpacityProperty, to(show ? 1 : 0));
        pageY.BeginAnimation(TranslateTransform.YProperty, to(show && !prefs.Over ? 22 : 0));
    }

    public static void Run(string shot)
    {
        bool first;
        using (var m = new Mutex(true, "ChromeAppBar.SettingsWindow", out first))
        using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "ChromeAppBar.ShowSettings"))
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
        Bar(true);
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        t.Tick += delegate
        {
            t.Stop();
            var c = Find<FrameworkElement>("Body");
            var v = new DrawingVisual();
            double w = window.ActualWidth, h = c.ActualHeight + 34;
            using (var d = v.RenderOpen()) { d.DrawRectangle(window.Background, null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(c) { Stretch = Stretch.None }, null, new Rect(20, 16, c.ActualWidth, c.ActualHeight)); }
            var b = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32);
            b.Render(v);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
            using (var f = File.Create(file)) e.Save(f);
            window.Close();
        };
        t.Start();
    }
}
