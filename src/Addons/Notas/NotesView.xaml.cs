using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.Notas
{
    /// <summary>Tela das notas: lista com busca, filtros por tipo e por cor, abrir a pasta, editar e apagar.</summary>
    public partial class NotesView : UserControl
    {
        static readonly CultureInfo PtBr = new("pt-BR");
        readonly PanelWindow _panel;
        Action _back;
        string _kind = "all";
        string _color;
        bool _dirty = true;
        readonly Button _engrenagem;

        public NotesView(PanelWindow panel)
        {
            InitializeComponent();
            SemSombra.Vestir(ColorPopup);
            _panel = panel;
            _engrenagem = PainelComConfiguracoes.Engrenagem(Topo, panel);
            // "todas as cores" primeiro, depois uma bolinha para cada cor
            var all = new ToggleButton { Style = (Style)FindResource("ColorFilter"), Tag = null, ToolTip = "Todas as cores", Margin = new Thickness(2), Background = RainbowBrush() };
            all.Click += OnColorFilter;
            ColorFilters.Children.Add(all);
            foreach (var (id, rgb, name) in NoteStream.Colors)
            {
                var t = new ToggleButton
                {
                    Style = (Style)FindResource("ColorFilter"), Tag = id, ToolTip = name, Margin = new Thickness(2),
                    Background = ThemeKit.Fixa(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)))
                };
                t.Click += OnColorFilter;
                ColorFilters.Children.Add(t);
            }
            UpdateColorButton();
            // lista virtualizada também com grupos (só os cartões visíveis existem), como no histórico da área de transferência
            VirtualizingPanel.SetIsVirtualizing(List, true);
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(List, true);
            VirtualizingPanel.SetVirtualizationMode(List, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(List, ScrollUnit.Pixel);
            ScrollViewer.SetCanContentScroll(List, true);
            NoteIndex.Changed += OnNotes;
            Editor.Done += saved => ShowList(true);
            PreviewKeyDown += OnKey;
        }

        void OnNotes() => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_panel.IsVisible && ListPage.Visibility == Visibility.Visible) Refresh(); else _dirty = true;
        }));

        // eventos estáticos seguram a tela na memória depois que a extensão é desligada
        public void Soltar()
        {
            NoteIndex.Changed -= OnNotes;
            _searchDelay?.Stop();
        }

        public void Prepare(Action back)
        {
            _back = back;
            ShowList(false);
            Search.Text = "";
            _searchDelay?.Stop();
            Refresh();
            List.SelectedIndex = -1;
            Dispatcher.BeginInvoke(new Action(() => { Search.Focus(); Keyboard.Focus(Search); }), DispatcherPriority.Input);
            // confere se algum item mudou de nome ou de lugar desde a última vez
            Task.Run(NoteIndex.Refresh);
        }

        // ---------------- páginas ----------------

        void ShowList(bool animate)
        {
            EditPage.Visibility = Visibility.Collapsed;
            ListPage.Visibility = Visibility.Visible;
            HeaderText.Text = "Notas";
            _engrenagem.Visibility = Aparencia.Tem ? Visibility.Visible : Visibility.Collapsed;
            BackButton.Visibility = _back != null ? Visibility.Visible : Visibility.Collapsed;
            HeadIcon.Visibility = _back != null ? Visibility.Collapsed : Visibility.Visible;
            if (animate) { PanelWindow.PageIn(ListPage, -1); if (_dirty) Refresh(); Search.Focus(); }
        }

        void ShowEditor(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return;
            Editor.Load(path);
            ListPage.Visibility = Visibility.Collapsed;
            EditPage.Visibility = Visibility.Visible;
            HeaderText.Text = "Editar nota";
            _engrenagem.Visibility = Visibility.Collapsed;
            BackButton.Visibility = Visibility.Visible;
            HeadIcon.Visibility = Visibility.Collapsed;
            PanelWindow.PageIn(EditPage, 1);
            Editor.FocusBox();
        }

        void OnBack(object sender, RoutedEventArgs e)
        {
            if (EditPage.Visibility == Visibility.Visible) { ShowList(true); return; }
            var b = _back;
            if (b == null) return;
            b();
            _panel.HideNow();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || e.Handled) return;
            e.Handled = true;
            if (EditPage.Visibility == Visibility.Visible) ShowList(true);
            else _panel.HidePanel();
        }

        // ---------------- lista ----------------

        void Refresh()
        {
            _dirty = false;
            var q = Search.Text.Trim();
            var cmp = PtBr.CompareInfo;
            const CompareOptions opt = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            var all = NoteIndex.Items;
            IEnumerable<NoteEntry> src = all.Where(i => !NoteIndex.InRecycleBin(i.Path));
            if (_kind == "due") src = src.Where(i => i.Due != null);
            else if (_kind == "file") src = src.Where(i => !i.IsDir);
            else if (_kind == "dir") src = src.Where(i => i.IsDir);
            if (_color != null) src = src.Where(i => i.Color == _color);
            if (q.Length > 0)
                src = src.Where(i => cmp.IndexOf(i.Text ?? "", q, opt) >= 0 || cmp.IndexOf(i.Name, q, opt) >= 0 || cmp.IndexOf(i.Path, q, opt) >= 0);
            // com prazo primeiro (o mais perto no topo), depois as outras pela mais recente
            var list = src.ToList();
            bool anyDue = list.Any(i => i.Due != null), anyFree = list.Any(i => i.Due == null);
            var shown = list.Where(i => i.Due != null).OrderBy(i => i.Due)
                .Concat(list.Where(i => i.Due == null).OrderByDescending(i => i.Updated))
                .Select(i => new NoteVM(i, anyDue && anyFree)).ToList();
            var sel = (List.SelectedItem as NoteVM)?.Item.Path;
            var view = new System.Windows.Data.ListCollectionView(shown);
            if (anyDue && anyFree) view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(NoteVM.Group)));
            List.ItemsSource = view;
            if (sel != null) List.SelectedItem = shown.FirstOrDefault(v => v.Item.Path == sel);
            CountText.Text = shown.Count == 1 ? "1 nota" : shown.Count.ToString("N0", PtBr) + " notas";
            CountText.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = all.Count == 0 ? "Nenhuma nota ainda" : "Nada encontrado";
        }

        // pesquisa: espera a pessoa parar de digitar um instante (cada Refresh refaz a lista inteira)
        DispatcherTimer _searchDelay;

        void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (_searchDelay == null)
            {
                _searchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                _searchDelay.Tick += (_, __) => { _searchDelay.Stop(); Refresh(); };
            }
            _searchDelay.Stop();
            _searchDelay.Start();
        }

        void OnKindChecked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton r && r.Tag is string k) { _kind = k; if (IsLoaded) Refresh(); }
        }

        void OnColorFilter(object sender, RoutedEventArgs e)
        {
            var t = (ToggleButton)sender;
            _color = t.Tag as string;
            UpdateColorButton();
            Refresh();
            CloseColors();
        }

        static Brush RainbowBrush()
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            uint[] c = { 0xFFC83D, 0x4CC2FF, 0x6CCB5F, 0xFF7A7A, 0xC9A0FF };
            for (int i = 0; i < c.Length; i++) g.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(c[i] >> 16), (byte)(c[i] >> 8), (byte)c[i]), i / (double)(c.Length - 1)));
            g.Freeze();
            return ThemeKit.Fixa(g);
        }

        // o botão mostra a cor escolhida (ou as cores todas, misturadas)
        void UpdateColorButton()
        {
            Brush fill = RainbowBrush();
            if (_color != null)
            {
                uint c = NoteStream.ColorRgb(_color);
                fill = ThemeKit.Fixa(new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)));
            }
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Fill = fill, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L3.5,3.5 L7,0"), Stroke = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)), StrokeThickness = 1.2, Margin = new Thickness(5, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
            ColorButton.Content = sp;
            ColorButton.ToolTip = _color == null ? "Filtrar por cor" : "Cor: " + NoteStream.Colors.FirstOrDefault(x => x.Id == _color).Name;
            foreach (ToggleButton o in ColorFilters.Children) o.IsChecked = (o.Tag as string) == _color;
        }

        // clicou: as bolinhas descem uma embaixo da outra até formar uma coluna
        void OnColorButton(object sender, RoutedEventArgs e)
        {
            if (ColorPopup.IsOpen) { CloseColors(); return; }
            ColorPopup.HorizontalOffset = (ColorButton.ActualWidth - 30) / 2;
            ColorPopup.IsOpen = true;
            ColorButton.IsChecked = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            int i = 0;
            foreach (FrameworkElement o in ColorFilters.Children)
            {
                var tt = new TranslateTransform(0, -26 * (i + 1));
                o.RenderTransform = tt;
                o.Opacity = 0;
                var begin = TimeSpan.FromMilliseconds(22 * i);
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-26 * (i + 1), 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, BeginTime = begin });
                o.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { BeginTime = begin });
                i++;
            }
            var st = new ScaleTransform(1, 0.2);
            ColorColumn.RenderTransformOrigin = new Point(0.5, 0);
            ColorColumn.RenderTransform = st;
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        }

        // escolheu (ou clicou fora): a coluna sobe de volta para dentro do botão
        void CloseColors()
        {
            if (!ColorPopup.IsOpen) { ColorButton.IsChecked = false; return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var st = ColorColumn.RenderTransform as ScaleTransform ?? new ScaleTransform(1, 1);
            ColorColumn.RenderTransform = st;
            var a = new DoubleAnimation(1, 0.2, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
            a.Completed += (s, e) => { ColorPopup.IsOpen = false; st.BeginAnimation(ScaleTransform.ScaleYProperty, null); };
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            ColorColumn.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.Stop });
            ColorButton.IsChecked = false;
        }

        void OnColorPopupClosed(object sender, EventArgs e) => ColorButton.IsChecked = false;

        void OnSearchKey(object sender, KeyEventArgs e)
        {
            // Enter ou seta logo depois de digitar: a lista já tem de ser a da pesquisa
            if (_searchDelay?.IsEnabled == true && e.Key is Key.Enter or Key.Up or Key.Down) { _searchDelay.Stop(); Refresh(); }
            var items = List.Items;
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                e.Handled = true;
                if (items.Count == 0) return;
                int i = List.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                List.SelectedIndex = Math.Max(0, Math.Min(items.Count - 1, i));
                List.ScrollIntoView(List.SelectedItem);
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                var vm = (List.SelectedItem ?? (items.Count > 0 ? items[0] : null)) as NoteVM;
                if (vm != null) Reveal(vm.Item.Path);
            }
        }

        /// <summary>Clique na linha: abre a pasta com o item já selecionado.</summary>
        void OnListClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (PanelWindow.FindParent<ButtonBase>(src) != null) return;
            var row = PanelWindow.FindParent<ListBoxItem>(src);
            if (row?.DataContext is NoteVM vm) Reveal(vm.Item.Path);
        }

        void OnOpenFolder(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is NoteVM vm) Reveal(vm.Item.Path);
        }

        void OnEdit(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is NoteVM vm) ShowEditor(vm.Item.Path);
        }

        // a lixeira fica vermelha no primeiro clique; o segundo apaga
        Button _armed;
        DispatcherTimer _disarm;

        void OnDelete(object sender, RoutedEventArgs e)
        {
            if (sender is not Button b || b.DataContext is not NoteVM vm) return;
            if (_armed != b)
            {
                Disarm();
                _armed = b;
                b.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4));
                b.ToolTip = "Clique de novo para apagar";
                _disarm ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                _disarm.Tick -= OnDisarm; _disarm.Tick += OnDisarm;
                _disarm.Stop(); _disarm.Start();
                return;
            }
            Disarm();
            var err = NoteIndex.Remove(vm.Item.Path);
            if (err != null) Shell.Log("apagar nota: " + err);
            Refresh();
        }

        void OnDisarm(object s, EventArgs e) => Disarm();

        void Disarm()
        {
            _disarm?.Stop();
            if (_armed != null) { _armed.ClearValue(ForegroundProperty); _armed.ToolTip = "Apagar a nota"; }
            _armed = null;
        }

        void Reveal(string p)
        {
            try
            {
                if (File.Exists(p) || Directory.Exists(p))
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + p + "\"") { UseShellExecute = true });
                else
                {
                    var dir = System.IO.Path.GetDirectoryName(p);
                    while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir = System.IO.Path.GetDirectoryName(dir);
                    if (string.IsNullOrEmpty(dir)) return;
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
                }
                _panel.HidePanel();
            }
            catch (Exception ex) { Shell.Log("mostrar na pasta: " + ex.Message); }
        }
    }

    /// <summary>Como cada nota aparece na lista.</summary>
    public sealed class NoteVM
    {
        static readonly CultureInfo PtBr = new("pt-BR");
        public NoteEntry Item { get; }
        readonly bool _grouped;
        public NoteVM(NoteEntry e, bool grouped = false) { Item = e; _grouped = grouped; }
        public string Group => Item.Due != null ? "Próximos prazos" : "Sem prazo";

        static SolidColorBrush Fz(byte a, uint c) { var b = new SolidColorBrush(Color.FromArgb(a, (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
        static readonly SolidColorBrush Orange = Fz(255, 0xFFB04C), OrangeBack = Fz(0x26, 0xFFB04C), Red = Fz(255, 0xFF7A7A), RedBack = Fz(0x26, 0xFF7A7A);
        bool Late => Item.Due is DateTime d && d <= DateTime.Now;
        public Visibility DueVisibility => Item.Due != null ? Visibility.Visible : Visibility.Collapsed;
        public Brush DueBrush => Late ? Red : Orange;
        public Brush DueBack => Late ? RedBack : OrangeBack;
        public string DueText
        {
            get
            {
                if (Item.Due is not DateTime d) return "";
                var today = DateTime.Today;
                string day = d.Date == today ? "Hoje" : d.Date == today.AddDays(1) ? "Amanhã" : d.Date == today.AddDays(-1) ? "Ontem"
                    : d.Date > today && d.Date < today.AddDays(7) ? NotesCap(d.ToString("dddd", PtBr).Replace("-feira", "")) + ", " + d.ToString("dd/MM")
                    : d.ToString(d.Year == today.Year ? "dd/MM" : "dd/MM/yyyy");
                if (Late) return d.Date == today ? "Hoje, " + d.ToString("HH:mm") : "Atrasado · " + day.ToLower(PtBr);
                return d.Date == today ? "Hoje, " + d.ToString("HH:mm") : day;
            }
        }
        static string NotesCap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
        /// <summary>Com prazo, a data da nota sai (o prazo já está ali).</summary>
        public string WhenPart => Item.Due != null ? "" : "  •  " + When;

        public string Name => Item.Name;
        public string Path => Item.Path;
        public string Text => Item.Text;
        public string Place => Places.Short(System.IO.Path.GetDirectoryName(Item.Path.TrimEnd('\\')));
        public Brush ColorBrush
        {
            get
            {
                uint c = NoteStream.ColorRgb(Item.Color);
                var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
                b.Freeze();
                return ThemeKit.Fixa(b);
            }
        }
        public string When
        {
            get
            {
                var d = Item.Updated.ToLocalTime();
                var today = DateTime.Today;
                if (d.Date == today) return "hoje";
                if (d.Date == today.AddDays(-1)) return "ontem";
                return d.ToString(d.Year == today.Year ? "dd/MM" : "dd/MM/yyyy", PtBr);
            }
        }
        public ImageSource Icon => HistoricoPC.FileIcons.For(Item.Path, Item.IsDir);
    }
}
