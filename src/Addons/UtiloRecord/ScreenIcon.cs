using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Telas = System.Windows.Forms.Screen;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O ícone de gravador no monitor da pessoa, no canto de cima à direita, por cima de tudo: quadrado azul parado, círculo vermelho gravando, duas barras cinza em pausa. É uma
    /// janela do tamanho dele, que não pega o mouse nem o foco e fica fora da captura: só quem grava o vê, e o motor nem sabe dele. Aparece com o Utilo Record aberto ou gravando. Fora
    /// disso, ou desligado, não sobra janela nem gancho.
    /// </summary>
    static class IconeNaTela
    {
        const double Lado = 10, Margem = 24; const uint NaFrente = 0x1 | 0x2 | 0x10 | 0x40 /*NOSIZE|NOMOVE|NOACTIVATE|SHOWWINDOW*/;
        static readonly TimeSpan Troca = TimeSpan.FromMilliseconds(180);

        static HwndSource _janela; static (int X, int Y, int L) _lugar; static FrameworkElement[] _formas; static Fase _fase;
        static IntPtr _gancho, _ganchoDoArraste; static bool _ligado, _pedido, _aberto; static DispatcherTimer _ronda;
        // o Windows guarda o endereço dela enquanto o gancho existe: não pode ser recolhida
        static readonly Aviso _aviso = (_, _, _, _, _, _, _) => { Pedir(); Rondar(); };

        /// <summary>A janela do Utilo Record está aberta (minimizada também conta).</summary>
        public static bool Aberto { set { if (_aberto == value) return; _aberto = value; Pedir(); } }

        public static void Start()
        {
            _ligado = true; Escolhas.Mudou += Pedir; Motor.Mudou += Pedir; SystemEvents.DisplaySettingsChanged += Telou;
            Pedir();
        }

        public static void Stop()
        {
            _ligado = false; Escolhas.Mudou -= Pedir; Motor.Mudou -= Pedir; SystemEvents.DisplaySettingsChanged -= Telou;
            Fechar();
        }

        static void Telou(object s, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(Pedir);

        /// <summary>Muitos avisos seguidos viram uma conferência só.</summary>
        static void Pedir()
        {
            if (_pedido) return;
            _pedido = true;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _pedido = false; try { Conferir(); } catch (Exception ex) { Falha.Registrar(ex); } });
        }

        static void Conferir()
        {
            if (!_ligado || !Escolhas.A.IconeDeGravador || !_aberto && Motor.Fase == Fase.Parado) { Fechar(); return; }
            var tela = Monitor(Escolhas.A.Fonte); var m = tela.Bounds;
            double k = PanelWindow.Scale(new PanelWindow.POINT { X = m.Left + m.Width / 2, Y = m.Top + m.Height / 2 });
            int lado = (int)Math.Round(Lado * k), margem = (int)Math.Round(Margem * k); var lugar = (m.Right - margem - lado, m.Top + margem, lado);
            // outro monitor ou outra escala: uma janela nova já nasce na medida certa
            if (_janela != null && lugar != _lugar && !Minimizada(Escolhas.A.Fonte)) Soltar();
            if (_janela == null) Abrir(lugar);
            else if (_fase != Motor.Fase) { Formar(_fase, 0); Formar(_fase = Motor.Fase, 1); }
            if (_fase != Fase.Parado) Rondar();
            // quem fica "sempre por cima" depois dele o cobriria: ele volta para a frente, sem tomar o foco
            if (Coberto()) SetWindowPos(_janela.Handle, new IntPtr(-1), 0, 0, 0, 0, NaFrente);
        }

        /// <summary>
        /// Um jogo ou vídeo pode subir por cima de tudo sem o Windows avisar, ou logo depois do aviso. Gravando, a conferência se repete uma vez por segundo; parado, é uma só depois de
        /// cada aviso, e nada fica rodando.
        /// </summary>
        static void Rondar()
        {
            if (_janela == null || _ronda?.IsEnabled == true) return;
            if (_ronda == null)
            {
                _ronda = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                _ronda.Tick += (_, __) => { _ronda.Stop(); try { Conferir(); } catch (Exception ex) { Falha.Registrar(ex); } };
            }
            _ronda.Start();
        }

        /// <summary>Há outra janela à vista por cima dele?</summary>
        static bool Coberto()
        {
            var eu = new RECT { L = _lugar.X, T = _lugar.Y, R = _lugar.X + _lugar.L, B = _lugar.Y + _lugar.L };
            for (var h = GetWindow(_janela.Handle, 3 /*HWNDPREV*/); h != IntPtr.Zero; h = GetWindow(h, 3))
                if (IsWindowVisible(h) && GetWindowRect(h, out var r) && r.L < eu.R && r.R > eu.L && r.T < eu.B && r.B > eu.T) return true;
            return false;
        }

        /// <summary>O monitor de onde a cena de agora tira a imagem; se ele saiu, o principal.</summary>
        static Telas Monitor(Origem o) => o.Tipo switch
        {
            "janela" when o.Janela != 0 => Telas.FromHandle((IntPtr)o.Janela),
            "regiao" => Telas.FromRectangle(new(o.X, o.Y, o.W, o.H)),
            _ => Telas.AllScreens.FirstOrDefault(t => t.DeviceName == o.Monitor) ?? Telas.PrimaryScreen,
        };

        /// <summary>Minimizada, a janela gravada não está em monitor nenhum: o ícone fica onde estava.</summary>
        static bool Minimizada(Origem o) => o.Tipo == "janela" && o.Janela != 0 && IsIconic((IntPtr)o.Janela);

        static void Abrir((int X, int Y, int L) lugar)
        {
            _lugar = lugar; _fase = Motor.Fase;
            _janela = new HwndSource(new HwndSourceParameters("Utilo Record - ícone de gravador")
            {
                WindowStyle = unchecked((int)0x80000000) /*POPUP*/, ExtendedWindowStyle = 0x80 | 0x08000000 | 0x20 | 0x8 /*TOOLWINDOW|NOACTIVATE|TRANSPARENT|TOPMOST*/,
                PositionX = lugar.X, PositionY = lugar.Y, Width = lugar.L, Height = lugar.L, UsesPerPixelOpacity = true,
            });
            // as medidas são em pixels da tela, para as bordas caírem em pontos inteiros
            double l = lugar.L, barra = Math.Max(1, Math.Round(l * 0.35)); var cinza = Cor(0x8A, 0x8A, 0x8A);
            var pausa = new Canvas { Width = l, Height = l, Children = { Bloco(barra, l, barra * 0.25, cinza), Bloco(barra, l, barra * 0.25, cinza) } }; Canvas.SetLeft(pausa.Children[1], l - barra);
            _formas = new FrameworkElement[] { Bloco(l, l, l * 0.2, Cor(0x00, 0x78, 0xD4)), Bloco(l, l, l / 2, Cor(0xE8, 0x11, 0x23)), pausa };
            var de = _janela.CompositionTarget.TransformFromDevice; var tudo = new Canvas { RenderTransform = new ScaleTransform(de.M11, de.M22) };
            foreach (var f in _formas) { f.Opacity = 0; tudo.Children.Add(f); }
            _janela.RootVisual = tudo; Formar(_fase, 1);
            Janelas.Esconder(_janela.Handle, true);
            SetWindowPos(_janela.Handle, new IntPtr(-1), 0, 0, 0, 0, NaFrente);
            if (_gancho != IntPtr.Zero) return;
            // a janela da frente mudou, ou uma acabou de ser arrastada (a gravada pode ter ido para outro monitor)
            _gancho = SetWinEventHook(3, 3, IntPtr.Zero, _aviso, 0, 0, 0); _ganchoDoArraste = SetWinEventHook(0xB, 0xB, IntPtr.Zero, _aviso, 0, 0, 0);
        }

        static void Formar(Fase f, double opaco) => _formas[(int)f].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(opaco, Troca) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        static Rectangle Bloco(double w, double h, double raio, Brush cor) => new() { Width = w, Height = h, RadiusX = raio, RadiusY = raio, Fill = cor };
        static Brush Cor(byte r, byte g, byte b) { var c = new SolidColorBrush(Color.FromRgb(r, g, b)); c.Freeze(); return c; }

        static void Soltar() { _janela?.Dispose(); _janela = null; _formas = null; }

        static void Fechar()
        {
            Soltar(); _ronda?.Stop(); _ronda = null;
            foreach (var g in new[] { _gancho, _ganchoDoArraste }) if (g != IntPtr.Zero) UnhookWinEvent(g);
            _gancho = _ganchoDoArraste = IntPtr.Zero;
        }

        delegate void Aviso(IntPtr gancho, uint evento, IntPtr h, int objeto, int filho, uint linha, uint quando);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint de, uint ate, IntPtr mod, Aviso f, uint pid, uint tid, uint como);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint q);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr g);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int a, uint como);
    }
}
