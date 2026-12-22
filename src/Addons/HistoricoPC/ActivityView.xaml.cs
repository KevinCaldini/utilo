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
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.HistoricoPC
{
    public partial class ActivityView : UserControl
    {
        static readonly CultureInfo PtBr = new("pt-BR");
        const int Page = 200;

        readonly PanelWindow _panel;
        Action _back;
        string _kind = "all";
        DateTime? _from, _to;   // filtro de dia: [de, até)
        int _limit = Page;
        bool _dirty = true;
        readonly FiltroDeData _filtro;
        System.Threading.CancellationTokenSource _cts;
        int _geracao;
        readonly System.Windows.Threading.DispatcherTimer _digitando;

        public ActivityView(PanelWindow panel)
        {
            InitializeComponent();
            _panel = panel;
            // filtro de datas padrão do Utilo (atalhos + calendário); a consulta roda fora da linha da interface
            _filtro = new FiltroDeData(DayButton, DayText, () => Store.Items.Select(i => i.Time).ToArray());
            _filtro.Mudou += () => { _from = _filtro.De; _to = _filtro.Ate; _limit = Page; Refresh(); };
            // digitação: espera uma pausa curta antes de consultar (cada tecla cancelaria a anterior de qualquer jeito)
            _digitando = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _digitando.Tick += (_, __) => { _digitando.Stop(); Refresh(); };
            // lista virtualizada (só as linhas visíveis existem), rolando por pixels para a rolagem suave
            VirtualizingPanel.SetIsVirtualizing(List, true);
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(List, true);
            VirtualizingPanel.SetVirtualizationMode(List, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(List, ScrollUnit.Pixel);
            List.Loaded += (_, __) => { if (List.Template?.FindName("Sv", List) is ScrollViewer sv) sv.CanContentScroll = true; };
            Store.Changed += OnActivity;
            PreviewKeyDown += OnKey;
            TextIndex.CountChanged += OnRead;
        }

        void OnActivity() { if (_panel.IsVisible && ListPage.Visibility == Visibility.Visible) Refresh(); else _dirty = true; }

        void OnRead() => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (SettingsPage.Visibility == Visibility.Visible) UpdateSmartStatus();
            else if (_panel.IsVisible && Search.Text.Trim().Length > 1) Refresh();
        }));

        // eventos estáticos seguram a tela na memória depois que a extensão é desligada
        public void Soltar()
        {
            Store.Changed -= OnActivity;
            TextIndex.CountChanged -= OnRead;
            _digitando.Stop();
            _cts?.Cancel();
        }

        public void Prepare(Action back)
        {
            _back = back;
            ShowList(false);
            Search.Text = "";
            _limit = Page;
            _digitando.Stop();
            Refresh();
            List.SelectedIndex = -1;
            Dispatcher.BeginInvoke(new Action(() => { Search.Focus(); Keyboard.Focus(Search); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ---------------- páginas ----------------

        void ShowList(bool animate)
        {
            SettingsPage.Visibility = Visibility.Collapsed;
            ListPage.Visibility = Visibility.Visible;
            HeaderText.Text = "Histórico do PC";
            GearButton.Visibility = Visibility.Visible;
            BackButton.Visibility = _back != null ? Visibility.Visible : Visibility.Collapsed;
            HeadIcon.Visibility = _back != null ? Visibility.Collapsed : Visibility.Visible;
            var st0 = Entry.Settings;
            SmartBanner.Visibility = !st0.SmartSearch && !st0.SmartBannerHidden ? Visibility.Visible : Visibility.Collapsed;
            if (animate) { PanelWindow.PageIn(ListPage, -1); if (_dirty) Refresh(); Search.Focus(); }
        }

        internal void ShowSettings() => OnSettings(null, null);

        void OnSettings(object sender, RoutedEventArgs e)
        {
            var st = Entry.Settings;
            foreach (RadioButton r in DaysList.Children) r.IsChecked = (string)r.Tag == st.Days.ToString(CultureInfo.InvariantCulture);
            WinHSwitch.IsChecked = st.ReplaceWinH;
            SystemSwitch.IsChecked = st.HideSystem;
            AdvancedSwitch.IsChecked = st.Advanced;
            SmartSwitch.IsChecked = st.SmartSearch;
            FillOcrFolders();
            UpdateSmartStatus();
            FillDrives();
            FillIgnored();
            IgnoredEditor.Visibility = Visibility.Collapsed;
            IgnoredButton.Content = "Escolher";
            ResetClear();
            ListPage.Visibility = Visibility.Collapsed;
            SettingsPage.Visibility = Visibility.Visible;
            HeaderText.Text = "Configurações do histórico";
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
            b();
            _panel.HideNow();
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

        sealed class Resultado
        {
            public List<ActVM> Mostrados;
            public int Total;
        }

        /// <summary>
        /// Consulta a lista: uma foto da lista é tirada aqui e tudo o mais (filtros, comparação sem acentos, busca no texto
        /// das imagens, conferir arquivos no disco) roda numa tarefa de fundo. Uma consulta nova cancela a anterior; só a
        /// mais nova chega na tela.
        /// </summary>
        void Refresh()
        {
            _dirty = false;
            _cts?.Cancel();
            var cts = _cts = new System.Threading.CancellationTokenSource();
            int gen = ++_geracao;
            var q = Search.Text.Trim();
            string kind = _kind; DateTime? from = _from, to = _to; int limit = _limit;
            var settings = Entry.Settings;
            var itens = Store.Items.ToArray();
            int totalGeral = itens.Length;
            var ct = cts.Token;
            Task.Run(() => Filtrar(itens, q, kind, from, to, limit, settings, ct), ct).ContinueWith(t =>
            {
                if (gen != _geracao || t.IsCanceled) return;
                if (t.IsFaulted) { Falha.Registrar(t.Exception?.GetBaseException()); return; }
                Mostrar(t.Result, q, totalGeral);
            }, System.Threading.CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.FromCurrentSynchronizationContext());
        }

        static Resultado Filtrar(Activity[] itens, string q, string kind, DateTime? from, DateTime? to, int limit, PcSettings settings, System.Threading.CancellationToken ct)
        {
            string chave = Normalizar(q);
            IEnumerable<Activity> src = itens.Where(settings.Shows);
            HashSet<string> textHits = settings.SmartSearch && q.Length >= 2
                ? new HashSet<string>(TextIndex.Search(q), StringComparer.OrdinalIgnoreCase) : null;
            if (kind != "all" && Enum.TryParse<ActKind>(kind, out var k)) src = src.Where(i => i.Kind == k);
            if (from is DateTime f) src = src.Where(i => i.Time >= f);
            if (to is DateTime t) src = src.Where(i => i.Time < t);
            if (chave.Length > 0)
                src = src.Where(i => Chave(i).Contains(chave, StringComparison.Ordinal)
                    || (textHits != null && i.Kind != ActKind.Apagou && textHits.Contains(i.Path)));
            var all = new List<Activity>();
            foreach (var a in src) { if ((all.Count & 255) == 0) ct.ThrowIfCancellationRequested(); all.Add(a); }
            var shown = all.Take(limit).Select(i => new ActVM(i, q, SnippetFor(i, q, textHits))).ToList();
            // imagens que não estão no histórico (das pastas escolhidas) mas têm o texto pesquisado
            if (textHits != null && kind == "all")
            {
                var seen = new HashSet<string>(all.Select(a => a.Path), StringComparer.OrdinalIgnoreCase);
                foreach (var p in textHits)
                {
                    ct.ThrowIfCancellationRequested();
                    if (seen.Contains(p) || !File.Exists(p)) continue;
                    var mt = File.GetLastWriteTime(p);
                    if ((from is DateTime f2 && mt < f2) || (to is DateTime t2 && mt >= t2)) continue;
                    var pseudo = new Activity { Id = p, Kind = ActKind.Criou, Path = p, Time = mt };
                    shown.Add(new ActVM(pseudo, q, TextIndex.Snippet(TextIndex.TextOf(p), q), fromText: true));
                    if (shown.Count > limit + 200) break;
                }
            }
            return new Resultado { Mostrados = shown, Total = all.Count };
        }

        // nome, nome antigo e caminho em minúsculas e sem acentos, calculado uma vez por item
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Activity, string> _chaves = new();
        static string Chave(Activity a) => _chaves.GetValue(a, x => Normalizar((x.Name ?? "") + "\n" + (x.OldPath != null ? Path.GetFileName(x.OldPath) : "") + "\n" + x.Path));

        static string Normalizar(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(d.Length);
            foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        void Mostrar(Resultado r, string q, int totalGeral)
        {
            var shown = r.Mostrados;
            var sel = (List.SelectedItem as ActVM)?.Item;
            var view = new ListCollectionView(shown);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ActVM.Group)));
            List.ItemsSource = view;
            if (sel != null) List.SelectedItem = shown.FirstOrDefault(v => v.Item == sel);
            MoreButton.Visibility = r.Total > _limit ? Visibility.Visible : Visibility.Collapsed;

            bool filtered = q.Length > 0 || _kind != "all" || _from != null;
            CountText.Text = r.Total == 1 ? "1 resultado" : r.Total.ToString("N0", PtBr) + " resultados";
            CountText.Visibility = filtered && r.Total > 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = totalGeral == 0 ? "Nada por aqui ainda" : "Nada encontrado";
        }

        static string SnippetFor(Activity a, string q, HashSet<string> hits)
        {
            if (hits == null || !hits.Contains(a.Path)) return null;
            if (PtBrCmp.IndexOf(a.Name ?? "", q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0) return null;
            return TextIndex.Snippet(TextIndex.TextOf(a.Path), q);
        }
        static readonly CompareInfo PtBrCmp = new CultureInfo("pt-BR").CompareInfo;

        // ---------------- busca inteligente ----------------

        void OnSmartOn(object sender, RoutedEventArgs e)
        {
            Entry.SetSmartSearch(true);
            SmartBanner.Visibility = Visibility.Collapsed;
            ShowToast("Busca inteligente ativada");
        }

        void OnSmartBannerClose(object sender, RoutedEventArgs e)
        {
            Entry.Settings.SmartBannerHidden = true;
            Entry.Settings.Save();
            SmartBanner.Visibility = Visibility.Collapsed;
        }

        void OnSmartToggle(object sender, RoutedEventArgs e)
        {
            Entry.SetSmartSearch(SmartSwitch.IsChecked == true);
            FillOcrFolders();
            UpdateSmartStatus();
        }

        void UpdateSmartStatus()
        {
            bool on = Entry.Settings.SmartSearch;
            OcrFoldersCard.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) { SmartStatus.Visibility = Visibility.Collapsed; return; }
            int n = TextIndex.Count, pend = TextIndex.Pending;
            SmartStatus.Text = TextIndex.NoEngine ? "O Windows não tem o leitor de texto para o idioma do seu PC."
                : (n == 1 ? "1 imagem com texto" : n.ToString("N0", PtBr) + " imagens com texto") + (pend > 0 ? $" · {pend.ToString("N0", PtBr)} na fila" : "");
            SmartStatus.Visibility = Visibility.Visible;
        }

        void FillOcrFolders()
        {
            OcrFolderList.Children.Clear();
            foreach (var f in Entry.Settings.OcrFolders.ToList())
            {
                var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new TextBlock { Text = ActVM.Place(f), ToolTip = f, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var x = new Button { Style = (Style)FindResource("IconButton"), Width = 24, Height = 24, ToolTip = "Tirar" };
                x.Content = new System.Windows.Shapes.Path { Width = 8, Height = 8, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"),
                    Stroke = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)) };
                x.Click += (s, e) => { Entry.Settings.OcrFolders.Remove(f); Entry.Settings.Save(); FillOcrFolders(); };
                Grid.SetColumn(x, 1);
                g.Children.Add(x);
                OcrFolderList.Children.Add(g);
            }
            OcrFolderList.Visibility = OcrFolderList.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnAddOcrFolder(object sender, RoutedEventArgs e)
        {
            _panel.Hold++;
            try
            {
                using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Escolha a pasta com as imagens", UseDescriptionForTitle = true,
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
                var owner = new System.Windows.Forms.NativeWindow();
                owner.AssignHandle(_panel.Handle);
                System.Windows.Forms.DialogResult res;
                try { res = dlg.ShowDialog(owner); } finally { owner.ReleaseHandle(); }
                if (res != System.Windows.Forms.DialogResult.OK) return;
                var p = dlg.SelectedPath;
                if (string.IsNullOrEmpty(p) || Entry.Settings.OcrFolders.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase))) return;
                Entry.Settings.OcrFolders.Add(p);
                Entry.Settings.Save();
                TextIndex.Rescan();
                FillOcrFolders();
                UpdateSmartStatus();
            }
            finally { _panel.Hold--; _panel.Activate(); }
        }

        void OnSearchChanged(object sender, TextChangedEventArgs e) { _limit = Page; _digitando.Stop(); _digitando.Start(); }

        void OnKindChecked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton r && r.Tag is string k) { _kind = k; _limit = Page; if (IsLoaded) Refresh(); }
        }

        void OnMore(object sender, RoutedEventArgs e) { _limit += Page; Refresh(); }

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
                var vm = (List.SelectedItem ?? (items.Count > 0 ? items[0] : null)) as ActVM;
                if (vm != null) Reveal(vm.Item);
            }
        }

        /// <summary>Clique na linha: abre a pasta com o item já selecionado.</summary>
        void OnListClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (PanelWindow.FindParent<ButtonBase>(src) != null) return;
            var row = PanelWindow.FindParent<ListBoxItem>(src);
            if (row?.DataContext is ActVM vm) Reveal(vm.Item);
        }

        void OnOpenFolder(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ActVM vm) Reveal(vm.Item);
        }

        void OnOpen(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not ActVM vm) return;
            var p = vm.Item.Path;
            if (!File.Exists(p) && !Directory.Exists(p)) { Reveal(vm.Item); return; }
            try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); _panel.HidePanel(); }
            catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
        }

        void Reveal(Activity a)
        {
            try
            {
                var p = a.Path;
                if (a.Kind == ActKind.Apagou && !a.Restored)
                {
                    // apagado: abre a pasta onde ele estava
                    var dir = Path.GetDirectoryName(p);
                    while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir = Path.GetDirectoryName(dir);
                    if (string.IsNullOrEmpty(dir)) return;
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
                }
                else if (File.Exists(p) || Directory.Exists(p))
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + p + "\"") { UseShellExecute = true });
                else
                {
                    var dir = Path.GetDirectoryName(p);
                    while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir = Path.GetDirectoryName(dir);
                    if (string.IsNullOrEmpty(dir)) return;
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
                }
                _panel.HidePanel();
            }
            catch (Exception ex) { Shell.Log("mostrar na pasta: " + ex.Message); }
        }

        /// <summary>Tira da Lixeira e põe de volta onde estava (o mesmo que "Restaurar" da Lixeira).</summary>
        async void OnRestore(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not ActVM vm) return;
            var a = vm.Item;
            string err = await Task.Run(() =>
            {
                try
                {
                    var bin = a.BinPath;
                    bool dir = Directory.Exists(bin);
                    if (!dir && !File.Exists(bin)) return "Não está mais na Lixeira.";
                    var dest = a.Path;
                    if (File.Exists(dest) || Directory.Exists(dest))
                    {
                        // já existe um com o mesmo nome: volta como "nome (2)"
                        var d = Path.GetDirectoryName(dest); var n = Path.GetFileNameWithoutExtension(dest); var x = dir ? "" : Path.GetExtension(dest);
                        int i = 2;
                        do dest = Path.Combine(d, $"{n} ({i++}){x}"); while (File.Exists(dest) || Directory.Exists(dest));
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (dir) Directory.Move(bin, dest); else File.Move(bin, dest);
                    // o arquivo de informação da Lixeira ($I...) acompanha o $R...
                    var info = Path.Combine(Path.GetDirectoryName(bin), "$I" + Path.GetFileName(bin).Substring(2));
                    try { if (File.Exists(info)) File.Delete(info); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    a.Path = dest;
                    return null;
                }
                catch (Exception ex) { Shell.Log("restaurar: " + ex.Message); return "Não consegui restaurar."; }
            });
            if (err == null) { a.Restored = true; ShowToast("Restaurado"); }
            else ShowToast(err);
            Store.Touch();
        }

        void ShowToast(string text)
        {
            ToastText.Text = text;
            Toast.BeginAnimation(OpacityProperty, null);
            var an = new DoubleAnimationUsingKeyFrames();
            an.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
            an.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1300))));
            an.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1500))));
            Toast.BeginAnimation(OpacityProperty, an);
        }

        // ---------------- filtro por dia ----------------

        public static string DayName(DateTime d) => FiltroDeData.Nome(d);

        // ---------------- engrenagem ----------------

        void OnWinHToggle(object sender, RoutedEventArgs e)
        {
            Entry.Settings.ReplaceWinH = WinHSwitch.IsChecked == true;
            Entry.ApplySettings(false);
        }

        void OnDaysChecked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton r || !int.TryParse((string)r.Tag, out int days)) return;
            var st = Entry.Settings;
            if (st.Days == days) return;
            st.Days = days;
            Entry.ApplySettings(false);
            Store.Purge();
        }

        void OnAdvancedToggle(object sender, RoutedEventArgs e)
        {
            Entry.Settings.Advanced = AdvancedSwitch.IsChecked == true;
            Entry.ApplySettings(false);
            _dirty = true; // a lista é refeita ao voltar para ela
        }

        void OnSystemToggle(object sender, RoutedEventArgs e)
        {
            Entry.Settings.HideSystem = SystemSwitch.IsChecked == true;
            Entry.ApplySettings(true);
        }

        void FillDrives()
        {
            DriveList.Children.Clear();
            var drives = Monitor.Drives();
            for (int i = 0; i < drives.Count; i++)
            {
                var d = drives[i];
                var root = d.RootDirectory.FullName;
                string label = "";
                try { label = d.VolumeLabel; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                if (string.IsNullOrWhiteSpace(label)) label = "Disco local";
                var g = new Grid { Margin = new Thickness(0, 7, 0, 7) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = new System.Windows.Shapes.Path
                {
                    Width = 16, Height = 16, Stretch = Stretch.Uniform, Stroke = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)), StrokeThickness = 1.2,
                    Data = Geometry.Parse("M4,6 H16 C17.1,6 18,6.9 18,8 V12 C18,13.1 17.1,14 16,14 H4 C2.9,14 2,13.1 2,12 V8 C2,6.9 2.9,6 4,6 Z"),
                    Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center
                };
                var tb = new TextBlock { Text = $"{label} ({root.TrimEnd('\\')})", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
                var sw = new CheckBox { Style = (Style)FindResource("Switch"), VerticalAlignment = VerticalAlignment.Center,
                    IsChecked = !Entry.Settings.OffDrives.Any(o => string.Equals(o, root, StringComparison.OrdinalIgnoreCase)) };
                sw.Click += (s, e) =>
                {
                    var off = Entry.Settings.OffDrives;
                    off.RemoveAll(o => string.Equals(o, root, StringComparison.OrdinalIgnoreCase));
                    if (sw.IsChecked != true) off.Add(root);
                    Entry.ApplySettings(true);
                };
                Grid.SetColumn(tb, 1); Grid.SetColumn(sw, 2);
                g.Children.Add(icon); g.Children.Add(tb); g.Children.Add(sw);
                if (i > 0) DriveList.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)) });
                DriveList.Children.Add(g);
            }
        }

        void FillIgnored()
        {
            var list = Entry.Settings.IgnoredFolders;
            IgnoredSummary.Text = list.Count == 0 ? "Nenhuma" : string.Join(", ", list);
            IgnoredChips.Children.Clear();
            foreach (var name in list.ToList())
            {
                var x = new Button { Style = (Style)FindResource("IconButton"), Width = 18, Height = 18, Margin = new Thickness(6, 0, -4, 0), ToolTip = "Tirar" };
                x.Content = new System.Windows.Shapes.Path { Width = 8, Height = 8, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"),
                    Stroke = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)) };
                x.Click += (s, e) => { Entry.Settings.IgnoredFolders.Remove(name); Entry.ApplySettings(true); FillIgnored(); };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(x);
                IgnoredChips.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255)), BorderThickness = new Thickness(1),
                    Padding = new Thickness(9, 3, 6, 4), Margin = new Thickness(0, 0, 6, 6), Child = sp
                });
            }
        }

        void OnIgnoredToggle(object sender, RoutedEventArgs e)
        {
            bool open = IgnoredEditor.Visibility != Visibility.Visible;
            IgnoredEditor.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            IgnoredButton.Content = open ? "Pronto" : "Escolher";
            if (open) IgnoredBox.Focus();
        }

        void OnIgnoredKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var name = IgnoredBox.Text.Trim().Trim('\\', '/');
            if (name.Contains('\\')) name = Path.GetFileName(name);
            if (name.Length == 0) return;
            if (!Entry.Settings.IgnoredFolders.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                Entry.Settings.IgnoredFolders.Add(name);
                Entry.ApplySettings(true);
            }
            IgnoredBox.Text = "";
            FillIgnored();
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
            Store.Clear();
            ResetClear();
            ClearHint.Text = "Histórico limpo.";
        }

        void ResetClear()
        {
            _clearTimer?.Stop();
            _confirmClear = false;
            ClearButton.Content = "Limpar";
            ClearButton.Style = (Style)FindResource("Pill");
            ClearHint.Text = "Os arquivos não são mexidos, só a lista.";
        }
    }

    /// <summary>Como cada linha aparece.</summary>
    public sealed class ActVM
    {
        public Activity Item { get; }
        public string Query { get; }
        readonly string _snippet;
        readonly bool _fromText;
        public ActVM(Activity a, string q, string snippet = null, bool fromText = false) { Item = a; Query = q; _snippet = snippet; _fromText = fromText; }

        static SolidColorBrush B(uint c) { var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
        static readonly SolidColorBrush Green = B(0x6CCB5F), Blue = B(0x4CC2FF), Lilac = B(0xC9A0FF), Orange = B(0xFFB04C), Red = B(0xFF7A7A), Pink = B(0xF9A8D4), White = B(0xF2F2F2), Dim = B(0xCFCFCF);

        public string Group => _fromText ? "Texto encontrado em imagens" : ActivityView.DayName(Item.Time.Date);
        public string TimeText => _fromText ? Item.Time.ToString("dd/MM/yy") : Item.Time.ToString("HH:mm");
        public string Name => Item.Name;
        public string Path => Item.Path;
        public Brush NameBrush => IsDeleted ? Dim : White;
        public bool IsDeleted => Item.Kind == ActKind.Apagou && !Item.Restored;

        public string KindText => _fromText ? "Imagem" : Item.Kind == ActKind.Apagou && Item.Restored ? "Restaurado" : Item.Kind.ToString();
        public Brush KindBrush => _fromText ? Pink : Item.Kind switch
        {
            ActKind.Criou => Green, ActKind.Baixou => Blue, ActKind.Renomeou => Lilac, ActKind.Moveu => Orange,
            _ => Item.Restored ? Green : Red
        };

        // nota grudada no arquivo pelo complemento Notas (lida uma vez por linha)
        NoteData _nota;
        bool _notaRead;
        NoteData Nota
        {
            get
            {
                if (_notaRead) return _nota;
                _notaRead = true;
                if (!IsDeleted && NotesOn) _nota = NoteStream.Read(Item.Path);
                return _nota;
            }
        }
        static bool NotesOn => (DateTime.Now - _notesChecked).TotalSeconds < 5 ? _notesOn : CheckNotes();
        static bool _notesOn; static DateTime _notesChecked;
        static bool CheckNotes() { _notesOn = NoteStream.Enabled; _notesChecked = DateTime.Now; return _notesOn; }
        public Visibility NotaVisibility => Nota != null ? Visibility.Visible : Visibility.Collapsed;
        public string NotaText => Nota?.Text.Replace("\n", "  ") ?? "";
        public Brush NotaBrush => Nota == null ? Dim : B(NoteStream.ColorRgb(Nota.Color));

        public string Detail => _snippet != null ? "“" + _snippet + "”" : Item.Kind switch
        {
            ActKind.Renomeou => System.IO.Path.GetFileName(Item.OldPath) + "  →  " + Item.Name,
            ActKind.Moveu => Place(System.IO.Path.GetDirectoryName(Item.OldPath)) + "  →  " + Place(System.IO.Path.GetDirectoryName(Item.Path)),
            _ => Place(System.IO.Path.GetDirectoryName(Item.Path))
        };

        static readonly (string Path, string Name)[] Known = BuildKnown();
        static (string, string)[] BuildKnown()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var list = new List<(string, string)>
            {
                (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Área de Trabalho"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documentos"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Imagens"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Músicas"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Vídeos"),
                (System.IO.Path.Combine(home, "Downloads"), "Downloads"),
                (home, "Pasta pessoal")
            };
            return list.Where(x => !string.IsNullOrEmpty(x.Item1)).OrderByDescending(x => x.Item1.Length).ToArray();
        }

        /// <summary>Onde fica, do jeito curto: "Documentos › Financeiro" no lugar de C:\Users\...\Documents\Financeiro.</summary>
        public static string Place(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return "";
            foreach (var (p, n) in Known)
            {
                if (string.Equals(dir, p, StringComparison.OrdinalIgnoreCase)) return n;
                if (dir.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = dir.Substring(p.Length + 1).Split('\\');
                    return n + " › " + (rest.Length > 2 ? "… › " + string.Join(" › ", rest.Skip(rest.Length - 2)) : string.Join(" › ", rest));
                }
            }
            var parts = dir.TrimEnd('\\').Split('\\');
            if (parts.Length <= 3) return string.Join(" › ", parts);
            return parts[0] + " › … › " + string.Join(" › ", parts.Skip(parts.Length - 2));
        }

        public Visibility OpenVisibility => Item.IsDir ? Visibility.Collapsed : Visibility.Visible;
        bool InBin => Item.BinPath != null && !Item.Restored && (File.Exists(Item.BinPath) || Directory.Exists(Item.BinPath));
        public Visibility RestoreVisibility => IsDeleted && InBin ? Visibility.Visible : Visibility.Collapsed;
        public Visibility NoteVisibility => IsDeleted && !InBin ? Visibility.Visible : Visibility.Collapsed;
        public string DeletedNote => Item.BinPath != null ? "Fora da Lixeira" : "Apagado de vez";

        public ImageSource Icon => FileIcons.For(Item.Path, Item.IsDir);
    }

    /// <summary>Destaca o trecho pesquisado no nome.</summary>
    public static class Hl
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Hl), new PropertyMetadata(null, Update));
        public static readonly DependencyProperty QueryProperty = DependencyProperty.RegisterAttached("Query", typeof(string), typeof(Hl), new PropertyMetadata(null, Update));
        public static void SetText(DependencyObject d, string v) => d.SetValue(TextProperty, v);
        public static string GetText(DependencyObject d) => (string)d.GetValue(TextProperty);
        public static void SetQuery(DependencyObject d, string v) => d.SetValue(QueryProperty, v);
        public static string GetQuery(DependencyObject d) => (string)d.GetValue(QueryProperty);

        static readonly SolidColorBrush Mark = MakeMark();
        static SolidColorBrush MakeMark() { var b = new SolidColorBrush(Color.FromArgb(0x50, 0x4C, 0xC2, 0xFF)); b.Freeze(); return b; }
        static readonly CompareInfo Cmp = new CultureInfo("pt-BR").CompareInfo;

        static void Update(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBlock tb) return;
            var text = GetText(tb) ?? "";
            var q = GetQuery(tb);
            tb.Inlines.Clear();
            if (string.IsNullOrEmpty(q)) { tb.Inlines.Add(new Run(text)); return; }
            int pos = 0;
            while (pos < text.Length)
            {
                int i = Cmp.IndexOf(text.AsSpan(pos), q.AsSpan(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out int len);
                if (i < 0 || len == 0) break;
                i += pos;
                if (i > pos) tb.Inlines.Add(new Run(text.Substring(pos, i - pos)));
                tb.Inlines.Add(new Run(text.Substring(i, len)) { Background = Mark });
                pos = i + len;
            }
            if (pos < text.Length) tb.Inlines.Add(new Run(text.Substring(pos)));
        }
    }
}
