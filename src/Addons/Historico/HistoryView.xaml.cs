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
        DateTime? _day;
        int _limit = Page;
        bool _dirty = true;
        DateTime _dayPopupClosed;

        public HistoryView(PanelWindow panel)
        {
            InitializeComponent();
            _panel = panel;
            Store.Changed += () => { if (_panel.IsVisible && ListPage.Visibility == Visibility.Visible) Refresh(); else _dirty = true; };
            PreviewKeyDown += OnKey;
        }

        /// <summary>Antes de abrir: de onde veio (card do Utilo ou Windows + V).</summary>
        public void Prepare(Action back, IntPtr target)
        {
            _back = back;
            _target = target;
            ShowList(false);
            Search.Text = "";
            _limit = Page;
            Refresh();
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

        void Refresh()
        {
            _dirty = false;
            var q = Search.Text.Trim();
            var cmp = PtBr.CompareInfo;
            IEnumerable<ClipItem> src = Store.Items;
            src = _kind switch
            {
                "text" => src.Where(i => i.Kind == ClipKind.Text),
                "link" => src.Where(i => i.Kind == ClipKind.Link),
                "image" => src.Where(i => i.Kind == ClipKind.Image || (i.Kind == ClipKind.Files && i.Files?.Count == 1 && ClipVM.IsImageFile(i.Files[0]))),
                "files" => src.Where(i => i.Kind == ClipKind.Files),
                _ => src
            };
            if (_day is DateTime d) src = src.Where(i => i.Time.Date == d);
            if (q.Length > 0) src = src.Where(i => i.Text != null && cmp.IndexOf(i.Text, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

            var all = src.ToList();
            var pinned = _day == null ? all.Where(i => i.Pinned).ToList() : new List<ClipItem>();
            var rest = all.Where(i => !pinned.Contains(i)).ToList();
            var shown = pinned.Concat(rest.Take(_limit)).Select(i => new ClipVM(i, i.Pinned && _day == null)).ToList();

            var sel = (List.SelectedItem as ClipVM)?.Item;
            var view = new ListCollectionView(shown);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ClipVM.Group)));
            List.ItemsSource = view;
            if (sel != null) List.SelectedItem = shown.FirstOrDefault(v => v.Item == sel);
            MoreButton.Visibility = rest.Count > _limit ? Visibility.Visible : Visibility.Collapsed;

            bool empty = shown.Count == 0;
            Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = Store.Items.Count == 0 ? "Nada copiado ainda" : "Nada encontrado";
        }

        void OnSearchChanged(object sender, TextChangedEventArgs e) { _limit = Page; Refresh(); }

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

        void OnDayButton(object sender, RoutedEventArgs e)
        {
            DayButton.IsChecked = false;
            if ((DateTime.Now - _dayPopupClosed).TotalMilliseconds < 250) return; // o clique que fechou a lista
            DayList.Children.Clear();
            AddDay("Qualquer dia", null);
            var today = DateTime.Today;
            AddDay("Hoje", today);
            AddDay("Ontem", today.AddDays(-1));
            foreach (var d in Store.Items.Select(i => i.Time.Date).Where(d => d < today.AddDays(-1)).Distinct().OrderByDescending(d => d).Take(90))
                AddDay(DayName(d), d);
            DayPopup.IsOpen = true;
        }

        void AddDay(string text, DateTime? day)
        {
            var r = new RadioButton { Style = (Style)FindResource("OptionRow"), Content = text, GroupName = "day", IsChecked = _day == day };
            r.Click += (s, e) =>
            {
                _day = day;
                DayText.Text = day == null ? "Qualquer dia" : text;
                DayButton.Tag = day == null ? null : "on";
                DayPopup.IsOpen = false;
                _limit = Page;
                Refresh();
            };
            DayList.Children.Add(r);
        }

        void OnDayPopupClosed(object sender, EventArgs e) => _dayPopupClosed = DateTime.Now;

        public static string DayName(DateTime d)
        {
            var today = DateTime.Today;
            if (d == today) return "Hoje";
            if (d == today.AddDays(-1)) return "Ontem";
            var s = d.ToString(d.Year == today.Year ? "dddd, d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", PtBr);
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        // ---------------- usar um item ----------------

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
                        d.SetData(WF.DataFormats.UnicodeText, false, item.Text);
                        if (item.HasHtml && File.Exists(item.HtmlPath)) d.SetData(WF.DataFormats.Html, false, File.ReadAllText(item.HtmlPath, Encoding.UTF8));
                        if (item.HasRtf && File.Exists(item.RtfPath)) d.SetData(WF.DataFormats.Rtf, false, File.ReadAllText(item.RtfPath, Encoding.UTF8));
                        break;
                    case ClipKind.Image:
                        if (!File.Exists(item.ImagePath)) return null;
                        var bytes = File.ReadAllBytes(item.ImagePath);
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

        static readonly Dictionary<string, ImageSource> _thumbs = new();
        static readonly SolidColorBrush Accent = Frozen(0x4CC2FF), Green = Frozen(0x6CCB5F), Yellow = Frozen(0xFFC83D), Lilac = Frozen(0xB59CFF), Text = Frozen(0xF2F2F2);
        static SolidColorBrush Frozen(uint c) { var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }

        public string Group => _inPinnedGroup ? "Fixados" : HistoryView.DayName(Item.Time.Date);
        public string TimeText => Item.Time.Date == DateTime.Today || _inPinnedGroup == false ? Item.Time.ToString("HH:mm") : Item.Time.ToString("dd/MM");

        public Geometry Glyph => Geometry.Parse(Item.Kind switch
        {
            ClipKind.Link => "M8.5,11.5 L11.5,8.5 M9.2,5.6 L10.6,4.2 C12,2.8 14.2,2.8 15.6,4.2 C17,5.6 17,7.8 15.6,9.2 L14.2,10.6 M10.8,14.4 L9.4,15.8 C8,17.2 5.8,17.2 4.4,15.8 C3,14.4 3,12.2 4.4,10.8 L5.8,9.4",
            ClipKind.Image => "M3,4.5 H17 V15.5 H3 Z M3,13 L7,9 L10.5,12.5 L12.5,10.5 L17,15 M13.6,7.4 A1.1,1.1 0 1 1 13.59,7.4 Z",
            ClipKind.Files => "M2,5.5 C2,4.7 2.7,4 3.5,4 H7.6 L9.4,5.8 H16.5 C17.3,5.8 18,6.5 18,7.3 V15 C18,15.8 17.3,16.5 16.5,16.5 H3.5 C2.7,16.5 2,15.8 2,15 Z",
            _ => "M4,4.5 H16 M4,8.5 H16 M4,12.5 H16 M4,16.5 H11"
        });
        public Brush GlyphBrush => Item.Kind switch { ClipKind.Link => Accent, ClipKind.Image => Green, ClipKind.Files => Yellow, _ => Lilac };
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

        public string Detail => Item.Kind switch
        {
            ClipKind.Image => Item.ImageW > 0 ? $"{Item.ImageW} × {Item.ImageH}" : null,
            ClipKind.Files => Item.Files?.Count > 0 ? Path.GetDirectoryName(Item.Files[0].TrimEnd('\\')) : null,
            _ => null
        };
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
                lock (_thumbs) if (_thumbs.TryGetValue(p, out var img)) return img;
                if (!_loading)
                {
                    _loading = true;
                    Task.Run(() =>
                    {
                        ImageSource img = null;
                        try
                        {
                            if (File.Exists(p))
                            {
                                int w = 0;
                                try { w = BitmapFrame.Create(new Uri(p), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth; } catch { }
                                var bi = new BitmapImage();
                                bi.BeginInit();
                                bi.CacheOption = BitmapCacheOption.OnLoad;
                                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                                if (w == 0 || w > 520) bi.DecodePixelWidth = 520;
                                bi.UriSource = new Uri(p);
                                bi.EndInit();
                                bi.Freeze();
                                img = bi;
                            }
                        }
                        catch { }
                        lock (_thumbs) { if (_thumbs.Count > 400) _thumbs.Clear(); _thumbs[p] = img; }
                        Application.Current?.Dispatcher.BeginInvoke(new Action(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumb)))));
                    });
                }
                return null;
            }
        }

        public string PinTip => Item.Pinned ? "Desafixar" : "Fixar";
        public Brush PinFill => Item.Pinned ? Accent : Brushes.Transparent;
    }
}
