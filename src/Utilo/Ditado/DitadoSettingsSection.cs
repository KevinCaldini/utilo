using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Utilo.Addons;

namespace Utilo
{
    public sealed partial class HubWindow
    {
        static readonly string[] EstilosDoDitado = { "Natural (com pontuação e acentos)", "Direto (mais seco)" };

        /// <summary>Configurações > Ditado. Desligado, só o interruptor.</summary>
        FrameworkElement DitadoSettingsSection()
        {
            var sp = new StackPanel();
            var cfg = App.Config;
            void Montar()
            {
                sp.Children.Clear();
                sp.Children.Add(Ui.SettingRow("Ativar o Ditado", "Fale, e o texto aparece na caixa em que você está escrevendo. Funciona sem internet, só com o processador.", Ui.Switch(cfg.Ditado, Ligar), "\uE720"));
                if (!DitadoModelo.Instalado ? cfg.Ditado : !cfg.Ditado) sp.Children.Add(LinhaDoMotor());
                if (!cfg.Ditado) return;
                sp.Children.Add(Ui.SettingRow("Tecla de atalho", null, HotkeyBox(DitadoService.Id), "\uE92E"));
                sp.Children.Add(Ui.SettingRow("Modo do atalho", null, Ui.Segmented(new[] { "Apertar para ligar e desligar", "Segurar para falar" }, cfg.DitadoSegurar ? 1 : 0, i => { cfg.DitadoSegurar = i == 1; cfg.Save(); }), "\uE765"));
                sp.Children.Add(Ui.SettingRow("Microfone", null, ListaDeMicrofones(), "\uE720"));
                var (estilo, nome) = BotaoDeLista(EstilosDoDitado[cfg.DitadoDireto ? 1 : 0]);
                estilo.Click += (_, __) => AbrirLista(estilo, EstilosDoDitado, cfg.DitadoDireto ? 1 : 0, i => { cfg.DitadoDireto = i == 1; cfg.Save(); nome.Text = EstilosDoDitado[i]; });
                sp.Children.Add(Ui.SettingRow("Estilo do texto", null, estilo, "\uE8D2"));
            }

            void Ligar(bool on)
            {
                cfg.Ditado = on;
                if (on && !cfg.Hotkeys.ContainsKey(DitadoService.Id)) cfg.Hotkeys[DitadoService.Id] = DitadoService.AtalhoPadrao;
                // menu rápido personalizado: o item novo entra marcado, e a pessoa tira se quiser
                if (on && cfg.TrayFavoritos?.Contains(DitadoService.Id) == false) cfg.TrayFavoritos.Add(DitadoService.Id);
                if (_app.ApplySettings().Contains(DitadoService.Id) && on)
                {
                    cfg.Hotkeys.Remove(DitadoService.Id);
                    _app.ApplySettings();
                    Toast("O atalho do Ditado já é usado por outro programa. Escolha outro.");
                }
                if (on) _ = DitadoModelo.Baixar(); else DitadoModelo.Cancelar();
                Refresh();      // a lista do menu rápido, mais acima, também mudou
            }

            Montar();
            sp.Loaded += (_, __) => { DitadoModelo.Mudou -= Montar; DitadoModelo.Mudou += Montar; };
            sp.Unloaded += (_, __) => DitadoModelo.Mudou -= Montar;
            return sp;
        }

        /// <summary>O motor de voz: baixando, faltando ou, com o Ditado desligado, ainda ocupando o disco.</summary>
        FrameworkElement LinhaDoMotor()
        {
            if (DitadoModelo.Instalado)
                return Ui.SettingRow("Motor de voz", $"Ainda ocupa {DitadoModelo.Peso} no disco.", Ui.Button("Apagar", "\uE74D", null, (_, __) => DitadoModelo.Apagar()), "\uE950");
            if (!DitadoModelo.Baixando)
                return Ui.SettingRow("Motor de voz", DitadoModelo.Erro ?? $"Baixa uma vez só ({DitadoModelo.Peso}).", Ui.Button("Baixar", "\uE896", "accent", (_, __) => _ = DitadoModelo.Baixar()), "\uE950");
            var quanto = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            void Contar() => quanto.Text = DitadoModelo.Andamento.ToString("P0");
            Contar();
            var direita = new StackPanel { Orientation = Orientation.Horizontal, Children = { quanto, Ui.Button("Cancelar", null, null, (_, __) => DitadoModelo.Cancelar()) } };
            var linha = Ui.SettingRow("Motor de voz", $"Baixando {DitadoModelo.Peso}, uma vez só.", direita, "\uE950");
            var relogio = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            relogio.Tick += (_, __) => Contar();
            linha.Loaded += (_, __) => relogio.Start();
            linha.Unloaded += (_, __) => relogio.Stop();
            return linha;
        }

        FrameworkElement ListaDeMicrofones()
        {
            const string Padrao = "Padrão do Windows";
            var cfg = App.Config;
            var (botao, nome) = BotaoDeLista(Padrao);
            async Task<List<(string Id, string Nome)>> Ler()
            {
                var l = new List<(string Id, string Nome)> { (null, Padrao) };
                try { l.AddRange(await Task.Run(DitadoMicrofone.Listar)); }
                catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { Falha.Registrar(ex); }
                // o escolhido que não está ligado agora: vale o padrão até ele voltar
                nome.Text = l.FirstOrDefault(m => m.Id == cfg.DitadoMicrofone).Nome ?? Padrao;
                return l;
            }
            if (cfg.DitadoMicrofone != null) _ = Ler();
            botao.Click += async (_, __) =>
            {
                var l = await Ler();
                if (!botao.IsLoaded) return;
                AbrirLista(botao, l.Select(m => m.Nome).ToArray(), Math.Max(0, l.FindIndex(m => m.Id == cfg.DitadoMicrofone)), i => { cfg.DitadoMicrofone = l[i].Id; cfg.Save(); nome.Text = l[i].Nome; });
            };
            return botao;
        }

        static (Button Botao, TextBlock Nome) BotaoDeLista(string agora)
        {
            var nome = new TextBlock { Text = agora, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var seta = Ui.Icon("\uE70D", 10); seta.Margin = new Thickness(10, 1, 0, 0);
            DockPanel.SetDock(seta, Dock.Right);
            // largura fixa: a lista abre embaixo sem passar da janela, seja qual for a opção escolhida
            return (new Button { Style = Ui.Res<Style>("HubBtn"), VerticalAlignment = VerticalAlignment.Center, Content = new DockPanel { Width = 250, Children = { seta, nome } } }, nome);
        }

        static void AbrirLista(Button dono, string[] opcoes, int agora, Action<int> escolheu) =>
            MenuDeContexto.Abrir(dono, opcoes.Select((o, i) => new MenuDeContexto.Item(i == agora ? "\uE73E" : "", o, () => escolheu(i))), noPonteiro: false);
    }
}
