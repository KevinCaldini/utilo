using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Camadas
{
    /// <summary>Janela das camadas: lista, criar e editar (nome, ícone, cor), animação da troca e a ilha.</summary>
    public sealed class CamadasWindow : MicaWindow
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        readonly Grid _host = new() { ClipToBounds = true };
        FrameworkElement _view;
        Layer _editing;
        bool _onEdit;

        public CamadasWindow() : base("Camadas", true, null, "")
        {
            Width = 440; Height = 600; MinWidth = 400; MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Body.Children.Add(_host);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox)) { if (_onEdit) Home(false); else Close(); e.Handled = true; }
            };
            Home(null);
        }

        public void Rebuild() { if (!_onEdit) Home(null); }

        public void NewLayer() { BringUp(); Edit(null); }

        public void Edit(Layer l) { BringUp(); _editing = l; Go(EditView(l), true); _onEdit = true; }

        void Home(bool? forward) { _onEdit = false; Go(HomeView(), forward); }

        // ---------------- deslizar como na Arca ----------------
        void Go(FrameworkElement next, bool? forward)
        {
            var old = _view;
            _view = next;
            _host.Children.Add(next);
            if (old == null || forward == null) { if (old != null) _host.Children.Remove(old); return; }
            double d = 56 * (forward.Value ? 1 : -1);
            var ein = new CubicEase { EasingMode = EasingMode.EaseIn };
            var eout = new CubicEase { EasingMode = EasingMode.EaseOut };
            var ot = new TranslateTransform(); old.RenderTransform = ot;
            ot.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -d, TimeSpan.FromMilliseconds(170)) { EasingFunction = ein });
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ein };
            fade.Completed += (_, __) => _host.Children.Remove(old);
            old.BeginAnimation(OpacityProperty, fade);
            old.IsHitTestVisible = false;
            var nt = new TranslateTransform(d, 0); next.RenderTransform = nt;
            next.Opacity = 0;
            nt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = eout, BeginTime = TimeSpan.FromMilliseconds(90) });
            next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = TimeSpan.FromMilliseconds(90) });
        }

        static ScrollViewer Page(UIElement content)
        {
            var sv = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.SetResourceReference(StyleProperty, "OverlayScroll");
            return sv;
        }

        static TextBlock Section(string t) => new() { Text = t, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 16, 0, 8) };

        // ---------------- início ----------------
        FrameworkElement HomeView()
        {
            var sp = new StackPanel { Margin = new Thickness(16, 0, 16, 16) };
            var head = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var add = U.Pill("Nova camada", "", "accent", (_, __) => Edit(null));
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            var title = Section("Camadas"); title.Margin = new Thickness(2, 0, 0, 0); title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(title);
            sp.Children.Add(head);
            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var l in Store.D.Layers) list.Children.Add(Row(l));
            sp.Children.Add(list);

            sp.Children.Add(Section("Troca de camada"));
            var chips = new WrapPanel();
            foreach (var (id, name) in new[] { ("z", "Profundidade"), ("v", "Vertical"), ("h", "Horizontal") })
            {
                var c = U.Chip(name, "anim");
                c.IsChecked = Store.D.Animation == id;
                c.Checked += (_, __) => { Store.D.Animation = id; Store.Save(); };
                chips.Children.Add(c);
            }
            sp.Children.Add(U.Card(chips));

            sp.Children.Add(Section("Ilha"));
            var modes = new WrapPanel();
            var note = new TextBlock
            {
                Text = "A ilha fica escondida e aparece quando você para o mouse na borda de cima da tela por meio segundo.",
                FontSize = 12, Foreground = U.B("#A8A8A8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 10, 0, 0)
            };
            foreach (var (id, name) in new[] { ("aberta", "Sempre aberta"), ("escondida", "Escondida") })
            {
                var c = U.Chip(name, "ilha");
                c.IsChecked = Store.D.IslandMode == id;
                c.Checked += (_, __) =>
                {
                    Store.D.IslandMode = id; Store.Save();
                    note.Visibility = id == "escondida" ? Visibility.Visible : Visibility.Collapsed;
                    Entry.IslandMode();
                };
                modes.Children.Add(c);
            }
            note.Visibility = Store.D.IslandMode == "escondida" ? Visibility.Visible : Visibility.Collapsed;
            sp.Children.Add(U.Card(new StackPanel { Children = { modes, note } }));
            return Page(sp);
        }

        Border Row(Layer l)
        {
            var col = Parse(l.Color);
            var tile = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(U.A(0x22, col.R, col.G, col.B)), BorderBrush = new SolidColorBrush(U.A(0x48, col.R, col.G, col.B)), BorderThickness = new Thickness(1),
                Child = LayerIcon(l, col, 17)
            };
            var d = new DockPanel();
            bool active = l.Id == Store.D.Active;
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(right, Dock.Right);
            if (active)
                right.Children.Add(new Border { Background = new SolidColorBrush(U.A(0x33, 0x4C, 0xC2, 0xFF)), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2, 8, 3), Child = new TextBlock { Text = "Atual", FontSize = 11, Foreground = U.B("#9FDCFF") }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            else
                right.Children.Add(U.IconButton("", "Ir para esta camada", (_, __) => Layers.Switch(l.Id)));
            right.Children.Add(U.IconButton("", "Editar", (_, __) => Edit(l)));
            d.Children.Add(right);
            d.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            text.Children.Add(new TextBlock { Text = l.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            if (l.IsMain) text.Children.Add(new TextBlock { Text = "Área de Trabalho original", FontSize = 12, Foreground = U.B("#A8A8A8") });
            d.Children.Add(text);
            var card = U.Card(d);
            card.Padding = new Thickness(12, 10, 10, 10);
            card.Cursor = Cursors.Hand;
            var bg = (SolidColorBrush)card.Background; var bd = (SolidColorBrush)card.BorderBrush;
            card.MouseEnter += (_, __) => { bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(U.A(0x17, 255, 255, 255), TimeSpan.FromMilliseconds(120))); bd.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(U.A(0x3A, 0x4C, 0xC2, 0xFF), TimeSpan.FromMilliseconds(120))); };
            card.MouseLeave += (_, __) => { bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(U.A(0x0D, 255, 255, 255), TimeSpan.FromMilliseconds(240))); bd.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(U.A(0x16, 255, 255, 255), TimeSpan.FromMilliseconds(240))); };
            card.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is DependencyObject o && FindButton(o)) return; if (!active) Layers.Switch(l.Id); };
            return card;
        }

        static bool FindButton(DependencyObject o)
        {
            for (; o != null; o = o is Visual || o is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o))
                if (o is ButtonBase) return true;
            return false;
        }

        static UIElement LayerIcon(Layer l, Color col, double size)
        {
            if (l.IsMain)
                return new Viewbox { Width = size - 2, Height = size - 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 20, Height = 20, Children = { new Path { Data = Geometry.Parse(Island.WindowsLogo), Fill = new SolidColorBrush(col) } } } };
            return new TextBlock { Text = l.Icon ?? Layers.Icons[0], FontFamily = IconFont, FontSize = size, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        // ---------------- criar / editar ----------------
        FrameworkElement EditView(Layer l)
        {
            bool isNew = l == null;
            int n = Store.D.Layers.Count;
            string icon = l?.Icon ?? Layers.Icons[(n) % Layers.Icons.Length];
            string color = l?.Color ?? Layers.Colors[n % Layers.Colors.Length];

            var sp = new StackPanel { Margin = new Thickness(16, 0, 16, 16) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6) };
            head.Children.Add(U.IconButton("", "Voltar", (_, __) => Home(false)));
            head.Children.Add(new TextBlock { Text = isNew ? "Nova camada" : l.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 2) });
            sp.Children.Add(head);

            var preview = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 4) };
            void Paint()
            {
                var c = Parse(color);
                preview.Background = new SolidColorBrush(U.A(0x22, c.R, c.G, c.B));
                preview.BorderBrush = new SolidColorBrush(U.A(0x48, c.R, c.G, c.B));
                preview.Child = LayerIcon(new Layer { Id = l?.Id ?? "x", Icon = icon }, c, 26);
            }
            Paint();
            sp.Children.Add(preview);

            sp.Children.Add(Section("Nome"));
            var name = new TextBox { Text = l?.Name ?? "", MaxLength = 40 };
            name.SetResourceReference(StyleProperty, "FieldBox");
            sp.Children.Add(name);

            if (l == null || !l.IsMain)
            {
                sp.Children.Add(Section("Ícone"));
                var icons = new WrapPanel();
                foreach (var g in Layers.Icons)
                {
                    var r = U.Tool(g, null, "icone");
                    r.Margin = new Thickness(0, 0, 6, 6); r.Width = 40;
                    r.IsChecked = g == icon;
                    r.Checked += (_, __) => { icon = g; Paint(); };
                    icons.Children.Add(r);
                }
                sp.Children.Add(icons);
            }

            sp.Children.Add(Section("Cor"));
            var colors = new WrapPanel();
            var rings = new System.Collections.Generic.List<(Border ring, string hex)>();
            foreach (var hex in Layers.Colors)
            {
                var ring = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Parse(hex)) } };
                rings.Add((ring, hex));
                ring.MouseLeftButtonUp += (_, __) => { color = hex; foreach (var (rb, h) in rings) rb.BorderBrush = h == color ? U.B("#4CC2FF") : Brushes.Transparent; Paint(); };
                colors.Children.Add(ring);
            }
            foreach (var (rb, h) in rings) rb.BorderBrush = h == color ? U.B("#4CC2FF") : Brushes.Transparent;
            sp.Children.Add(colors);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };
            var save = U.Pill(isNew ? "Criar camada" : "Salvar", null, "accent", (_, __) =>
            {
                var nm = string.IsNullOrWhiteSpace(name.Text) ? "Camada " + Store.D.Layers.Count : name.Text.Trim();
                if (isNew) Layers.Create(nm, icon, color);
                else { l.Name = nm; l.Color = color; if (!l.IsMain) l.Icon = icon; Store.Save(); Entry.Refresh(); }
                Home(false);
            });
            actions.Children.Add(save);
            if (!isNew && !l.IsMain)
            {
                var del = new Button { Content = "Excluir camada", Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand };
                del.SetResourceReference(StyleProperty, "DangerPill");
                del.Click += (_, __) => Confirm(l, sp);
                actions.Children.Add(del);
            }
            sp.Children.Add(actions);
            Dispatcher.BeginInvoke(new Action(() => { name.Focus(); name.SelectAll(); }), System.Windows.Threading.DispatcherPriority.Input);
            return Page(sp);
        }

        void Confirm(Layer l, StackPanel sp)
        {
            if (sp.Children[^1] is Border b && b.Tag as string == "confirm") return;
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = "Excluir \"" + l.Name + "\"?", FontSize = 14, FontWeight = FontWeights.SemiBold });
            box.Children.Add(new TextBlock { Text = "Os arquivos dela vão para a Área de Trabalho principal, numa pasta \"Camada " + l.Name + "\".", FontSize = 12, Foreground = U.B("#A8A8A8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var yes = new Button { Content = "Excluir", Cursor = Cursors.Hand };
            yes.SetResourceReference(StyleProperty, "DangerPill");
            yes.Click += (_, __) => { Layers.Delete(l); Home(false); };
            row.Children.Add(yes);
            var no = U.Pill("Cancelar", null, null, null);
            no.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(no);
            box.Children.Add(row);
            var card = U.Card(box);
            card.Tag = "confirm";
            card.Margin = new Thickness(0, 16, 0, 0);
            no.Click += (_, __) => sp.Children.Remove(card);
            sp.Children.Add(card);
            U.Rise(card);
        }

        static Color Parse(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Color.FromRgb(0x4C, 0xC2, 0xFF); } }
    }
}
