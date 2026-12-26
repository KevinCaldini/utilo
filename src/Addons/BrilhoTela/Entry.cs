using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// Extensão "Brilho e Tela": brilho, temperatura de cor e entrada de cada monitor, por DDC/CI, num painel da barra de tarefas. Fechado, só ficam os
    /// atalhos registrados: nenhum monitor aberto, nenhuma linha e nenhuma pergunta de tempos em tempos.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _painel;
        static BrilhoView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "brilhotela";
            Settings.Ler();
            Tema.Start();
            Tema.Mudou += Repintar;
            Central.Start();
            Atalhos.Start();
        }

        public static void Stop()
        {
            Tema.Mudou -= Repintar;
            Atalhos.Stop();
            _view?.Sair();
            Central.Stop();
            Tema.Stop();
            Settings.Gravar();
            try { _painel?.Close(); } catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _painel = null; _view = null;
        }

        static void Garantir()
        {
            if (_painel != null && _view != null) return;
            // falhou no meio: a próxima tentativa começa do zero
            var p = new PanelWindow { Title = "Brilho e Tela" };
            Tema.Propria(p);
            try
            {
                var v = new BrilhoView(p);
                p.Body = v;
                p.Hidden += Settings.Gravar;
                p.SourceInitialized += (_, __) => Pintar(p);
                _painel = p; _view = v;
            }
            catch { p.Close(); throw; }
        }

        static void Repintar()
        {
            if (_painel == null) return;
            Pintar(_painel);
            _view.Construir();
        }

        // o painel do Utilo nasce escuro: no tema claro troca o véu, o texto e o modo da janela
        static void Pintar(PanelWindow p)
        {
            bool claro = Tema.Light;
            p.Foreground = Tema.Texto;
            if (p.Content is Border fundo)
            {
                bool vidro = fundo.Background is SolidColorBrush b && b.Color.A < 255;
                fundo.Background = Tokens.Pincel(claro ? (vidro ? Color.FromArgb(0xE0, 0xF3, 0xF3, 0xF3) : Color.FromRgb(0xF3, 0xF3, 0xF3)) : vidro ? Tokens.Superficie : Tokens.SuperficieSolida);
            }
            Native.Dwm(p.Handle, 20, claro ? 0 : 1);
        }

        /// <summary>Sobe da barra de tarefas: a altura acompanha quantas telas há.</summary>
        public static void Launch()
        {
            Garantir();
            _view.Preparar(null);
            _painel.ShowSliding(Tokens.AlturaDoPainel);
            Pintar(_painel);
        }

        public static void Options() => Launch();

        /// <summary>Aberto pelo card do Utilo: no mesmo lugar e do mesmo tamanho da tela dele.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Garantir();
            _view.Preparar(back);
            _painel.ShowInPlace(x, y, w, h);
            Pintar(_painel);
        }
    }
}
