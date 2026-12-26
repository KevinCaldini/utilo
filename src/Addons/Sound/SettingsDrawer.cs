using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Utilo.Addons.Sound
{
    /// <summary>Configurações: os aparelhos padrão do Windows, vistos e trocados sem sair da mesa, e o estado do HI-FI Cable.</summary>
    sealed class GavetaDeConfiguracoes : Gaveta
    {
        readonly TextBlock _mic = Valor(), _som = Valor(), _micPapel = Fraco(), _somPapel = Fraco(), _notaSom, _taxas, _aviso, _avisoDaTaxa;
        readonly Button _porMic, _porSom, _voltar, _instalar, _por48, _painel;
        readonly SoundView _v;
        CaboVirtual.Estado _hifi = CaboVirtual.Estado.Instalado;
        bool _ocupada;

        public GavetaDeConfiguracoes(SoundView v)
        {
            _v = v;
            var p = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };
            if (ThemeKit.PodeEscolher) { p.Children.Add(Secao("Aparência")); p.Children.Add(Cartao(Temas())); }
            p.Children.Add(Secao("Dispositivos padrão do Windows"));

            p.Children.Add(Cartao(Linha(Icone.Microfone, "Entrada atual", _mic, _micPapel), Risco(), Linha(Icone.Saida, "Saída atual", _som, _somPapel)));

            _porMic = Acao("Definir microfone como padrão\n(geral + comunicação)", () => Fazer(PadroesDoWindows.Microfone, "Pronto. Os programas passam a ouvir o microfone virtual."));
            _porSom = Acao("Definir saída como padrão\n(geral + comunicação)", () => Fazer(PadroesDoWindows.Saida, TemFone() ? "Pronto. O som do PC passa pelo Utilo Sound até as saídas que marcarem \"" + CartaoSaida.HiFiNome + "\"." : "Pronto. Para ouvir o PC, escolha o seu fone no Dispositivo de Saída."));
            _instalar = Acao("Instalar o HI-FI Cable", Preparo.Abrir);
            _voltar = Acao("Restaurar padrão anterior", () => Fazer(PadroesDoWindows.Restaurar, "Pronto. O Windows voltou aos aparelhos de antes."));
            _aviso = Aviso(); _notaSom = Nota("");
            var abrir = Acao("Abrir configurações de som do Windows", SomDoWindows); abrir.Margin = new Thickness(0);
            p.Children.Add(Cartao(_porMic, Nota("Com o Utilo Sound desligado no card do microfone, os programas ouvem silêncio."), _porSom, _notaSom, _instalar, _voltar, _aviso, abrir));

            // o HI-FI Cable não converte taxas: as duas pontas têm de estar iguais
            _taxas = Nota("");
            _por48 = Acao($"Definir {TaxaDoHiFi.Taxa} Hz (entrada e saída)", Por48); _por48.Margin = new Thickness(0);
            // só quando o Windows recusa: o que trocar à mão, e onde
            _avisoDaTaxa = Aviso(); _avisoDaTaxa.Margin = new Thickness(2, 10, 2, 8); _avisoDaTaxa.Tag = "atencao";
            _painel = Acao("Abrir o painel de Som", () => Externo.Abrir("control.exe", "mmsys.cpl")); _painel.Margin = new Thickness(0); _painel.Visibility = Visibility.Collapsed;
            _cartaoDasTaxas = new StackPanel(); _cartaoDasTaxas.Children.Add(Secao("HI-FI Cable")); _cartaoDasTaxas.Children.Add(Cartao(_taxas, _por48, _avisoDaTaxa, _painel));
            p.Children.Add(_cartaoDasTaxas);

            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(Topo("Configurações")); g.Children.Add(Kit.Em(Rolagem(p), 0, 1));
            Child = g;
        }
        readonly StackPanel _cartaoDasTaxas;

        static void SomDoWindows() => Externo.Abrir("ms-settings:sound");
        static TextBlock Secao(string t) { var x = Kit.Texto(t, "Section"); x.Margin = new Thickness(4, 2, 0, 6); return x; }
        static Border Risco() { var r = Kit.Divisor(); r.Margin = new Thickness(0, 10, 0, 10); return r; }
        static TextBlock Valor() => new() { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
        static TextBlock Fraco() => Cores.Pintar(new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
        static TextBlock Nota(string t) { var x = Fraco(); x.Text = t; x.LineHeight = 16; x.Margin = new Thickness(2, 0, 2, 12); return x; }
        static TextBlock Aviso(string t = null)
        {
            var x = Kit.Texto(t ?? "", "Aviso"); x.FontSize = 11.5; x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(2, 2, 2, 10);
            if (t == null) x.Visibility = Visibility.Collapsed; else x.Tag = "atencao";
            return x;
        }

        static Border Cartao(params UIElement[] itens)
        {
            var b = Kit.Estilo(new Border(), "Card");
            var s = new StackPanel(); foreach (var i in itens) s.Children.Add(i);
            b.Child = s;
            return b;
        }

        static Grid Linha(string icone, string nome, TextBlock valor, TextBlock papel)
        {
            var g = Kit.Colunas("28", "*");
            var i = Kit.Glifo(icone, 15); i.HorizontalAlignment = HorizontalAlignment.Left;
            var t = new StackPanel();
            var rotulo = Fraco(); rotulo.Text = nome;
            t.Children.Add(rotulo); t.Children.Add(valor); t.Children.Add(papel);
            g.Children.Add(i); g.Children.Add(Kit.Em(t, 1));
            return g;
        }

        static Button Acao(string texto, Action clique)
        {
            var b = Kit.Botao("Pill", new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, null, clique);
            b.MinHeight = 34; b.Margin = new Thickness(0, 0, 0, 8);
            return b;
        }

        static bool TemFone() => Store.Mesa.Ativos(TipoCanal.Saida).Any(s => Motor.Catalogo.Resolver(s.AparelhoId, s.AparelhoNome, false) is { Cabo: null });

        async void Fazer(Func<Task<PadroesDoWindows.Resultado>> oque, string pronto)
        {
            if (_ocupada) return;
            _ocupada = true; Avisar(null); Atualizar();
            var r = PadroesDoWindows.Resultado.Recusado;
            try { r = await oque(); }
            catch (Exception ex) { Falha.Registrar(ex); }
            _ocupada = false;
            // pediu a saída agora: as saídas da mesa que estão em "Nada" passam a ouvir o PC, mesmo que o HI-FI Cable já fosse o padrão de algo
            if (r == PadroesDoWindows.Resultado.Pronto && oque == PadroesDoWindows.Saida)
            {
                Store.Mesa.WindowsNoHiFi = false;
                if (Store.Mesa.LigarHiFi(Motor.Catalogo)) { Motor.Aplicar(Store.Mesa); Store.Touch(); _v.Sincronizar(null); }
            }
            Avisar(r switch
            {
                PadroesDoWindows.Resultado.Pronto => pronto,
                PadroesDoWindows.Resultado.SemCabo => "O microfone virtual não está no Windows agora. Instale o VB-CABLE ou confira nas configurações de som.",
                PadroesDoWindows.Resultado.SemHiFi => _hifi == CaboVirtual.Estado.SemVersao ? "Nada foi trocado: o HI-FI Cable não funciona neste PC." : "Nada foi trocado: esta saída precisa do HI-FI Cable.",
                PadroesDoWindows.Resultado.SemAparelho => "O aparelho de antes não está ligado. Conecte-o e tente de novo, ou escolha outro nas configurações de som.",
                _ => "O Windows não deixou trocar por aqui. Dá para escolher nas configurações de som.",
            }, r != PadroesDoWindows.Resultado.Pronto);
            Atualizar();
        }

        /// <summary>
        /// Põe as duas pontas do HI-FI Cable em 48000 Hz. Primeiro sem administrador; só se o Windows negar, este clique (e nunca a
        /// abertura do Utilo) pede a confirmação dele. A captura do som do PC é refeita sozinha na taxa nova.
        /// </summary>
        async void Por48()
        {
            if (_ocupada) return;
            _ocupada = true; RecusaDaTaxa(false); Atualizar();
            var r = TaxaDoHiFi.Resultado.Falhou;
            try
            {
                r = await Task.Run(() => TaxaDoHiFi.Pedir(false, CancellationToken.None));
                if (r is TaxaDoHiFi.Resultado.SemPermissao)
                {
                    _v.Segurar(true);
                    try { r = await Task.Run(() => TaxaDoHiFi.Pedir(true, CancellationToken.None)); }
                    finally { _v.Segurar(false); }
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            _ocupada = false;
            Motor.Reler();      // as taxas de verdade, lidas do Windows
            RecusaDaTaxa(r is not (TaxaDoHiFi.Resultado.Pronto or TaxaDoHiFi.Resultado.JaEstava));
            Atualizar();
        }

        void RecusaDaTaxa(bool sim)
        {
            var h = Motor.Catalogo.HiFi;
            _avisoDaTaxa.Text = $"O Windows não deixou trocar por aqui. No painel de Som, abra as Propriedades de \"{GuiaDoCabo.Ponta(h?.Entrada, NomesDoCabo.Reproducao)}\", em Reprodução, e de \"{GuiaDoCabo.Ponta(h?.Saida, NomesDoCabo.Retorno)}\" (VB-Audio Hi-Fi Cable), em Gravação, e escolha {TaxaDoHiFi.Taxa} Hz na aba Avançado.";
            _avisoDaTaxa.Visibility = _painel.Visibility = sim ? Visibility.Visible : Visibility.Collapsed;
        }

        void Avisar(string t, bool atencao = false)
        {
            _aviso.Text = t ?? ""; _aviso.Tag = atencao ? "atencao" : null;
            _aviso.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
        }

        protected override void Abrindo() { Avisar(null); RecusaDaTaxa(false); Atualizar(); }

        public override void Atualizar()
        {
            if (!Aberta) return;
            var cat = Motor.Catalogo;
            Mostrar(cat, true, _mic, _micPapel); Mostrar(cat, false, _som, _somPapel);
            // já é o padrão em tudo: não há o que fazer. Sem o cabo o botão continua vivo e explica o que falta
            _porMic.IsEnabled = !_ocupada && !PadroesDoWindows.Definido(cat, true);
            _porSom.IsEnabled = !_ocupada && !PadroesDoWindows.Definido(cat, false);
            _voltar.IsEnabled = !_ocupada && !Store.Mesa.Antes.Vazio;

            if (cat.HiFi != null) Situar(CaboVirtual.Estado.Instalado);
            else Task.Run(() => CaboVirtual.Ver(CaboVirtual.Driver.HiFi)).ContinueWith(t => { if (t.IsCompletedSuccessfully) Dispatcher.BeginInvoke(() => Situar(t.Result)); else Falha.Registrar(t.Exception); });

            int entra = cat.HiFi?.Entrada.Taxa ?? 0, sai = cat.HiFi?.Saida?.Taxa ?? 0;
            _cartaoDasTaxas.Visibility = entra > 0 && sai > 0 ? Visibility.Visible : Visibility.Collapsed;
            _taxas.Text = entra == sai ? $"Entrada e saída na mesma taxa: {entra} Hz." : $"Taxas diferentes: \"{GuiaDoCabo.Ponta(cat.HiFi?.Entrada, "")}\" em {entra} Hz e \"{GuiaDoCabo.Ponta(cat.HiFi?.Saida, "")}\" em {sai} Hz. O som sai na velocidade errada ou falhando.";
            _taxas.Margin = new Thickness(2, 0, 2, 10);
            _por48.IsEnabled = !_ocupada && !cat.HiFiEm48;
            if (cat.HiFiEm48) RecusaDaTaxa(false);
        }

        /// <summary>O aparelho padrão e em que papéis ele está: o Windows guarda o geral e o de comunicação separados.</summary>
        static void Mostrar(Catalogo cat, bool captura, TextBlock valor, TextBlock papel)
        {
            Aparelho geral = cat.PadraoDoWindows(captura), chamada = cat.PadraoDeChamadas(captura);
            valor.Text = Nome(geral, "Nenhuma"); valor.ToolTip = geral?.Nome;
            papel.Visibility = geral == null && chamada == null ? Visibility.Collapsed : Visibility.Visible;
            papel.Text = geral?.Id == chamada?.Id ? "Padrão geral e de comunicação" : "Só padrão geral. Comunicação: " + Nome(chamada, "nenhuma");
        }
        static string Nome(Aparelho a, string sem) => a?.Cabo != null ? GuiaDoCabo.Ponta(a, sem) : Nomes.Curto(a?.Nome) ?? sem;

        /// <summary>O que dizer sobre o HI-FI Cable embaixo do botão da saída.</summary>
        void Situar(CaboVirtual.Estado e)
        {
            _hifi = e;
            _instalar.Visibility = e == CaboVirtual.Estado.Falta ? Visibility.Visible : Visibility.Collapsed;
            _notaSom.Text = e switch
            {
                CaboVirtual.Estado.Instalado => $"O PC passa a tocar em \"{GuiaDoCabo.Ponta(Motor.Catalogo.HiFi?.Entrada, NomesDoCabo.Reproducao)}\", separado da sua voz.",
                CaboVirtual.Estado.Reiniciar => "O HI-FI Cable foi instalado. Reinicie o PC para o Windows mostrar a saída.",
                CaboVirtual.Estado.SemVersao => $"O HI-FI Cable não tem versão para PCs ARM64. Deixe a saída no seu fone e marque \"{CartaoSaida.PcNome}\" em Monitorar.",
                _ => $"Precisa do HI-FI Cable. Sem ele, deixe a saída no seu fone e marque \"{CartaoSaida.PcNome}\" em Monitorar.",
            };
        }
    }
}
