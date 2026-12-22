using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using WF = System.Windows.Forms;

namespace Utilo.Addons.Historico
{
    public partial class HistoryView : UserControl
    {
        static readonly CultureInfo PtBr = new("pt-BR");
        const int Page = 150;

        readonly PanelWindow _panel;
        Action _back;          // aberto pelo card do Utilo: a seta volta para ele
        IntPtr _target;        // aberto pelo Windows + V: cola nesta janela
        string _kind = "all";
        int _limit = Page;
        bool _dirty = true;
        FiltroDeData _filtro;

        public HistoryView(PanelWindow panel)
        {
            InitializeComponent();
            // filtro de datas padrão do Utilo (atalhos + calendário)
            _filtro = new FiltroDeData(DayButton, DayText, () => Store.Items.Select(i => i.Time).ToArray());
            // o período escolhido fica guardado: na primeira vez é "Hoje" (abre leve), depois o último que a pessoa escolheu
            _filtro.Definir(Entry.Settings?.Periodo ?? "hoje");
            _filtro.Mudou += () =>
            {
                _limit = Page;
                Refresh(topo: true);
                var st = Entry.Settings;
                if (st != null && st.Periodo != _filtro.Preset) { st.Periodo = _filtro.Preset; Task.Run(st.Save); }
            };
            // lista virtualizada (só os cartões visíveis existem), rolando por pixel com a rolagem suave
            VirtualizingPanel.SetIsVirtualizing(List, true);
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(List, true);
            VirtualizingPanel.SetVirtualizationMode(List, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(List, ScrollUnit.Pixel);
            List.Loaded += (_, __) => { if (List.Template?.FindName("Sv", List) is ScrollViewer sv) sv.CanContentScroll = true; };
            _panel = panel;
            Store.Changed += OnHistory;
            PreviewKeyDown += OnKey;
        }

        void OnHistory() { if (_panel.IsVisible && ListPage.Visibility == Visibility.Visible) Refresh(); else _dirty = true; }

        // eventos estáticos seguram a tela na memória depois que a extensão é desligada
        public void Soltar()
        {
            Store.Changed -= OnHistory;
            _searchDelay?.Stop();
            _gen++; // uma pesquisa em andamento não volta para a tela
        }

        /// <summary>Antes de abrir: de onde veio (card do Utilo ou Windows + V).</summary>
        public void Prepare(Action back, IntPtr target)
        {
            _back = back;
            _target = target;
            ShowList(false);
            Search.Text = "";
            _limit = Page;
            // "Hoje" e "Últimos dias" recalculados a partir de hoje (o painel pode ter ficado aberto de um dia para outro)
            _filtro.Definir(Entry.Settings?.Periodo ?? _filtro.Preset);
            Refresh(topo: true);
            List.SelectedIndex = -1;
            Dispatcher.BeginInvoke(new Action(() => { Search.Focus(); Keyboard.Focus(Search); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ---------------- páginas ----------------

        void ShowList(bool animate)
        {
            SettingsPage.Visibility = Visibility.Collapsed;
            ListPage.Visibility = Visibility.Visible;
            HeaderText.Text = "Área de transferência";
            GearButton.Visibility = Visibility.Visible;
            BackButton.Visibility = _back != null ? Visibility.Visible : Visibility.Collapsed;
            HeadIcon.Visibility = _back != null ? Visibility.Collapsed : Visibility.Visible;
            if (animate) { PanelWindow.PageIn(ListPage, -1); if (_dirty) Refresh(); Search.Focus(); }
        }

        internal void ShowSettings() => OnSettings(null, null);

        void OnSettings(object sender, RoutedEventArgs e)
        {
            var st = Entry.Settings;
            foreach (RadioButton r in DaysList.Children) r.IsChecked = (string)r.Tag == st.Days.ToString(CultureInfo.InvariantCulture);
            WinVSwitch.IsChecked = st.ReplaceWinV;
            ResetClear();
            ListPage.Visibility = Visibility.Collapsed;
            SettingsPage.Visibility = Visibility.Visible;
            HeaderText.Text = "Configurações";
            GearButton.Visibility = Visibility.Collapsed;
            BackButton.Visibility = Visibility.Visible;
            HeadIcon.Visibility = Visibility.Collapsed;
            PanelWindow.PageIn(SettingsPage, 1);
        }

        void OnBack(object sender, RoutedEventArgs e)
        {
            if (SettingsPage.Visibility == Visibility.Visible) { ShowList(true); return; }
            var b = _back;
            if (b == null) return;
            b();              // a tela do Utilo volta no mesmo lugar...
            _panel.HideNow(); // ...e esta some
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (SettingsPage.Visibility == Visibility.Visible) ShowList(true);
                else _panel.HidePanel();
            }
        }

        // ---------------- lista ----------------

        // pesquisa: espera a pessoa parar de digitar um instante e filtra fora da interface (textos longos de
        // milhares de linhas não travam mais a digitação); só a resposta da última pesquisa entra na lista
        System.Windows.Threading.DispatcherTimer _searchDelay;
        int _gen;
        const int PageSearch = 60;

        bool _irAoTopo;

        void Refresh(bool topo = false)
        {
            _dirty = false;
            _irAoTopo |= topo;
            int gen = ++_gen;
            var q = Normalize(Search.Text.Trim());
            var kind = _kind;
            DateTime? de = _filtro?.De, ate = _filtro?.Ate;
            var items = Store.Items.ToList(); // retrato da lista: a filtragem roda em outra linha
            var limit = _limit;
            Task.Run(() =>
            {
                IEnumerable<ClipItem> src = items;
                src = kind switch
                {
                    "text" => src.Where(i => i.Kind == ClipKind.Text),
                    "link" => src.Where(i => i.Kind == ClipKind.Link),
                    "image" => src.Where(i => i.Kind == ClipKind.Image || (i.Kind == ClipKind.Files && i.Files?.Count == 1 && ClipVM.IsImageFile(i.Files[0]))),
                    "files" => src.Where(i => i.Kind == ClipKind.Files),
                    _ => src
                };
                if (de is DateTime d) src = src.Where(i => i.Time >= d);
                if (ate is DateTime a) src = src.Where(i => i.Time < a);
                if (q.Length > 0) src = src.Where(i => i.Text != null && Chave(i).Contains(q, StringComparison.Ordinal));
                var all = new List<ClipItem>();
                foreach (var i in src) { if (gen != _gen) return null; all.Add(i); }
                return all;
            }).ContinueWith(t =>
            {
                if (t.IsFaulted) { global::Utilo.Addons.Falha.Registrar(t.Exception); return; }
                if (t.Result == null || gen != _gen) return;
                Mostrar(t.Result, de, limit);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Mostrar(List<ClipItem> all, DateTime? day, int limit)
        {
            var pinned = day == null ? all.Where(i => i.Pinned).ToList() : new List<ClipItem>();
            var pinSet = new HashSet<ClipItem>(pinned);
            var rest = all.Where(i => !pinSet.Contains(i)).ToList();
            // o mesmo item reaproveita o mesmo cartão (as miniaturas e os cartões recicláveis não recomeçam a cada filtro)
            var shown = pinned.Concat(rest.Take(limit)).Select(i => Vm(i, i.Pinned && day == null)).ToList();

            var sel = (List.SelectedItem as ClipVM)?.Item;
            var view = new ListCollectionView(shown);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ClipVM.Group)));
            List.ItemsSource = view;
            if (sel != null) List.SelectedItem = shown.FirstOrDefault(v => v.Item == sel);
            if (_irAoTopo) { _irAoTopo = false; if (List.Template?.FindName("Sv", List) is ScrollViewer sv) sv.ScrollToTop(); }
            MoreButton.Visibility = rest.Count > limit ? Visibility.Visible : Visibility.Collapsed;

            bool empty = shown.Count == 0;
            Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = Store.Items.Count == 0 ? "Nada copiado ainda" : "Nada encontrado";
        }

        static readonly ConditionalWeakTable<ClipItem, ClipVM>[] _vms = { new(), new() };
        static ClipVM Vm(ClipItem i, bool fixado)
        {
            var t = _vms[fixado ? 1 : 0];
            if (t.TryGetValue(i, out var vm)) { vm.Atualizar(); return vm; } // fixado/dia podem ter mudado
            vm = new ClipVM(i, fixado);
            t.AddOrUpdate(i, vm);
            return vm;
        }

        /// <summary>Texto de pesquisa de cada item (minúsculo e sem acentos), calculado uma vez só.</summary>
        static readonly ConditionalWeakTable<ClipItem, string> _chaves = new();
        static string Chave(ClipItem i) => _chaves.GetValue(i, x => Normalize(x.Text));

        static string Normalize(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            var d = t.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var ch in d)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            _limit = Search.Text.Trim().Length > 0 ? PageSearch : Page;
            if (_searchDelay == null)
            {
                _searchDelay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
                _searchDelay.Tick += (_, __) => { _searchDelay.Stop(); Refresh(); };
            }
            _searchDelay.Stop();
            _searchDelay.Start();
        }

        void OnKindChecked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton r && r.Tag is string k) { _kind = k; _limit = Search.Text.Trim().Length > 0 ? PageSearch : Page; if (IsLoaded) Refresh(topo: true); }
        }

        void OnMore(object sender, RoutedEventArgs e) { _limit += Search.Text.Trim().Length > 0 ? PageSearch : Page; Refresh(); }

        void OnSearchKey(object sender, KeyEventArgs e)
        {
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
                var vm = (List.SelectedItem ?? (items.Count > 0 ? items[0] : null)) as ClipVM;
                if (vm != null) _ = Use(vm.Item);
            }
        }

