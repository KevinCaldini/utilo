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
using System.Windows.Shell;
using System.Windows.Threading;

namespace Utilo.Addons.Microfone
{
    /// <summary>Painel do microfone, no visual das Configurações Rápidas do Windows 11. Sobe da barra de tarefas.</summary>
    public sealed class MicFlyout : Window
    {
        const string Ui = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:u='clr-namespace:Utilo.Addons;assembly=Utilo.Microfone'
      x:Name='Clipper'>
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
      <Setter Property='Focusable' Value='False'/><Setter Property='Foreground' Value='#F2F2F2'/><Setter Property='Background' Value='Transparent'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <u:HoverBorder x:Name='Bd' CornerRadius='4' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></u:HoverBorder>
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
          <u:HoverBorder x:Name='Bd' CornerRadius='6' Background='{TemplateBinding Background}' BorderBrush='#12FFFFFF' BorderThickness='1' Margin='0,0,0,4'>
            <Grid>
              <Border x:Name='Mark' Width='3' Height='16' CornerRadius='1.5' Background='{StaticResource Accent}' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='-1,0,0,0' Visibility='{TemplateBinding Tag}'/>
              <ContentPresenter Margin='13,10,12,11'/>
            </Grid>
          </u:HoverBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#17FFFFFF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#0AFFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
  </Grid.Resources>

  <Grid x:Name='Root'>
    <Grid.RenderTransform><TranslateTransform x:Name='Slide'/></Grid.RenderTransform>
    <Border x:Name='Surface' Background='Transparent'>
      <StackPanel Margin='0,0,0,12'>
        <!-- título, com a engrenagem em cima como nas Configurações Rápidas -->
        <Grid Margin='16,12,10,8'>
          <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
            <Path x:Name='HeadIcon' Data='M9,1.5 C7.6,1.5 6.5,2.6 6.5,4 V9 C6.5,10.4 7.6,11.5 9,11.5 C10.4,11.5 11.5,10.4 11.5,9 V4 C11.5,2.6 10.4,1.5 9,1.5 Z M3.5,8.5 C3.5,11.6 6,14 9,14 C12,14 14.5,11.6 14.5,8.5 M9,14 V16.5 M6,16.5 H12' Width='15' Height='15' Stretch='Uniform' Stroke='#F2F2F2' StrokeThickness='1.3' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' VerticalAlignment='Center'/>
            <TextBlock Text='Microfone' FontSize='14' Foreground='#FFFFFF' Margin='12,0,0,1' VerticalAlignment='Center'/>
          </StackPanel>
          <Button x:Name='SettingsBtn' Style='{StaticResource Icon}' Width='32' Height='32' HorizontalAlignment='Right' ToolTip='Configurações de som'>
            <Path Width='15' Height='15' Stretch='Uniform' Stroke='#F2F2F2' StrokeThickness='1.2' StrokeLineJoin='Round' Data='M16.20,7.74 L18.38,8.07 L18.38,11.93 L16.20,12.26 L15.98,12.79 L17.29,14.56 L14.56,17.29 L12.79,15.98 L12.26,16.20 L11.93,18.38 L8.07,18.38 L7.74,16.20 L7.21,15.98 L5.44,17.29 L2.71,14.56 L4.02,12.79 L3.80,12.26 L1.62,11.93 L1.62,8.07 L3.80,7.74 L4.02,7.21 L2.71,5.44 L5.44,2.71 L7.21,4.02 L7.74,3.80 L8.07,1.62 L11.93,1.62 L12.26,3.80 L12.79,4.02 L14.56,2.71 L17.29,5.44 L15.98,7.21 Z M12.8,10 A2.8,2.8 0 1 1 7.2,10 A2.8,2.8 0 1 1 12.8,10 Z'/>
          </Button>
        </Grid>

