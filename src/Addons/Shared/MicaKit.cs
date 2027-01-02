using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace Utilo.Addons
{
    /// <summary>Janela no padrão Windows 11 do Utilo: Mica, cantos arredondados, botões de legenda próprios.</summary>
    public class MicaWindow : Window
    {
        protected readonly DockPanel Bar = new();
        protected readonly Grid Body = new();
        /// <summary>Os botões da legenda (minimizar e fechar): a engrenagem da janela entra antes deles.</summary>
        protected readonly StackPanel Botoes = new() { Orientation = Orientation.Horizontal };
        readonly Grid _root = new();

        /// <summary>
        /// A extensão já desenha as telas pelas cores do tema (U.B, U.A): segue o tema claro do Utilo.
        /// Desligado, as janelas dela continuam escuras. Cada extensão tem a própria cópia deste campo.
        /// </summary>
        public static bool SupportsLight;
        internal static bool Light => SupportsLight && ThemeKit.Light;

        public MicaWindow(string title, bool minimize = true, string brandGlyph = null, string brandIcon = null)
        {
            Title = title;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
            Foreground = U.B("#F2F2F2"); Background = U.B("#202020");
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            try
            {
                var themed = Light ? ThemeKit.Load(GetType().Assembly, "Theme.xaml.txt") : null;
                Resources.MergedDictionaries.Add(themed ?? new ResourceDictionary { Source = new Uri("pack://application:,,,/" + GetType().Assembly.GetName().Name + ";component/Theme.xaml") });
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(-1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });

            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            _root.RowDefinitions.Add(new RowDefinition());
            var caps = Botoes;
            DockPanel.SetDock(caps, Dock.Right);
            if (minimize) caps.Children.Add(Caption(Simbolo.Minimizar, "Minimizar", (_, __) => WindowState = WindowState.Minimized));
            var close = Caption(Simbolo.FecharJanela, "Fechar", (_, __) => Close());
            close.Tag = "close";
            caps.Children.Add(close);
            Bar.Children.Add(caps);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement head = brandIcon != null ? U.Icon(brandIcon, 15, "#4CC2FF") : U.Glyph(brandGlyph ?? U.Camera, U.B("#4CC2FF"), 16);
            head.Name = "HeadIcon"; // o Utilo troca pelo ícone colorido da extensão
            brand.Children.Add(head);
            brand.Children.Add(new TextBlock { Text = title, FontSize = 12, Foreground = U.B("#E8E8E8"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            Bar.Children.Add(brand);
            _root.Children.Add(Bar);
            Grid.SetRow(Body, 1);
            _root.Children.Add(Body);
            Content = _root;
            SourceInitialized += (_, __) => { ApplyBackdrop(new WindowInteropHelper(this).Handle); RenderKit.AplicarModo(this); };
            IsVisibleChanged += (_, __) => { if (!IsVisible) { _cancelarRevelar?.Invoke(); _cancelarRevelar = null; } };
            RenderKit.Marcar(this);
            SmoothWheel.Attach(this);
        }

        protected Button Caption(string glyph, string tip, RoutedEventHandler click)
        {
            var b = new Button { Width = 46, Focusable = false, Content = U.Icon(glyph, 10, Simbolo.Cor), ToolTip = tip, Template = U.CaptionTemplate() };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += click;
            return b;
        }

        int _geracao = RenderKit.Geracao;
        bool _falhou;   // o primeiro quadro não chegou na última abertura: só esta janela refaz a superfície na próxima
        Action _cancelarRevelar;

        /// <summary>
        /// Mostra, traz para a frente e sobe com a animação dos painéis do Windows 11. Uma janela que estava escondida
        /// abre escondida (cloak) e só aparece com um quadro de verdade pronto (RenderKit): sem fundo vazio nem cinza.
        /// </summary>
        public void BringUp()
        {
            bool first = !IsVisible;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (!first)
            {
                Activate(); RenderKit.Frente(new WindowInteropHelper(this).Handle);
                return;
            }
            _cancelarRevelar?.Invoke();
            var h = new WindowInteropHelper(this).EnsureHandle();
            // restos de uma abertura interrompida: conteúdo inteiro, visível e sem mouse preso
            _root.BeginAnimation(OpacityProperty, null); _root.Opacity = 1;
            if (_root.RenderTransform is TranslateTransform t) { t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = 0; }
            if (Mouse.Captured is DependencyObject d && Window.GetWindow(d) == this) Mouse.Capture(null);
            RenderKit.Esconder(h, true);
            Show();
            bool refazer = (_geracao != RenderKit.Geracao || _falhou) && WindowState == WindowState.Normal;
            _geracao = RenderKit.Geracao;
            _falhou = false;
            _cancelarRevelar = RenderKit.Revelar(this, h, refazer, atrasou =>
            {
                _cancelarRevelar = null;
                _falhou = atrasou;
                if (!IsVisible) return;
                U.Rise(_root);
            }, antes: () => { if (IsVisible) { Activate(); RenderKit.Frente(h); } });
        }

        void ApplyBackdrop(IntPtr h)
        {
            SetWindowLong(h, -16, GetWindowLong(h, -16) & ~0x00080000);
            try
            {
                int dark = ThemeKit.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    var src = HwndSource.FromHwnd(h);
                    if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = 2;
                    if (DwmSetWindowAttribute(h, 38, ref type, 4) == 0) { Background = Brushes.Transparent; return; }
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Background = U.B("#202020");
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }

    public static class U
    {
        public const string Camera = "M3,6.5 a1.5,1.5 0 0 1 1.5,-1.5 H6.5 L8,3 H12 L13.5,5 H15.5 a1.5,1.5 0 0 1 1.5,1.5 V15 a1.5,1.5 0 0 1 -1.5,1.5 H4.5 A1.5,1.5 0 0 1 3,15 Z M10,7.5 a3,3 0 1 0 0.01,0 Z";
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        /// <summary>Cor do tema: escrita nas cores do escuro, convertida no claro (quando a extensão segue o tema).</summary>
        public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(Map((Color)ColorConverter.ConvertFromString(hex))); b.Freeze(); return b; }
        public static Color Map(Color c) => MicaWindow.Light ? ThemeKit.ToLight(c) : c;
        public static Color A(byte a, byte r, byte g, byte b) => Map(Color.FromArgb(a, r, g, b));
        public static Color Rgb(byte r, byte g, byte b) => Map(Color.FromRgb(r, g, b));

        public static TextBlock Icon(string glyph, double size, string color) => new()
        {
            Text = glyph, FontFamily = IconFont, FontSize = size, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };

        public static FrameworkElement Glyph(string data, Brush color, double size, double stroke = 1.4)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Stroke = color, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 20, Height = 20 };
            return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 20, Height = 20, Children = { p } }, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Botão só com ícone, com o ícone centralizado e dica no estilo do Utilo.</summary>
        public static Button IconButton(string glyph, string tip, RoutedEventHandler click, double size = 14)
        {
            var b = new Button { Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = size }, ToolTip = tip, Cursor = Cursors.Hand };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            if (click != null) b.Click += click;
            return b;
        }

        public static Button Pill(string text, string glyph, string kind, RoutedEventHandler click)
        {
            object content = text;
            if (glyph != null)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
                sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                content = sp;
            }
            var b = new Button { Content = content, Cursor = Cursors.Hand };
            b.SetResourceReference(FrameworkElement.StyleProperty, kind == "accent" ? "AccentPill" : "Pill");
            if (click != null) b.Click += click;
            return b;
        }

        /// <summary>Opção de ferramenta (ícone) que fica azul quando selecionada.</summary>
        public static RadioButton Tool(string glyph, string tip, string group)
        {
            var r = new RadioButton { GroupName = group, ToolTip = tip, Width = 36, Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 15, Margin = new Thickness(0, 1, 0, 0) } };
            r.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            return r;
        }

        public static RadioButton Chip(string text, string group)
        {
            var r = new RadioButton { GroupName = group, Content = text };
            r.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            return r;
        }

        public static CheckBox Switch()
        {
            var c = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            return c;
        }

        public static Border Card(UIElement child) => new()
        {
            CornerRadius = Tokens.Raio, Background = new SolidColorBrush(Map(Tokens.Cartao)),
            Borda = Bordas.Cartao, BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 16, 12), Child = child, Margin = Tokens.CartaoMargem
        };

        /// <summary>Sobe 24px e aparece, como os painéis do Windows 11.</summary>
        public static void Rise(FrameworkElement e)
        {
            var t = new TranslateTransform(0, 24);
            e.RenderTransform = t;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var move = new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180));
            // no fim a animação sai e fica o valor final de verdade: se o relógio da animação parar (janela escondida
            // no meio, troca de placa de vídeo), o conteúdo não fica preso invisível
            move.Completed += (_, __) => { t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = 0; };
            fade.Completed += (_, __) => { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1; };
            t.BeginAnimation(TranslateTransform.YProperty, move);
            e.BeginAnimation(UIElement.OpacityProperty, fade);
            // garantia: pouco depois do fim, o conteúdo está no lugar e visível, aconteça o que acontecer
            var guard = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            guard.Tick += (_, __) =>
            {
                guard.Stop();
                if (e.Opacity < 1 || t.Y != 0)
                {
                    t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = 0;
                    e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1;
                }
                e.InvalidateVisual();
            };
            guard.Start();
        }

        /// <summary>Aviso curto que aparece embaixo e some sozinho.</summary>
        public static void Toast(Grid host, string text)
        {
            var b = new Border
            {
                Background = B("#2B2B2B"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 7, 12, 8), Borda = Bordas.Janela, BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = text, Foreground = B("#FFFFFF"), FontSize = 12 },
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20), IsHitTestVisible = false
            };
            Grid.SetRowSpan(b, 9);
            host.Children.Add(b);
            Rise(b);
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
            t.Tick += (_, __) =>
            {
                t.Stop();
                var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
                a.Completed += (_, ___) => host.Children.Remove(b);
                b.BeginAnimation(UIElement.OpacityProperty, a);
            };
            t.Start();
        }

        public static ControlTemplate CaptionTemplate()
        {
            var t = new ControlTemplate(typeof(Button));
            var bg = new FrameworkElementFactory(typeof(Border), "Bg");
            bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bg.AppendChild(cp);
            t.VisualTree = bg;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(A(0x14, 255, 255, 255)), "Bg"));
            t.Triggers.Add(hover);
            var close = new MultiTrigger();
            close.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
            close.Conditions.Add(new Condition(FrameworkElement.TagProperty, "close"));
            close.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)), "Bg"));
            t.Triggers.Add(close);
            return t;
        }
    }
}
