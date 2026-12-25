using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>Peças de tela da extensão, nas cores do tema escolhido.</summary>
    static class Ui
    {
        public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

        public static TextBlock Glyph(string g, double size, Brush color = null)
        {
            var t = new TextBlock { Text = g, FontFamily = Icons, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            if (color != null) t.Foreground = color;
            return t;
        }

        public static TextBlock Label(string text, double top = 12)
        {
            var t = new TextBlock { Text = text, Margin = new Thickness(2, top, 0, 6) };
            t.SetResourceReference(FrameworkElement.StyleProperty, "Label");
            if (t.Style == null) { t.FontSize = 12; t.FontWeight = FontWeights.SemiBold; t.Foreground = Tema.B("#A8A8A8"); }
            return t;
        }

        public static FrameworkElement SwitchRow(string text, bool on, Action<bool> set, string glyph = null)
        {
            var line = new Grid { MinHeight = 32 };
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (glyph != null) { var g = Glyph(glyph, 14); g.Margin = new Thickness(0, 1, 10, 0); sp.Children.Add(g); }
            sp.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            line.Children.Add(sp);
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            sw.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        /// <summary>Linha de opção: ícone, texto (com o "i" de explicação, se tiver) e o controle à direita.</summary>
        public static FrameworkElement OptionRow(string glyph, string text, string info, out Border control)
        {
            var g = new Grid { MinHeight = 38 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glyph(glyph, 15);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            g.Children.Add(ic);
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) });
            if (info != null) sp.Children.Add(Info(info));
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            control = new Border { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(control, 2); g.Children.Add(control);
            return g;
        }

        /// <summary>O "i" num círculo: ao passar o mouse, explica o que a opção faz.</summary>
        public static FrameworkElement Info(string text)
        {
            var t = Glyph("\uE946", 13, Tema.B("#8A8A8A"));
            t.IsHitTestVisible = true;
            t.Margin = new Thickness(7, 1, 0, 0);
            t.Cursor = Cursors.Help;
            t.ToolTip = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 240 };
            ToolTipService.SetInitialShowDelay(t, 150);
            ToolTipService.SetShowDuration(t, 20000);
            t.MouseEnter += (_, __) => t.Foreground = Tema.Accent;
            t.MouseLeave += (_, __) => t.Foreground = Tema.B("#8A8A8A");
            return t;
        }

        public static CheckBox Switch(bool on, Action<bool> set)
        {
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            sw.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            return sw;
        }

        public static FrameworkElement Divider() =>
            new Border { Height = 1, Background = Tema.B("#14FFFFFF"), Margin = new Thickness(0, 14, 0, 6) };

        /// <summary>Linha clicável no jeito dos menus do Windows 11 (ícone, texto, seta).</summary>
        public static FrameworkElement MenuRow(string glyph, string text, Action click)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glyph(glyph, 15); ic.HorizontalAlignment = HorizontalAlignment.Left;
            g.Children.Add(ic);
            var t = new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) };
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var ch = Glyph("\uE76C", 11, Tema.B("#8A8A8A"));
            Grid.SetColumn(ch, 2); g.Children.Add(ch);
            var b = new Border { Child = g, Padding = new Thickness(8, 9, 8, 9), Margin = new Thickness(-8, 0, -8, 0), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(b, Tema.B("#14FFFFFF"));
            b.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(b, Brushes.Transparent);
            b.MouseLeftButtonUp += (_, __) => click();
            return b;
        }

        /// <summary>Ícone de "lado a lado": três aparelhos de alturas diferentes, alinhados embaixo.</summary>
        public static FrameworkElement ArrangeIcon()
        {
            var gg = new GeometryGroup();
            gg.Children.Add(new RectangleGeometry(new Rect(1, 5, 4.2, 9), 1, 1));
            gg.Children.Add(new RectangleGeometry(new Rect(6.9, 2, 6.2, 12), 1.2, 1.2));
            gg.Children.Add(new RectangleGeometry(new Rect(14.8, 7, 4.2, 7), 1, 1));
            var p = new Path { Data = gg, StrokeThickness = 1.3, Width = 16, Height = 13, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            p.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            return p;
        }

        public static Button Pill(string text, string glyph, Action click, string style = "Pill")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (glyph != null) sp.Children.Add(new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, text.Length > 0 ? 8 : 0, 0) });
            if (text.Length > 0) sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand, Focusable = false };
            b.SetResourceReference(FrameworkElement.StyleProperty, style);
            b.Click += (_, __) => click();
            return b;
        }

        public static Button IconButton(string glyph, string tip, Action click, double size = 32)
        {
            var b = new Button { Width = size, Height = size, ToolTip = tip, Content = Glyph(glyph, 14), Cursor = Cursors.Hand, Focusable = false };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            b.Click += (_, __) => click();
            return b;
        }

        public static TextBox Field(string text, string placeholder, Action<string> commit)
        {
            var box = new TextBox { Text = text ?? "", Tag = placeholder };
            box.SetResourceReference(FrameworkElement.StyleProperty, "FieldBox");
            string last = box.Text;
            void Commit() { if (box.Text != last) { last = box.Text; commit(box.Text); } }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; last = box.Text; commit(box.Text); } };
            // texto trocado por fora (a página navegou): não conta como edição ao sair da caixa
            box.TextChanged += (_, __) => { if (!box.IsKeyboardFocused) last = box.Text; };
            box.LostKeyboardFocus += (_, __) => Commit();
            return box;
        }

        /// <summary>Endereço da página + botão que pega a aba aberta no navegador (com aviso curto se não achar).</summary>
        public static FrameworkElement UrlRow(Func<string> get, Action<string> go)
        {
            var sp = new StackPanel();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var box = Field(get(), "Endereço da página", v => go(v));
            g.Children.Add(box);
            var err = new TextBlock { Text = "Nenhuma aba de navegador aberta foi encontrada.", FontSize = 12, Foreground = Tema.B("#FF99A4"), Margin = new Thickness(2, 6, 0, 0), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
            var pick = IconButton("\uE71B", "Usar a aba aberta no navegador", async () =>
            {
                if (await Navegador.UrlDaAba() is { } url) { err.Visibility = Visibility.Collapsed; box.Text = url; go(url); }
                else err.Visibility = Visibility.Visible;
            });
            pick.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(pick, 1);
            g.Children.Add(pick);
            sp.Children.Add(g);
            sp.Children.Add(err);
            sp.Tag = box;
            return sp;
        }

        /// <summary>Claro / Escuro / Automático lado a lado.</summary>
        public static FrameworkElement Segment((string id, string text)[] items, string current, Action<string> pick, double height = 30)
        {
            var outer = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = Tema.B("#1FFFFFFF"), Background = Tema.B("#0FFFFFFF"), Height = height, ClipToBounds = true };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            outer.Child = sp;
            var cells = new List<Border>();
            void Paint(string id)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    bool on = items[i].id == id;
                    var c = cells[i];
                    global::Utilo.Addons.Hover.Fundo(c, on ? Tema.Accent : Brushes.Transparent);
                    ((TextBlock)c.Child).Foreground = on ? Tema.B("#000000", "#FFFFFF") : Tema.B("#C8C8C8");
                }
            }
            foreach (var (id, text) in items)
            {
                var c = new Border { Padding = new Thickness(11, 0, 11, 1), Cursor = Cursors.Hand, CornerRadius = new CornerRadius(6), Margin = new Thickness(1), Child = new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center } };
                c.MouseEnter += (_, __) => { if (c.Background is SolidColorBrush b && b.Color.A == 0) global::Utilo.Addons.Hover.Fundo(c, Tema.B("#14FFFFFF")); };
                c.MouseLeave += (_, __) => Paint(SegmentValue(outer));
                c.MouseLeftButtonUp += (_, __) => { outer.Tag = id; Paint(id); pick(id); };
                cells.Add(c);
                sp.Children.Add(c);
            }
            outer.Tag = current;
            Paint(current);
            return outer;
        }

        static string SegmentValue(Border b) => b.Tag as string;

        /// <summary>Desenho do aparelho (vetor), para os cartões. Nunca abre WebView2.</summary>
        public static FrameworkElement DeviceArt(Aparelho a, bool paisagem, bool desdobrado, double maxW, double maxH)
        {
            var one = Layout.Of(a, paisagem, desdobrado, 1);
            double s = Math.Min(maxW / one.Dw, maxH / one.Dh);
            var L = Layout.Of(a, paisagem, desdobrado, s);
            var pal = new Pal(Tema.Light);
            var c = new Canvas { Width = L.Dw, Height = L.Dh, IsHitTestVisible = false };
            var bezel = new LinearGradientBrush(pal.Bezel, pal.Bezel2, 90); bezel.Freeze();
            var edge = new SolidColorBrush(pal.Edge);
            var screen = new LinearGradientBrush(Color.FromRgb(0xFF, 0xD9, 0xC2), Color.FromRgb(0xFF, 0xFF, 0xFF), 45); screen.Freeze();
            Shape Box(Rect r, double rad, Brush fill, Brush stroke = null)
            {
                var b = new Rectangle { Width = r.Width, Height = r.Height, RadiusX = rad, RadiusY = rad, Fill = fill, Stroke = stroke, StrokeThickness = stroke != null ? 1 : 0 };
                Canvas.SetLeft(b, r.X); Canvas.SetTop(b, r.Y); c.Children.Add(b);
                return b;
            }
            double sr = Math.Max(1, L.ScreenR);
            if (a.Notebook)
            {
                Box(L.Lid, Math.Max(2, L.OuterR * 0.6), bezel, edge);
                Box(L.BaseR, L.BaseR.Height * 0.4, pal.Base, edge);
            }
            else Box(new Rect(0, 0, L.Dw, L.Dh), Math.Max(2, L.OuterR), bezel, edge);
            Box(L.Screen, a.Notebook ? Math.Min(sr, 2) : sr, screen);
            foreach (var k in L.Cortes)
            {
                var r = new Rect(L.Screen.X + k.R.X, L.Screen.Y + k.R.Y, Math.Max(1, k.R.Width), Math.Max(1, k.R.Height));
                if (k.Forma == "line") Box(r, 0, new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)));
                else Box(r, k.Forma == "circle" || k.Forma == "pill" ? Math.Min(r.Width, r.Height) / 2 : Math.Min(2, k.Raio), Brushes.Black);
            }
            return c;
        }
    }

    /// <summary>Escala: barra deslizante (25% a 200%) com leitura e botões Auto e 100%.</summary>
    sealed class EscalaBox : Grid
    {
        readonly Border _track, _fill;
        readonly Grid _thumb;
        readonly Ellipse _dot;
        readonly TextBlock _value;
        readonly Button _auto, _hundred;
        double _v = 1;
        bool _isAuto, _dragging;

        /// <summary>(escala, automática?) — chamado ao arrastar e ao tocar nos botões.</summary>
        public event Action<double, bool> Mudou;

        public EscalaBox()
        {
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var bar = new Grid { Height = 28, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(9, 0, 9, 0) };
            _track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Tema.B("#8A8A8A"), Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center };
            _fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Tema.Accent, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            _thumb = new Grid { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            _thumb.Children.Add(new Ellipse { Fill = Tema.B("#454545", "#FFFFFF"), Stroke = Tema.B("#1FFFFFFF"), StrokeThickness = 1 });
            _dot = new Ellipse { Width = 10, Height = 10, Fill = Tema.Accent };
            _thumb.Children.Add(_dot);
            bar.Children.Add(_track); bar.Children.Add(_fill); bar.Children.Add(_thumb);
            bar.MouseEnter += (_, __) => Grow(14);
            bar.MouseLeave += (_, __) => { if (!_dragging) Grow(10); };
            bar.MouseLeftButtonDown += (_, e) => { _dragging = true; bar.CaptureMouse(); FromMouse(bar, e); Grow(8); };
            bar.MouseMove += (_, e) => { if (_dragging) FromMouse(bar, e); };
            bar.MouseLeftButtonUp += (_, __) => { _dragging = false; bar.ReleaseMouseCapture(); Grow(bar.IsMouseOver ? 14 : 10); };
            bar.SizeChanged += (_, __) => Paint();
            Children.Add(bar);
            _value = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 1) };
            SetColumn(_value, 1); Children.Add(_value);
            _auto = new Button { Content = "Auto", Focusable = false, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 4, 0) };
            _auto.SetResourceReference(StyleProperty, "Pill");
            _auto.Click += (_, __) => { _isAuto = true; Paint(); Mudou?.Invoke(_v, true); };
            SetColumn(_auto, 2); Children.Add(_auto);
            _hundred = new Button { Content = "100%", Focusable = false, Cursor = Cursors.Hand };
            _hundred.SetResourceReference(StyleProperty, "Pill");
            _hundred.Click += (_, __) => { _isAuto = false; _v = 1; Paint(); Mudou?.Invoke(1, false); };
            SetColumn(_hundred, 3); Children.Add(_hundred);
        }

        void Grow(double d)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _dot.BeginAnimation(WidthProperty, new DoubleAnimation(d, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
            _dot.BeginAnimation(HeightProperty, new DoubleAnimation(d, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        }

        void FromMouse(Grid bar, MouseEventArgs e)
        {
            double w = Math.Max(1, bar.ActualWidth);
            double f = Math.Clamp(e.GetPosition(bar).X / w, 0, 1);
            double v = Layout.Min + f * (Layout.Max - Layout.Min);
            v = Math.Round(v * 100) / 100;
            if (Math.Abs(v - _v) < 0.005 && !_isAuto) return;
            _v = v; _isAuto = false;
            Paint();
            Mudou?.Invoke(_v, false);
        }

        /// <summary>Mostra o valor sem avisar ninguém (veio do aparelho ou do outro painel).</summary>
        public void Set(double v, bool auto)
        {
            if (_dragging) return;
            _v = Math.Clamp(v, Layout.Min, Layout.Max); _isAuto = auto;
            Paint();
        }

        void Paint()
        {
            var bar = (Grid)Children[0];
            double w = Math.Max(0, bar.ActualWidth);
            double f = (_v - Layout.Min) / (Layout.Max - Layout.Min);
            _fill.Width = Math.Max(0, w * f);
            _thumb.Margin = new Thickness(w * f - 10, 0, 0, 0);
            _value.Text = $"{Math.Round(_v * 100)}%";
            // destaque de acento só no que está escolhido
            _auto.SetResourceReference(StyleProperty, _isAuto ? "AccentPill" : "Pill");
        }
    }

    /// <summary>Escolher o aparelho: mostra o atual e abre a lista por grupo (Celulares, Tablets, Notebooks, Dobráveis).</summary>
    sealed class AparelhoPicker : StackPanel
    {
        readonly Border _head;
        readonly TextBlock _name, _chev;
        readonly Border _listHost;
        string _id;
        public event Action<string> Escolheu;

        public AparelhoPicker(string id)
        {
            _id = id;
            _name = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            _chev = Ui.Glyph("\uE70D", 10, Tema.B("#A8A8A8"));
            _chev.RenderTransformOrigin = new Point(0.5, 0.5);
            _chev.RenderTransform = new RotateTransform();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(_name);
            Grid.SetColumn(_chev, 1); g.Children.Add(_chev);
            _head = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Tema.B("#0FFFFFFF"), BorderBrush = Tema.B("#17FFFFFF"), BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 0, 11, 0), Height = 32, Child = g, Cursor = Cursors.Hand
            };
            _head.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(_head, Tema.B("#15FFFFFF"));
            _head.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(_head, Tema.B("#0FFFFFFF"));
            _head.MouseLeftButtonUp += (_, __) => Toggle();
            Children.Add(_head);
            _listHost = new Border { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0), CornerRadius = new CornerRadius(8), BorderBrush = Tema.B("#17FFFFFF"), BorderThickness = new Thickness(1), Background = Tema.B("#08FFFFFF") };
            Children.Add(_listHost);
            Show();
        }

        void Show() => _name.Text = Catalogo.Get(_id).Nome;

        void Toggle()
        {
            bool open = _listHost.Visibility != Visibility.Visible;
            if (open) Fill();
            _listHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            ((RotateTransform)_chev.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 180 : 0, TimeSpan.FromMilliseconds(150)));
            if (open)
            {
                _listHost.Opacity = 0;
                _listHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
            }
        }

        void Fill()
        {
            var sp = new StackPanel { Margin = new Thickness(4) };
            foreach (var (tipo, nome) in Catalogo.Grupos)
            {
                var itens = Catalogo.Todos.Where(a => a.Tipo == tipo).ToList();
                if (itens.Count == 0) continue;
                sp.Children.Add(new TextBlock { Text = nome, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Tema.B("#A8A8A8"), Margin = new Thickness(8, sp.Children.Count == 0 ? 4 : 10, 0, 4) });
                foreach (var a in itens)
                {
                    bool on = a.Id == _id;
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.Children.Add(new TextBlock { Text = a.Nome, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    var res = new TextBlock { Text = $"{a.W}x{a.H}", FontFamily = Ui.Mono, FontSize = 11, Foreground = Tema.B("#8A8A8A"), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(res, 1); g.Children.Add(res);
                    var accentBar = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = Tema.Accent, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-8, 0, 0, 0), Visibility = on ? Visibility.Visible : Visibility.Collapsed };
                    g.Children.Add(accentBar);
                    var row = new Border { Padding = new Thickness(12, 6, 10, 7), CornerRadius = new CornerRadius(8), Child = g, Cursor = Cursors.Hand, Background = on ? Tema.B("#14FFFFFF") : Brushes.Transparent };
                    row.MouseEnter += (_, __) => global::Utilo.Addons.Hover.Fundo(row, Tema.B("#1AFFFFFF"));
                    row.MouseLeave += (_, __) => global::Utilo.Addons.Hover.Fundo(row, on ? Tema.B("#14FFFFFF") : Brushes.Transparent);
                    var id = a.Id;
                    row.MouseLeftButtonUp += (_, __) => { _id = id; Show(); Toggle(); Escolheu?.Invoke(id); };
                    sp.Children.Add(row);
                }
            }
            var sv = new ScrollViewer { Content = sp, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.SetResourceReference(FrameworkElement.StyleProperty, "OverlayScroll");
            _listHost.Child = sv;
        }

        public void Set(string id) { _id = id; Show(); if (_listHost.Visibility == Visibility.Visible) Fill(); }
    }

    /// <summary>
    /// As opções de um aparelho (iguais no painel de opções da engrenagem e no detalhe do cartão).
    /// Mudar aqui muda o aparelho aberto na hora, e o que muda no aparelho volta para cá.
    /// </summary>
    sealed class Opcoes : StackPanel
    {
        readonly Salvo _m;
        readonly bool _flyout;
        readonly TextBox _url;
        readonly AparelhoPicker _picker;
        readonly EscalaBox _escala;
        readonly CheckBox _fixo, _cima;
        readonly FrameworkElement _cimaRow;
        readonly StackPanel _formato = new();
        bool _sync;

        public Opcoes(Salvo m, bool flyout)
        {
            _m = m; _flyout = flyout;
            Children.Add(Ui.Label("Página", flyout ? 4 : 12));
            var urlRow = Ui.UrlRow(() => _m.Url, v => Gerente.MudarUrl(_m, v));
            _url = (TextBox)((StackPanel)urlRow).Tag;
            Children.Add(urlRow);

            Children.Add(Ui.Label("Aparelho"));
            _picker = new AparelhoPicker(m.Aparelho);
            _picker.Escolheu += id => { _m.Aparelho = id; if (!_m.Ficha.Dobravel) _m.Desdobrado = false; Gerente.Aplicar(_m, "aparelho"); Atualizar(); };
            Children.Add(_picker);

            Children.Add(Ui.Label("Escala"));
            _escala = new EscalaBox();
            _escala.Mudou += (v, auto) => { if (_sync) return; _m.EscalaAuto = auto; if (!auto) _m.Escala = v; Gerente.Aplicar(_m, "escala"); if (auto) Atualizar(); };
            Children.Add(_escala);

            Children.Add(Ui.Divider());
            var fixoRow = Ui.OptionRow("\uE718", "Fixar na tela", "Trava a posição e o tamanho do aparelho. A página continua funcionando normalmente.", out var fixoHost);
            _fixo = Ui.Switch(m.Fixo, on => { if (_sync) return; _m.Fixo = on; Gerente.Aplicar(_m, "fixo"); Atualizar(); });
            fixoHost.Child = _fixo;
            Children.Add(fixoRow);
            _cimaRow = Ui.OptionRow("\uE8A7", "Sempre por cima", "Com o aparelho fixo na tela, ele fica por cima de todas as outras janelas.", out var cimaHost);
            _cima = Ui.Switch(m.PorCima, on => { if (_sync) return; _m.PorCima = on; Gerente.Aplicar(_m, "porcima"); });
            cimaHost.Child = _cima;
            Children.Add(_cimaRow);
            Children.Add(_formato);

            if (flyout)
            {
                Children.Add(Ui.Divider());
                Children.Add(Ui.MenuRow("\uEC7A", "Ferramentas do desenvolvedor", () => Gerente.De(_m)?.DevTools()));
            }
            Atualizar();
        }

        /// <summary>Mostra o estado atual do cartão (sem disparar mudanças).</summary>
        public void Atualizar()
        {
            _sync = true;
            try
            {
                if (!_url.IsKeyboardFocused) _url.Text = _m.Url ?? "";
                _picker.Set(_m.Aparelho);
                _escala.Set(Gerente.EscalaDe(_m), _m.EscalaAuto);
                _fixo.IsChecked = _m.Fixo;
                _cima.IsChecked = _m.Fixo && _m.PorCima;
                // "Sempre por cima" só vale com o aparelho fixo
                _cima.IsEnabled = _m.Fixo;
                _cimaRow.Opacity = _m.Fixo ? 1 : 0.45;
                var a = _m.Ficha;
                _formato.Children.Clear();
                if (a.Girar)
                {
                    var r = Ui.OptionRow("\uE7AD", "Orientação", null, out var host);
                    host.Child = Ui.Segment(new[] { ("retrato", "Retrato"), ("paisagem", "Paisagem") }, _m.Paisagem ? "paisagem" : "retrato",
                        id => { bool p = id == "paisagem"; if (p == _m.Paisagem) return; _m.Paisagem = p; Gerente.Aplicar(_m, "aparelho"); Atualizar(); }, 28);
                    _formato.Children.Add(r);
                }
                if (a.Dobravel)
                {
                    var r = Ui.OptionRow("\uE8A1", "Tela", null, out var host);
                    host.Child = Ui.Segment(new[] { ("fechada", "Fechada"), ("aberta", "Aberta") }, _m.Desdobrado ? "aberta" : "fechada",
                        id => { bool o = id == "aberta"; if (o == _m.Desdobrado) return; _m.Desdobrado = o; Gerente.Aplicar(_m, "aparelho"); Atualizar(); }, 28);
                    _formato.Children.Add(r);
                }
            }
            finally { _sync = false; }
        }
    }
}
