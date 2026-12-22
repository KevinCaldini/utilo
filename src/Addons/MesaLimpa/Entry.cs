using System;
using System.Windows;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Extensão "Tela de Descanso": uma tela calma de vidro fosco por cima de tudo quando o PC fica parado ou no atalho,
    /// com relógio e downloads em andamento. Parada, só olha a hora do último uso a cada segundo (se ligado) e
    /// espera o atalho; a tela existe só enquanto está aparecendo.
    /// </summary>
    public static class Entry
    {
        static PanelWindow _panel;
        static MesaView _view;
        static Gatilhos _gat;

        public static void Start(string dir)
        {
            Shell.LogName = "mesalimpa";
            Settings.Load();
            try { _gat = new Gatilhos(); } catch (Exception ex) { Shell.Log("gatilhos: " + ex.Message); }
            var c = Settings.Current;
            Shell.Log($"ativa (parado: {(c.Ocioso ? c.OciosoSegundos + " s" : "desligado")}, atalho: {(c.AtalhoLigado ? Gatilhos.Texto(c.Atalho) : "desligado")}, fundo: {c.Fundo})");
        }

        public static void Stop()
        {
            Settings.Flush();
            Mesa.Cancelar();
            try { Mesa.Esconder(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _gat?.Dispose(); _gat = null;
            try { _panel?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        /// <summary>
        /// Acionar (ícone no menu da barra, botão de abrir no Utilo): abre o painel lateral com as opções e o botão
        /// "Ativar Tela de Descanso". Quem mostra a tela é esse botão (ou o atalho e o PC parado).
        /// </summary>
        public static void Launch() => Options();

        /// <summary>Configurações no painel que sobe da barra de tarefas.</summary>
        public static void Options()
        {
            Ensure();
            _view.Prepare(null);
            _panel.ShowSliding(620);
        }

        /// <summary>Configurações dentro da tela da extensão no Utilo.</summary>
        public static FrameworkElement Embed() => new MesaView(null);

        /// <summary>Depois de um bloqueio do Windows: o painel escondido é refeito do zero na próxima vez que abrir
        /// (a janela antiga pode voltar só com o fundo cinza).</summary>
        public static void Reciclar()
        {
            if (_panel == null || _panel.IsVisible) return;
            try { _panel.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _panel = null; _view = null;
        }

        static void Ensure()
        {
            if (_panel != null) return;
            _panel = new PanelWindow { Title = "Tela de Descanso" };
            _view = new MesaView(_panel);
            _panel.Body = _view;
            _panel.Hidden += Settings.Flush;
        }
    }
}
