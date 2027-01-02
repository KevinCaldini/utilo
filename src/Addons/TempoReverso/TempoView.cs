using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.TempoReverso
{
    /// <summary>
    /// A linha do tempo, no painel padrão do Utilo (PanelWindow: sobe da barra de tarefas, mesmo fundo, cartões e bordas
    /// dos outros painéis). O primeiro item já vem selecionado; Enter (ou clique) traz de volta, as setas (ou T de novo)
    /// andam na lista, Esc fecha.
    /// </summary>
    public sealed class TempoView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        readonly StackPanel _list = new();
        readonly ScrollViewer _scroll;
        string _filter = "tudo";
        int _sel;
        readonly List<(Border row, Ev ev)> _rows = new();
        readonly List<Border> _marcas = new();   // a marca azul à esquerda: só do item selecionado (teclado), nunca do hover
        int _hover = -1;
        string _expanded;

        readonly PanelWindow _panel;
        readonly Grid Body = new();

        public TempoView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.TempoReverso;component/Theme.xaml") });
            Focusable = false;
            Content = Body;
            Body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Body.RowDefinitions.Add(new RowDefinition());
            // cabeçalho no padrão dos painéis (ícone, título)
            var head = new Grid { Margin = Tokens.Cabecalho, MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.Children.Add(PanelWindow.IconeDaLoja());
            var title = new TextBlock { Text = "Tempo Reverso", Margin = new Thickness(12, 0, 8, 1) };
            title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            PainelComConfiguracoes.Engrenagem(head, _panel);
            Body.Children.Add(head);
            var chips = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(Tokens.Respiro - 3, 0, Tokens.Respiro - 3, Tokens.Respiro) };
            foreach (var (id, name) in new[] { ("tudo", "Tudo"), ("janelas", "Janelas"), ("notificacoes", "Notificações"), ("arquivos", "Arquivos") })
            {
                var c = U.Chip(name, "filtro");
                c.IsChecked = id == _filter;
                c.Checked += (_, __) => { _filter = id; _sel = 0; Fill(); };
                c.HorizontalAlignment = HorizontalAlignment.Stretch; c.HorizontalContentAlignment = HorizontalAlignment.Center; c.Margin = new Thickness(3, 0, 3, 0);
                chips.Children.Add(c);
            }
            Grid.SetRow(chips, 1);
            Body.Children.Add(chips);
            // o estilo da rolagem fina ignora Padding: a margem vai na própria lista
            _list.Margin = Tokens.Pagina;
            _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _scroll.SetResourceReference(StyleProperty, "OverlayScroll8");
            Grid.SetRow(_scroll, 2);
            Body.Children.Add(_scroll);
            PreviewKeyDown += OnKey;
            History.Changed += OnHistory;
        }

        void OnHistory() { if (IsVisible) Fill(); }

        // eventos estáticos seguram a tela na memória depois que a extensão é desligada
        public void Soltar() => History.Changed -= OnHistory;

        void Hide() => _panel.HidePanel();

        /// <summary>Antes de subir: lista nova, primeiro item selecionado, no topo.</summary>
        public void Prepare()
        {
            _sel = 0; _expanded = null;
            Fill();
            _scroll.ScrollToTop();
        }

        public void Next() { Move(1); }

        void OnKey(object s, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape: Hide(); break;
                case Key.Down: Move(1); break;
                case Key.Up: Move(-1); break;
                case Key.Enter: if (_sel < _rows.Count) Act(_rows[_sel].ev); break;
                default: return;
            }
            e.Handled = true;
        }

        void Move(int d)
        {
            if (_rows.Count == 0) return;
            _sel = (_sel + d + _rows.Count) % _rows.Count;
            Paint();
            _rows[_sel].row.BringIntoView();
        }

        IEnumerable<Ev> Visible() => History.Items.Where(e => _filter switch
        {
            "janelas" => e.Kind is "janela" or "pasta",
            "notificacoes" => e.Kind == "notificacao",
            "arquivos" => e.Kind is "renomeado" or "movido" or "excluido",
            _ => true
        });

        void Fill()
        {
            _list.Children.Clear();
            _rows.Clear();
            _marcas.Clear();
            _hover = -1;
            var items = Visible().ToList();
            if (items.Count == 0)
            {
                _list.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 40, Foreground = U.B("#30FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 120, 0, 10) });
                _list.Children.Add(new TextBlock { Text = "Nada por aqui ainda", FontSize = 13, Foreground = U.B("#8A8A8A"), HorizontalAlignment = HorizontalAlignment.Center });
                return;
            }
            string lastDay = null;
            foreach (var e in items)
            {
                var day = Day(e.Time);
                if (day != lastDay) { _list.Children.Add(new TextBlock { Text = day, FontSize = 12, Foreground = U.B("#A8A8A8"), Margin = new Thickness(4, _rows.Count == 0 ? 2 : 12, 0, 8) }); lastDay = day; }
                var row = Row(e);
                _rows.Add((row, e));
                _list.Children.Add(row);
            }
            if (_sel >= _rows.Count) _sel = 0;
            Paint();
        }

        static string Day(DateTime t) => t.Date == DateTime.Today ? "Hoje" : t.Date == DateTime.Today.AddDays(-1) ? "Ontem" : t.ToString("dd/MM");

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalSeconds < 60) return "agora";
            if (d.TotalMinutes < 60) return $"há {(int)d.TotalMinutes} min";
            return t.ToString("HH:mm");
        }

        void Paint()
        {
            // hover: só o fundo clareia (suave); selecionado: fundo claro e a marca azul à esquerda
            for (int i = 0; i < _rows.Count; i++)
            {
                var b = _rows[i].row;
                bool sel = i == _sel;
                global::Utilo.Addons.Hover.Fundo(b, sel || i == _hover ? U.B("#1AFFFFFF") : U.B("#0FFFFFFF"));
                if (i < _marcas.Count) _marcas[i].Opacity = sel ? 1 : 0;
            }
        }

        Border Row(Ev e)
        {
            var (glyph, color, verb) = e.Kind switch
            {
                "janela" => ("", "#4CC2FF", "Janela fechada"),
                "pasta" => ("", "#FCD34D", "Pasta fechada"),
                "notificacao" => ("", "#C792EA", e.App ?? "Notificação"),
                "renomeado" => ("", "#5ED47A", "Renomeado · era " + e.Body),
                "movido" => ("", "#FFB04C", "Movido para " + System.IO.Path.GetFileName(e.App ?? "")),
                "excluido" => (Simbolo.Lixeira, "#FF6B6B", "Excluído de " + System.IO.Path.GetFileName(e.App ?? "")),
                _ => (Simbolo.Desfazer, "#4CC2FF", "")
            };
            var col = (Color)ColorConverter.ConvertFromString(color);
            UIElement icon = null;
            if (e.Kind == "janela" && e.Exe != null && File.Exists(e.Exe))
            {
                var src = ShellImage.Get(e.Exe, 32);
                if (src != null) icon = new Image { Source = src, Width = 20, Height = 20 };
            }
            icon ??= new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 16, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (icon is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
            var tile = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x22, col.R, col.G, col.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, col.R, col.G, col.B)), BorderThickness = new Thickness(1), Child = icon
            };
            var d = new DockPanel();
            var time = new TextBlock { Text = Ago(e.Time), FontSize = 11.5, Foreground = U.B("#8A8A8A"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(time, Dock.Right);
            d.Children.Add(time);
            DockPanel.SetDock(tile, Dock.Left);
            d.Children.Add(tile);
            var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = e.Title, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis });
            var sub = e.Kind == "janela" ? verb + " · " + e.App : verb;
            text.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = U.B("#A8A8A8"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            if (e.Kind == "notificacao" && _expanded == e.Id)
            {
                if (!string.IsNullOrEmpty(e.Body))
                    text.Children.Add(new TextBlock { Text = e.Body, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = U.B("#E0E0E0") });
                var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 2) };
                if (!string.IsNullOrEmpty(e.Aumid)) acts.Children.Add(U.Pill("Abrir app", null, "accent", (_, __) => { if (NotificationTracker.OpenApp(e)) _panel.HideNow(); }));
                var copy = U.Pill("Copiar texto", null, null, (_, __) => { try { Clipboard.SetText(e.Title + (e.Body != null ? "\n" + e.Body : "")); U.Toast(Body, "Copiado!"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } });
                copy.Margin = new Thickness(acts.Children.Count > 0 ? 8 : 0, 0, 0, 0);
                acts.Children.Add(copy);
                text.Children.Add(acts);
                U.Rise(acts);
            }
            d.Children.Add(text);
            var marca = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = U.B("#4CC2FF"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-13, 0, 0, 0), Opacity = 0, IsHitTestVisible = false };
            _marcas.Add(marca);
            var corpo = new Grid();
            corpo.Children.Add(d);
            corpo.Children.Add(marca);
            var card = U.Card(corpo);
            card.Padding = new Thickness(12, 10, 12, 10);
            card.Margin = new Thickness(0, 0, 0, 4);
            card.Cursor = Cursors.Hand;
            card.MouseEnter += (_, __) => { _hover = _rows.FindIndex(r => r.ev == e); Paint(); };
            card.MouseLeave += (_, __) => { if (_hover == _rows.FindIndex(r => r.ev == e)) { _hover = -1; Paint(); } };
            card.MouseLeftButtonUp += (_, a) => { if (a.OriginalSource is DependencyObject o && IsButton(o)) return; Act(e); };
            return card;
        }

        static bool IsButton(DependencyObject o)
        {
            for (; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o))
                if (o is Button) return true;
            return false;
        }

        /// <summary>Traz de volta: reabre a janela ou a pasta, mostra a notificação, ou desfaz a mudança no arquivo.</summary>
        void Act(Ev e)
        {
            switch (e.Kind)
            {
                case "janela":
                    if (WindowTracker.Reopen(e)) { History.Remove(e); _panel.HideNow(); }
                    else U.Toast(Body, "O programa não foi encontrado.");
                    break;
                case "pasta":
                    if (FolderTracker.Reopen(e)) { History.Remove(e); _panel.HideNow(); }
                    break;
                case "notificacao":
                    _expanded = _expanded == e.Id ? null : e.Id;
                    Fill();
                    break;
                default:
                    var err = FileTracker.Undo(e);
                    if (err == null) { History.Remove(e); U.Toast(Body, "Desfeito"); }
                    else U.Toast(Body, err);
                    break;
            }
        }
    }
}
