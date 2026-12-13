using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.Lembretes
{
    public partial class RemindersView : UserControl
    {
        static readonly CultureInfo Br = new("pt-BR");
        static List<string> _outputs;   // saídas de som (carregadas uma vez)

        readonly PanelWindow _panel;
        Action _back;
        string _page = "list";
        Reminder _editing;              // null = novo
        DateTime _date = DateTime.Today;
        DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        string _device = "";
        string _voice = "faber";
        Action _confirmed;

        public RemindersView(PanelWindow panel)
        {
            InitializeComponent();
            _panel = panel;
            PreviewKeyDown += OnKey;
            foreach (var b in new[] { StartH, StartM, UntilH, UntilM }) TimeField(b);
            Store.Changed += () => { if (_page == "list") Refresh(); };
        }

        public void Prepare(Action back)
        {
            _back = back;
            HideConfirm(false);
            Show("list", 0);
        }

        // ---------------- páginas ----------------

        void Show(string page, int dir)
        {
            _page = page;
            ListPage.Visibility = page == "list" ? Visibility.Visible : Visibility.Collapsed;
            EditPage.Visibility = page == "edit" ? Visibility.Visible : Visibility.Collapsed;
            HeaderText.Text = page == "edit" ? (_editing == null ? "Novo lembrete" : "Editar lembrete") : "Lembretes";
            bool showBack = page != "list" || _back != null;
            BackButton.Visibility = showBack ? Visibility.Visible : Visibility.Collapsed;
            HeadIcon.Visibility = showBack ? Visibility.Collapsed : Visibility.Visible;
            NewButton.Visibility = page == "list" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "list") Refresh();
            if (dir != 0) PanelWindow.PageIn(page == "edit" ? EditPage : ListPage, dir);
        }

        void OnBack(object sender, RoutedEventArgs e) => GoBack();

        void GoBack()
        {
            if (_page == "edit") { Show("list", -1); return; }
            if (_back == null) return;
            _back();
            _panel.HideNow();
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
            var now = DateTime.Now;
            var list = Store.Items.Select(r => new Row(r, now))
                .OrderBy(v => v.Next == null ? 1 : 0).ThenBy(v => v.Next ?? DateTime.MaxValue).ThenBy(v => v.Item.Start)
                .ToList();
            List.ItemsSource = list;
            Empty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CountText.Visibility = CountNumber.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            CountNumber.Text = list.Count.ToString();
        }

        void OnListClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (PanelWindow.FindParent<ToggleButton>(src) != null || PanelWindow.FindParent<ButtonBase>(src) != null) return;
            if (PanelWindow.FindParent<ListBoxItem>(src)?.DataContext is Row vm) Edit(vm.Item);
        }

        void OnToggle(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not Row vm) return;
            var r = vm.Item;
            r.Enabled = !r.Enabled;
            if (r.Enabled) { r.LastFired = DateTime.Now; r.SnoozeUntil = null; }
            Store.Save();
        }

        // ---------------- criar / editar ----------------

        void OnNew(object sender, RoutedEventArgs e) => Edit(null);

        void Edit(Reminder r)
        {
            _editing = r;
            var now = DateTime.Now;
            var e = r?.Clone() ?? NewReminder(now);
            TitleBox.Text = e.Title;
            MsgBox.Text = e.Message;
            (e.Repeat == "diario" ? RepDaily : e.Repeat == "semana" ? RepWeek : RepNever).IsChecked = true;
            foreach (ToggleButton d in DaysRow.Children) d.IsChecked = e.Days.Contains(int.Parse((string)d.Tag));
            _date = e.Date.Date < DateTime.Today && e.Repeat == "nunca" && r == null ? DateTime.Today : e.Date.Date;
            _month = new DateTime(_date.Year, _date.Month, 1);
            SetTime(StartH, StartM, e.Start);
            SetTime(UntilH, UntilM, Reminder.TryTime(e.Until, out _) ? e.Until : e.Start);
            VoiceSwitch.IsChecked = e.Voice;
            _voice = Piper.Find(e.VoiceName).Id;
            (_voice == "cadu" ? VoiceCadu : _voice == "jeff" ? VoiceJeff : VoiceFaber).IsChecked = true;
            _device = e.Device ?? "";
            DeleteButton.Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
            ErrorText.Visibility = Visibility.Collapsed;
            UpdateBlocks();
            BuildCalendar();
            if (e.Voice) { LoadDevices(); PrepareVoice(); }
            EditScroll.ScrollToTop();
            Show("edit", 1);
            Dispatcher.BeginInvoke(new Action(() => { TitleBox.Focus(); TitleBox.CaretIndex = TitleBox.Text.Length; }), System.Windows.Threading.DispatcherPriority.Input);
        }

        static Reminder NewReminder(DateTime now)
        {
            // próxima hora "redonda" de 5 em 5 minutos, com pelo menos 5 minutos de folga
            var t = now.AddMinutes(5);
            t = t.Date.AddHours(t.Hour).AddMinutes((t.Minute + 4) / 5 * 5);
            var start = t.ToString("HH:mm");
            return new Reminder { Date = t.Date, Start = start, Until = Plus(start, 60) };
        }

        static string Plus(string hhmm, int minutes)
        {
            if (!Reminder.TryTime(hhmm, out var t)) return "10:00";
            var u = t.Add(TimeSpan.FromMinutes(minutes));
            if (u.TotalHours >= 24) u -= TimeSpan.FromHours(24);
            return $"{u.Hours:00}:{u.Minutes:00}";
        }

        void OnRepeatChanged(object sender, RoutedEventArgs e) { if (IsLoaded) UpdateBlocks(); }
        void OnVoiceChanged(object sender, RoutedEventArgs e)
        {
            UpdateBlocks();
            if (VoiceSwitch.IsChecked == true) { LoadDevices(); PrepareVoice(); }
        }

        void UpdateBlocks()
        {
            DaysRow.Visibility = RepWeek.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            DateBlock.Visibility = RepNever.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            VoiceBlock.Visibility = VoiceSwitch.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        string Repeat => RepDaily.IsChecked == true ? "diario" : RepWeek.IsChecked == true ? "semana" : "nunca";

        void OnSave(object sender, RoutedEventArgs e)
        {
            var title = TitleBox.Text.Trim();
            if (title.Length == 0) { Error("Dê um título ao lembrete."); TitleBox.Focus(); return; }
            var start = GetTime(StartH, StartM);
            if (start == null) { Error("Horário inválido."); StartH.Focus(); return; }
            var until = GetTime(UntilH, UntilM);
            if (until == null) { Error("Horário final inválido."); UntilH.Focus(); return; }
            if (until == start) until = "";
            var days = DaysRow.Children.OfType<ToggleButton>().Where(d => d.IsChecked == true).Select(d => int.Parse((string)d.Tag)).ToList();
            if (Repeat == "semana" && days.Count == 0) { Error("Escolha pelo menos um dia da semana."); return; }

            var r = _editing?.Clone() ?? new Reminder();
            r.Title = title;
            r.Message = MsgBox.Text.Trim();
            r.Repeat = Repeat;
            r.Date = _date;
            if (Repeat == "semana") r.Days = days;
            r.Start = start;
            r.Until = until;
            r.Voice = VoiceSwitch.IsChecked == true;
            r.VoiceName = _voice;
            r.Device = _device;
            r.Enabled = true;
            r.SnoozeUntil = null;
            // só valem as ocorrências daqui para frente
            var now = DateTime.Now;
            r.LastFired = now;
            if (r.Next(now) == null) { Error("Esse horário já passou."); return; }

            Store.Put(r);
            Show("list", -1);
        }

        void Error(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        void OnDelete(object sender, RoutedEventArgs e)
        {
            if (_editing == null) return;
            var id = _editing.Id;
            AskConfirm(Alert.Title(_editing), () => { Store.Remove(id); Show("list", -1); });
        }

        // ---------------- horário ----------------

        void TimeField(TextBox b)
        {
            bool hour = b == StartH || b == UntilH;
            b.PreviewTextInput += (s, e) => e.Handled = !e.Text.All(char.IsDigit);
            DataObject.AddPastingHandler(b, (s, e) => e.CancelCommand());
            b.GotKeyboardFocus += (s, e) => b.Dispatcher.BeginInvoke(new Action(b.SelectAll));
            b.PreviewMouseLeftButtonDown += (s, e) => { if (!b.IsKeyboardFocusWithin) { e.Handled = true; b.Focus(); } };
            b.LostKeyboardFocus += (s, e) => Normalize(b, hour);
            b.TextChanged += (s, e) =>
            {
                ErrorText.Visibility = Visibility.Collapsed;
                // dois dígitos na hora: pula para os minutos
                if (hour && b.IsKeyboardFocusWithin && b.Text.Length == 2 && b.CaretIndex == 2)
                    (b == StartH ? StartM : UntilM).Focus();
                else if (b == StartM && b.IsKeyboardFocusWithin && b.Text.Length == 2 && b.CaretIndex == 2)
                    UntilH.Focus();
            };
            b.PreviewKeyDown += (s, e) =>
            {
                int step = e.Key == Key.Up ? 1 : e.Key == Key.Down ? -1 : 0;
                if (step == 0) return;
                e.Handled = true;
                int max = hour ? 24 : 60;
                int.TryParse(b.Text, out int v);
                v = ((v + step) % max + max) % max;
                b.Text = v.ToString("00");
                b.SelectAll();
            };
        }

        static void Normalize(TextBox b, bool hour)
        {
            if (!int.TryParse(b.Text, out int v)) v = 0;
            v = Math.Max(0, Math.Min(hour ? 23 : 59, v));
            b.Text = v.ToString("00");
        }

        static void SetTime(TextBox h, TextBox m, string hhmm)
        {
            if (!Reminder.TryTime(hhmm, out var t)) t = new TimeSpan(9, 0, 0);
            h.Text = t.Hours.ToString("00");
            m.Text = t.Minutes.ToString("00");
        }

        static string GetTime(TextBox h, TextBox m)
        {
            if (!int.TryParse(h.Text, out int hh) || !int.TryParse(m.Text, out int mm) || hh > 23 || mm > 59) return null;
            return $"{hh:00}:{mm:00}";
        }

        // ---------------- calendário ----------------

        void OnPrevMonth(object sender, RoutedEventArgs e)
        {
            var first = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            if (_month <= first) return;
            _month = _month.AddMonths(-1);
            BuildCalendar(-1);
        }

        void OnNextMonth(object sender, RoutedEventArgs e)
        {
            _month = _month.AddMonths(1);
            BuildCalendar(1);
        }

        void BuildCalendar(int dir = 0)
        {
            var s = _month.ToString("MMMM 'de' yyyy", Br);
            MonthText.Text = char.ToUpper(s[0]) + s[1..];
            DaysGrid.Children.Clear();
            int lead = (int)_month.DayOfWeek;
            int count = DateTime.DaysInMonth(_month.Year, _month.Month);
            var today = DateTime.Today;
            var style = (Style)FindResource("DayToggle");
            for (int i = 0; i < 42; i++)
            {
                int d = i - lead + 1;
                if (d < 1 || d > count) { DaysGrid.Children.Add(new Border()); continue; }
                var day = new DateTime(_month.Year, _month.Month, d);
                var content = new Grid();
                content.Children.Add(new TextBlock { Text = d.ToString(), HorizontalAlignment = HorizontalAlignment.Center, FontWeight = day == today ? FontWeights.SemiBold : FontWeights.Normal });
                if (day == today)
                    content.Children.Add(new Ellipse { Width = 4, Height = 4, Fill = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, -6) });
                var b = new ToggleButton
                {
                    Style = style, Width = 32, Height = 32, Margin = new Thickness(0, 1, 0, 1), Content = content,
                    IsChecked = day == _date, IsEnabled = day >= today, Opacity = day >= today ? 1 : 0.35
                };
                b.Click += (_, __) =>
                {
                    _date = day;
                    ErrorText.Visibility = Visibility.Collapsed;
                    foreach (var o in DaysGrid.Children.OfType<ToggleButton>()) o.IsChecked = o == b;
                };
                DaysGrid.Children.Add(b);
            }
            if (dir != 0) PanelWindow.PageIn(DaysGrid, dir);
        }

        // ---------------- voz ----------------

        void LoadDevices()
        {
            if (_outputs != null) { BuildDevices(); return; }
            BuildDevices();
            Task.Run(() =>
            {
                var o = Voice.Outputs();
                Dispatcher.BeginInvoke(new Action(() => { _outputs = o; BuildDevices(); }));
            });
        }

        void BuildDevices()
        {
            DeviceList.Children.Clear();
            var names = new List<string> { "" };
            if (_outputs != null) names.AddRange(_outputs);
            if (_device.Length > 0 && !names.Contains(_device)) names.Add(_device);
            var style = (Style)FindResource("OptionRow");
            foreach (var n in names)
            {
                var rb = new RadioButton
                {
                    Style = style, GroupName = "saida", IsChecked = n == _device,
                    Content = new TextBlock { Text = n.Length == 0 ? "Padrão do Windows" : n, TextTrimming = TextTrimming.CharacterEllipsis }
                };
                string name = n;
                rb.Checked += (_, __) => _device = name;
                DeviceList.Children.Add(rb);
            }
        }

        void OnVoicePicked(object sender, RoutedEventArgs e)
        {
            _voice = sender == VoiceCadu ? "cadu" : sender == VoiceJeff ? "jeff" : "faber";
            if (IsLoaded && VoiceSwitch.IsChecked == true) PrepareVoice();
        }

        // a voz é baixada uma vez só (Piper, roda no PC); enquanto isso o "Ouvir" usa a voz do Windows
        void PrepareVoice()
        {
            var id = _voice;
            if (Piper.Ready(id)) { VoiceStatus.Visibility = Visibility.Collapsed; return; }
            VoiceStatus.Text = "Baixando a voz (só na primeira vez)...";
            VoiceStatus.Visibility = Visibility.Visible;
            Task.Run(async () =>
            {
                bool ok = await Piper.EnsureAsync(id);
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_voice != id) return;
                    if (ok) VoiceStatus.Visibility = Visibility.Collapsed;
                    else VoiceStatus.Text = "Não deu para baixar a voz agora. Vou usar a voz do Windows até conseguir.";
                }));
            });
        }

        void OnTestVoice(object sender, RoutedEventArgs e)
        {
            var r = new Reminder { Title = TitleBox.Text.Trim(), Message = MsgBox.Text.Trim(), Start = GetTime(StartH, StartM) ?? "" };
            if (r.Title.Length == 0 && r.Message.Length == 0) r.Title = "Teste do lembrete";
            Voice.Speak(string.IsNullOrWhiteSpace(r.Message) ? "Lembrete: " + Alert.Title(r) : Alert.Title(r) + ". " + r.Message, _device, _voice);
        }

        // ---------------- confirmação que sobe dentro da tela ----------------

        void AskConfirm(string detail, Action yes)
        {
            _confirmed = yes;
            ConfirmDetail.Text = detail;
            Confirm.Visibility = Visibility.Visible;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ConfirmDim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            ConfirmSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(60, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            ConfirmSheet.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        void HideConfirm(bool animate)
        {
            _confirmed = null;
            if (Confirm.Visibility != Visibility.Visible) return;
            if (!animate) { Confirm.Visibility = Visibility.Collapsed; return; }
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
            a.Completed += (s, e) => { if (_confirmed == null) Confirm.Visibility = Visibility.Collapsed; };
            ConfirmDim.BeginAnimation(OpacityProperty, a);
            ConfirmSheet.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)));
            ConfirmSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(40, TimeSpan.FromMilliseconds(130)));
        }

        void OnConfirmYes(object sender, RoutedEventArgs e)
        {
            var a = _confirmed;
            HideConfirm(true);
            a?.Invoke();
        }

        void OnConfirmNo(object sender, RoutedEventArgs e) => HideConfirm(true);
        void OnConfirmDim(object sender, MouseButtonEventArgs e) => HideConfirm(true);

        // ---------------- linha da lista ----------------

        public sealed class Row
        {
            public Reminder Item { get; }
            public DateTime? Next { get; }
            public Row(Reminder r, DateTime now) { Item = r; Next = r.Next(now); }
            public string Title => Alert.Title(Item);
            public string Time => Item.SnoozeUntil is DateTime s && Item.Enabled ? s.ToString("HH:mm") : Item.Start;
            public bool Enabled => Item.Enabled;
            public double RowOpacity => Next != null ? 1 : 0.5;
            public string RepeatGlyph => Item.SnoozeUntil != null && Item.Enabled ? "" : Item.Repeat == "nunca" ? "" : "";
            public Visibility VoiceVisibility => Item.Voice ? Visibility.Visible : Visibility.Collapsed;
            public string When
            {
                get
                {
                    if (Item.SnoozeUntil != null && Item.Enabled) return "Adiado";
                    var w = Item.When().Replace(" às " + Item.Start, "");
                    if (Item.Repeat == "nunca" && Next == null && Item.Enabled) return "Concluído · " + w;
                    return w;
                }
            }
        }
    }
}
