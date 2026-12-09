using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Notas
{
    /// <summary>Escrever a nota e escolher a cor. Usado na janelinha do botão direito e dentro da tela das notas.</summary>
    public partial class NoteEditor : UserControl
    {
        string _path;
        string _color = "amarelo";
        bool _existing;
        bool _confirmDelete;
        DateTime? _dueDay;      // dia do prazo (sem hora)
        TimeSpan _dueTime = new(9, 0, 0);
        DateTime _calMonth;
        DateTime _calClosed;
        static readonly System.Globalization.CultureInfo PtBr = new("pt-BR");

        /// <summary>Salvou ou apagou (true) ou desistiu (false).</summary>
        public event Action<bool> Done;

        public NoteEditor()
        {
            InitializeComponent();
            foreach (var (id, rgb, name) in NoteStream.Colors)
            {
                var r = new RadioButton
                {
                    Style = (Style)FindResource("ColorDot"), GroupName = "cor", Tag = id, ToolTip = name,
                    Background = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb))
                };
                r.Checked += (s, e) => _color = id;
                Colors.Children.Add(r);
            }
            foreach (var d in "DSTQQSS")
                WeekHead.Children.Add(new TextBlock { Text = d.ToString(), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0x9C, 0x9C)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
            for (int h = 6; h <= 23; h++)
                foreach (int m in new[] { 0, 30 })
                {
                    var t = new TimeSpan(h, m, 0);
                    var r = new RadioButton { Style = (Style)FindResource("OptionRow"), Content = t.ToString(@"hh\:mm"), GroupName = "hora", Tag = t };
                    r.Click += (s, e) => { _dueTime = (TimeSpan)((RadioButton)s).Tag; TimePopup.IsOpen = false; UpdateDue(); };
                    TimeList.Children.Add(r);
                }
        }

        public string Path => _path;
        public bool Existing => _existing;

        public void Load(string path)
        {
            _path = path;
            var note = NoteStream.Read(path);
            _existing = note != null;
            bool dir = Directory.Exists(path);
            FileIcon.Source = HistoricoPC.FileIcons.For(path, dir);
            FileName.Text = System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;
            FilePlace.Text = Places.Short(System.IO.Path.GetDirectoryName(path.TrimEnd('\\')));
            Box.Text = note?.Text ?? "";
            Box.CaretIndex = Box.Text.Length;
            Box.ScrollToEnd();
            _color = note?.Color ?? "amarelo";
            foreach (RadioButton r in Colors.Children) r.IsChecked = (string)r.Tag == _color;
            _dueDay = note?.Due?.Date;
            _dueTime = note?.Due?.TimeOfDay ?? new TimeSpan(9, 0, 0);
            BuildDueChips();
            UpdateDue();
            DeleteButton.Visibility = _existing ? Visibility.Visible : Visibility.Collapsed;
            ResetDelete();
            ShowError(null);
        }

        public void FocusBox()
        {
            Dispatcher.BeginInvoke(new Action(() => { Box.Focus(); Keyboard.Focus(Box); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        // Enter salva; Shift+Enter pula linha; Esc desiste
        void OnBoxKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                Save();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Done?.Invoke(false);
            }
        }

        void OnSave(object sender, RoutedEventArgs e) => Save();
        void OnCancel(object sender, RoutedEventArgs e) => Done?.Invoke(false);

        void Save()
        {
            var err = NoteIndex.Set(_path, Box.Text, _color, _dueDay is DateTime d ? d + _dueTime : null);
            if (err != null) { ShowError(err); return; }
            Done?.Invoke(true);
        }

        void OnDelete(object sender, RoutedEventArgs e)
        {
            if (!_confirmDelete)
            {
                _confirmDelete = true;
                DeleteButton.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4));
                DeleteButton.ToolTip = "Clique de novo para apagar";
                return;
            }
            var err = NoteIndex.Remove(_path);
            if (err != null) { ShowError(err); return; }
            Done?.Invoke(true);
        }

        void ResetDelete()
        {
            _confirmDelete = false;
            DeleteButton.ClearValue(ForegroundProperty);
            DeleteButton.ToolTip = "Apagar a nota";
        }

        // ---------------- prazo ----------------

        // atalhos: Sem prazo, Hoje, Amanhã, o próximo dia útil depois de amanhã e "Escolher dia…"
        static DateTime NextWorkday()
        {
            var d = DateTime.Today.AddDays(2);
            while (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) d = d.AddDays(1);
            return d;
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        void BuildDueChips()
        {
            DueChips.Children.Clear();
            var today = DateTime.Today;
            var next = NextWorkday();
            AddDueChip("Sem prazo", null);
            AddDueChip("Hoje", today);
            AddDueChip("Amanhã", today.AddDays(1));
            AddDueChip(Cap(next.ToString("dddd", PtBr).Replace("-feira", "")), next);
            var pick = new RadioButton { Style = (Style)FindResource("Chip"), GroupName = "prazo", Margin = new Thickness(0, 0, 5, 5), Tag = "pick" };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new System.Windows.Shapes.Path
            {
                Width = 12, Height = 12, Stretch = Stretch.Uniform, StrokeThickness = 1.2, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                Stroke = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)),
                Data = Geometry.Parse("M5,4.5 H15 C16.1,4.5 17,5.4 17,6.5 V15 C17,16.1 16.1,17 15,17 H5 C3.9,17 3,16.1 3,15 V6.5 C3,5.4 3.9,4.5 5,4.5 Z M3,8.5 H17 M7,2.8 V6 M13,2.8 V6")
            });
            sp.Children.Add(new TextBlock { Text = "Escolher dia…", VerticalAlignment = VerticalAlignment.Center });
            pick.Content = sp;
            pick.Click += OnPickDay;
            DueChips.Children.Add(pick);
            SyncChips();
        }

        void AddDueChip(string text, DateTime? day)
        {
            var r = new RadioButton { Style = (Style)FindResource("Chip"), GroupName = "prazo", Content = text, Margin = new Thickness(0, 0, 5, 5), Tag = day };
            r.Click += (s, e) =>
            {
                _dueDay = day;
                // hoje depois da hora padrão: avisa na próxima hora cheia
                if (day == DateTime.Today && DateTime.Today + _dueTime <= DateTime.Now)
                    _dueTime = TimeSpan.FromHours(Math.Min(23, DateTime.Now.Hour + 1));
                UpdateDue();
            };
            DueChips.Children.Add(r);
        }

        void SyncChips()
        {
            bool matched = false;
            foreach (RadioButton r in DueChips.Children)
            {
                bool on = r.Tag is "pick" ? false : (r.Tag as DateTime?) == _dueDay;
                if (r.Tag is null) on = _dueDay == null;
                if (on) matched = true;
                r.IsChecked = on;
            }
            if (!matched) foreach (RadioButton r in DueChips.Children) if (r.Tag is "pick") r.IsChecked = true;
        }

        void UpdateDue()
        {
            SyncChips();
            if (_dueDay is DateTime d)
            {
                DueText.Text = Cap(d.ToString("dddd, d 'de' MMMM", PtBr).Replace("-feira", ""));
                TimeText.Text = _dueTime.ToString(@"hh\:mm");
                DueLine.Visibility = Visibility.Visible;
            }
            else DueLine.Visibility = Visibility.Hidden;
        }

        void OnTimeButton(object sender, RoutedEventArgs e)
        {
            TimeButton.IsChecked = false;
            RadioButton sel = null;
            foreach (RadioButton r in TimeList.Children)
            {
                r.IsChecked = (TimeSpan)r.Tag == _dueTime;
                if (r.IsChecked == true) sel = r;
            }
            TimePopup.IsOpen = true;
            if (sel != null) Dispatcher.BeginInvoke(new Action(() => sel.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        void OnPickDay(object sender, RoutedEventArgs e)
        {
            SyncChips();
            if ((DateTime.Now - _calClosed).TotalMilliseconds < 250) return;
            var basis = _dueDay ?? DateTime.Today;
            _calMonth = new DateTime(basis.Year, basis.Month, 1);
            FillCalendar();
            CalPopup.IsOpen = true;
        }

        void OnCalClosed(object sender, EventArgs e) => _calClosed = DateTime.Now;
        void OnPrevMonth(object sender, RoutedEventArgs e) { var m = _calMonth.AddMonths(-1); if (m >= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)) { _calMonth = m; FillCalendar(); } }
        void OnNextMonth(object sender, RoutedEventArgs e) { _calMonth = _calMonth.AddMonths(1); FillCalendar(); }

        void FillCalendar()
        {
            MonthText.Text = Cap(_calMonth.ToString("MMMM 'de' yyyy", PtBr));
            DayGrid.Children.Clear();
            int lead = (int)_calMonth.DayOfWeek;
            for (int i = 0; i < lead; i++) DayGrid.Children.Add(new Border());
            int days = DateTime.DaysInMonth(_calMonth.Year, _calMonth.Month);
            var accent = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            for (int d = 1; d <= days; d++)
            {
                var day = new DateTime(_calMonth.Year, _calMonth.Month, d);
                var b = new Button { Style = (Style)FindResource("DayCell"), Content = d.ToString(), IsEnabled = day >= DateTime.Today };
                if (day == _dueDay) { b.Background = accent; b.Foreground = Brushes.Black; }
                else if (day == DateTime.Today) b.BorderBrush = accent;
                b.Click += (s, e) =>
                {
                    _dueDay = day;
                    if (day == DateTime.Today && DateTime.Today + _dueTime <= DateTime.Now)
                        _dueTime = TimeSpan.FromHours(Math.Min(23, DateTime.Now.Hour + 1));
                    CalPopup.IsOpen = false;
                    UpdateDue();
                };
                DayGrid.Children.Add(b);
            }
        }

        void ShowError(string text)
        {
            ErrorText.Text = text ?? "";
            ErrorText.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
