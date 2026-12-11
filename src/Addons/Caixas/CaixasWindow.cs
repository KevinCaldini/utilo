using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Caixas
{
    /// <summary>Janela dos gaveteiros da camada atual: criar e, para cada um, nome, quantas gavetas, o nome de cada gaveta e como os atalhos saem.</summary>
    public sealed class CaixasWindow : MicaWindow
    {
        static readonly string[] Colors = { "#4CC2FF", "#5ED47A", "#FFB04C", "#FF6B6B", "#C792EA", "#FCD34D", "#5EEAD4", "#FF8CC6" };
        readonly Grid _host = new() { ClipToBounds = true };
        FrameworkElement _view;
        Box _editing;

        public CaixasWindow() : base("Caixas", true, null, "")
        {
            Width = 440; Height = 600; MinWidth = 400; MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Body.Children.Add(_host);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox)) { if (_editing != null) Home(false); else Close(); e.Handled = true; }
            };
            Home(null);
        }

        public static void Open(Box b) => Entry.Window().Edit(b);

        public void Rebuild() { if (_editing == null) Home(null); }

        public void Edit(Box b) { BringUp(); _editing = b; Go(EditView(b), true); }

        void Home(bool? forward) { _editing = null; Go(HomeView(), forward); }

        void Go(FrameworkElement next, bool? forward)
        {
            var old = _view;
            _view = next;
            _host.Children.Add(next);
            if (old == null || forward == null) { if (old != null) _host.Children.Remove(old); return; }
            double d = 56 * (forward.Value ? 1 : -1);
            var ot = new TranslateTransform(); old.RenderTransform = ot;
            ot.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -d, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(170));
            fade.Completed += (_, __) => _host.Children.Remove(old);
            old.BeginAnimation(OpacityProperty, fade);
            old.IsHitTestVisible = false;
            var nt = new TranslateTransform(d, 0); next.RenderTransform = nt; next.Opacity = 0;
            nt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, BeginTime = TimeSpan.FromMilliseconds(90) });
            next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = TimeSpan.FromMilliseconds(90) });
        }

        static ScrollViewer Page(UIElement content)
        {
            var sv = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.SetResourceReference(StyleProperty, "OverlayScroll");
            return sv;
        }

        static TextBlock Section(string t) => new() { Text = t, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 16, 0, 8) };

        FrameworkElement HomeView()
        {
            var sp = new StackPanel { Margin = new Thickness(16, 0, 16, 16) };
            var head = new DockPanel { Margin = new Thickness(0, 4, 0, 10) };
            var add = U.Pill("Nova caixa", "", "accent", (_, __) => { var b = Entry.Create("Caixa " + (Entry.Current.Count() + 1)); if (b != null) Edit(b); });
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            head.Children.Add(new TextBlock { Text = "Gaveteiros desta área de trabalho", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(head);
            foreach (var b in Entry.Current) sp.Children.Add(Row(b));
            return Page(sp);
        }

        Border Row(Box b)
        {
            var col = Parse(b.Color);
            var tile = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x22, col.R, col.G, col.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, col.R, col.G, col.B)), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            int count = 0;
            for (int i = 0; i < b.Drawers; i++) count += Store.Items(b, b.Desktop, i).Count;
            var d = new DockPanel();
            var edit = U.IconButton("", "Opções", (_, __) => Edit(b));
            DockPanel.SetDock(edit, Dock.Right);
            d.Children.Add(edit);
            d.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            text.Children.Add(new TextBlock { Text = b.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = $"{b.Drawers} {(b.Drawers == 1 ? "gaveta" : "gavetas")} · {count} {(count == 1 ? "atalho" : "atalhos")}", FontSize = 12, Foreground = U.B("#A8A8A8") });
            d.Children.Add(text);
            var card = U.Card(d);
            card.Padding = new Thickness(12, 10, 10, 10);
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, __) => Entry.Focus(b);
            return card;
        }

        FrameworkElement EditView(Box b)
        {
            var sp = new StackPanel { Margin = new Thickness(16, 0, 16, 16) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6) };
            head.Children.Add(U.IconButton("", "Voltar", (_, __) => Home(false)));
            var title = new TextBlock { Text = b.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 2) };
            head.Children.Add(title);
            sp.Children.Add(head);

            sp.Children.Add(Section("Nome"));
            var name = new TextBox { Text = b.Name, MaxLength = 40 };
            name.SetResourceReference(StyleProperty, "FieldBox");
            name.TextChanged += (_, __) => { var t = name.Text.Trim(); if (t.Length > 0) { b.Name = t; title.Text = t; Entry.Apply(b); } };
            sp.Children.Add(name);

            sp.Children.Add(Section("Gavetas"));
            var labels = new StackPanel();
            void Labels()
            {
                labels.Children.Clear();
                for (int i = 0; i < b.Drawers; i++)
                {
                    int k = i;
                    while (b.Labels.Count <= k) b.Labels.Add("");
                    while (b.Modes.Count <= k) b.Modes.Add("");
                    var row = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 10, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var box = new TextBox { Text = b.Labels[k], MaxLength = 30, Tag = "Gaveta " + (k + 1), Margin = new Thickness(0, 0, 8, 0) };
                    box.SetResourceReference(StyleProperty, "FieldBox");
                    box.TextChanged += (_, __) => { b.Labels[k] = box.Text.Trim(); Entry.Apply(b); };
                    row.Children.Add(box);
                    var mode = Chips("modo" + k, new[] { ("", "Igual"), ("grade", "Grade"), ("coluna", "Coluna") }, b.Modes[k] ?? "", v => { b.Modes[k] = v; Entry.Apply(b); });
                    Grid.SetColumn(mode, 1); row.Children.Add(mode);
                    labels.Children.Add(row);
                }
            }
            sp.Children.Add(U.Card(Chips("quantas", new[] { ("1", "1 gaveta"), ("2", "2 gavetas"), ("3", "3 gavetas") }, b.Drawers.ToString(), v => { b.Drawers = int.Parse(v); b.Height = 0; Entry.Apply(b); Labels(); })));
            sp.Children.Add(new TextBlock { Text = "Nome de cada gaveta e como ela abre", FontSize = 12, Foreground = U.B("#A8A8A8"), Margin = new Thickness(2, 10, 0, 6) });
            Labels();
            sp.Children.Add(U.Card(labels));

            sp.Children.Add(Section("Como os atalhos saem"));
            sp.Children.Add(U.Card(Chips("abertura", new[] { ("grade", "Grade ao lado"), ("coluna", "Uma coluna") }, b.Mode, v => { b.Mode = v; Entry.Apply(b); })));

            sp.Children.Add(Section("Tamanho"));
            var size = new StackPanel();
            size.Children.Add(Stepper("Largura", () => (int)Math.Round(b.Width / 20), v => { b.Width = Math.Clamp(v * 20, 160, 520); Entry.Apply(b); }, 8, 26));
            size.Children.Add(new Border { Height = 1, Background = U.B("#14FFFFFF"), Margin = new Thickness(0, 8, 0, 8) });
            size.Children.Add(Stepper("Altura", () => (int)Math.Round((b.Height > 0 ? b.Height : 46 + b.Drawers * 68) / 20), v => { b.Height = Math.Clamp(v * 20, 60 + b.Drawers * 44, 720); Entry.Apply(b); }, 4, 36));
            sp.Children.Add(U.Card(size));

            var del = new Button { Content = "Excluir gaveteiro", Margin = new Thickness(0, 24, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand };
            del.SetResourceReference(StyleProperty, "DangerPill");
            del.Click += (_, __) => Confirm(b, sp);
            sp.Children.Add(del);
            return Page(sp);
        }

        static UIElement Stepper(string label, Func<int> get, Action<int> set, int min = 1, int max = 12)
        {
            var d = new DockPanel();
            var val = new TextBlock { Text = get().ToString(), Width = 28, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 14 };
            var minus = U.IconButton("", "Menos", (_, __) => { int v = Math.Max(min, get() - 1); set(v); val.Text = v.ToString(); });
            var plus = U.IconButton("", "Mais", (_, __) => { int v = Math.Min(max, get() + 1); set(v); val.Text = v.ToString(); });
            var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { minus, val, plus } };
            DockPanel.SetDock(right, Dock.Right);
            d.Children.Add(right);
            d.Children.Add(new TextBlock { Text = label, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            return d;
        }

        static UIElement Chips(string group, (string id, string name)[] opts, string current, Action<string> pick)
        {
            var w = new WrapPanel();
            foreach (var (id, nm) in opts)
            {
                var c = U.Chip(nm, group);
                c.IsChecked = current == id;
                c.Checked += (_, __) => pick(id);
                w.Children.Add(c);
            }
            return w;
        }

        void Confirm(Box b, StackPanel sp)
        {
            if (sp.Children[^1] is Border x && x.Tag as string == "confirm") return;
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = "Excluir \"" + b.Name + "\"?", FontSize = 14, FontWeight = FontWeights.SemiBold });
            box.Children.Add(new TextBlock { Text = "Os atalhos das gavetas voltam soltos para a área de trabalho.", FontSize = 12, Foreground = U.B("#A8A8A8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var yes = new Button { Content = "Excluir", Cursor = Cursors.Hand };
            yes.SetResourceReference(StyleProperty, "DangerPill");
            yes.Click += (_, __) => { Entry.Delete(b); Home(false); };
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
