using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Utilo.Addons.Espiar
{
    /// <summary>Janela de prévia no estilo do Windows 11 (fundo Acrylic, cantos arredondados, animação nativa).</summary>
    public sealed class PreviewWindow : Window
    {
        const string Ui = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:u='clr-namespace:Utilo.Addons;assembly=Utilo.Espiar'>
  <Grid.Resources>
    <Style x:Key='Pill' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <u:HoverBorder x:Name='Bd' CornerRadius='8' Background='#14FFFFFF' BorderBrush='{DynamicResource Utilo.Borda.Cartao}' BorderThickness='1' Padding='12,4,12,5'>
            <ContentPresenter TextElement.Foreground='#F2F2F2' TextElement.FontSize='12' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </u:HoverBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#22FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style x:Key='Icon' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/><Setter Property='Width' Value='32'/><Setter Property='Height' Value='28'/>
      <Setter Property='Foreground' Value='#D0D0D0'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <u:HoverBorder x:Name='Bd' CornerRadius='8' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></u:HoverBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#14FFFFFF'/><Setter Property='Foreground' Value='#FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='12'/><Setter Property='MinWidth' Value='0'/><Setter Property='Height' Value='12'/><Setter Property='MinHeight' Value='0'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
                <Border x:Name='T' CornerRadius='1.5' Background='#80FFFFFF' Width='3' HorizontalAlignment='Right' Margin='0,2,3,2'/>
                <ControlTemplate.Triggers>
                  <DataTrigger Binding='{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollBar}}' Value='True'>
                    <Setter TargetName='T' Property='Width' Value='6'/><Setter TargetName='T' Property='CornerRadius' Value='3'/>
                  </DataTrigger>
                </ControlTemplate.Triggers>
              </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value></Setter>
      <Style.Triggers>
        <Trigger Property='Orientation' Value='Horizontal'><Setter Property='Template'><Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='Transparent'>
              <Track x:Name='PART_Track'>
                <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
                  <Border CornerRadius='1.5' Background='#80FFFFFF' Height='3' VerticalAlignment='Bottom' Margin='2,0,2,3'/>
                </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value></Setter></Trigger>
      </Style.Triggers>
    </Style>
  </Grid.Resources>
  <Grid.RowDefinitions><RowDefinition Height='44'/><RowDefinition Height='*'/></Grid.RowDefinitions>

  <Grid x:Name='Header' Background='Transparent' Margin='14,0,8,0'>
    <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
    <Image x:Name='SmallIcon' Width='18' Height='18' VerticalAlignment='Center' RenderOptions.BitmapScalingMode='HighQuality'/>
    <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center' Margin='10,0,10,1'>
      <TextBlock x:Name='NameText' FontSize='13' Foreground='#F2F2F2' TextTrimming='CharacterEllipsis'/>
      <TextBlock x:Name='InfoText' FontSize='12' Foreground='#9C9C9C' Margin='10,0,0,0' VerticalAlignment='Center'/>
    </StackPanel>
    <Button x:Name='OpenButton' Grid.Column='2' Style='{StaticResource Pill}' VerticalAlignment='Center' Margin='0,0,6,0'/>
    <Border x:Name='Engrenagem' Grid.Column='3'/>
    <Button x:Name='CloseButton' Grid.Column='4' Style='{StaticResource Icon}' ToolTip='Fechar (Espaço)'>
      <Path Width='10' Height='10' Stretch='Uniform' Data='M1,1 L11,11 M11,1 L1,11' StrokeThickness='1.3' StrokeStartLineCap='Round' StrokeEndLineCap='Round'
            Stroke='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}'/>
    </Button>
  </Grid>

  <Grid x:Name='Body' Grid.Row='1'>
    <Image x:Name='Picture' Margin='12,0,12,12' Stretch='Uniform' StretchDirection='DownOnly' RenderOptions.BitmapScalingMode='HighQuality' Visibility='Collapsed'/>
    <Border x:Name='TextHost' Margin='12,0,12,12' CornerRadius='8' Background='#CC1B1B1B' BorderBrush='{DynamicResource Utilo.Borda.Cartao}' BorderThickness='1' Visibility='Collapsed'>
      <TextBox x:Name='TextView' IsReadOnly='True' Background='Transparent' BorderThickness='0' Foreground='#E6E6E6' Padding='10,8'
               FontFamily='Cascadia Mono, Consolas' FontSize='12.5' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Auto'
               CaretBrush='Transparent' SelectionBrush='#4CC2FF' IsUndoEnabled='False'/>
    </Border>
    <Border x:Name='WebHost' Margin='8,0,8,8' Visibility='Collapsed'/>
    <StackPanel x:Name='InfoCard' VerticalAlignment='Center' HorizontalAlignment='Center' Margin='24,0,24,28' Visibility='Collapsed'>
      <Image x:Name='BigIcon' Width='128' Height='128' RenderOptions.BitmapScalingMode='HighQuality'/>
      <TextBlock x:Name='BigName' FontSize='16' FontWeight='SemiBold' Foreground='#F2F2F2' HorizontalAlignment='Center' Margin='0,14,0,0' TextTrimming='CharacterEllipsis' MaxWidth='440'/>
      <TextBlock x:Name='BigType' FontSize='12' Foreground='#A8A8A8' HorizontalAlignment='Center' Margin='0,6,0,0'/>
      <TextBlock x:Name='BigDate' FontSize='12' Foreground='#A8A8A8' HorizontalAlignment='Center' Margin='0,3,0,0'/>
    </StackPanel>
  </Grid>
</Grid>";

        readonly Grid _root;
        readonly Image _smallIcon, _picture, _bigIcon;
        readonly TextBlock _name, _info, _bigName, _bigType, _bigDate;
        readonly Button _open;
        readonly Border _textHost, _webHost;
        readonly TextBox _text;
        readonly StackPanel _infoCard;
        WebView2 _web;
        Task _webReady;

        List<string> _order = new();
        int _index;
        string _path;
        IntPtr _explorer;
        public IntPtr Handle { get; private set; }

        public PreviewWindow(string dir)
        {
            Title = "Espiar";
            SmoothWheel.Attach(this);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            _root = (Grid)XamlReader.Parse(Ui);
            var fundo = new Border { Child = _root };
            SemMoldura.Riscar(fundo);
            Content = fundo;
            T F<T>(string n) where T : class => (T)_root.FindName(n);
            _smallIcon = F<Image>("SmallIcon"); _picture = F<Image>("Picture"); _bigIcon = F<Image>("BigIcon");
            _name = F<TextBlock>("NameText"); _info = F<TextBlock>("InfoText");
            _bigName = F<TextBlock>("BigName"); _bigType = F<TextBlock>("BigType"); _bigDate = F<TextBlock>("BigDate");
            _open = F<Button>("OpenButton"); _textHost = F<Border>("TextHost"); _webHost = F<Border>("WebHost");
            _text = F<TextBox>("TextView"); _infoCard = F<StackPanel>("InfoCard");
            var close = F<Button>("CloseButton");
            F<Border>("Engrenagem").Child = Aparencia.Icone(32, 14);
            _open.Click += (s, e) => OpenCurrent();
            close.Click += (s, e) => HidePreview(true);

            // o navegador é uma janela do Windows por dentro desta: a curva dele sai de um recorte
            _webHost.SizeChanged += (s, e) => RecortarWeb();

            SourceInitialized += (s, e) =>
            {
                Handle = new WindowInteropHelper(this).Handle;
                new SemMoldura(this, false);
                Vidro.Vestir(this, fundo);
                HwndSource.FromHwnd(Handle)?.AddHook(Bordas);
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Space || e.Key == Key.Escape) { HidePreview(true); e.Handled = true; }
                else if (e.Key == Key.Left) { Step(-1); e.Handled = true; }
                else if (e.Key == Key.Right) { Step(1); e.Handled = true; }
                else if (e.Key == Key.Enter) { OpenCurrent(); e.Handled = true; }
            };
            Closing += (s, e) => { if (!_forGood) { e.Cancel = true; HidePreview(true); } };
        }

        bool _forGood;
        public void CloseForGood() { _forGood = true; try { _web?.Dispose(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } Close(); }

        // ---------------- mostrar ----------------

        public void ShowFor(string path, List<string> order, IntPtr explorer)
        {
            _explorer = explorer;
            _order = order.Count > 0 ? order : new List<string> { path };
            _index = Math.Max(0, _order.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
            Load(path);
        }

        public void Step(int d)
        {
            if (_order.Count < 2) return;
            _index = (_index + d + _order.Count) % _order.Count;
            Load(_order[_index]);
        }

        public void OpenCurrent()
        {
            if (_path == null) return;
            var p = _path;
            HidePreview(false);
            try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch (Exception ex) { Shell.Log("abrir arquivo: " + ex.Message); }
        }

        public void HidePreview(bool backToExplorer)
        {
            if (backToExplorer && Aparencia.Aberta) { Aparencia.Fechar(); return; }     // Esc e Espaço fecham primeiro a janelinha da engrenagem
            if (!IsVisible) return;
            StopWeb();
            Hide();
            _picture.Source = null;
            _text.Text = "";
            if (backToExplorer && _explorer != IntPtr.Zero) Shell.SetForegroundWindow(_explorer);
        }

        /// <summary>Sem a moldura do Windows, quem diz onde a janela estica (6 px da borda) e onde ela é arrastada (o cabeçalho) é ela mesma.</summary>
        IntPtr Bordas(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            if (msg != 0x0084 /*WM_NCHITTEST*/) return IntPtr.Zero;
            var p = PointFromScreen(new Point((short)(l.ToInt64() & 0xFFFF), (short)((l.ToInt64() >> 16) & 0xFFFF)));
            const double b = 6;
            int x = p.X < b ? 1 : p.X >= ActualWidth - b ? 2 : 0, y = p.Y < b ? 3 : p.Y >= ActualHeight - b ? 6 : 0;
            int onde = x + y > 0 ? 9 + x + y /*HTLEFT 10 … HTBOTTOMRIGHT 17*/ : p.Y < 44 && !NoBotao(p) ? 2 /*HTCAPTION*/ : 1 /*HTCLIENT*/;
            tratada = true;
            return new IntPtr(onde);
        }

        bool NoBotao(Point p)
        {
            for (var d = InputHitTest(p) as DependencyObject; d != null; d = System.Windows.Media.VisualTreeHelper.GetParent(d)) if (d is Button) return true;
            return false;
        }

        void RecortarWeb()
        {
            if (_web is not { ActualWidth: > 0 } || _web.Handle == IntPtr.Zero) return;
            SemSombra.Recortar(_web.Handle, _web.ActualWidth, _web.ActualHeight, SemMoldura.Raio, System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
        }

        enum Kind { Image, Web, Text, Info }

        static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".tif", ".tiff", ".ico", ".heic", ".heif", ".jxr", ".dds" };
        static readonly HashSet<string> WebImageExt = new(StringComparer.OrdinalIgnoreCase) { ".gif", ".webp", ".avif", ".svg" };
        static readonly HashSet<string> VideoExt = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".m4v", ".webm", ".mkv", ".mov", ".ogv" };
        static readonly HashSet<string> AudioExt = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg", ".opus", ".weba" };
        static readonly HashSet<string> DocExt = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".html", ".htm", ".xhtml", ".mht", ".mhtml" };
        static readonly HashSet<string> TextExt = new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".log", ".md", ".markdown", ".json", ".jsonc", ".xml", ".csv", ".tsv", ".ini", ".cfg", ".conf", ".yml", ".yaml", ".toml",
            ".cs", ".csproj", ".sln", ".xaml", ".js", ".mjs", ".cjs", ".ts", ".tsx", ".jsx", ".py", ".java", ".kt", ".c", ".cpp", ".cc", ".h", ".hpp",
            ".go", ".rs", ".rb", ".php", ".sh", ".bash", ".bat", ".cmd", ".ps1", ".psm1", ".sql", ".css", ".scss", ".less", ".vue", ".svelte",
            ".swift", ".lua", ".r", ".gradle", ".properties", ".gitignore", ".gitattributes", ".editorconfig", ".env", ".reg", ".nfo", ".srt",
            ".vtt", ".ass", ".nsi", ".iss", ".inf", ".manifest", ".config", ".dart", ".pl", ".vb", ".fs", ".asm", ".m3u", ".m3u8", ".diff", ".patch"
        };

        void Load(string path)
        {
            _path = path;
            bool isDir = Directory.Exists(path);
            var ext = isDir ? "" : Path.GetExtension(path);
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            if (string.IsNullOrEmpty(name)) name = path;
            _name.Text = name;
            _smallIcon.Source = ShellThumb.Get(path, 32, iconOnly: true);
            _open.Content = isDir ? "Abrir pasta" : "Abrir";
            long size = 0;
            try { if (!isDir) size = new FileInfo(path).Length; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _info.Text = _order.Count > 1 ? $"{_index + 1} de {_order.Count}" : (isDir ? "" : FormatSize(size));

            Kind kind = Kind.Info;
            double natW = 0, natH = 0;
            if (!isDir && ImageExt.Contains(ext))
            {
                var img = LoadImage(path, out natW, out natH);
                if (img != null) { _picture.Source = img; kind = Kind.Image; }
            }
            else if (!isDir && (WebImageExt.Contains(ext) || VideoExt.Contains(ext) || AudioExt.Contains(ext) || DocExt.Contains(ext))) kind = Kind.Web;
            if (kind == Kind.Info && !isDir && (TextExt.Contains(ext) || (size > 0 && size < 2_000_000 && LooksLikeText(path))))
            {
                var txt = ReadText(path);
                if (txt != null) { _text.Text = txt; _text.ScrollToHome(); kind = Kind.Text; }
            }

            _picture.Visibility = kind == Kind.Image ? Visibility.Visible : Visibility.Collapsed;
            _textHost.Visibility = kind == Kind.Text ? Visibility.Visible : Visibility.Collapsed;
            _webHost.Visibility = kind == Kind.Web ? Visibility.Visible : Visibility.Collapsed;
            _infoCard.Visibility = kind == Kind.Info ? Visibility.Visible : Visibility.Collapsed;
            if (kind != Kind.Web) StopWeb();
            if (kind != Kind.Image) _picture.Source = null;
            if (kind == Kind.Info) FillInfo(path, isDir, size);

            // tamanho da janela de acordo com o conteúdo
            var wa = WorkArea(_explorer, out double scale);
            double maxW = wa.Width * 0.86, maxH = wa.Height * 0.86;
            double w, h;
            switch (kind)
            {
                case Kind.Image:
                    double iw = natW / scale, ih = natH / scale;
                    double k = Math.Min(1, Math.Min((maxW - 24) / Math.Max(iw, 1), (maxH - 56) / Math.Max(ih, 1)));
                    w = Math.Max(420, iw * k + 24); h = Math.Max(300, ih * k + 56);
                    break;
                case Kind.Web when AudioExt.Contains(ext): w = 640; h = 200; break;
                case Kind.Web when VideoExt.Contains(ext): w = Math.Min(1100, maxW); h = Math.Min((w - 16) * 9 / 16 + 52, maxH); break;
                case Kind.Web: w = Math.Min(980, maxW); h = Math.Min(860, maxH); break;
                case Kind.Text: w = Math.Min(900, maxW); h = Math.Min(720, maxH); break;
                default: w = 520; h = 380; break;
            }
            w = Math.Min(w, maxW); h = Math.Min(h, maxH);
            Width = w; Height = h;
            Left = wa.Left + (wa.Width - w) / 2;
            Top = wa.Top + (wa.Height - h) / 2;

            if (!IsVisible) { _root.Opacity = 0; Show(); Appear(); }
            BringToFront();
            if (kind == Kind.Web) _ = NavigateAsync(path);
            else Focus();
        }

        // aparece como as janelas do Windows 11: sobe um pouco e clareia, rápido e suave
        void Appear()
        {
            var t = new System.Windows.Media.TranslateTransform(0, 12);
            _root.RenderTransform = t;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(220);
            _root.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, d) { EasingFunction = ease });
            t.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(12, 0, d) { EasingFunction = ease });
        }

        // Traz a prévia para a frente de verdade. O Windows só deixa quem está na frente passar o foco,
        // então junta por um instante com a linha do Explorador (que está na frente) para poder passar.
        void BringToFront()
        {
            var me = new WindowInteropHelper(this).Handle;
            var fg = GetForegroundWindow();
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, IntPtr.Zero) : 0;
            uint myThread = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != myThread && AttachThreadInput(myThread, fgThread, true);
            try
            {
                SetWindowPos(me, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002); // por cima de tudo...
                SetWindowPos(me, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002); // ...e volta a ser janela normal, já na frente
                BringWindowToTop(me);
                SetForegroundWindow(me);
                Activate();
            }
            finally { if (attached) AttachThreadInput(myThread, fgThread, false); }
            if (GetForegroundWindow() != me) Shell.Log("prévia: o Windows não deixou vir para a frente");
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        // ---------------- conteúdo ----------------

        static BitmapSource LoadImage(string path, out double w, out double h)
        {
            w = h = 0;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(path);
                bi.EndInit();
                bi.Freeze();
                w = bi.PixelWidth; h = bi.PixelHeight;
                return bi;
            }
            catch (Exception ex) { Shell.Log("imagem: " + ex.Message); return null; }
        }

        static bool LooksLikeText(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                var buf = new byte[(int)Math.Min(fs.Length, 8192)];
                int n = fs.Read(buf, 0, buf.Length);
                if (n == 0) return false;
                if (n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF))) return true;
                int ctrl = 0;
                for (int i = 0; i < n; i++)
                {
                    if (buf[i] == 0) return false;
                    if (buf[i] < 9 || (buf[i] > 13 && buf[i] < 32 && buf[i] != 27)) ctrl++;
                }
                return ctrl < n / 100 + 1;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        static string ReadText(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                var buf = new byte[(int)Math.Min(fs.Length, 1_000_000)];
                int n = fs.Read(buf, 0, buf.Length);
                string s;
                if (n >= 2 && buf[0] == 0xFF && buf[1] == 0xFE) s = Encoding.Unicode.GetString(buf, 2, n - 2);
                else if (n >= 2 && buf[0] == 0xFE && buf[1] == 0xFF) s = Encoding.BigEndianUnicode.GetString(buf, 2, n - 2);
                else
                {
                    int off = n >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF ? 3 : 0;
                    try { s = new UTF8Encoding(false, true).GetString(buf, off, n - off); }
                    catch (DecoderFallbackException) { s = Encoding.Latin1.GetString(buf, off, n - off); }
                }
                if (fs.Length > n) s += "\n\n…";
                return s.Replace("\t", "    ");
            }
            catch (Exception ex) { Shell.Log("texto: " + ex.Message); return null; }
        }

        void FillInfo(string path, bool isDir, long size)
        {
            _bigIcon.Source = ShellThumb.Get(path, 256, iconOnly: false);
            _bigName.Text = _name.Text;
            var pt = new CultureInfo("pt-BR");
            if (isDir)
            {
                int count = 0;
                try { count = Directory.EnumerateFileSystemEntries(path).Take(100000).Count(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                _bigType.Text = count == 1 ? "Pasta · 1 item" : $"Pasta · {count.ToString("N0", pt)} itens";
            }
            else _bigType.Text = ShellThumb.TypeName(path) + " · " + FormatSize(size);
            try
            {
                var t = isDir ? Directory.GetLastWriteTime(path) : File.GetLastWriteTime(path);
                _bigDate.Text = "Modificado em " + t.ToString("dd/MM/yyyy 'às' HH:mm", pt);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); _bigDate.Text = ""; }
        }

        static string FormatSize(long b)
        {
            var pt = new CultureInfo("pt-BR");
            if (b < 1024) return b + " bytes";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#", pt) + " KB";
            if (b < 1024L * 1024 * 1024) return (b / 1024.0 / 1024).ToString("0.#", pt) + " MB";
            return (b / 1024.0 / 1024 / 1024).ToString("0.##", pt) + " GB";
        }

        async Task NavigateAsync(string path)
        {
            try
            {
                if (_web == null)
                {
                    _web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 32, 32, 32) };
                    _webHost.Child = _web;
                    var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "WebView2");
                    // a prévia só mostra arquivos do PC: nenhum nome de site é resolvido (nem por preconnect/dns-prefetch)
                    var env = await CoreWebView2Environment.CreateAsync(null, data, new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --host-resolver-rules=\"MAP * ~NOTFOUND\""));
                    _webReady = _web.EnsureCoreWebView2Async(env);
                    await _webReady;
                    var s = _web.CoreWebView2.Settings;
                    s.AreDevToolsEnabled = false;
                    s.IsStatusBarEnabled = false;
                    _web.CoreWebView2.NewWindowRequested += (o, e) => e.Handled = true;
                    BlockOutside(_web.CoreWebView2);
                }
                else await _webReady;
                if (_path != path || !IsVisible) return;
                // página baixada não roda JavaScript (o leitor de PDF precisa dele); vale para a próxima navegação
                _web.CoreWebView2.Settings.IsScriptEnabled = Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
                _web.CoreWebView2.Navigate(new Uri(path).AbsoluteUri);
            }
            catch (Exception ex)
            {
                Shell.Log("webview: " + ex);
                _webHost.Visibility = Visibility.Collapsed;
                _infoCard.Visibility = Visibility.Visible;
                long size = 0; try { size = new FileInfo(path).Length; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                FillInfo(path, false, size);
            }
        }

        // ---------------- nada sai do PC ----------------

        void BlockOutside(CoreWebView2 core)
        {
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (o, e) =>
            {
                if (Outside(e.Request.Uri)) e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
            };
            core.NavigationStarting += (o, e) =>
            {
                // a janela principal só abre o próprio arquivo: nada de site nem de protocolo que chama outro programa
                bool local = e.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase);
                if (!local || Outside(e.Uri)) e.Cancel = true;
            };
            core.FrameNavigationStarting += (o, e) => { if (Outside(e.Uri)) e.Cancel = true; };
            core.LaunchingExternalUriScheme += (o, e) => e.Cancel = true;
            core.DownloadStarting += (o, e) => e.Cancel = true;
        }

        /// <summary>Endereço na rede: site, ou arquivo de outro computador (que não o da prévia).</summary>
        bool Outside(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var u)) return false;
            if (u.Scheme is "http" or "https" or "ws" or "wss" or "ftp") return true;
            if (!u.IsFile || u.Host.Length == 0) return false;
            return _path == null || !Uri.TryCreate(_path, UriKind.Absolute, out var mine) || !string.Equals(mine.Host, u.Host, StringComparison.OrdinalIgnoreCase);
        }

        void StopWeb()
        {
            try { if (_web?.CoreWebView2 != null) _web.CoreWebView2.Navigate("about:blank"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        // ---------------- tela ----------------

        static Rect WorkArea(IntPtr near, out double scale)
        {
            scale = 1;
            var mon = MonitorFromWindow(near, 2);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return SystemParameters.WorkArea;
            if (GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 && dx > 0) scale = dx / 96.0;
            return new Rect(mi.rcWork.L / scale, mi.rcWork.T / scale, (mi.rcWork.R - mi.rcWork.L) / scale, (mi.rcWork.B - mi.rcWork.T) / scale);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
    }

    /// <summary>Miniatura / ícone do Windows para um arquivo (IShellItemImageFactory), com transparência.</summary>
    static class ShellThumb
    {
        public static BitmapSource Get(string path, int size, bool iconOnly)
        {
            try
            {
                var iid = typeof(IShellItemImageFactory).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out IShellItemImageFactory f) != 0 || f == null) return null;
                try
                {
                    int flags = iconOnly ? 0x4 /*ICONONLY*/ : 0x1 /*BIGGERSIZEOK*/;
                    if (f.GetImage(new SIZE { cx = size, cy = size }, flags, out IntPtr hbmp) != 0 || hbmp == IntPtr.Zero) return null;
                    try { return FromHBitmap(hbmp); }
                    finally { DeleteObject(hbmp); }
                }
                finally { Marshal.ReleaseComObject(f); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        static BitmapSource FromHBitmap(IntPtr hbmp)
        {
            var bm = new BITMAP();
            GetObject(hbmp, Marshal.SizeOf<BITMAP>(), ref bm);
            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
            var bmi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var px = new byte[w * h * 4];
            var dc = GetDC(IntPtr.Zero);
            try { GetDIBits(dc, hbmp, 0, (uint)h, px, ref bmi, 0); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            // ícones antigos sem canal alfa: deixa opaco
            bool anyAlpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
            src.Freeze();
            return src;
        }

        public static string TypeName(string path)
        {
            var fi = new SHFILEINFO();
            SHGetFileInfo(path, 0x80, ref fi, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x400 | 0x10);
            return string.IsNullOrWhiteSpace(fi.szTypeName) ? "Arquivo" : fi.szTypeName;
        }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint dwAttributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint size, uint flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref BITMAP bm);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bmi, uint usage);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    }
}
