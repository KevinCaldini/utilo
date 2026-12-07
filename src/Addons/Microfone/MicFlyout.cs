using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Utilo.Addons.Microfone
{
    /// <summary>Painel do microfone, no visual das Configurações Rápidas do Windows 11. Sobe da barra de tarefas.</summary>
    public sealed class MicFlyout : Window
    {
        const string Ui = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
      x:Name='Clipper' ClipToBounds='True'>
  <Grid.Resources>
    <SolidColorBrush x:Key='Accent' Color='#4CC2FF'/>
    <Style x:Key='Slider' TargetType='Slider'>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='Minimum' Value='0'/><Setter Property='Maximum' Value='100'/>
      <Setter Property='IsMoveToPointEnabled' Value='True'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Slider'>
          <Grid Height='24' Background='Transparent'>
            <Border Height='4' CornerRadius='2' Background='#9A9A9A' VerticalAlignment='Center'/>
            <Track x:Name='PART_Track' VerticalAlignment='Center'>
              <Track.DecreaseRepeatButton>
                <RepeatButton Focusable='False' Command='Slider.DecreaseLarge'>
                  <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
                    <Border Height='4' CornerRadius='2,0,0,2' Background='{StaticResource Accent}'/>
                  </ControlTemplate></RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Focusable='False' Command='Slider.IncreaseLarge'>
                  <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width='20' Height='20' Focusable='False'>
                  <Thumb.Template><ControlTemplate TargetType='Thumb'>
                    <Grid>
                      <Ellipse Fill='#454545' Stroke='#505050' StrokeThickness='1'/>
                      <Ellipse x:Name='Dot' Width='10' Height='10' Fill='{StaticResource Accent}'/>
                    </Grid>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Dot' Property='Width' Value='12'/><Setter TargetName='Dot' Property='Height' Value='12'/></Trigger>
                      <Trigger Property='IsDragging' Value='True'><Setter TargetName='Dot' Property='Width' Value='8'/><Setter TargetName='Dot' Property='Height' Value='8'/></Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate></Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style x:Key='Icon' TargetType='Button'>
      <Setter Property='Focusable' Value='False'/><Setter Property='Foreground' Value='#F2F2F2'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Bd' CornerRadius='4' Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#14FFFFFF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#0AFFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style x:Key='Row' TargetType='Button'>
      <Setter Property='Focusable' Value='False'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Bd' CornerRadius='4' Background='{TemplateBinding Background}' Margin='0,1'>
            <Grid>
              <Border x:Name='Mark' Width='3' Height='16' CornerRadius='1.5' Background='{StaticResource Accent}' HorizontalAlignment='Left' VerticalAlignment='Center' Visibility='{TemplateBinding Tag}'/>
              <ContentPresenter Margin='14,9,12,10'/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#14FFFFFF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#0AFFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
  </Grid.Resources>

  <Grid x:Name='Root' Margin='16' RenderTransformOrigin='0.5,1'>
    <Grid.RenderTransform><TranslateTransform x:Name='Slide'/></Grid.RenderTransform>
    <Border CornerRadius='8' Background='#2C2C2C'>
      <Border.Effect><DropShadowEffect BlurRadius='28' ShadowDepth='8' Direction='270' Opacity='0.5' Color='Black'/></Border.Effect>
    </Border>
    <Border CornerRadius='8' Background='#2C2C2C' BorderBrush='#3F3F3F' BorderThickness='1'>
      <Grid>
        <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>

        <!-- volume -->
        <Grid Margin='16,18,12,18'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
          <Button x:Name='MuteBtn' Style='{StaticResource Icon}' Width='34' Height='34' Margin='-6,0,6,0'>
            <Grid Width='18' Height='18'>
              <Path Data='M9,1.5 C7.6,1.5 6.5,2.6 6.5,4 V9 C6.5,10.4 7.6,11.5 9,11.5 C10.4,11.5 11.5,10.4 11.5,9 V4 C11.5,2.6 10.4,1.5 9,1.5 Z M3.5,8.5 C3.5,11.6 6,14 9,14 C12,14 14.5,11.6 14.5,8.5 M9,14 V16.5 M6,16.5 H12'
                    Stroke='#F2F2F2' StrokeThickness='1.3' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
              <Path x:Name='MuteSlash' Data='M2,2 L16,16' Stroke='#F2F2F2' StrokeThickness='1.4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Visibility='Collapsed'/>
            </Grid>
          </Button>
          <Slider x:Name='Vol' Grid.Column='1' Style='{StaticResource Slider}' VerticalAlignment='Center' Margin='6,0,10,0'/>
          <TextBlock x:Name='VolText' Grid.Column='2' FontSize='12' Foreground='#C8C8C8' VerticalAlignment='Center' Width='30' TextAlignment='Right' Margin='0,0,4,1'/>
          <Button x:Name='ExpandBtn' Grid.Column='3' Style='{StaticResource Icon}' Width='34' Height='34' ToolTip='Escolher a entrada'>
            <Path x:Name='Chevron' Data='M1,1 L5,5 L1,9' Stroke='#F2F2F2' StrokeThickness='1.3' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'
                  RenderTransformOrigin='0.5,0.5'><Path.RenderTransform><RotateTransform x:Name='ChevronRot'/></Path.RenderTransform></Path>
          </Button>
        </Grid>

        <!-- entradas -->
        <StackPanel x:Name='DevicesBox' Grid.Row='1' Margin='8,0,8,10' Visibility='Collapsed'>
          <TextBlock Text='Entrada de áudio' FontSize='12' FontWeight='SemiBold' Foreground='#A8A8A8' Margin='10,0,0,6'/>
          <StackPanel x:Name='Devices'/>
          <TextBlock x:Name='NoDevices' Text='Nenhum microfone encontrado.' FontSize='12' Foreground='#A8A8A8' Margin='10,4,0,4' Visibility='Collapsed'/>
        </StackPanel>

        <!-- rodapé -->
        <Border Grid.Row='2' Background='#1C1C1C' CornerRadius='0,0,7,7' BorderBrush='#383838' BorderThickness='0,1,0,0'>
          <Grid Margin='14,6,8,6'>
            <TextBlock x:Name='DeviceName' FontSize='12' Foreground='#C8C8C8' VerticalAlignment='Center' TextTrimming='CharacterEllipsis' Margin='0,0,40,0'/>
            <Button x:Name='SettingsBtn' Style='{StaticResource Icon}' Width='32' Height='32' HorizontalAlignment='Right' ToolTip='Configurações de som'>
              <Path Width='15' Height='15' Stretch='Uniform' Stroke='#F2F2F2' StrokeThickness='1.2' StrokeLineJoin='Round'
                    Data='M16.20,7.74 L18.38,8.07 L18.38,11.93 L16.20,12.26 L15.98,12.79 L17.29,14.56 L14.56,17.29 L12.79,15.98 L12.26,16.20 L11.93,18.38 L8.07,18.38 L7.74,16.20 L7.21,15.98 L5.44,17.29 L2.71,14.56 L4.02,12.79 L3.80,12.26 L1.62,11.93 L1.62,8.07 L3.80,7.74 L4.02,7.21 L2.71,5.44 L5.44,2.71 L7.21,4.02 L7.74,3.80 L8.07,1.62 L11.93,1.62 L12.26,3.80 L12.79,4.02 L14.56,2.71 L17.29,5.44 L15.98,7.21 Z M12.8,10 A2.8,2.8 0 1 1 7.2,10 A2.8,2.8 0 1 1 12.8,10 Z'/>
            </Button>
          </Grid>
        </Border>
      </Grid>
    </Border>
  </Grid>
</Grid>";

        public event Action MuteChanged;
        public DateTime LastHidden { get; private set; } = DateTime.MinValue;
        readonly Grid _root, _rootInner;
        readonly TranslateTransform _slide;
        readonly RotateTransform _chevron;
        readonly Slider _vol;
        readonly TextBlock _volText, _deviceName, _noDevices;
        readonly Path _slash;
        readonly StackPanel _devicesBox, _devices;
        readonly DispatcherTimer _poll;
        bool _updating, _closing;
        const double ShadowMargin = 16, Gap = 12;

        T F<T>(string n) where T : class => (T)_root.FindName(n);

        public MicFlyout()
        {
            Title = "Microfone";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height; Width = 392;
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            _root = (Grid)XamlReader.Parse(Ui);
            Content = _root;
            _rootInner = F<Grid>("Root"); _slide = F<TranslateTransform>("Slide"); _chevron = F<RotateTransform>("ChevronRot");
            _vol = F<Slider>("Vol"); _volText = F<TextBlock>("VolText"); _deviceName = F<TextBlock>("DeviceName");
            _noDevices = F<TextBlock>("NoDevices"); _slash = F<Path>("MuteSlash");
            _devicesBox = F<StackPanel>("DevicesBox"); _devices = F<StackPanel>("Devices");

            _vol.ValueChanged += (s, e) =>
            {
                _volText.Text = ((int)Math.Round(_vol.Value)).ToString();
                if (!_updating) { Audio.SetVolume((float)(_vol.Value / 100)); if (Audio.Get(out _, out bool m) && m && _vol.Value > 0) { Audio.SetMute(false); RefreshMute(); } }
            };
            _vol.PreviewMouseWheel += (s, e) => { _vol.Value = Math.Clamp(_vol.Value + (e.Delta > 0 ? 2 : -2), 0, 100); e.Handled = true; };
            F<Button>("MuteBtn").Click += (s, e) => { if (Audio.Get(out _, out bool m)) { Audio.SetMute(!m); RefreshMute(); } };
            F<Button>("ExpandBtn").Click += (s, e) => ToggleDevices();
            F<Button>("SettingsBtn").Click += (s, e) =>
            {
                HideFlyout();
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch { }
            };

            Deactivated += (s, e) => HideFlyout();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) HideFlyout(); };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80); // WS_EX_TOOLWINDOW
            };
            SizeChanged += (s, e) => { if (IsVisible) Reposition(); };

            // volume mudado em outro lugar enquanto o painel está aberto
            _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _poll.Tick += (s, e) => { if (Mouse.LeftButton != MouseButtonState.Pressed) RefreshVolume(); };
        }

        // ---------------- conteúdo ----------------

        void RefreshVolume()
        {
            _updating = true;
            try
            {
                if (Audio.Get(out float v, out _)) { _vol.IsEnabled = true; _vol.Value = Math.Round(v * 100); }
                else { _vol.IsEnabled = false; _vol.Value = 0; }
            }
            catch { }
            finally { _updating = false; }
            RefreshMute();
        }

        void RefreshMute()
        {
            bool m = false;
            try { Audio.Get(out _, out m); } catch { }
            _slash.Visibility = m ? Visibility.Visible : Visibility.Collapsed;
            _vol.Opacity = m ? 0.5 : 1;
            F<Button>("MuteBtn").ToolTip = m ? "Ligar o microfone" : "Desligar o microfone";
            MuteChanged?.Invoke();
        }

        void RefreshDevices()
        {
            _devices.Children.Clear();
            var list = Audio.List();
            _noDevices.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var def = list.FirstOrDefault(d => d.IsDefault);
            _deviceName.Text = def?.Name ?? "Sem microfone";
            foreach (var d in list)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var icon = new Path
                {
                    Data = Geometry.Parse("M9,1.5 C7.6,1.5 6.5,2.6 6.5,4 V9 C6.5,10.4 7.6,11.5 9,11.5 C10.4,11.5 11.5,10.4 11.5,9 V4 C11.5,2.6 10.4,1.5 9,1.5 Z M3.5,8.5 C3.5,11.6 6,14 9,14 C12,14 14.5,11.6 14.5,8.5 M9,14 V16.5"),
                    Width = 16, Height = 16, Stretch = Stretch.Uniform, StrokeThickness = 1.3, VerticalAlignment = VerticalAlignment.Center,
                    Stroke = d.IsDefault ? (Brush)_root.FindResource("Accent") : new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)),
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                };
                var text = new TextBlock { Text = d.Name, FontSize = 13, Margin = new Thickness(12, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = d.Name };
                Grid.SetColumn(text, 1);
                row.Children.Add(icon); row.Children.Add(text);
                var b = new Button
                {
                    Style = (Style)_root.FindResource("Row"), Content = row,
                    Background = d.IsDefault ? new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
                    Tag = d.IsDefault ? Visibility.Visible : Visibility.Collapsed
                };
                var id = d.Id;
                b.Click += (s, e) =>
                {
                    try { Audio.SetDefault(id); } catch (Exception ex) { Shell.Log("trocar entrada: " + ex.Message); }
                    RefreshDevices();
                    RefreshVolume();
                };
                _devices.Children.Add(b);
            }
        }

        void ToggleDevices()
        {
            bool open = _devicesBox.Visibility != Visibility.Visible;
            if (open) RefreshDevices();
            _devicesBox.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            _chevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 90 : 0, TimeSpan.FromMilliseconds(150)));
        }

        // ---------------- abrir / fechar ----------------

        POINT _anchor;

        public void Toggle()
        {
            if (IsVisible && !_closing) { HideFlyout(); return; }
            if ((DateTime.Now - LastHidden).TotalMilliseconds < 250) return; // o clique no ícone acabou de fechar
            ShowFlyout();
        }

        public void ShowFlyout()
        {
            GetCursorPos(out _anchor);
            RefreshDevices();
            RefreshVolume();
            _closing = false;
            _rootInner.BeginAnimation(OpacityProperty, null);
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
            _rootInner.Opacity = 0;
            if (!IsVisible) { Left = -32000; Top = -32000; Show(); }
            UpdateLayout();
            Reposition();
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            double from = Math.Min(Math.Max(_rootInner.ActualHeight * 0.35, 80), 220);
            _slide.BeginAnimation(TranslateTransform.YProperty, Spline(from, 0, 300, 0.1, 0.9, 0.2, 1.0));
            _rootInner.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
            _poll.Start();
        }

        public void HideFlyout()
        {
            if (!IsVisible || _closing) return;
            _closing = true;
            _poll.Stop();
            LastHidden = DateTime.Now;
            double to = Math.Min(Math.Max(_rootInner.ActualHeight * 0.25, 60), 160);
            var a = Spline(_slide.Y, to, 160, 0.7, 0.0, 1.0, 0.5);
            a.Completed += (s, e) =>
            {
                if (!_closing) return;
                Hide();
                _closing = false;
                _devicesBox.Visibility = Visibility.Collapsed;
                _chevron.BeginAnimation(RotateTransform.AngleProperty, null);
                _chevron.Angle = 0;
            };
            _slide.BeginAnimation(TranslateTransform.YProperty, a);
            _rootInner.BeginAnimation(OpacityProperty, new DoubleAnimation(_rootInner.Opacity, 0, TimeSpan.FromMilliseconds(160)) { BeginTime = TimeSpan.FromMilliseconds(20) });
        }

        static DoubleAnimationUsingKeyFrames Spline(double from, double to, int ms, double x1, double y1, double x2, double y2)
        {
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new KeySpline(x1, y1, x2, y2)));
            return a;
        }

        void Reposition()
        {
            var mon = MonitorFromPoint(_anchor, 2);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return;
            double scale = GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 && dx > 0 ? dx / 96.0 : 1;
            var wa = mi.rcWork; var b = mi.rcMonitor;
            int w = (int)Math.Round(ActualWidth * scale), h = (int)Math.Round(ActualHeight * scale);
            int margin = (int)Math.Round(ShadowMargin * scale), gap = (int)Math.Round(Gap * scale);
            int x = wa.R - gap - w + margin;
            int y = wa.T > b.T ? wa.T + gap - margin : wa.B - gap - h + margin;
            if (wa.L > b.L) x = wa.L + gap - margin;
            SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), x, y, 0, 0, 0x0001);
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }
}