        <!-- volume e nível da voz -->
        <Border Margin='12,0,12,0' CornerRadius='6' Background='#0DFFFFFF' BorderBrush='#14FFFFFF' BorderThickness='1' Padding='12,10,14,12'>
          <StackPanel>
            <Grid>
              <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
              <Button x:Name='MuteBtn' Style='{StaticResource Icon}' Width='34' Height='34' Background='#14FFFFFF'>
                <Grid Width='18' Height='18'>
                  <Path Data='M9,1.5 C7.6,1.5 6.5,2.6 6.5,4 V9 C6.5,10.4 7.6,11.5 9,11.5 C10.4,11.5 11.5,10.4 11.5,9 V4 C11.5,2.6 10.4,1.5 9,1.5 Z M3.5,8.5 C3.5,11.6 6,14 9,14 C12,14 14.5,11.6 14.5,8.5 M9,14 V16.5 M6,16.5 H12' Stroke='#F2F2F2' StrokeThickness='1.3' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
                  <Path x:Name='MuteSlash' Data='M2,2 L16,16' Stroke='#F2F2F2' StrokeThickness='1.4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Visibility='Collapsed'/>
                </Grid>
              </Button>
              <Slider x:Name='Vol' Grid.Column='1' Style='{StaticResource Slider}' VerticalAlignment='Center' Margin='12,0,12,0'/>
              <TextBlock x:Name='VolText' Grid.Column='2' FontSize='13' Foreground='#E6E6E6' VerticalAlignment='Center' Width='26' TextAlignment='Right' Margin='0,0,0,1'/>
            </Grid>
            <UniformGrid x:Name='Meter' Rows='1' Margin='2,12,0,0' Height='4'/>
          </StackPanel>
        </Border>

        <!-- entradas -->
        <TextBlock Text='Entrada' FontSize='12' FontWeight='SemiBold' Foreground='#B8B8B8' Margin='16,14,0,8'/>
        <StackPanel x:Name='DevicesBox' Margin='12,0,12,0'>
          <StackPanel x:Name='Devices'/>
          <TextBlock x:Name='NoDevices' Text='Nenhum microfone encontrado.' FontSize='13' Foreground='#C8C8C8' Margin='4,4,0,4' Visibility='Collapsed'/>
        </StackPanel>
      </StackPanel>
    </Border>
  </Grid>
</Grid>";

        public event Action MuteChanged;
        public DateTime LastHidden { get; private set; } = DateTime.MinValue;
        readonly Grid _root, _rootInner;
        readonly TranslateTransform _slide;
        readonly Slider _vol;
        readonly TextBlock _volText, _noDevices;
        readonly UniformGrid _meter;
        readonly DispatcherTimer _meterTick;
        const int Bars = 28;
        readonly Path _slash;
        readonly StackPanel _devicesBox, _devices;
        bool _listAnimating;
        readonly DispatcherTimer _poll, _guard;
        bool _updating, _closing, _animating;
        const double Gap = 12;
        readonly Border _surface;
        DateTime _shownAt;
        int _tx, _ty, _animGen;

        T F<T>(string n) where T : class => (T)_root.FindName(n);

