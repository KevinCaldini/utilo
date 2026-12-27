using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons;
using static Utilo.Addons.CaboVirtual;

namespace Utilo
{
    // "Preparar o Utilo Sound": os dois drivers da VB-Audio que a extensão usa. O instalador do Utilo não os traz: esta tela só
    // aparece quando a pessoa instala ou liga o Utilo Sound, ou pede por ela dentro da mesa.
    public sealed partial class HubWindow
    {
        static readonly (Driver Qual, string Icone, string Cor, string Titulo, string Texto)[] Drivers =
        {
            (Driver.VbCable, "\uE720", "#4CC2FF", "Entrada de áudio: VB-CABLE", "Cria o microfone virtual \"Utilo Sound - Entrada\", para o Discord, os jogos e o OBS ouvirem a mesa."),
            (Driver.HiFi, "\uE7F5", "#6CCB5F", "Saída de áudio: HI-FI Cable", "Leva o som do PC às saídas S1, S2 e seguintes, separado da sua voz. Depois de instalar, é preciso reiniciar o PC."),
        };

        // fica fora da janela: fechar a tela, ou trocar o tema, não perde a instalação que está andando
        static Driver? _instalando;
        static readonly Dictionary<Driver, (string Texto, bool Atencao)> _recados = new();
        static readonly HashSet<Driver> _peloSite = new();
        static event Action _driversMudaram;

        /// <summary>Mostra a tela. Com "soSeFaltar", só quando ainda há algum driver para instalar neste PC.</summary>
        public async void PrepararSom(bool soSeFaltar)
        {
            var estados = await LerDrivers();
            if (_disposed || soSeFaltar && !estados.Values.Contains(Estado.Falta)) return;

            var lista = new StackPanel { Margin = new Thickness(0, 16, 0, 4) };
            var fechar = Ui.Button("Agora não", null, null, (_, __) => CloseDialog());
            var corpo = Texto("O Utilo Sound usa dois drivers de áudio da VB-Audio. O Utilo baixa cada um do site oficial, vb-audio.com/Cable, e só quando você clica em Instalar.");
            corpo.Children.Add(lista);
            corpo.Children.Add(Ui.Muted("Os dois são gratuitos para você, com doação para quem quiser. O Utilo não altera os arquivos da VB-Audio.", 11.5));

            async void Montar()
            {
                var agora = await LerDrivers();
                lista.Children.Clear();
                foreach (var d in Drivers) lista.Children.Add(LinhaDoDriver(d.Qual, d.Icone, d.Cor, d.Titulo, d.Texto, agora[d.Qual]));
                fechar.Content = Ui.T(agora.Values.Contains(Estado.Falta) ? "Agora não" : "Concluir");
            }
            _driversMudaram += Montar;
            lista.Unloaded += (_, __) => _driversMudaram -= Montar;
            foreach (var d in Drivers) lista.Children.Add(LinhaDoDriver(d.Qual, d.Icone, d.Cor, d.Titulo, d.Texto, estados[d.Qual]));
            if (!estados.Values.Contains(Estado.Falta)) fechar.Content = Ui.T("Concluir");

            Dialogo("Preparar o Utilo Sound", corpo, 520, Ui.Button("Abrir o site da VB-Audio", "\uE774", null, (_, __) => AbrirSite()), fechar);
        }

        static Task<Dictionary<Driver, Estado>> LerDrivers() => Task.Run(() => Drivers.ToDictionary(d => d.Qual, d => Ver(d.Qual)));

        static void AbrirSite() => Task.Run(() =>
        {
            try { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Site) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception ex) { Falha.Registrar(ex); }
        });

