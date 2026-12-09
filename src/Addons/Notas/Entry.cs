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
        static DispatcherTimer _refresh;

        public static void Start(string dir)
        {
            Shell.LogName = "notas";
            _ui = Dispatcher.CurrentDispatcher;
            NoteIndex.Load();
            NoteStream.Enabled = true;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            new Thread(() => PipeLoop(token)) { IsBackground = true, Name = "Utilo.Notas.Pipe" }.Start();
            Task.Run(NoteIndex.Refresh);
            _refresh = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            _refresh.Tick += (s, e) => Task.Run(NoteIndex.Refresh);
            _refresh.Start();
            Shell.Log($"ativo ({NoteIndex.Items.Count} notas)");
        }

        public static void Stop()
        {
            _refresh?.Stop();
            _cts?.Cancel();
            // destrava a espera do pipe
            try { using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out); c.Connect(200); } catch { }
            // desligado pela pessoa (e não só fechando o Utilo): o Explorador para de mostrar as notas
            if (!StillEnabled()) NoteStream.Enabled = false;
            try { _panel?.Close(); } catch { }
            try { _popup?.Close(); } catch { }
            _panel = null; _view = null; _popup = null; _popupEditor = null;
        }

        static bool StillEnabled()
        {
            try
            {
                var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "config.json");
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                return doc.RootElement.TryGetProperty("Enabled", out var en) && en.EnumerateArray().Any(x => x.GetString() == "notas");
            }
            catch { return true; }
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

        [DllImport("user32.dll")] static extern bool GetCursorPos(out PanelWindow.POINT p);
    }
}