        public MicFlyout()
        {
            Title = "Microfone";
            WindowStyle = WindowStyle.SingleBorderWindow; AllowsTransparency = false; Background = Brushes.Transparent;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height; Width = 360;
            // a largura é fixa: se algo de fora mexer nela (na primeira vez que a janela aparece), volta na hora
            SizeChanged += (_, e) =>
            {
                if (Math.Abs(ActualWidth - 360) < 1) return;
                Trace($"largura mudou para {ActualWidth:0}: volta para 360");
                Dispatcher.BeginInvoke(new Action(() => { if (Math.Abs(ActualWidth - 360) >= 1) { Width = 360; SizeToContent = SizeToContent.Height; } }), DispatcherPriority.Send);
            };
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            _root = (Grid)XamlReader.Parse(Ui);
            Content = _root;
            _rootInner = F<Grid>("Root"); _surface = F<Border>("Surface"); _slide = F<TranslateTransform>("Slide");
            _vol = F<Slider>("Vol"); _volText = F<TextBlock>("VolText"); _meter = F<UniformGrid>("Meter");
            _noDevices = F<TextBlock>("NoDevices"); _slash = F<Path>("MuteSlash");
            _devicesBox = F<StackPanel>("DevicesBox"); _devices = F<StackPanel>("Devices");
            for (int i = 0; i < Bars; i++)
                _meter.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 3, 0), Background = Off });
            _meterTick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
            _meterTick.Tick += (s, e) => PaintMeter();

            _vol.ValueChanged += (s, e) =>
            {
                _volText.Text = ((int)Math.Round(_vol.Value)).ToString();
                // só grava no Windows quando é a pessoa mexendo no controle (nunca ao abrir ou atualizar o painel)
                if (!_updating && (_vol.IsMouseOver || _vol.IsMouseCaptureWithin)) { Audio.SetVolume((float)(_vol.Value / 100)); if (Audio.Get(out _, out bool m) && m && _vol.Value > 0) { Audio.SetMute(false); RefreshMute(); } }
            };
            _vol.PreviewMouseWheel += (s, e) => { _vol.Value = Math.Clamp(_vol.Value + (e.Delta > 0 ? 2 : -2), 0, 100); e.Handled = true; };
            F<Button>("MuteBtn").Click += (s, e) => { if (Audio.Get(out _, out bool m)) { Audio.SetMute(!m); RefreshMute(); } };
            PreviewMouseLeftButtonDown += (s, e) => Trace("clique em " + DescribeHit(e.OriginalSource as DependencyObject));
            F<Button>("SettingsBtn").Click += (s, e) =>
            {
                HideFlyout();
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            };

            Deactivated += (s, e) =>
            {
                Trace($"perdeu o foco {(DateTime.Now - _shownAt).TotalMilliseconds:0} ms depois de abrir");
                // logo depois de abrir o Windows às vezes tira o foco por um instante (o clique no ícone)
                if ((DateTime.Now - _shownAt).TotalMilliseconds < 350 && !_closing)
                {
                    Dispatcher.BeginInvoke(new Action(() => { if (!_closing && IsVisible) { Activate(); SetForegroundWindow(new WindowInteropHelper(this).Handle); } }), DispatcherPriority.Input);
                    return;
                }
                HideFlyout();
            };
            // trava de segurança: se o painel ficou aberto sem foco (trocou de janela bem na hora de abrir), fecha
            _guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _guard.Tick += (s, e) =>
            {
                if (!IsVisible) { _guard.Stop(); return; }
                if (_closing || _animating || (DateTime.Now - _shownAt).TotalMilliseconds < 700) return;
                if (GetForegroundWindow() != new WindowInteropHelper(this).Handle) { Trace("sem foco: fechando pela trava"); HideFlyout(); }
            };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) HideFlyout(); };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80); // WS_EX_TOOLWINDOW
                ApplyBackdrop(h);
                SemSombra.Painel(this, 3);
                // registro: mostra se o clique chega na janela (antes de qualquer coisa do WPF)
                HwndSource.FromHwnd(h)?.AddHook((IntPtr hw, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                {
                    if (msg == 0x201) Trace($"WM_LBUTTONDOWN em x={(short)((long)lp & 0xFFFF)} y={(short)(((long)lp >> 16) & 0xFFFF)}");
                    else if (msg == 0x21) Trace("WM_MOUSEACTIVATE");
                    return IntPtr.Zero;
                });
            };
            Activated += (s, e) => Trace("ganhou o foco");
            SizeChanged += (s, e) => KeepAboveTaskbar();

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
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            finally { _updating = false; }
            RefreshMute();
        }

        void RefreshMute()
        {
            bool m = false;
            try { Audio.Get(out _, out m); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _slash.Visibility = m ? Visibility.Visible : Visibility.Collapsed;
            _vol.Opacity = m ? 0.5 : 1;
            F<Button>("MuteBtn").ToolTip = m ? "Ligar o microfone" : "Desligar o microfone";
            MuteChanged?.Invoke();
        }

        int _devGen;
        async void RefreshDevices()
        {
            int gen = ++_devGen;
            System.Collections.Generic.List<MicDevice> list;
            try { list = await System.Threading.Tasks.Task.Run(() => Audio.List()); }
            catch (Exception ex) { Shell.Log("listar entradas: " + ex.Message); return; }
            if (gen != _devGen) return;
            _devices.Children.Clear();
            _noDevices.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var d in list)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                if (d.IsDefault)
                {
                    var check = new Path { Data = Geometry.Parse("M1,5 L4.5,8.5 L11,1.5"), Stroke = Accent, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 1, 2, 0) };
                    Grid.SetColumn(check, 2); row.Children.Add(check);
                }
                var icon = new Path
                {
                    Data = Geometry.Parse("M9,1.5 C7.6,1.5 6.5,2.6 6.5,4 V9 C6.5,10.4 7.6,11.5 9,11.5 C10.4,11.5 11.5,10.4 11.5,9 V4 C11.5,2.6 10.4,1.5 9,1.5 Z M3.5,8.5 C3.5,11.6 6,14 9,14 C12,14 14.5,11.6 14.5,8.5 M9,14 V16.5"),
                    Width = 16, Height = 16, Stretch = Stretch.Uniform, StrokeThickness = 1.3, VerticalAlignment = VerticalAlignment.Center,
                    Stroke = Brushes.White,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                };
                var text = new TextBlock { Text = d.Name, FontSize = 13, FontWeight = FontWeights.Normal, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)), Margin = new Thickness(10, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = d.Name };
                Grid.SetColumn(text, 1);
                row.Children.Add(icon); row.Children.Add(text);
                var b = new Button
                {
                    Style = (Style)_root.FindResource("Row"), Content = row,
                    Background = new SolidColorBrush(Color.FromArgb(d.IsDefault ? (byte)0x14 : (byte)0x0B, 0xFF, 0xFF, 0xFF)),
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

        static readonly SolidColorBrush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)));
        static readonly SolidColorBrush Off = Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)));
        static readonly SolidColorBrush AccentLight = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0x5F, 0xB8)));
        static readonly SolidColorBrush OffLight = Freeze(new SolidColorBrush(Color.FromArgb(0x1F, 0x00, 0x00, 0x00)));
        static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
        double _level;

        // nível da voz em bolinhas, como na prévia da Loja: sobe rápido e desce suave
        void PaintMeter()
        {
            bool muted = false; try { Audio.Get(out _, out muted); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            double peak = muted ? 0 : Math.Sqrt(Math.Clamp(Audio.Peak(), 0f, 1f));
            _level = peak > _level ? peak : Math.Max(peak, _level - 0.06);
            int lit = (int)Math.Round(_level * Bars);
            bool light = ThemeKit.Light;
            var on = light ? AccentLight : Accent; var off = light ? OffLight : Off;
            for (int i = 0; i < Bars; i++) ((Border)_meter.Children[i]).Background = i < lit ? on : off;
        }

        // ---------------- abrir / fechar ----------------

        POINT _anchor;

        public void Toggle()
        {
            if (IsVisible && !_closing) { HideFlyout(); return; }
            if ((DateTime.Now - LastHidden).TotalMilliseconds < 250) return; // o clique no ícone acabou de fechar
            ShowFlyout();
        }

        static string DescribeHit(DependencyObject d)
        {
            for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is FrameworkElement f && !string.IsNullOrEmpty(f.Name) && f.Name != "Bd") return f.Name;
            return "?";
        }

        void Trace(string what) => Shell.Log($"painel: {what} (visível={IsVisible}, fechando={_closing}, animando={_animating})");

        public void ShowFlyout()
        {
            Trace("abrir");
            GetCursorPos(out _anchor);
            RefreshDevices();
            RefreshVolume();
            bool wasVisible = IsVisible && !_closing;
            _closing = false;
            _shownAt = DateTime.Now;
            if (!wasVisible) { _level = 0; Audio.StartMeter(); _meterTick.Start(); }
            // largura fixa do painel: nada de fora (troca de tema, DPI) pode deixar ele estreito
            if (SizeToContent != SizeToContent.Height) SizeToContent = SizeToContent.Height;
            if (Math.Abs(Width - 360) > 0.5) Width = 360;
            if (!IsVisible) { Left = -32000; Top = -32000; Show(); }
            if (Math.Abs(ActualWidth - 360) >= 1) { Width = 360; SizeToContent = SizeToContent.Height; }
            SlideAnimator.Cloak(new WindowInteropHelper(this).Handle, false);
            UpdateLayout();
            double scale = Scale(out _, out _);
            int px = (int)Math.Round(Math.Min(Math.Max(ActualHeight * 0.4, 90), 260) * scale);
            int from = TaskbarOnTop() ? -px : px;
            if (!wasVisible) { ComputeTarget(); MoveTo(_ty + from); }
            Activate();
            bool fg = SetForegroundWindow(new WindowInteropHelper(this).Handle);
            var cap = GetCapture();
            Trace($"na frente={fg}, captura do mouse={(cap == IntPtr.Zero ? "ninguém" : Shell.ClassOf(cap))}");
            if (!wasVisible) StartSlide(true, from, 0, 230);
            _poll.Start();
            _guard.Start();
        }

        public void HideFlyout()
        {
            Trace("fechar, chamado por " + (new System.Diagnostics.StackTrace(1, false).GetFrame(0)?.GetMethod()?.Name ?? "?"));
            if (!IsVisible || _closing) return;
            _closing = true;
            _poll.Stop();
            LastHidden = DateTime.Now;
            double scale = Scale(out _, out _);
            // fecha descendo o painel inteiro para trás da barra (com a altura de agora, lista aberta ou não)
            int px = (int)Math.Round((ActualHeight + Gap) * scale);
            StartSlide(false, 0, TaskbarOnTop() ? -px : px, 190);
        }

        readonly SlideAnimator _anim = new();

        // Igual ao Utilo: a janela inteira desliza por baixo da barra de tarefas, com trava contra ficar parada no meio.
        void StartSlide(bool opening, int fromOffset, int toOffset, double ms)
        {
            ++_animGen;
            _animating = true;
            ComputeTarget();
            var h = new WindowInteropHelper(this).Handle;
            var tray = FindWindow("Shell_TrayWnd", null);
            IntPtr after = tray != IntPtr.Zero && (GetWindowLong(tray, -20) & 0x8) != 0 ? tray : new IntPtr(-1);
            int startY = opening ? _ty + fromOffset : (GetWindowRect(h, out var r) ? r.T : _ty);
            Trace($"animação {(opening ? "abrir" : "fechar")} de {startY} até {_ty + toOffset}");
            _anim.Start(h, after, _tx, startY, _ty + toOffset, ms, opening, () =>
            {
                _animating = false;
                Trace($"animação {(opening ? "abrir" : "fechar")} terminou");
                if (opening) { if (!_closing) { ComputeTarget(); MoveTo(_ty); } return; }
                if (!_closing) return;
                SlideAnimator.Cloak(h, true);
                Hide();
                Trace("escondido");
                _closing = false;
                _meterTick.Stop(); Audio.StopMeter();
            });
        }

        // quando o conteúdo muda de altura (lista de entradas), o painel cresce para cima, nunca para baixo da barra
        void KeepAboveTaskbar()
        {
            if (!IsVisible || _closing || _listAnimating) return;
            UpdateLayout();
            if (!_animating) { ComputeTarget(); MoveTo(_ty); }
            Dispatcher.BeginInvoke(new Action(() => { if (IsVisible && !_closing && !_animating) { ComputeTarget(); MoveTo(_ty); } }), DispatcherPriority.Loaded);
            if (GetWindowRect(new WindowInteropHelper(this).Handle, out var r)) Trace($"altura agora {r.B - r.T}px, topo {r.T}");
        }

        void MoveTo(int y)
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            SetWindowPos(new WindowInteropHelper(this).Handle, tray != IntPtr.Zero && (GetWindowLong(tray, -20) & 0x8) != 0 ? tray : new IntPtr(-1), _tx, y, 0, 0, 0x0001 | 0x0010);
        }

        double Scale(out RECT wa, out RECT b)
        {
            var mon = MonitorFromPoint(_anchor, 2);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(mon, ref mi);
            wa = mi.rcWork; b = mi.rcMonitor;
            return GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 && dx > 0 ? dx / 96.0 : 1;
        }

        bool TaskbarOnTop() { Scale(out _, out var b); return TaskbarEdge(b) == 'T'; }

        /// <summary>
        /// Em que borda está a barra de tarefas, pela própria janela dela. Pela área de trabalho não dá: a reserva das bordas
        /// da Moldura de tela (e outras barras) também tira espaço de cima e da esquerda.
        /// </summary>
        static char TaskbarEdge(RECT b)
        {
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                IntPtr h = IntPtr.Zero;
                while ((h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                {
                    if (!GetWindowRect(h, out var r)) continue;
                    int cx = (r.L + r.R) / 2, cy = (r.T + r.B) / 2;
                    if (cx < b.L || cx >= b.R || cy < b.T || cy >= b.B) continue;
                    if (r.R - r.L >= r.B - r.T) return cy < (b.T + b.B) / 2 ? 'T' : 'B';
                    return cx < (b.L + b.R) / 2 ? 'L' : 'R';
                }
            }
            return 'B';
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

        void ComputeTarget()
        {
            double scale = Scale(out var wa, out var b);
            int w = (int)Math.Round(ActualWidth * scale), h = (int)Math.Round(ActualHeight * scale);
            int gap = (int)Math.Round(Gap * scale);
            int x = wa.R - gap - w;
            char edge = TaskbarEdge(b);
            int y = edge == 'T' ? wa.T + gap : wa.B - gap - h;
            if (edge == 'L') x = wa.L + gap;
            if (y < wa.T) y = wa.T;
            _tx = x; _ty = y;
        }

        // fundo acrílico das Configurações Rápidas do Windows 11 (o mesmo do Vitals)
        void ApplyBackdrop(IntPtr h)
        {
            bool ok = false;
            try
            {
                int v = 1; DwmSetWindowAttribute(h, 20, ref v, 4);         // modo escuro
                v = 3; DwmSetWindowAttribute(h, 33, ref v, 4);             // canto pequeno = sombra quase nula (CLAUDE.md)
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    v = 3; ok = DwmSetWindowAttribute(h, 38, ref v, 4) == 0; // acrílico transitório
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            SetWindowLong(h, -16, GetWindowLong(h, -16) & ~(0x00080000 | 0x00020000 | 0x00010000)); // sem botões de janela
            _surface.Background = ok ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24)) : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetCapture();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);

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
