using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A faixa "Ativar microfone virtual", em cima dos cartões enquanto o VB-CABLE não está no Windows. Um clique baixa e
    /// instala (<see cref="CaboVirtual"/>); quando o Windows mostra o cabo, a saída virtual já funciona, sem reabrir nada.
    /// </summary>
    sealed class FaixaDoCabo : Border
    {
        readonly SoundView _v;
        readonly TextBlock _titulo = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold };
        readonly TextBlock _texto = new() { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
        readonly Button _ativar, _site, _fechar;
        readonly Border _anda;
        CancellationTokenSource _fim;
        CaboVirtual.Resultado? _deu;
        bool _pronto;          // acabou de ativar: mostra o recado por uns segundos
        int _vez;

        const string Convite = "Para jogos, Discord e chamadas ouvirem o Utilo Sound. VB-CABLE, da VB-Audio (www.vb-cable.com): gratuito, com doação.";

        public FaixaDoCabo(SoundView v)
        {
            _v = v;
            Margin = new Thickness(12, 0, 12, 6); CornerRadius = new CornerRadius(6); BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            Visibility = Visibility.Collapsed; ClipToBounds = true;
            Cores.Pintar(_texto, TextBlock.ForegroundProperty, Tokens.TextoFraco);

            var g = Kit.Colunas("Auto", "*", "Auto", "Auto", "Auto");
            g.Margin = new Thickness(14, 7, 8, 7);
            var i = Kit.Glifo(Icone.Microfone, 16); i.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(i);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 1) };
            t.Children.Add(_titulo); t.Children.Add(_texto);
            g.Children.Add(Kit.Em(t, 1));
            _site = Kit.Botao("Pill", "x", "Site oficial da VB-Audio", () => Externo.Abrir(CaboVirtual.Site)); _site.Content = Kit.Meio("Abrir o site");
            _ativar = Kit.Botao("AccentPill", "x", null, () => _ = Ativar()); _ativar.Content = Kit.Meio("Ativar microfone virtual");
            _site.Height = _ativar.Height = 32; _site.Margin = new Thickness(0, 0, 6, 0); _ativar.Margin = new Thickness(0, 0, 4, 0);
            _fechar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 11), "Agora não", () => { Store.Mesa.SemCabo = true; Store.Touch(); _deu = null; Atualizar(); });
            g.Children.Add(Kit.Em(_site, 2)); g.Children.Add(Kit.Em(_ativar, 3)); g.Children.Add(Kit.Em(_fechar, 4));

            // o risquinho que passa embaixo enquanto instala
            _anda = new Border { Height = 2, Width = 160, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed, RenderTransform = new TranslateTransform(-160, 0) };
            Cores.Pintar(_anda, BackgroundProperty, Tokens.Acento);
            var tudo = new Grid(); tudo.Children.Add(g); tudo.Children.Add(_anda);
            Child = tudo;
        }

        public bool Trabalhando => _fim != null;

        /// <summary>A pessoa ligou "Utilo Sound" sem o cabo: o convite volta, mesmo que ela já o tenha fechado.</summary>
        public void Convidar() { Store.Mesa.SemCabo = false; Store.Touch(); Atualizar(); }

        public void Atualizar()
        {
            bool tem = Motor.Catalogo.TemCabo;
            if (tem && !_pronto && _fim == null) { _deu = null; Visibility = Visibility.Collapsed; return; }
            Visibility = _fim != null || _pronto || _deu != null || (Motor.CatalogoLido && !Store.Mesa.SemCabo) ? Visibility.Visible : Visibility.Collapsed;
            if (_fim != null) return;
            if (_pronto)
            {
                var c = Motor.Catalogo.ResolverCabo(null);
                Escrever("Microfone virtual ativo", $"Nos jogos e no Discord, escolha o microfone \"{GuiaDoCabo.Ponta(c?.Saida, "CABLE Output")}\".");
            }
            else switch (_deu)
            {
                case CaboVirtual.Resultado.Reiniciar: Escrever("Falta reiniciar o PC", "O VB-CABLE foi instalado, mas o Windows só mostra o microfone virtual depois de reiniciar."); break;
                case CaboVirtual.Resultado.Cancelado: Escrever("Instalação cancelada", "O resto do Utilo Sound continua funcionando. Dá para ativar quando quiser."); break;
                case CaboVirtual.Resultado.SemInternet: Escrever("Sem conexão com o site da VB-Audio", "Confira a internet e tente de novo."); break;
                case CaboVirtual.Resultado.Recusado: Escrever("Download recusado", "O arquivo baixado não tem a assinatura da VB-Audio, então não foi aberto."); break;
                case CaboVirtual.Resultado.Falhou: Escrever("O VB-CABLE não foi instalado", "Tente de novo ou instale pelo site oficial."); break;
                default: Escrever("Microfone virtual", Convite); break;
            }
            bool reiniciar = _deu == CaboVirtual.Resultado.Reiniciar;
            ((TextBlock)_ativar.Content).Text = _deu is null ? "Ativar microfone virtual" : "Tentar de novo";
            _ativar.Visibility = _pronto || reiniciar ? Visibility.Collapsed : Visibility.Visible;
            _site.Visibility = !_pronto && _deu is CaboVirtual.Resultado.Falhou or CaboVirtual.Resultado.Recusado ? Visibility.Visible : Visibility.Collapsed;
            _fechar.Visibility = _pronto ? Visibility.Collapsed : Visibility.Visible;
        }

        void Escrever(string titulo, string texto) { _titulo.Text = titulo; _texto.Text = texto; _texto.ToolTip = null; }

        async Task Ativar()
        {
            if (_fim != null) return;
            _fim = new CancellationTokenSource();
            _deu = null;
            _ativar.Visibility = _site.Visibility = _fechar.Visibility = Visibility.Collapsed;
            _anda.Visibility = Visibility.Visible;
            _anda.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-160, Math.Max(400, ActualWidth), TimeSpan.FromMilliseconds(1400)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            // os pedidos do Windows (administrador, driver) tomam o foco: o painel não desce no meio
            _v.Segurar(true);
            var r = CaboVirtual.Resultado.Falhou;
            try
            {
                var fim = _fim.Token;
                r = await Task.Run(() => CaboVirtual.Instalar(e => Dispatcher.BeginInvoke(() => Passo(e)), fim));
                // o Windows avisa sozinho dos aparelhos novos; reler aqui não depende de o aviso chegar
                if (r == CaboVirtual.Resultado.Instalado)
                    for (int i = 0; i < 20 && !Motor.Catalogo.TemCabo; i++) { Motor.Reler(); await Task.Delay(300, fim); }
                if (Motor.Catalogo.TemCabo)
                {
                    await GuiaDoCabo.Trocar(NomesDoCabo.Pedido.Automatico, null);
                    await Task.Delay(500, fim);   // a releitura do Windows, já com os nomes novos
                }
            }
            catch (OperationCanceledException) { r = CaboVirtual.Resultado.Cancelado; }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally
            {
                _fim.Dispose(); _fim = null;
                _v.Segurar(false);
                _anda.RenderTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _anda.Visibility = Visibility.Collapsed;
            }
            _pronto = r == CaboVirtual.Resultado.Instalado && Motor.Catalogo.TemCabo;
            _deu = _pronto ? null : r == CaboVirtual.Resultado.Instalado ? CaboVirtual.Resultado.Reiniciar : r;
            _v.Sincronizar(null);
            if (!_pronto) return;
            int vez = ++_vez;
            await Task.Delay(9000);
            if (vez != _vez) return;
            _pronto = false;
            Atualizar();
        }

        void Passo(CaboVirtual.Etapa e)
        {
            if (_fim == null) return;
            switch (e)
            {
                case CaboVirtual.Etapa.Baixando: Escrever("Baixando o VB-CABLE…", "Do site oficial da VB-Audio (www.vb-cable.com)."); break;
                case CaboVirtual.Etapa.Instalando: Escrever("Instalando o VB-CABLE…", "Confirme as perguntas do Windows para instalar o driver da VB-Audio."); break;
                default: Escrever("Ligando o microfone virtual…", "O som pode falhar por um instante."); break;
            }
        }

        public void Soltar() => _fim?.Cancel();
    }
}