        FrameworkElement LinhaDoDriver(Driver qual, string icone, string cor, string titulo, string texto, Estado estado)
        {
            var g = new Grid();
            foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            var ic = Ui.Icon(icone, 18, cor); ic.Width = 24; ic.Margin = new Thickness(0, 1, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(ic);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.T(titulo, 13, "#F2F2F2", FontWeights.SemiBold));
            var sobre = Ui.Muted(estado == Estado.SemVersao ? "A VB-Audio não tem versão dele para PCs ARM64. O Utilo Sound usa \"Todo o áudio do PC (WASAPI)\" no lugar." : texto); sobre.Margin = new Thickness(0, 3, 0, 0);
            t.Children.Add(sobre);
            if (_recados.TryGetValue(qual, out var recado))
            {
                var r = Ui.Muted(recado.Texto); r.Margin = new Thickness(0, 6, 0, 0);
                if (recado.Atencao) r.Foreground = Ui.B(ThemeKit.Light ? "#8A5A00" : "#FFB04C");
                t.Children.Add(r);
            }
            Grid.SetColumn(t, 1); g.Children.Add(t);

            FrameworkElement lado = estado switch
            {
                Estado.Instalado => Ui.Badge("Já instalado", "#6CCB5F"),
                Estado.Reiniciar => Ui.Badge("Falta reiniciar", "#FFB04C"),
                Estado.SemVersao => Ui.Badge("Indisponível", "#A8A8A8"),
                _ => Ui.Button(_instalando == qual ? "Instalando..." : _peloSite.Contains(qual) ? "Baixar no site" : _recados.ContainsKey(qual) ? "Tentar de novo" : "Instalar", null, "accent",
                    (_, __) => { if (_peloSite.Contains(qual)) AbrirSite(); else InstalarDriver(qual); }),
            };
            lado.VerticalAlignment = VerticalAlignment.Center; lado.Margin = new Thickness(16, 0, 0, 0);
            lado.IsEnabled = _instalando == null;
            Grid.SetColumn(lado, 2); g.Children.Add(lado);
            return Ui.Card(g, false, new Thickness(14, 12, 14, 12));
        }

        static async void InstalarDriver(Driver qual)
        {
            if (_instalando != null) return;
            void Dizer(string t, bool atencao = false) { if (t == null) _recados.Remove(qual); else _recados[qual] = (t, atencao); _driversMudaram?.Invoke(); }
            var tela = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            _instalando = qual;
            var r = Resultado.Falhou;
            try
            {
                r = await Task.Run(() => Instalar(qual, e => tela.BeginInvoke(() =>
                {
                    if (_instalando == qual) Dizer(e switch
                    {
                        Etapa.Baixando => "Baixando do site da VB-Audio...",
                        Etapa.Instalando => qual == Driver.HiFi ? "Confirme o pedido do Windows e siga a janela da VB-Audio até o fim." : "Confirme os pedidos do Windows para instalar o driver da VB-Audio.",
                        _ => "Procurando o aparelho novo no Windows...",
                    });
                }), CancellationToken.None));
                // os nomes "Utilo Sound" entram já, sem esperar a mesa abrir
                if (r == Resultado.Instalado) await NomesDoCabo.Pedir(NomesDoCabo.Pedido.Automatico, false, CancellationToken.None);
                // e as duas pontas do HI-FI Cable na mesma taxa, se o Windows deixar sem pedir nada
                if (r == Resultado.Instalado && qual == Driver.HiFi) await TaxaDoHiFi.Pedir(false, CancellationToken.None);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _instalando = null; }
            if (r == Resultado.Recusado) _peloSite.Add(qual);
            Dizer(r switch
            {
                Resultado.Instalado => null,
                Resultado.Reiniciar => "Instalado. Reinicie o PC para o Windows mostrar o aparelho.",
                Resultado.Cancelado => "Instalação cancelada. O resto do Utilo Sound continua funcionando.",
                Resultado.SemInternet => "Sem conexão com o site da VB-Audio. Confira a internet e tente de novo.",
                Resultado.Recusado => "Não deu para confirmar a assinatura da VB-Audio no arquivo baixado, então ele não foi aberto. Baixe e instale pelo site oficial.",
                _ when qual == Driver.HiFi => "O Windows ainda não mostra o HI-FI Cable. Se você terminou a instalação, reinicie o PC. Se não, tente de novo.",
                _ => "O VB-CABLE não foi instalado. Tente de novo ou use o site oficial.",
            }, r is not (Resultado.Instalado or Resultado.Reiniciar));
        }
    }
}
