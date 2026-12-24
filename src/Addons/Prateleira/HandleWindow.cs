using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using WF = System.Windows.Forms;

namespace Utilo.Addons.Prateleira
{
    /// <summary>
    /// A alça fininha numa das 4 bordas da tela, com o número de itens. Encostou o mouse, ela espia o que tem dentro;
    /// clicou, ou chegou arrastando um arquivo, a prateleira abre inteira.
    /// </summary>
    public sealed class HandleWindow : Window
    {
        public event Action Opened;
        readonly Border _surface = new();
        readonly StackPanel _root = new();
        readonly StackPanel _peek = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _num = new() { FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        string _edge = "direita";
        bool Vertical => _edge is "direita" or "esquerda";

        public HandleWindow()
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            AllowDrop = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Foreground = Visuals.Gray(0xDA);
            Cursor = Cursors.Hand;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            _surface.Child = _root;
            Content = _surface;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/);
                int dark = Utilo.Addons.ThemeKit.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
                int round = 3; DwmSetWindowAttribute(h, 33, ref round, 4);   // cantos levemente arredondados
                bool ok = false;
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(h, ref m);
                    int type = 3; ok = DwmSetWindowAttribute(h, 38, ref type, 4) == 0;
                }
                SetWindowLong(h, -16, GetWindowLong(h, -16) & ~(0x00080000 | 0x00020000 | 0x00010000));
                _surface.Background = ok ? new SolidColorBrush(Color.FromArgb(0xD6, 0x24, 0x24, 0x24)) : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
            };
            SemSombra.Painel(this, Tokens.Cantos);
            MouseEnter += (s, e) => { _peek.Visibility = Visibility.Visible; global::Utilo.Addons.Hover.Fundo(_surface, Lighter(true)); Dispatcher.BeginInvoke(new Action(Place), System.Windows.Threading.DispatcherPriority.Loaded); };
            MouseLeave += (s, e) => { _peek.Visibility = Visibility.Collapsed; global::Utilo.Addons.Hover.Fundo(_surface, Lighter(false)); Dispatcher.BeginInvoke(new Action(Place), System.Windows.Threading.DispatcherPriority.Loaded); };
            MouseLeftButtonUp += (s, e) => Opened?.Invoke();
            DragEnter += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; Opened?.Invoke(); };
        }

        Brush _base;
        Brush Lighter(bool on)
        {
            _base ??= _surface.Background;
            return on ? new SolidColorBrush(Color.FromArgb(0xE6, 0x30, 0x30, 0x34)) : _base;
        }

        public void ShowAt(string edge)
        {
            _edge = edge;
            Build();
            if (!IsVisible) { Left = -32000; Top = -32000; Show(); }
            Place();
        }

        public void Refresh()
        {
            if (!IsVisible) return;
            Build();
            Place();
        }

        void Build()
        {
            _root.Children.Clear();
            _root.Orientation = Vertical ? Orientation.Horizontal : Orientation.Vertical;
            int n = Store.Items.Count;
            _num.Text = n.ToString();
            var core = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            core.Children.Add(Visuals.Glyph(Visuals.ShelfGlyph, Visuals.Brush(Visuals.Teal), 16));
            _num.Margin = Vertical ? new Thickness(0, 10, 0, 0) : new Thickness(8, 0, 0, 0);
            if (_num.Parent is Panel old) old.Children.Remove(_num);
            core.Children.Add(_num);
            var coreBox = new Border { Width = Vertical ? 30 : 120, Height = Vertical ? 120 : 30, Child = core };

            _peek.Children.Clear();
            _peek.Margin = new Thickness(6, 8, 12, 8);
            foreach (var it in Store.Items.Take(4))
            {
                var ic = Visuals.IconFor(it, 30);
                ic.Margin = new Thickness(0, 0, 6, 0);
                _peek.Children.Add(ic);
            }
            if (n > 4) _peek.Children.Add(new TextBlock { Text = "+" + (n - 4), FontSize = 11.5, Foreground = Visuals.Gray(0xA8), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) });
            _peek.Visibility = IsMouseOver ? Visibility.Visible : Visibility.Collapsed;

            // a parte que espia fica do lado de dentro da tela
            if (_edge is "direita" or "baixo") { _root.Children.Add(_peek); _root.Children.Add(coreBox); }
            else { _root.Children.Add(coreBox); _root.Children.Add(_peek); }
            if (!Vertical) _peek.HorizontalAlignment = HorizontalAlignment.Center;
        }

        void Place()
        {
            if (!IsVisible) return;
            UpdateLayout();
            var h = new WindowInteropHelper(this).Handle;
            var screen = WF.Screen.PrimaryScreen;
            var wa = screen.WorkingArea;
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = wa.Left + wa.Width / 2, Y = wa.Top + wa.Height / 2 });
            int w = (int)Math.Round(ActualWidth * sc), hh = (int)Math.Round(ActualHeight * sc);
            int x, y;
            switch (_edge)
            {
                case "esquerda": x = wa.Left; y = wa.Top + (wa.Height - hh) / 2; break;
                case "cima": x = wa.Left + (wa.Width - w) / 2; y = wa.Top; break;
                case "baixo": x = wa.Left + (wa.Width - w) / 2; y = wa.Bottom - hh; break;
                default: x = wa.Right - w; y = wa.Top + (wa.Height - hh) / 2; break;
            }
            SetWindowPos(h, new IntPtr(-1), x, y, 0, 0, 0x1 | 0x10);
        }

        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    }
}
