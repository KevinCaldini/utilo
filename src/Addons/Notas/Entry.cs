using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons.Notas
{
    /// <summary>
    /// Complemento "Notas": um recado grudado em qualquer arquivo ou pasta.
    /// Botão direito > "Adicionar nota" abre a janelinha; a nota aparece ao passar o mouse no Explorador e no Histórico do PC.
    /// </summary>
    public static class Entry
    {
        public const string PipeName = "Utilo.Notas.5C1E";
        static Dispatcher _ui;
        static PanelWindow _panel;
        static NotesView _view;
        static PanelWindow _popup;
        static NoteEditor _popupEditor;
        static CancellationTokenSource _cts;
        static DispatcherTimer _refresh, _dueTimer;
        static PanelWindow _alert;
        static readonly System.Collections.Generic.Queue<NoteEntry> _alerts = new();

        public static void Start(string dir)
        {
            Shell.LogName = "notas";
            _ui = Dispatcher.CurrentDispatcher;
            NoteIndex.Load();
            NoteStream.Enabled = true;
            // com o menu novo do Windows 11 registrado (pacote Utilo.MenuDeContexto) o item já aparece nos dois menus;
            // o verbo clássico só entra como reserva, para não ficar "Adicionar nota" duas vezes em Mostrar mais opções
            Task.Run(() => ClassicVerb(!MenuNovoRegistrado()));
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            new Thread(() => PipeLoop(token)) { IsBackground = true, Name = "Utilo.Notas.Pipe" }.Start();
            Task.Run(NoteIndex.Refresh);
            _refresh = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            _refresh.Tick += (s, e) => Task.Run(NoteIndex.Refresh);
            _refresh.Start();
            _dueTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _dueTimer.Tick += (s, e) => CheckDue();
            _dueTimer.Start();
            // PC desligado na hora do prazo: avisa logo depois de abrir
            _ui.BeginInvoke(new Action(CheckDue), DispatcherPriority.ApplicationIdle);
            Shell.Log($"ativo ({NoteIndex.Items.Count} notas)");
        }

        public static void Stop()
        {
            _refresh?.Stop();
            _dueTimer?.Stop();
            _cts?.Cancel();
            // destrava a espera do pipe
            try { using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out); c.Connect(200); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // desligado pela pessoa (e não só fechando o Utilo): o Explorador para de mostrar as notas
            if (!StillEnabled()) { NoteStream.Enabled = false; ClassicVerb(false); }
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { _popup?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { _alert?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _alert = null; _alerts.Clear();
            _panel = null; _view = null; _popup = null; _popupEditor = null;
        }

        /// <summary>"Adicionar nota" também no menu clássico (Mostrar mais opções), só para esta conta e só com o complemento ligado.</summary>
        static void ClassicVerb(bool on)
        {
            foreach (var root in new[] { @"Software\Classes\*\shell\UtiloNota", @"Software\Classes\Directory\shell\UtiloNota" })
            {
                try
                {
                    if (!on) { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false); continue; }
                    var exe = Environment.ProcessPath;
                    if (string.IsNullOrEmpty(exe)) return;
                    using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
                    k.SetValue("MUIVerb", "Adicionar nota");
                    var ico = Path.Combine(Path.GetDirectoryName(exe), "nota.ico");
                    k.SetValue("Icon", File.Exists(ico) ? ico : "\"" + exe + "\",0");
                    using var c = k.CreateSubKey("command");
                    c.SetValue("", "\"" + exe + "\" --nota \"%1\"");
                }
                catch (Exception ex) { Shell.Log("menu clássico: " + ex.Message); }
            }
        }

        /// <summary>O pacote de identidade do menu novo está instalado para esta conta?</summary>
        static bool MenuNovoRegistrado()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
                return k != null && k.GetSubKeyNames().Any(n => n.StartsWith("Utilo.MenuDeContexto_", StringComparison.OrdinalIgnoreCase));
            }
            catch (System.Security.SecurityException ex) { global::Utilo.Addons.Falha.Registrar(ex); return false; }
        }

        static bool StillEnabled()
        {
            try
            {
                var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "config.json");
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                return doc.RootElement.TryGetProperty("Enabled", out var en) && en.EnumerateArray().Any(x => x.GetString() == "notas");
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return true; }
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Notas" };
                _view = new NotesView(_panel);
                _panel.Body = _view;
            }
            _view.Prepare(null);
            _panel.ShowSliding(640);
        }

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            if (_panel == null)
            {
                _panel = new PanelWindow { Title = "Notas" };
                _view = new NotesView(_panel);
                _panel.Body = _view;
            }
            _view.Prepare(back);
            _panel.ShowInPlace(x, y, w, h);
        }

        // ---------------- botão direito > Adicionar nota ----------------

        static void PipeLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1);
                    s.WaitForConnection();
                    if (token.IsCancellationRequested) break;
                    using var r = new StreamReader(s, Encoding.UTF8);
                    var path = r.ReadToEnd().Split('\n').Select(l => l.Trim().Trim('"')).FirstOrDefault(l => l.Length > 0);
                    if (path == null || (!File.Exists(path) && !Directory.Exists(path))) continue;
                    _ui.BeginInvoke(new Action(() => Edit(path)));
                }
                catch (Exception ex) { Shell.Log("pipe: " + ex.Message); Thread.Sleep(300); }
            }
        }

        /// <summary>A janelinha de escrever a nota, ao lado do mouse.</summary>
        static void Edit(string path)
        {
            NoteIndex.Notice(path);
            if (_popup == null)
            {
                _popup = new PanelWindow { Title = "Nota", Hold = 1 };
                _popupEditor = new NoteEditor();
                _popupEditor.Done += _ => _popup.HideNow();
                _popup.Body = BuildPopup(_popupEditor, () => _popup.HideNow());
                _popup.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; _popup.HideNow(); } };
            }
            _popupEditor.Load(path);
            _popupHeader.Text = _popupEditor.Existing ? "Editar nota" : "Nota";

            GetCursorPos(out var pt);
            var anchor = new PanelWindow.POINT { X = pt.X, Y = pt.Y };
            double sc = PanelWindow.Scale(anchor);
            const double width = 380;
            var body = (FrameworkElement)_popup.Body;
            body.Measure(new Size(width, double.PositiveInfinity));
            double height = Math.Ceiling(body.DesiredSize.Height);
            int w = (int)Math.Round(width * sc), h = (int)Math.Round(height * sc);
            var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y)).WorkingArea;
            int x = pt.X + (int)(16 * sc), y = pt.Y - (int)(40 * sc);
            if (x + w > wa.Right - 8) x = pt.X - w - (int)(16 * sc);
            x = Math.Max(wa.Left + 8, Math.Min(x, wa.Right - w - 8));
            y = Math.Max(wa.Top + 8, Math.Min(y, wa.Bottom - h - 8));
            _popup.ShowInPlace(x, y, w, h);
            _popupEditor.FocusBox();
        }

        static TextBlock _popupHeader;

        static UIElement BuildPopup(NoteEditor editor, Action close)
        {
            var root = new StackPanel();
            var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new Viewbox { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center, Child = NoteGlyph() };
            _popupHeader = new TextBlock { Text = "Nota", FontSize = 14, Margin = new Thickness(12, 0, 8, 1), VerticalAlignment = VerticalAlignment.Center };
            var x = new Button { Width = 28, Height = 28, Margin = new Thickness(2, -4, 0, -4), ToolTip = "Fechar" };
            x.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            x.Content = new System.Windows.Shapes.Path
            {
                Width = 10, Height = 10, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"),
                Stroke = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            x.Click += (s, e) => close();
            Grid.SetColumn(_popupHeader, 1); Grid.SetColumn(x, 2);
            head.Children.Add(icon); head.Children.Add(_popupHeader); head.Children.Add(x);
            root.Children.Add(head);
            root.Children.Add(editor);
            // os estilos (IconButton etc.) vêm do tema do editor
            root.Resources.MergedDictionaries.Add(editor.Resources.MergedDictionaries[0]);
            return root;
        }

        public static Canvas NoteGlyph()
        {
            var c = new Canvas { Width = 20, Height = 20 };
            c.Children.Add(new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D)), Data = Geometry.Parse("M4,3 H16 C16.6,3 17,3.4 17,4 V12.5 L12.5,17 H4 C3.4,17 3,16.6 3,16 V4 C3,3.4 3.4,3 4,3 Z") });
            c.Children.Add(new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromRgb(0xD9, 0xA9, 0x2A)), Data = Geometry.Parse("M17,12.5 H13.5 C12.9,12.5 12.5,12.9 12.5,13.5 V17 Z") });
            c.Children.Add(new System.Windows.Shapes.Path
            {
                Stroke = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)), StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Data = Geometry.Parse("M6,7 H14 M6,10 H11")
            });
            return c;
        }

        // ---------------- aviso do prazo ----------------

        static void CheckDue()
        {
            foreach (var e in NoteIndex.DueNow())
            {
                NoteIndex.MarkWarned(e);
                if (File.Exists(e.Path) || Directory.Exists(e.Path)) _alerts.Enqueue(e);
            }
            if (_alert == null || !_alert.IsVisible) ShowNextAlert();
        }

        static void ShowNextAlert()
        {
            if (_alerts.Count == 0) return;
            var e = _alerts.Dequeue();
            if (_alert == null)
            {
                _alert = new PanelWindow { Title = "Prazo", Hold = 1, Width = 364 };
                _alert.Hidden += () => _ui.BeginInvoke(new Action(ShowNextAlert), DispatcherPriority.Background);
            }
            var body = BuildAlert(e);
            _alert.Body = body;
            body.Measure(new Size(364, double.PositiveInfinity));
            // aparece sem tirar o foco de quem está digitando
            var prev = PanelWindow.GetForegroundWindow();
            _alert.ShowSliding(Math.Ceiling(body.DesiredSize.Height));
            if (prev != IntPtr.Zero) PanelWindow.SetForegroundWindow(prev);
        }

        static FrameworkElement BuildAlert(NoteEntry e)
        {
            var theme = new NoteEditor().Resources.MergedDictionaries[0];
            var root = new StackPanel { Margin = new Thickness(14, 12, 14, 14) };
            root.Resources.MergedDictionaries.Add(theme);

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(new Viewbox { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, Child = NoteGlyph() });
            var app = new TextBlock { Text = "Utilo", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(app, 1); head.Children.Add(app);
            var x = new Button { Width = 26, Height = 26, Margin = new Thickness(0, -4, -4, -4), ToolTip = "Fechar" };
            x.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            x.Content = new System.Windows.Shapes.Path { Width = 9, Height = 9, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"), Stroke = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)) };
            x.Click += (s, a) => _alert.HidePanel();
            Grid.SetColumn(x, 2); head.Children.Add(x);
            root.Children.Add(head);

            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new Image { Source = HistoricoPC.FileIcons.For(e.Path, e.IsDir), Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Top });
            var txt = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            bool today = e.Due?.Date == DateTime.Today;
            txt.Children.Add(new TextBlock { Text = (today ? "Prazo hoje: " : "Prazo atrasado: ") + e.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            txt.Children.Add(new TextBlock { Text = e.Text, FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xD6)), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(txt, 1); row.Children.Add(txt);
            root.Children.Add(row);

            var buttons = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            for (int i = 0; i < 5; i++) buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(6) : new GridLength(1, GridUnitType.Star) });
            Button Btn(string text, bool accent, int col, Action act)
            {
                var b = new Button { Content = text };
                b.SetResourceReference(FrameworkElement.StyleProperty, accent ? "AccentPill" : "Pill");
                b.Click += (s, a) => { act(); _alert.HidePanel(); };
                Grid.SetColumn(b, col);
                buttons.Children.Add(b);
                return b;
            }
            Btn("Abrir", true, 0, () =>
            {
                try
                {
                    if (Directory.Exists(e.Path)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + e.Path + "\"") { UseShellExecute = true });
                    else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Path) { UseShellExecute = true });
                }
                catch (Exception ex) { Shell.Log("abrir: " + ex.Message); }
            });
            Btn("Amanhã", false, 2, () =>
            {
                var d = e.Due ?? DateTime.Now;
                var next = DateTime.Today.AddDays(1) + d.TimeOfDay;
                var err = NoteIndex.SetDue(e.Path, next);
                if (err != null) Shell.Log("adiar: " + err);
            });
            Btn("Concluído", false, 4, () =>
            {
                var err = NoteIndex.SetDue(e.Path, null);
                if (err != null) Shell.Log("concluir: " + err);
            });
            root.Children.Add(buttons);
            return root;
        }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out PanelWindow.POINT p);
    }
}
