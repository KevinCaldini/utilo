using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons.Prateleira
{
    /// <summary>A tela da Prateleira dentro do Utilo: abrir, chacoalho, atalho, o que guardar, quando apagar e para onde minimizar.</summary>
    public sealed class SettingsView : UserControl
    {
        readonly PanelWindow _panel;
        readonly ResourceDictionary _theme;
        readonly Button _back; readonly FrameworkElement _icone;
        readonly TextBlock _summary = new();
        readonly StackPanel _body = new() { Margin = new Thickness(12, 0, 12, 12) };
        Action _backAction;
        bool _loading;

        public SettingsView(PanelWindow panel)
        {
            _panel = panel;
            _theme = new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Prateleira;component/Theme.xaml") };
            Resources.MergedDictionaries.Add(_theme);
            Focusable = false;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            var head = new Grid { Margin = new Thickness(18, 16, 14, 12), Height = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Style = (Style)_theme["IconButton"] };
            var arrow = Visuals.Glyph("M9,2 L3,8 L9,14 M3,8 H16", null, 12);
            arrow.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            _back.Content = arrow;
            _back.Click += (s, e) => GoBack();
            _icone = PanelWindow.IconeDaLoja();
            head.Children.Add(_icone);
            head.Children.Add(_back);
            var title = new TextBlock { Text = "Prateleira", Margin = new Thickness(12, 0, 8, 1), Style = (Style)_theme["PageTitle"] };
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            root.Children.Add(head);

            var sv = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Style = (Style)_theme["OverlayScroll"] };
            Grid.SetRow(sv, 1);
            root.Children.Add(sv);
            Content = root;
            Build();
        }

        public void Prepare(Action back)
        {
            _backAction = back;
            _back.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            _icone.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            Build();
        }

        void GoBack()
        {
            var b = _backAction;
            _panel.HideNow();
            b?.Invoke();
        }

        // ---------------- montagem ----------------

        void Build()
        {
            _loading = true;
            var st = Entry.Settings;
            _body.Children.Clear();
            (_summary.Parent as Panel)?.Children.Remove(_summary);     // ainda preso no cartão da montagem de antes: sem isto as opções nem abriam

            int n = Store.Items.Count;
            _summary.Text = n == 0 ? "Vazia. Chacoalhe o mouse arrastando um arquivo." : n == 1 ? "1 item guardado." : n + " itens guardados.";
            var open = Pill("Abrir", (s, e) => { _panel.HideNow(); Entry.OpenShelf(); });
            _body.Children.Add(Card("Prateleira", _summary, open));

            _body.Children.Add(Card("Abrir ao chacoalhar", Hint("Enquanto arrasta um arquivo, texto ou link."),
                Switch(st.Shake, v => { st.Shake = v; Entry.ApplySettings(); })));

            _body.Children.Add(Section("Força do chacoalho"));
            _body.Children.Add(Options("forca", new[] { ("Leve: abre fácil", "0"), ("Média", "1"), ("Forte: precisa chacoalhar bem", "2") }, st.Strength.ToString(),
                v => { st.Strength = int.Parse(v); Entry.ApplySettings(); }));

            var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var k in new[] { "Ctrl", "Shift", "Espaço" }) keys.Children.Add(Key(k));
            _body.Children.Add(Card("Atalho de teclado", Hint("Abre e minimiza a prateleira."), keys));

            _body.Children.Add(Aparencia.Secao());

            _body.Children.Add(Section("Guardar"));
            _body.Children.Add(Card("Prints entram sozinhos", Hint("Prints salvos em Imagens > Capturas de Tela (Print Screen e Windows + Shift + S) vão direto para a prateleira."),
                Switch(st.AutoPrints, v => { st.AutoPrints = v; Entry.ApplySettings(); })));
            _body.Children.Add(Section("Ao guardar um arquivo"));
            _body.Children.Add(Options("copia", new[] { ("Só o caminho: o arquivo fica onde está", "0"), ("Uma cópia: continua aqui mesmo se o original sumir", "1") },
                st.CopyFiles ? "1" : "0", v => { st.CopyFiles = v == "1"; Entry.ApplySettings(); }));
            _body.Children.Add(Section("Apagar o que for esquecido"));
            _body.Children.Add(Options("dias", new[] { ("Depois de 1 dia", "1"), ("Depois de 3 dias", "3"), ("Depois de 1 semana", "7"), ("Depois de 30 dias", "30"), ("Nunca", "0") },
                st.ForgetDays.ToString(), v => { st.ForgetDays = int.Parse(v); Entry.ApplySettings(); Store.Purge(st.ForgetDays); }));

            _body.Children.Add(Section("Ao minimizar, ir para"));
            _body.Children.Add(Options("onde", new[] { ("Barra de tarefas", "barra"), ("Borda direita", "direita"), ("Borda esquerda", "esquerda"), ("Borda de cima", "cima"), ("Borda de baixo", "baixo") },
                st.MinimizeTo, v => { st.MinimizeTo = v; Entry.ApplySettings(); }));

            var clear = Pill("Esvaziar", (s, e) => { Store.Clear(); Build(); });
            clear.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x9A));
            var last = Card("Esvaziar a prateleira", Hint("Os arquivos originais não são mexidos."), clear);
            last.Margin = new Thickness(0, 8, 0, 0);
            _body.Children.Add(last);
            _loading = false;
        }

        Border Card(string title, UIElement sub, UIElement right)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13 });
            if (sub != null) sp.Children.Add(sub);
            g.Children.Add(sp);
            if (right != null) { Grid.SetColumn(right, 1); g.Children.Add(right); }
            return new Border { Style = (Style)_theme["Card"], Child = g };
        }

        TextBlock Hint(string text) => new() { Text = text, Style = (Style)_theme["Hint"] };

        TextBlock Section(string text) => new() { Text = text, Style = (Style)_theme["Section"], Margin = new Thickness(6, 12, 0, 8) };

        UIElement Switch(bool on, Action<bool> changed)
        {
            var cb = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Style = (Style)_theme["Switch"] };
            cb.Click += (s, e) => { if (!_loading) changed(cb.IsChecked == true); };
            return cb;
        }

        Button Pill(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Style = (Style)_theme["Pill"], VerticalAlignment = VerticalAlignment.Center };
            b.Click += click;
            return b;
        }

        static Border Key(string k) => new()
        {
            CornerRadius = new CornerRadius(4), Background = Visuals.Gray(0xFF, 0x14), Borda = Bordas.Cartao,
            BorderThickness = new Thickness(1, 1, 1, 2), Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(4, 0, 0, 0),
            Child = new TextBlock { Text = k, FontSize = 11.5, Foreground = Visuals.Gray(0xE6) }
        };

        Border Options(string group, (string label, string value)[] items, string current, Action<string> changed)
        {
            var sp = new StackPanel();
            foreach (var (label, value) in items)
            {
                var rb = new RadioButton { Content = label, GroupName = "prateleira-" + group, Tag = value, Style = (Style)_theme["OptionRow"], IsChecked = value == current };
                rb.Checked += (s, e) => { if (!_loading) changed((string)rb.Tag); };
                sp.Children.Add(rb);
            }
            var bd = new Border { Style = (Style)_theme["Card"], Padding = new Thickness(4), Child = sp };
            return bd;
        }
    }
}
