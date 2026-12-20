using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Microfone
{
    /// <summary>
    /// Botão do microfone DENTRO da barra de tarefas (janela filha dela, como o contador do Vitals),
    /// logo antes dos ícones perto do relógio. Roda numa linha própria.
    /// </summary>
    public sealed class TaskbarMicButton
    {
        public event Action<int> Clicked; // 0 esquerdo, 1 meio, 2 direito (chamado fora da linha da interface)
        static int _count;
        Thread _thread;
        volatile IntPtr _hwnd;
        volatile bool _running;
        WndProc _proc;
        string _cls;
        volatile int _trayLeft;
        volatile bool _reading;
        DateTime _trayReadAt = DateTime.MinValue;
        RECT _lastBar;
        bool _hover, _tracking;
        volatile bool _muted;

        public bool Muted { get => _muted; set { if (_muted == value) return; _muted = value; Refresh(); } }

        public bool TryStart()
        {
            var ok = new ManualResetEventSlim();
            bool created = false;
            _running = true;
            _thread = new Thread(() =>
            {
                bool first = true;
                while (_running)
                {
                    bool made = Create();
                    if (first) { created = made; first = false; ok.Set(); if (!made) return; }
                    if (made) Loop();
                    for (int i = 0; i < 20 && _running; i++) Thread.Sleep(100); // Explorer reiniciou: cria de novo
                }
            }) { IsBackground = true, Name = "Utilo.TaskbarMic" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ok.Wait(3000);
            if (!created) _running = false;
            return created;
        }

        public void Stop()
        {
            _running = false;
            var h = _hwnd;
            if (h != IntPtr.Zero) PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        public void Refresh() { var h = _hwnd; if (h != IntPtr.Zero) PostMessage(h, WM_REFRESH, IntPtr.Zero, IntPtr.Zero); }

        bool Create()
        {
            try
            {
                var bar = FindWindow("Shell_TrayWnd", null);
                if (bar == IntPtr.Zero) return false;
                if (_proc == null)
                {
                    _proc = Proc;
                    _cls = "Utilo.TaskbarMic." + Environment.ProcessId + "." + Interlocked.Increment(ref _count);
                    var wc = new WNDCLASSEX
                    {
                        cbSize = Marshal.SizeOf<WNDCLASSEX>(),
                        lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
                        hInstance = GetModuleHandle(null),
                        hCursor = LoadCursor(IntPtr.Zero, 32512),
                        lpszClassName = _cls,
                    };
                    if (RegisterClassEx(ref wc) == 0) return false;
                }
                var h = CreateWindowEx(WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, _cls, "Microfone", WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS,
                    0, 0, 1, 1, bar, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
                if (h == IntPtr.Zero) { Shell.Log("botão na barra: CreateWindowEx falhou " + Marshal.GetLastWin32Error()); return false; }
                _hwnd = h;
                SetTimer(h, (IntPtr)1, 2000, IntPtr.Zero);
                Place(h);
                return true;
            }
            catch (Exception ex) { Shell.Log("botão na barra: " + ex.Message); return false; }
        }

        void Loop()
        {
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref msg); DispatchMessage(ref msg); }
            _hwnd = IntPtr.Zero;
        }

        IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            switch (msg)
            {
                case WM_TIMER: try { Place(h); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } return IntPtr.Zero;
                case WM_REFRESH: try { Place(h); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } return IntPtr.Zero;
                case WM_MOUSEMOVE:
                    if (!_tracking)
                    {
                        var tme = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2 /*TME_LEAVE*/, hwndTrack = h };
                        TrackMouseEvent(ref tme);
                        _tracking = true;
                    }
                    if (!_hover) { _hover = true; Draw(h); }
                    return IntPtr.Zero;
                case WM_MOUSELEAVE: _tracking = false; _hover = false; Draw(h); return IntPtr.Zero;
                case WM_LBUTTONUP: Clicked?.Invoke(0); return IntPtr.Zero;
                case WM_MBUTTONUP: Clicked?.Invoke(1); return IntPtr.Zero;
                case WM_RBUTTONUP: Clicked?.Invoke(2); return IntPtr.Zero;
                case WM_LBUTTONDOWN: case WM_RBUTTONDOWN: case WM_MBUTTONDOWN: return IntPtr.Zero;
                case WM_CLOSE: DestroyWindow(h); return IntPtr.Zero;
                case WM_DESTROY: KillTimer(h, (IntPtr)1); PostQuitMessage(0); return IntPtr.Zero;
            }
            return DefWindowProc(h, msg, w, l);
        }

        int _w, _h; double _scale = 1;

        void Place(IntPtr h)
        {
            var bar = GetParent(h);
            if (bar == IntPtr.Zero || !GetWindowRect(bar, out var br)) return;
            bool horizontal = br.Right - br.Left > br.Bottom - br.Top;
            if (!horizontal) { ShowWindow(h, 0); return; }
            _scale = Scale(bar);
            _w = (int)Math.Round(32 * _scale);
            _h = Math.Min(br.Bottom - br.Top, (int)Math.Round(40 * _scale));

            bool moved = br.Left != _lastBar.Left || br.Right != _lastBar.Right || br.Top != _lastBar.Top || br.Bottom != _lastBar.Bottom;
            _lastBar = br;
            if ((moved || (DateTime.Now - _trayReadAt).TotalSeconds > (_trayLeft == 0 ? 4 : 20)) && !_reading)
            {
                _reading = true;
                _trayReadAt = DateTime.Now;
                var b2 = br;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { _trayLeft = FindTrayLeft(bar, b2); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } finally { _reading = false; }
                    Refresh();
                });
            }
            int right;
            if (_trayLeft > br.Left + (br.Right - br.Left) / 2) right = _trayLeft - (int)(2 * _scale);
            else
            {
                var tray = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
                right = tray != IntPtr.Zero && GetWindowRect(tray, out var tr) && tr.Left > br.Left ? tr.Left - (int)(2 * _scale) : br.Right - (int)(240 * _scale);
            }
            // o contador de internet do Vitals também fica aqui: entra à esquerda dele
            foreach (var other in Children(bar))
            {
                if (other == h) continue;
                var c = ClassOf(other);
                if (!c.StartsWith("Vitals.TaskbarSpeed", StringComparison.Ordinal) || !IsWindowVisible(other)) continue;
                if (GetWindowRect(other, out var vr) && vr.Right > right - _w && vr.Left < right) right = vr.Left - (int)(2 * _scale);
            }
            var pt = new POINT { X = right - _w, Y = br.Top + (br.Bottom - br.Top - _h) / 2 };
            ScreenToClient(bar, ref pt);
            SetWindowPos(h, IntPtr.Zero, pt.X, pt.Y, _w, _h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            Draw(h);
        }

        void Draw(IntPtr h)
        {
            if (_w <= 0 || _h <= 0) return;
            bool light = false;
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                light = Convert.ToInt32(k?.GetValue("SystemUsesLightTheme") ?? 0) == 1;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            var color = light ? System.Windows.Media.Color.FromRgb(0x3A, 0x3A, 0x3A) : System.Windows.Media.Colors.White;
            var px = MicIcon.Render(_w, _h, _scale, color, _muted, _hover);
            // o "hover" só aparece com alfa; sem nada desenhado o clique passaria direto, então põe um fundo quase invisível
            for (int i = 3; i < px.Length; i += 4) if (px[i] == 0) { px[i] = 1; }

            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = _w, biHeight = -_h, biPlanes = 1, biBitCount = 32 };
            IntPtr hbmp = CreateDIBSection(mem, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (hbmp == IntPtr.Zero) { DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); return; }
            Marshal.Copy(px, 0, bits, px.Length);
            IntPtr old = SelectObject(mem, hbmp);
            try
            {
                var size = new SIZE { cx = _w, cy = _h };
                var src = new POINT();
                var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                UpdateLayeredWindow(h, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally { SelectObject(mem, old); DeleteObject(hbmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
        }

        /// <summary>Tela onde está a barra e o ponto central dela, em pixels físicos (para posicionar o painel).</summary>
        public bool ButtonRect(out int left, out int top, out int right, out int bottom)
        {
            left = top = right = bottom = 0;
            var h = _hwnd;
            if (h == IntPtr.Zero || !GetWindowRect(h, out var r)) return false;
            left = r.Left; top = r.Top; right = r.Right; bottom = r.Bottom;
            return true;
        }

        static double Scale(IntPtr h)
        {
            try { uint dpi = GetDpiForWindow(h); if (dpi > 0) return dpi / 96.0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return 1;
        }

        /// <summary>Onde começam os ícones perto do relógio (a setinha dos ícones ocultos), lendo a barra pela UI Automation.</summary>
        static int FindTrayLeft(IntPtr bar, RECT br)
        {
            var root = System.Windows.Automation.AutomationElement.FromHandle(bar);
            var cond = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button);
            var rects = new List<System.Windows.Rect>();
            foreach (System.Windows.Automation.AutomationElement el in root.FindAll(System.Windows.Automation.TreeScope.Descendants, cond))
            {
                try
                {
                    if (el.Current.ClassName?.StartsWith("Utilo", StringComparison.Ordinal) == true) continue;
                    var r = el.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || r.Width > (br.Right - br.Left) / 3.0) continue;
                    if (r.Left < br.Left + (br.Right - br.Left) / 2) continue;
                    rects.Add(r);
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            if (rects.Count == 0) return 0;
            rects.Sort((a, b) => b.Left.CompareTo(a.Left));
            double left = rects[0].Left;
            double gap = (br.Bottom - br.Top) * 0.9;
            foreach (var r in rects.Skip(1))
            {
                if (left - r.Right > gap) break;
                left = Math.Min(left, r.Left);
            }
            return (int)left;
        }

        static List<IntPtr> Children(IntPtr parent)
        {
            var list = new List<IntPtr>();
            EnumChildWindows(parent, (w, l) => { list.Add(w); return true; }, IntPtr.Zero);
            return list;
        }

        static string ClassOf(IntPtr h) { var sb = new StringBuilder(128); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }

        // ---------------- Win32 ----------------
        delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public int cbSize; public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public int cbSize; public uint dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        const uint WM_REFRESH = 0x8001, WM_DESTROY = 0x0002, WM_CLOSE = 0x0010, WM_TIMER = 0x0113, WM_MOUSEMOVE = 0x0200,
            WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205,
            WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208, WM_MOUSELEAVE = 0x02A3;
        const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
        const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPSIBLINGS = 0x04000000;
        const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG msg);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr h, IntPtr id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, int id);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pptDst, ref SIZE size, IntPtr src, ref POINT pptSrc, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    }
}
