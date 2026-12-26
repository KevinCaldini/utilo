using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Atalhos
{
    public partial class SnippetsView : UserControl
    {
        static readonly CompareInfo Cmp = new CultureInfo("pt-BR").CompareInfo;
        readonly PanelWindow _panel;
        Action _back;
        string _page = "list";
        Snippet _editing;          // null = novo
        Draft _draft;              // rascunho que está aberto no editor
        bool _resume;              // a tela fechou no meio da edição: volta direto para ela
        string _origTitle = "", _origCode = "", _origText = "";
        Action _confirmed;
        byte[] _image;             // imagem do atalho em edição (PNG)
        bool _imageChanged;

        public SnippetsView(PanelWindow panel)
        {
            InitializeComponent();
            Aparencia.Primeira(SettingsPage);
            _panel = panel;
            PreviewKeyDown += OnKey;
            // clicou fora no meio da edição: guarda como rascunho
            _panel.Hidden += () => { if (_page == "edit") { SaveDraft(); _resume = _draft != null; } };
        }

        public void Prepare(Action back)
        {
            _back = back;
            Search.Text = "";
            HideConfirm(false);
            Store.PurgeDrafts();
            if (_resume && _draft != null && Store.Drafts.Contains(_draft))
            {
                _resume = false;
                OpenDraft(_draft);
                return;
            }
            _resume = false;
            Show("list", 0);
            Dispatcher.BeginInvoke(new Action(() => Search.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ---------------- páginas ----------------

        void Show(string page, int dir)
        {
            _page = page;
            ListPage.Visibility = page == "list" ? Visibility.Visible : Visibility.Collapsed;
            EditPage.Visibility = page == "edit" ? Visibility.Visible : Visibility.Collapsed;
            SettingsPage.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;
            PickPage.Visibility = page == "pick" ? Visibility.Visible : Visibility.Collapsed;
            HeaderText.Text = page switch
            {
                "edit" => _editing == null ? "Novo atalho" : "Editar atalho",
                "settings" => "Configurações",
                "pick" => "Adicionar programa",
                _ => "Atalhos de texto"
            };
            bool showBack = page != "list" || _back != null;
            BackButton.Visibility = showBack ? Visibility.Visible : Visibility.Collapsed;
            HeadIcon.Visibility = showBack ? Visibility.Collapsed : Visibility.Visible;
            GearButton.Visibility = page == "list" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "list") Refresh();
            UIElement el = page switch { "edit" => EditPage, "settings" => SettingsPage, "pick" => PickPage, _ => ListPage };
            if (dir != 0) PanelWindow.PageIn(el, dir);
        }

        void OnBack(object sender, RoutedEventArgs e) => GoBack();

        void GoBack()
        {
            switch (_page)
            {
                case "edit": SaveDraft(); Show("list", -1); Search.Focus(); break;
                case "settings": Show("list", -1); Search.Focus(); break;
                case "pick": ShowSettings(-1); break;
                default:
                    if (_back == null) break;
                    _back();
                    _panel.HideNow();
                    break;
            }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (Confirm.Visibility == Visibility.Visible) HideConfirm(true);
                else if (_page == "list") _panel.HidePanel(); else GoBack();
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && _page == "edit")
            {
                e.Handled = true;
                OnSave(null, null);
            }
        }

        // ---------------- lista ----------------

        void Refresh()
        {
            var q = Search.Text.Trim();
            var items = Store.Items.AsEnumerable();
            if (q.Length > 0)
                items = items.Where(s => Has(s.Title, q) || Has(s.Code, q) || Has(s.Text, q));
            var drafts = Store.Drafts.Where(d => q.Length == 0 || Has(d.Title, q) || Has(d.Code, q) || Has(d.Text, q))
                .OrderByDescending(d => d.Updated).Select(d => new SnipVM(d));
            var list = drafts.Concat(items.OrderBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).Select(s => new SnipVM(s))).ToList();
            if (list.Count > 0) list[^1].IsLast = true;
            List.ItemsSource = list;
            Empty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CountText.Text = q.Length > 0 ? "Resultados" : "Seus atalhos";
            CountNumber.Text = list.Count > 0 ? list.Count.ToString() : "";
            bool none = Store.Items.Count == 0 && Store.Drafts.Count == 0;
            CountText.Visibility = CountNumber.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
            EmptyText.Text = none ? "Nenhum atalho ainda" : "Nada encontrado";
            EmptyNew.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        }

        static bool Has(string s, string q) => s != null && Cmp.IndexOf(s, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

        void OnSearchChanged(object sender, TextChangedEventArgs e) { if (_page == "list") Refresh(); }

        void OnListClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (PanelWindow.FindParent<ButtonBase>(src) != null) return;
            if (PanelWindow.FindParent<ListBoxItem>(src)?.DataContext is not SnipVM vm) return;
            if (vm.Draft != null) OpenDraft(vm.Draft); else Edit(vm.Item);
        }

        void OnDeleteRow(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not SnipVM vm) return;
            if (vm.Draft != null)
                AskConfirm("Apagar este rascunho?", vm.Title, () => { Store.DeleteDraft(vm.Draft); Refresh(); });
            else
                AskConfirm("Apagar este atalho?", $"{vm.Title}  ·  {vm.Code}", () => { Store.Delete(vm.Item); Refresh(); });
        }

        // ---------------- confirmação que sobe dentro da tela ----------------

        void AskConfirm(string title, string detail, Action yes)
        {
            _confirmed = yes;
            ConfirmTitle.Text = title;
            ConfirmDetail.Text = detail;
            Confirm.Visibility = Visibility.Visible;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            ConfirmDim.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            ConfirmSlide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(60, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            ConfirmSheet.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        void HideConfirm(bool animate)
        {
            _confirmed = null;
            if (Confirm.Visibility != Visibility.Visible) return;
            if (!animate) { Confirm.Visibility = Visibility.Collapsed; return; }
            var a = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
            a.Completed += (s, e) => { if (_confirmed == null) Confirm.Visibility = Visibility.Collapsed; };
            ConfirmDim.BeginAnimation(OpacityProperty, a);
            ConfirmSheet.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(130)));
            ConfirmSlide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(40, TimeSpan.FromMilliseconds(130)));
        }

        void OnConfirmYes(object sender, RoutedEventArgs e)
        {
            var a = _confirmed;
            HideConfirm(true);
            a?.Invoke();
        }

        void OnConfirmNo(object sender, RoutedEventArgs e) => HideConfirm(true);
        void OnConfirmDim(object sender, MouseButtonEventArgs e) => HideConfirm(true);

        // ---------------- criar / editar ----------------

        void OnNew(object sender, RoutedEventArgs e) => Edit(null);

        void OpenDraft(Draft d)
        {
            var s = d.ForId != null ? Store.Items.FirstOrDefault(x => x.Id == d.ForId) : null;
            Edit(s, d);
        }

        void Edit(Snippet s, Draft d = null)
        {
            _editing = s;
            _draft = d;
            _origTitle = s?.Title ?? ""; _origCode = s?.Code ?? ""; _origText = s?.Text ?? "";
            TitleBox.Text = d?.Title ?? _origTitle;
            CodeBox.Text = d?.Code ?? _origCode;
            BodyBox.Text = d?.Text ?? _origText;
            CodeError.Visibility = Visibility.Collapsed;
            if (d != null && d.ImageChanged)
            {
                _image = d.HasImage && File.Exists(d.ImagePath) ? File.ReadAllBytes(d.ImagePath) : null;
                _imageChanged = true;
            }
            else
            {
                _image = s != null && s.HasImage && File.Exists(s.ImagePath) ? File.ReadAllBytes(s.ImagePath) : null;
                _imageChanged = false;
            }
            ShowImage();
            DeleteButton.Visibility = s == null && d == null ? Visibility.Collapsed : Visibility.Visible;
            Show("edit", 1);
            Dispatcher.BeginInvoke(new Action(() => (s == null ? TitleBox : BodyBox).Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        void OnCodeChanged(object sender, TextChangedEventArgs e) { CodeError.Visibility = Visibility.Collapsed; UpdateSlots(); }

        void OnBodyChanged(object sender, TextChangedEventArgs e) => UpdateSlots();

        // [] no texto: mostra como usar com as palavras na ordem
        void UpdateSlots()
        {
            if (SlotsInfo == null || BodyBox == null) return;
            int n = Slots.Count(BodyBox.Text);
            SlotsInfo.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (n == 0) return;
            var code = CodeBox.Text.Trim().Length > 0 ? CodeBox.Text.Trim() : "/código";
            var words = string.Join(" ", Enumerable.Range(1, n).Select(i => "palavra" + i));
            SlotsInfo.Text = (n == 1 ? "1 campo [] · " : n + " campos [] · ") + "digite " + code + " " + words;
        }

        bool Dirty => TitleBox.Text != _origTitle || CodeBox.Text != _origCode || BodyBox.Text != _origText || _imageChanged;

        /// <summary>Saiu do editor sem salvar: guarda o que foi escrito como rascunho.</summary>
        void SaveDraft()
        {
            if (!Dirty)
            {
                // voltou tudo ao que era: o rascunho não serve mais
                if (_draft != null) { Store.DeleteDraft(_draft); _draft = null; }
                return;
            }
            var d = _draft ?? new Draft { ForId = _editing?.Id };
            d.Title = TitleBox.Text; d.Code = CodeBox.Text; d.Text = BodyBox.Text;
            d.ImageChanged = _imageChanged;
            d.HasImage = _image != null;
            try
            {
                if (_imageChanged && _image != null) { Directory.CreateDirectory(Store.DraftsDir); File.WriteAllBytes(d.ImagePath, _image); }
                else if (File.Exists(d.ImagePath)) File.Delete(d.ImagePath);
            }
            catch (Exception ex) { Shell.Log("imagem do rascunho: " + ex.Message); }
            d.Updated = DateTime.Now;
            if (!Store.Drafts.Contains(d)) Store.Drafts.Add(d);
            Store.SaveDrafts();
            _draft = d;
        }

        void OnCancel(object sender, RoutedEventArgs e)
        {
            if (_draft != null) { Store.DeleteDraft(_draft); _draft = null; }
            _origTitle = TitleBox.Text; _origCode = CodeBox.Text; _origText = BodyBox.Text; _imageChanged = false; // não vira rascunho
            Show("list", -1);
        }

        void OnSave(object sender, RoutedEventArgs e)
        {
            var code = CodeBox.Text.Trim();
            var err = Store.Validate(code, _editing);
            if (err == null && BodyBox.Text.Length == 0 && _image == null) err = "Escreva o texto ou adicione uma imagem.";
            if (err != null)
            {
                CodeError.Text = err;
                CodeError.Visibility = Visibility.Visible;
                return;
            }
            var s = _editing ?? new Snippet();
            s.Title = TitleBox.Text.Trim().Length > 0 ? TitleBox.Text.Trim() : code;
            s.Code = code;
            s.Text = BodyBox.Text; // exatamente como foi escrito: espaços, linhas em branco, tabulação
            if (_imageChanged)
            {
                try
                {
                    if (_image != null) { Directory.CreateDirectory(Store.ImagesDir); File.WriteAllBytes(s.ImagePath, _image); }
                    else if (File.Exists(s.ImagePath)) File.Delete(s.ImagePath);
                }
                catch (Exception ex) { Shell.Log("imagem do atalho: " + ex.Message); }
            }
            s.HasImage = _image != null;
            if (_editing == null) Store.Items.Add(s);
            Store.Save();
            if (_draft != null) { Store.DeleteDraft(_draft); _draft = null; }
            _editing = s; _origTitle = TitleBox.Text; _origCode = CodeBox.Text; _origText = BodyBox.Text; _imageChanged = false;
            Show("list", -1);
        }

        void OnDeleteEditing(object sender, RoutedEventArgs e)
        {
            var name = TitleBox.Text.Trim().Length > 0 ? TitleBox.Text.Trim() : CodeBox.Text.Trim();
            AskConfirm(_editing != null ? "Apagar este atalho?" : "Apagar este rascunho?", name, () =>
            {
                if (_draft != null) { Store.DeleteDraft(_draft); _draft = null; }
                if (_editing != null) Store.Delete(_editing);
                _editing = null;
                _origTitle = TitleBox.Text; _origCode = CodeBox.Text; _origText = BodyBox.Text; _imageChanged = false;
                Show("list", -1);
            });
        }

        // Ctrl+V com uma imagem copiada (e sem texto) dentro do texto: vira a imagem do atalho
        void OnBodyKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return;
            try
            {
                if (Clipboard.ContainsText() || !Clipboard.ContainsImage()) return;
                var png = ClipboardPng();
                if (png == null) return;
                _image = png; _imageChanged = true;
                ShowImage();
                e.Handled = true;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        static byte[] ClipboardPng()
        {
            var d = System.Windows.Forms.Clipboard.GetDataObject();
            if (d == null) return null;
            if (d.GetDataPresent("PNG") && d.GetData("PNG") is MemoryStream ms && ms.Length > 8) return ms.ToArray();
            using var img = System.Windows.Forms.Clipboard.GetImage();
            if (img == null) return null;
            using var outMs = new MemoryStream();
            img.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
            return outMs.ToArray();
        }

        void OnAddImage(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Escolher imagem",
                Filter = "Imagens|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp|Todos os arquivos|*.*"
            };
            _panel.Hold++;
            bool ok;
            try { ok = dlg.ShowDialog(Window.GetWindow(this)) == true; }
            finally { _panel.Hold--; _panel.BringToFront(); }
            if (!ok) return;
            try
            {
                var bytes = File.ReadAllBytes(dlg.FileName);
                if (!Path.GetExtension(dlg.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
                {
                    // guarda sempre como PNG
                    var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(frame);
                    using var ms = new MemoryStream();
                    enc.Save(ms);
                    bytes = ms.ToArray();
                }
                _image = bytes; _imageChanged = true;
                ShowImage();
            }
            catch (Exception ex) { Shell.Log("abrir imagem: " + ex.Message); }
        }

        void OnRemoveImage(object sender, RoutedEventArgs e) { _image = null; _imageChanged = true; ShowImage(); }

        void ShowImage()
        {
            if (_image == null)
            {
                ImagePreview.Source = null;
                ImageCard.Visibility = Visibility.Collapsed;
                AddImageButton.Visibility = Visibility.Visible;
                return;
            }
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = new MemoryStream(_image);
                bi.EndInit();
                bi.Freeze();
                ImagePreview.Source = bi;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); ImagePreview.Source = null; }
            ImageCard.Visibility = Visibility.Visible;
            AddImageButton.Visibility = Visibility.Collapsed;
        }

        // ---------------- engrenagem: onde não funciona ----------------

        void OnSettings(object sender, RoutedEventArgs e) => ShowSettings(1);

        internal void ShowSettingsNow() => ShowSettings(0);

        void ShowSettings(int dir)
        {
            BlockedList.Children.Clear();
            foreach (var b in Store.Settings.Blocked)
            {
                var card = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(12, 8, 8, 8) };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = new Image { Source = AppIcon(b.Path), Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                g.Children.Add(icon);
                var names = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                names.Children.Add(new TextBlock { Text = b.Name ?? b.Process, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
                names.Children.Add(new TextBlock { Text = b.Process + ".exe", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0x9C, 0x9C)), Margin = new Thickness(0, 2, 0, 0) });
                Grid.SetColumn(names, 1);
                g.Children.Add(names);
                var rm = new Button { Style = (Style)FindResource("IconButton"), ToolTip = "Tirar da lista", VerticalAlignment = VerticalAlignment.Center };
                rm.Content = new System.Windows.Shapes.Path
                {
                    Width = 10, Height = 10, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Data = Geometry.Parse("M2,2 L14,14 M14,2 L2,14"),
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                };
                ((System.Windows.Shapes.Path)rm.Content).SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = rm });
                var item = b;
                rm.Click += (s, a) => { Store.Settings.Blocked.Remove(item); Store.SaveSettings(); ShowSettings(0); };
                Grid.SetColumn(rm, 2);
                g.Children.Add(rm);
                card.Child = g;
                BlockedList.Children.Add(card);
            }
            NoBlocked.Visibility = Store.Settings.Blocked.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Show("settings", dir);
        }

        void OnPickApp(object sender, RoutedEventArgs e)
        {
            AppList.ItemsSource = OpenApps();
            Show("pick", 1);
        }

        void OnAppClick(object sender, MouseButtonEventArgs e)
        {
            if (PanelWindow.FindParent<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is AppVM a) AddBlocked(a.Process, a.Name, a.Path);
        }

        void OnBrowseExe(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Escolher programa", Filter = "Programas|*.exe" };
            _panel.Hold++;
            bool ok;
            try { ok = dlg.ShowDialog(Window.GetWindow(this)) == true; }
            finally { _panel.Hold--; _panel.BringToFront(); }
            if (!ok) return;
            AddBlocked(Path.GetFileNameWithoutExtension(dlg.FileName), FriendlyName(dlg.FileName), dlg.FileName);
        }

        void AddBlocked(string process, string name, string path)
        {
            if (string.IsNullOrEmpty(process)) return;
            if (!Store.Settings.Blocked.Any(b => string.Equals(b.Process, process, StringComparison.OrdinalIgnoreCase)))
            {
                Store.Settings.Blocked.Add(new BlockedApp { Process = process, Name = name, Path = path });
                Store.SaveSettings();
            }
            ShowSettings(-1);
        }

        static List<AppVM> OpenApps()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<AppVM>();
            uint me = (uint)Environment.ProcessId;
            EnumWindows((h, l) =>
            {
                try
                {
                    if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;
                    if ((GetWindowLong(h, -20) & 0x80) != 0) return true; // janelas de ferramenta
                    int len = GetWindowTextLength(h);
                    if (len == 0) return true;
                    GetWindowThreadProcessId(h, out uint pid);
                    if (pid == me) return true;
                    using var p = Process.GetProcessById((int)pid);
                    var name = p.ProcessName;
                    if (name is "explorer" or "ApplicationFrameHost" or "TextInputHost" or "SystemSettings" || !seen.Add(name)) return true;
                    string path = null;
                    try { path = p.MainModule?.FileName; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    var sb = new StringBuilder(len + 1);
                    GetWindowText(h, sb, sb.Capacity);
                    list.Add(new AppVM { Process = name, Path = path, Name = FriendlyName(path) ?? name, Detail = sb.ToString(), Icon = AppIcon(path) });
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                return true;
            }, IntPtr.Zero);
            return list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static string FriendlyName(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null;
                var d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                return string.IsNullOrWhiteSpace(d) ? Path.GetFileNameWithoutExtension(path) : d.Trim();
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        static ImageSource AppIcon(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null;
                using var ico = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (ico == null) return null;
                var src = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }

    public sealed class SnipVM
    {
        public Snippet Item { get; }
        public SnipVM(Snippet s) { Item = s; }
        /// <summary>Rascunho mostrado na lista (fica em cima, marcado como rascunho).</summary>
        public SnipVM(Draft d)
        {
            Draft = d;
            Item = new Snippet { Id = d.Id, Title = d.Title?.Trim().Length > 0 ? d.Title.Trim() : "Sem título", Code = d.Code?.Trim().Length > 0 ? d.Code.Trim() : "sem código", Text = d.Text, HasImage = d.HasImage };
        }
        public Draft Draft { get; }
        public Visibility DraftVisibility => Draft != null ? Visibility.Visible : Visibility.Collapsed;
        public bool IsLast { get; set; }
        /// <summary>Uma linha só: o começo do texto e, depois, quantas linhas tem e se tem imagem.</summary>
        public string Line
        {
            get
            {
                var first = (Item.Text ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
                var meta = Meta;
                return first.Length == 0 ? meta : meta.Length == 0 ? first : first + "  ·  " + meta;
            }
        }
        public string Code => Item.Code;
        public string Title => Item.Title;
        public string Preview
        {
            get
            {
                // as duas primeiras linhas com texto, do jeito que foram escritas
                var lines = (Item.Text ?? "").Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).Take(2)
                    .Select(l => l.Replace("\t", "    ").TrimEnd());
                return string.Join("\n", lines);
            }
        }
        public string Meta
        {
            get
            {
                int n = (Item.Text ?? "").Replace("\r\n", "\n").TrimEnd('\n').Split('\n').Length;
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(Item.Text)) parts.Add(n == 1 ? "1 linha" : n + " linhas");
                if (Item.HasImage) parts.Add("com imagem");
                if (Draft != null)
                {
                    var left = Draft.Updated.AddHours(24) - DateTime.Now;
                    parts.Insert(0, left.TotalHours >= 1 ? $"some em {(int)left.TotalHours} h" : "some em menos de 1 h");
                }
                return string.Join(" · ", parts);
            }
        }
        public Geometry Glyph => Geometry.Parse(Item.HasImage && string.IsNullOrEmpty(Item.Text)
            ? "M5.5,3.5 H14.5 C16.2,3.5 17.5,4.8 17.5,6.5 V13.5 C17.5,15.2 16.2,16.5 14.5,16.5 H5.5 C3.8,16.5 2.5,15.2 2.5,13.5 V6.5 C2.5,4.8 3.8,3.5 5.5,3.5 Z M3.2,14.8 L7.6,10.4 C8,10 8.6,10 9,10.4 L12.4,13.8 M11.2,12.6 L12.6,11.2 C13,10.8 13.6,10.8 14,11.2 L17,14.2 M13.9,7.3 A1.2,1.2 0 1 1 13.89,7.3 Z"
            : "M6,2.5 H11.2 C11.6,2.5 12,2.7 12.3,3 L15.5,6.2 C15.8,6.5 16,6.9 16,7.3 V15.5 C16,16.6 15.1,17.5 14,17.5 H6 C4.9,17.5 4,16.6 4,15.5 V4.5 C4,3.4 4.9,2.5 6,2.5 Z M7,10 H13 M7,13 H11.5");
        public Visibility PreviewVisibility => string.IsNullOrWhiteSpace(Item.Text) ? Visibility.Collapsed : Visibility.Visible;
        public Visibility ImageVisibility => Item.HasImage ? Visibility.Visible : Visibility.Collapsed;
    }

    public sealed class AppVM
    {
        public string Process { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public string Detail { get; set; }
        public ImageSource Icon { get; set; }
    }
}