        void OnListClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (PanelWindow.FindParent<ButtonBase>(src) != null) return;
            var row = PanelWindow.FindParent<ListBoxItem>(src);
            if (row?.DataContext is ClipVM vm) _ = Use(vm.Item);
        }

        void OnPin(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ClipVM vm) Store.TogglePin(vm.Item);
        }

        void OnDelete(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ClipVM vm) Store.Remove(vm.Item);
        }

        // ---------------- filtro por dia ----------------

        public static string DayName(DateTime d) => FiltroDeData.Nome(d);

        // ---------------- usar um item ----------------

        /// <summary>Botão de copiar: só põe na área de transferência (Ctrl+V), a tela continua aberta.</summary>
        void OnCopy(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not ClipVM vm) return;
            var data = Build(vm.Item);
            if (data != null && ClipKit.Set(data)) ShowToast();
        }

        /// <summary>Clique no item: cola direto no campo onde você estava digitando.</summary>
        async Task Use(ClipItem item)
        {
            var data = Build(item);
            if (data == null || !ClipKit.Set(data)) return;
            var target = _target;
            if (target != IntPtr.Zero && IsWindow(target))
            {
                // Windows + V: some na hora e cola no programa que estava na frente
                _panel.HideNow();
                PanelWindow.SetForegroundWindow(target);
                await Task.Delay(90);
                KeySender.ReleaseModifiers();
                KeySender.CtrlV();
            }
            else
            {
                ShowToast();
                await Task.Delay(700);
                _panel.HidePanel();
            }
        }

        static WF.DataObject Build(ClipItem item)
        {
            try
            {
                var d = new WF.DataObject();
                switch (item.Kind)
                {
                    case ClipKind.Text:
                    case ClipKind.Link:
                        if (string.IsNullOrEmpty(item.Text)) return null; // cifrado por outra conta: não troca o que está copiado
                        d.SetData(WF.DataFormats.UnicodeText, false, item.Text);
                        if (item.HasHtml && File.Exists(item.HtmlPath)) d.SetData(WF.DataFormats.Html, false, Cofre.LerTexto(item.HtmlPath));
                        if (item.HasRtf && File.Exists(item.RtfPath)) d.SetData(WF.DataFormats.Rtf, false, Cofre.LerTexto(item.RtfPath));
                        break;
                    case ClipKind.Image:
                        if (!File.Exists(item.ImagePath)) return null;
                        var bytes = Cofre.Ler(item.ImagePath);
                        d.SetData("PNG", false, new MemoryStream(bytes));
                        d.SetImage(new System.Drawing.Bitmap(new MemoryStream(bytes)));
                        break;
                    case ClipKind.Files:
                        var sc = new StringCollection();
                        foreach (var f in item.Files ?? new List<string>()) sc.Add(f);
                        d.SetFileDropList(sc);
                        break;
                }
                d.SetData(ClipKit.UtiloFormat, false, new MemoryStream(Encoding.UTF8.GetBytes(item.Id)));
                return d;
            }
            catch (Exception ex) { Shell.Log("montar item: " + ex.Message); return null; }
        }

        void ShowToast()
        {
            Toast.BeginAnimation(OpacityProperty, null);
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1100))));
            Toast.BeginAnimation(OpacityProperty, a);
        }

        // ---------------- engrenagem ----------------

        void OnDaysChecked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton r || !int.TryParse((string)r.Tag, out int days)) return;
            var st = Entry.Settings;
            if (st.Days == days) return;
            st.Days = days;
            st.Save();
            Store.Purge();
        }

        void OnWinVToggle(object sender, RoutedEventArgs e)
        {
            var st = Entry.Settings;
            st.ReplaceWinV = WinVSwitch.IsChecked == true;
            st.Save();
            Entry.ApplyWinV();
        }

        bool _confirmClear;
        System.Windows.Threading.DispatcherTimer _clearTimer;

        void OnClear(object sender, RoutedEventArgs e)
        {
            if (!_confirmClear)
            {
                _confirmClear = true;
                ClearButton.Content = "Apagar tudo";
                ClearButton.Style = (Style)FindResource("DangerPill");
                ClearHint.Text = "Clique de novo para confirmar.";
                if (_clearTimer == null)
                {
                    _clearTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                    _clearTimer.Tick += (s, a) => ResetClear();
                }
                _clearTimer.Stop();
                _clearTimer.Start();
                return;
            }
            Store.ClearUnpinned();
            ResetClear();
            ClearHint.Text = "Histórico limpo.";
        }

        void ResetClear()
        {
            _clearTimer?.Stop();
            _confirmClear = false;
            ClearButton.Content = "Limpar";
            ClearButton.Style = (Style)FindResource("Pill");
            ClearHint.Text = "Os itens fixados ficam.";
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    }

    /// <summary>Como cada item aparece na lista.</summary>
    public sealed class ClipVM : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public ClipItem Item { get; }
        readonly bool _inPinnedGroup;
        public ClipVM(ClipItem item, bool inPinnedGroup) { Item = item; _inPinnedGroup = inPinnedGroup; }

        /// <summary>Reaproveitado numa lista nova: os textos que dependem de fixado/dia/hora são lidos de novo.</summary>
        public void Atualizar() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

        // miniaturas decodificadas (cada uma pode passar de 500 KB): guarda só as últimas, saindo a mais antiga
        const int MaxThumbs = 80;
        static readonly Dictionary<string, ImageSource> _thumbs = new();
        static readonly Queue<string> _thumbOrder = new();
        static readonly SolidColorBrush Accent = Frozen(0x4CC2FF), Green = Frozen(0x6CCB5F), Yellow = Frozen(0xFFC83D), Lilac = Frozen(0xB59CFF), Text = Frozen(0xF2F2F2);
        static SolidColorBrush Frozen(uint c) { var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }

        public string Group => _inPinnedGroup ? "Fixados" : HistoryView.DayName(Item.Time.Date);
        public string TimeText => Item.Time.Date == DateTime.Today || _inPinnedGroup == false ? Item.Time.ToString("HH:mm") : Item.Time.ToString("dd/MM");

        // ícones brancos e arredondados, no padrão do Windows 11
        static readonly Dictionary<ClipKind, Geometry> _glyphs = new();
        public Geometry Glyph => _glyphs.TryGetValue(Item.Kind, out var g) ? g : _glyphs[Item.Kind] = Congelar(Geometry.Parse(Item.Kind switch
        {
            ClipKind.Link => "M8.6,11.4 L11.4,8.6 M9.3,5.5 L10.5,4.3 C12,2.8 14.4,2.8 15.8,4.2 C17.2,5.6 17.2,8 15.7,9.5 L14.5,10.7 M10.7,14.5 L9.5,15.7 C8,17.2 5.6,17.2 4.2,15.8 C2.8,14.4 2.8,12 4.3,10.5 L5.5,9.3",
            ClipKind.Image => "M5.5,3.5 H14.5 C16.2,3.5 17.5,4.8 17.5,6.5 V13.5 C17.5,15.2 16.2,16.5 14.5,16.5 H5.5 C3.8,16.5 2.5,15.2 2.5,13.5 V6.5 C2.5,4.8 3.8,3.5 5.5,3.5 Z M3.2,14.8 L7.6,10.4 C8,10 8.6,10 9,10.4 L12.4,13.8 M11.2,12.6 L12.6,11.2 C13,10.8 13.6,10.8 14,11.2 L17,14.2 M13.9,7.3 A1.2,1.2 0 1 1 13.89,7.3 Z",
            ClipKind.Files => "M2.5,6 C2.5,4.6 3.6,3.5 5,3.5 H7.4 C7.9,3.5 8.4,3.7 8.8,4.1 L10,5.3 H15 C16.4,5.3 17.5,6.4 17.5,7.8 V14 C17.5,15.4 16.4,16.5 15,16.5 H5 C3.6,16.5 2.5,15.4 2.5,14 Z",
            _ => "M6,2.5 H11.2 C11.6,2.5 12,2.7 12.3,3 L15.5,6.2 C15.8,6.5 16,6.9 16,7.3 V15.5 C16,16.6 15.1,17.5 14,17.5 H6 C4.9,17.5 4,16.6 4,15.5 V4.5 C4,3.4 4.9,2.5 6,2.5 Z M7,10 H13 M7,13 H11.5"
        }));
        static Geometry Congelar(Geometry g) { g.Freeze(); return g; }
        public Brush GlyphBrush => IconWhite;
        static readonly SolidColorBrush IconWhite = Frozen(0xE6E6E6);
        public Brush TextBrush => Item.Kind == ClipKind.Link ? Accent : Text;

        public string Preview
        {
            get
            {
                if (Item.Kind == ClipKind.Files)
                {
                    var n = Item.Files?.Count ?? 0;
                    if (n == 0) return "";
                    var first = Path.GetFileName(Item.Files[0].TrimEnd('\\'));
                    if (string.IsNullOrEmpty(first)) first = Item.Files[0];
                    return n == 1 ? first : $"{first} e mais {n - 1}";
                }
                var t = Item.Text ?? "";
                if (t.Length > 600) t = t.Substring(0, 600);
                // as linhas aparecem como estão, só sem as linhas em branco do começo
                return t.Replace("\r\n", "\n").Trim('\n').Replace("\t", "    ");
            }
        }
        public Visibility TextVisibility => Item.Kind == ClipKind.Image ? Visibility.Collapsed : Visibility.Visible;

        // legenda embaixo: o tipo colorido (como no Histórico do PC) e um detalhe curto
        public string KindText => Item.Kind switch
        {
            ClipKind.Link => "Link",
            ClipKind.Image => "Imagem",
            ClipKind.Files => Item.Files?.Count > 1 ? "Arquivos" : "Arquivo",
            _ => "Texto"
        };
        static readonly SolidColorBrush KText = Frozen(0xC8C8C8), KImage = Frozen(0xF9A8D4), KFile = Frozen(0xFFB04C);
        public Brush KindBrush => Item.Kind switch { ClipKind.Link => Accent, ClipKind.Image => KImage, ClipKind.Files => KFile, _ => KText };
        public string DetailSep => string.IsNullOrEmpty(Detail) ? "" : " • ";

        public string Detail
        {
            get
            {
                switch (Item.Kind)
                {
                    case ClipKind.Image: return Item.ImageW > 0 ? $"{Item.ImageW} × {Item.ImageH}" : null;
                    case ClipKind.Files: return Item.Files?.Count > 0 ? Path.GetDirectoryName(Item.Files[0].TrimEnd('\\')) : null;
                    case ClipKind.Link:
                        try { var t = Item.Text.Trim(); if (!t.Contains("://")) t = "https://" + t; return new Uri(t).Host.Replace("www.", ""); } catch { return null; }
                    default:
                        var lines = (Item.Text ?? "").Replace("\r\n", "\n").Trim('\n').Split('\n').Length;
                        return lines == 1 ? $"{(Item.Text ?? "").Length} caracteres" : $"{lines} linhas";
                }
            }
        }
        public Visibility DetailVisibility => string.IsNullOrEmpty(Detail) ? Visibility.Collapsed : Visibility.Visible;

        public static bool IsImageFile(string p)
        {
            var ext = Path.GetExtension(p ?? "").ToLowerInvariant();
            return ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tif" or ".tiff";
        }

        string ThumbPath => Item.Kind == ClipKind.Image ? Item.ImagePath
            : Item.Kind == ClipKind.Files && Item.Files?.Count == 1 && IsImageFile(Item.Files[0]) ? Item.Files[0] : null;

        public Visibility ThumbVisibility => ThumbPath != null ? Visibility.Visible : Visibility.Collapsed;

        bool _loading;
        public ImageSource Thumb
        {
            get
            {
                var p = ThumbPath;
                if (p == null) return null;
                lock (_thumbs)
                {
                    if (_thumbs.TryGetValue(p, out var img)) return img;
                    if (_loading) return null;
                    _loading = true;
                }
                bool ours = Item.Kind == ClipKind.Image; // imagem copiada fica cifrada; arquivo da pessoa é lido como está
                Task.Run(() =>
                {
                    ImageSource img = null;
                    try
                    {
                        if (File.Exists(p)) img = Load(p, ours);
                    }
                    catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    lock (_thumbs)
                    {
                        if (!_thumbs.ContainsKey(p)) _thumbOrder.Enqueue(p);
                        _thumbs[p] = img;
                        while (_thumbOrder.Count > MaxThumbs) _thumbs.Remove(_thumbOrder.Dequeue());
                        _loading = false; // se ela sair do cache, o cartão carrega de novo
                    }
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumb)))));
                });
                return null;
            }
        }

        static BitmapSource Load(string path, bool ours)
        {
            using var data = ours ? new MemoryStream(Cofre.Ler(path)) : (Stream)File.OpenRead(path);
            int w = 0;
            try { w = BitmapFrame.Create(data, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            data.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (w == 0 || w > 520) bi.DecodePixelWidth = 520;
            bi.StreamSource = data;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }

        public string PinTip => Item.Pinned ? "Desafixar" : "Fixar";
        public Brush PinFill => Item.Pinned ? Accent : Brushes.Transparent;
    }
}
