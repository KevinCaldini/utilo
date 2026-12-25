using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Extensão "Prévia de Dispositivos": até 4 aparelhos flutuantes (celular, tablet, notebook, dobrável) mostrando
    /// uma página de verdade na resolução CSS exata de cada um, com escala visual livre. Parado, não abre WebView2:
    /// só os aparelhos na tela gastam memória.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _panel;
        static PainelView _view;

        public static void Start(string dir)
        {
            Shell.LogName = "dispositivos";
            try { Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(dir); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Settings.Load();
            Tema.Start();
            Gerente.Start();
            Tema.Mudou += OnTema;
            // os que estavam na tela quando o Utilo fechou voltam, sem pressa
            var volta = Settings.Current.Salvos.Where(s => s.AbrirAoIniciar).Take(Gerente.Limite).ToList();
            if (volta.Count > 0)
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => { foreach (var s in volta) Gerente.Abrir(s); }), DispatcherPriority.ApplicationIdle);
            Shell.Log($"ativo ({Settings.Current.Salvos.Count} salvos, WebView2 {Web.Versao() ?? "ausente"})");
        }

        public static void Stop()
        {
            Tema.Mudou -= OnTema;
            _view?.Soltar();
            Gerente.Stop();
            Tema.Stop();
            Settings.Flush();
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        static void Ensure()
        {
            if (_panel != null && _view != null) return;
            // se algo falhar no meio, a próxima tentativa começa do zero (não fica um painel pela metade)
            var panel = new PanelWindow { Title = "Prévia de Dispositivos" };
            Tema.Propria(panel);
            try
            {
                var view = new PainelView(panel);
                panel.Body = view;
                panel.Hidden += Settings.Flush;
                panel.SourceInitialized += (_, __) => PintarPainel();
                _panel = panel; _view = view;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha);
                try { panel.Close(); } catch (System.Exception falha2) { global::Utilo.Addons.Falha.Registrar(falha2); }
                throw;
            }
        }

        static void OnTema()
        {
            if (_panel == null) return;
            PintarPainel();
            _view.Construir();
        }

        // o painel do Utilo nasce escuro; no tema claro troca o fundo, o texto e a moldura do Windows
        static void PintarPainel()
        {
            if (_panel == null) return;
            bool light = Tema.Light;
            _panel.Foreground = Tema.B("#F2F2F2");
            if (_panel.Content is Border surface)
            {
                bool acrylic = surface.Background is SolidColorBrush b && b.Color.A < 255;
                surface.Background = new SolidColorBrush(light
                    ? (acrylic ? Color.FromArgb(0xE0, 0xF3, 0xF3, 0xF3) : Color.FromRgb(0xF3, 0xF3, 0xF3))
                    : (acrylic ? Tokens.Superficie : Tokens.SuperficieSolida));
                if (surface.Child is Grid g && g.Children[^1] is Border risco) risco.BorderBrush = Tema.B("#30FFFFFF");
            }
            try { Native.Dwm(_panel.Handle, 20, light ? 0 : 1); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): sobe da barra de tarefas.</summary>
        public static void Launch()
        {
            Ensure();
            _view.Prepare(null);
            _panel.ShowSliding(680);
            PintarPainel();
        }

        public static void Options() => Launch();

        /// <summary>Aberto pelo card do Utilo: aparece no mesmo lugar e do mesmo tamanho da tela do Utilo.</summary>
        public static void Open(int x, int y, int w, int h, Action back)
        {
            Ensure();
            _view.Prepare(back);
            _panel.ShowInPlace(x, y, w, h);
            PintarPainel();
        }
    }
}
