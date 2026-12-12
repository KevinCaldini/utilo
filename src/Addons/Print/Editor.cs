using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Utilo.Addons.Print
{
    /// <summary>
    /// Edição leve do print: seta, retângulo, destaque (marca-texto) e recorte, com desfazer.
    /// Copiar (Enter ou Ctrl+C) põe a imagem na área de transferência como arquivo temporário e fecha.
    /// </summary>
    public sealed class Editor : MicaWindow
    {
        enum ToolKind { Arrow, Box, Mark, Crop }
        sealed class Ann { public Geometry Geo; public Brush Fill; public Pen Pen; }

        static readonly Color[] Palette = { Color.FromRgb(0xFF, 0x4D, 0x4F), Color.FromRgb(0xFF, 0xD4, 0x3B), Color.FromRgb(0x4C, 0xC2, 0xFF), Color.FromRgb(0x5E, 0xD4, 0x7A) };
        static readonly string[] PaletteNames = { "Vermelho", "Amarelo", "Azul", "Verde" };

        BitmapSource _base;
        readonly List<Ann> _anns = new();
        readonly Stack<(BitmapSource img, List<Ann> anns)> _undo = new();
        readonly Grid _paper = new();
        readonly Image _img = new() { Stretch = Stretch.Fill };
        readonly Canvas _layer = new() { Background = Brushes.Transparent, ClipToBounds = true };
        readonly Viewbox _view = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        readonly Grid _stage = new();
        readonly Button _undoBtn;
        readonly List<Border> _swatches = new();
        ToolKind _tool = ToolKind.Arrow;
        Point? _from;
        Shape _ghost;
        public event Action NewRequested;

        public Editor(BitmapSource img) : base("Print")
        {
            _base = img;
            MinWidth = 600; MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            Body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Body.RowDefinitions.Add(new RowDefinition());

            // barra de ferramentas
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var arrow = U.Tool("", "Seta (1)", "tool"); arrow.IsChecked = true;
            var box = U.Tool("", "Retângulo (2)", "tool");
            var mark = U.Tool("", "Destaque (3)", "tool");
            var crop = U.Tool("", "Recortar (4)", "tool");
            arrow.Checked += (_, __) => SetTool(ToolKind.Arrow);
            box.Checked += (_, __) => SetTool(ToolKind.Box);
            mark.Checked += (_, __) => SetTool(ToolKind.Mark);
            crop.Checked += (_, __) => SetTool(ToolKind.Crop);
            foreach (var t in new[] { arrow, box, mark, crop }) tools.Children.Add(t);
            tools.Children.Add(new Border { Width = 1, Height = 20, Background = U.B("#26FFFFFF"), Margin = new Thickness(6, 0, 12, 0) });
            for (int i = 0; i < Palette.Length; i++) tools.Children.Add(Swatch(i));
            tools.Children.Add(new Border { Width = 1, Height = 20, Background = U.B("#26FFFFFF"), Margin = new Thickness(6, 0, 6, 0) });
            _undoBtn = U.IconButton("", "Desfazer (Ctrl+Z)", (_, __) => Undo());
            _undoBtn.IsEnabled = false;
            tools.Children.Add(_undoBtn);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);
            actions.Children.Add(U.IconButton("", "Novo print", (_, __) => { NewRequested?.Invoke(); }));
            actions.Children.Add(U.IconButton("", "Salvar uma cópia (Ctrl+S)", (_, __) => SaveCopy()));
            var copy = U.Pill("Copiar", "", "accent", (_, __) => CopyAndClose());
            copy.Margin = new Thickness(8, 0, 0, 0);
            copy.ToolTip = "Copiar (Enter)";
            actions.Children.Add(copy);

            var toolbar = new DockPanel { Margin = new Thickness(16, 0, 16, 12) };
            toolbar.Children.Add(actions);
            toolbar.Children.Add(tools);
            Body.Children.Add(toolbar);

            // área da imagem: em tamanho real quando cabe, reduzida quando não
            _paper.Children.Add(_img);
            _paper.Children.Add(_layer);
            _view.Child = new Border
            {
                Child = _paper, BorderBrush = U.B("#30FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.35 }
            };
            _stage.Margin = new Thickness(16, 0, 16, 16);
            _stage.Children.Add(_view);
            Grid.SetRow(_stage, 1);
            Body.Children.Add(_stage);
            RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.HighQuality);

            _layer.MouseLeftButtonDown += OnDown;
            _layer.MouseMove += OnMove;
            _layer.MouseLeftButtonUp += OnUp;
            _layer.Cursor = Cursors.Cross;
            PreviewKeyDown += OnKey;
            Loaded += (_, __) => FitWindow();
            Show(_base);
        }

        Border Swatch(int i)
        {
            var c = Palette[i];
            var dot = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(c) };
            var ring = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2), Child = dot, Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 4, 0), ToolTip = PaletteNames[i], Background = Brushes.Transparent
            };
            ring.MouseLeftButtonUp += (_, __) => { Config.D.Color = i; Config.Save(); PaintSwatches(); };
            _swatches.Add(ring);
            PaintSwatches();
            return ring;
        }

        void PaintSwatches()
        {
            for (int i = 0; i < _swatches.Count; i++)
                _swatches[i].BorderBrush = i == Config.D.Color ? U.B("#4CC2FF") : Brushes.Transparent;
        }

        Color Current => Palette[Math.Max(0, Math.Min(Palette.Length - 1, Config.D.Color))];

        void SetTool(ToolKind k) { _tool = k; }

        void Show(BitmapSource img)
        {
            _base = img;
            _img.Source = img;
            _paper.Width = img.PixelWidth; _paper.Height = img.PixelHeight;
            _layer.Width = img.PixelWidth; _layer.Height = img.PixelHeight;
            var dpi = VisualTreeHelper.GetDpi(this);
            _view.MaxWidth = img.PixelWidth / dpi.DpiScaleX + 2;
            _view.MaxHeight = img.PixelHeight / dpi.DpiScaleY + 2;
            Redraw();
        }

        void FitWindow()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var wa = SystemParameters.WorkArea;
            double w = _base.PixelWidth / dpi.DpiScaleX + 34, h = _base.PixelHeight / dpi.DpiScaleY + 40 + 52 + 18;
            Width = Math.Max(MinWidth, Math.Min(wa.Width * 0.85, w));
            Height = Math.Max(MinHeight, Math.Min(wa.Height * 0.85, h));
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
        }

        /// <summary>Espessura das marcas: proporcional ao tamanho em que o print aparece na tela.</summary>
        double Stroke
        {
            get
            {
                double shown = _paper.ActualWidth > 0 ? _paper.TransformToAncestor(this).TransformBounds(new Rect(0, 0, _paper.ActualWidth, 1)).Width : _paper.Width;
                double k = _paper.Width / Math.Max(1, shown);
                var dpi = VisualTreeHelper.GetDpi(this);
                return Math.Max(2, 3 * dpi.DpiScaleX * k);
            }
        }

        // ---------------- desenho ----------------

        void OnDown(object s, MouseButtonEventArgs e)
        {
            _from = e.GetPosition(_layer);
            _layer.CaptureMouse();
            e.Handled = true;
        }

        void OnMove(object s, MouseEventArgs e)
        {
            if (_from == null) return;
            var p = Clamp(e.GetPosition(_layer));
            var ann = Make(_from.Value, p);
            if (_ghost != null) _layer.Children.Remove(_ghost);
            _ghost = ann == null ? null : ToShape(ann);
            if (_ghost != null) _layer.Children.Add(_ghost);
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            if (_from == null) return;
            _layer.ReleaseMouseCapture();
            var a = _from.Value; var b = Clamp(e.GetPosition(_layer));
            _from = null;
            if (_ghost != null) { _layer.Children.Remove(_ghost); _ghost = null; }
            if ((b - a).Length < 4) return;
            if (_tool == ToolKind.Crop)
            {
                var r = new Rect(a, b);
                if (r.Width < 4 || r.Height < 4) return;
                Push();
                var flat = Flatten();
                var c = new CroppedBitmap(flat, new Int32Rect((int)r.X, (int)r.Y, Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height)));
                c.Freeze();
                _anns.Clear();
                Show(c);
                return;
            }
            var ann = Make(a, b);
            if (ann == null) return;
            Push();
            _anns.Add(ann);
            Redraw();
        }

        Point Clamp(Point p) => new(Math.Max(0, Math.Min(_base.PixelWidth, p.X)), Math.Max(0, Math.Min(_base.PixelHeight, p.Y)));

        Ann Make(Point a, Point b)
        {
            double t = Stroke;
            var col = Current;
            switch (_tool)
            {
                case ToolKind.Arrow:
                    if ((b - a).Length < 2) return null;
                    return new Ann { Geo = ArrowGeometry(a, b, t), Fill = Frozen(new SolidColorBrush(col)) };
                case ToolKind.Box:
                    return new Ann { Geo = new RectangleGeometry(new Rect(a, b), t, t), Pen = FrozenPen(new SolidColorBrush(col), t) };
                case ToolKind.Mark:
                    return new Ann { Geo = new RectangleGeometry(new Rect(a, b), t * 0.6, t * 0.6), Fill = Frozen(new SolidColorBrush(Color.FromArgb(0x66, col.R, col.G, col.B))) };
                case ToolKind.Crop:
                    return new Ann
                    {
                        Geo = new RectangleGeometry(new Rect(a, b)),
                        Fill = Frozen(new SolidColorBrush(Color.FromArgb(0x22, 0x4C, 0xC2, 0xFF))),
                        Pen = FrozenPen(new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)), Math.Max(1, t * 0.5), true)
                    };
            }
            return null;
        }

        /// <summary>Seta preenchida: haste afinando para a ponta e cabeça triangular.</summary>
        static Geometry ArrowGeometry(Point a, Point b, double t)
        {
            var v = b - a; double len = v.Length;
            v.Normalize();
            var n = new Vector(-v.Y, v.X);
            double head = Math.Min(len * 0.6, t * 5.5), hw = t * 2.6;
            var hb = b - v * head;
            var pts = new[]
            {
                a + n * (t * 0.35), hb + n * (t * 0.7), hb + n * hw, b, hb - n * hw, hb - n * (t * 0.7), a - n * (t * 0.35)
            };
            var fig = new PathFigure { StartPoint = pts[0], IsClosed = true, IsFilled = true };
            fig.Segments.Add(new PolyLineSegment(pts.Skip(1), true) { IsSmoothJoin = true });
            var g = new PathGeometry(new[] { fig });
            g.Freeze();
            return g;
        }

        static Brush Frozen(Brush b) { b.Freeze(); return b; }
        static Pen FrozenPen(Brush b, double t, bool dash = false)
        {
            var p = new Pen(b, t) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (dash) p.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
            p.Freeze();
            return p;
        }

        static Shape ToShape(Ann a) => new System.Windows.Shapes.Path
        {
            Data = a.Geo, Fill = a.Fill, Stroke = a.Pen?.Brush, StrokeThickness = a.Pen?.Thickness ?? 0, StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = a.Pen?.DashStyle != null ? new DoubleCollection(a.Pen.DashStyle.Dashes) : null, IsHitTestVisible = false
        };

        void Redraw()
        {
            _layer.Children.Clear();
            foreach (var a in _anns) _layer.Children.Add(ToShape(a));
            _undoBtn.IsEnabled = _undo.Count > 0;
        }

        void Push() { _undo.Push((_base, _anns.ToList())); _undoBtn.IsEnabled = true; }

        void Undo()
        {
            if (_undo.Count == 0) return;
            var (img, anns) = _undo.Pop();
            _anns.Clear(); _anns.AddRange(anns);
            Show(img);
        }

        /// <summary>Imagem final: o print com as marcas, no tamanho original em pixels.</summary>
        BitmapSource Flatten()
        {
            if (_anns.Count == 0) return _base;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawImage(_base, new Rect(0, 0, _base.PixelWidth, _base.PixelHeight));
                foreach (var a in _anns) dc.DrawGeometry(a.Fill, a.Pen, a.Geo);
            }
            var rtb = new RenderTargetBitmap(_base.PixelWidth, _base.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        // ---------------- ações ----------------

        void CopyAndClose()
        {
            if (Temp.Copy(Flatten()))
            {
                U.Toast(Body, "Copiado!");
                IsEnabled = false;
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
                t.Tick += (_, __) => { t.Stop(); Close(); };
                t.Start();
            }
            else U.Toast(Body, "Não deu para copiar. Tente de novo.");
        }

        void SaveCopy()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "Print " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"), DefaultExt = ".png", Filter = "Imagem PNG|*.png|Imagem JPG|*.jpg",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                BitmapEncoder enc = dlg.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? new JpegBitmapEncoder { QualityLevel = 92 } : new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(Flatten()));
                using var fs = File.Create(dlg.FileName);
                enc.Save(fs);
                U.Toast(Body, "Salvo");
            }
            catch (Exception ex) { Shell.Log("salvar: " + ex.Message); U.Toast(Body, "Não deu para salvar."); }
        }

        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key == Key.Escape) { if (_from != null) { _from = null; _layer.ReleaseMouseCapture(); if (_ghost != null) _layer.Children.Remove(_ghost); _ghost = null; } else Close(); }
            else if (e.Key == Key.Enter || (ctrl && e.Key == Key.C)) CopyAndClose();
            else if (ctrl && e.Key == Key.Z) Undo();
            else if (ctrl && e.Key == Key.S) SaveCopy();
            else if (ctrl && e.Key == Key.N) { NewRequested?.Invoke(); }
            else if (!ctrl && e.Key is Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3 or Key.NumPad4)
            {
                int i = e.Key >= Key.NumPad1 ? e.Key - Key.NumPad1 : e.Key - Key.D1;
                var tools = FindTools().ToList();
                if (i < tools.Count) tools[i].IsChecked = true;
            }
            else return;
            e.Handled = true;
        }

        IEnumerable<RadioButton> FindTools()
        {
            var bar = (DockPanel)Body.Children[0];
            var sp = bar.Children.OfType<StackPanel>().First(p => p.Children.OfType<RadioButton>().Any());
            return sp.Children.OfType<RadioButton>();
        }
    }
}
