using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// O mini-player da Entrada Virtual: anterior, tocar, próxima, em que faixa da lista está e a barra de andamento, que leva
    /// a qualquer ponto da faixa com um clique ou arrastando. Aparece só com um arquivo escolhido. No Stream Deck Virtual está
    /// sempre à vista, com o nome do último botão em cima, e anda também de 5 em 5 segundos.
    /// </summary>
    sealed class MiniPlayer : Border
    {
        readonly SoundView _v;
        readonly Canal _c;
        const double Passo = 5;       // segundos de Voltar e Avançar
        readonly bool _deck;
        readonly Button _antes, _tocar, _depois, _recua, _avanca;
        readonly TextBlock _nome = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 4, 0, 1) };
        readonly TextBlock _faixa = Miudo(), _passou = Miudo(), _total = Miudo();
        readonly BarraDeTempo _barra = new() { Margin = new Thickness(4, -3, 0, -3) };

        public MiniPlayer(SoundView v, Canal c)
        {
            _v = v; _c = c; _deck = c.Tipo == TipoCanal.Deck;
            Height = _deck ? 88 : 68; CornerRadius = new CornerRadius(6); BorderThickness = new Thickness(1); Padding = new Thickness(6, 3, 10, 6);
            Cores.Pintar(this, BackgroundProperty, Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);

            Button B(string icone, double tam, string dica, Action clique) => Kit.Botao("BotaoIcone", Kit.Glifo(icone, tam), dica, clique);
            _antes = B(Icone.Anterior, 12, _deck ? "Botão anterior" : "Anterior", () => Pular(-1));
            _tocar = B(Icone.Tocar, 16, "Tocar", () => _v.Tocar(_c, !_c.Tocando));
            _depois = B(Icone.Proxima, 12, _deck ? "Próximo botão" : "Próxima", () => Pular(1));
            _recua = B(Icone.Recuar, 12, $"Voltar {Passo:0} segundos", () => Andar(-Passo));
            _avanca = B(Icone.Avancar, 12, $"Avançar {Passo:0} segundos", () => Andar(Passo));
            var cima = Kit.Colunas("Auto", "*");
            cima.Children.Add(_deck ? Kit.Fila(_antes, _recua, _tocar, _avanca, _depois) : Kit.Fila(_antes, _tocar, _depois));
            _faixa.HorizontalAlignment = HorizontalAlignment.Right; cima.Children.Add(Kit.Em(_faixa, 1));

            _barra.Ir += s => { _v.IrPara(_c, s); Andar(); };

            var baixo = Kit.Colunas("*", "Auto"); baixo.Margin = new Thickness(4, 0, 0, 0);
            baixo.Children.Add(_passou); baixo.Children.Add(Kit.Em(_total, 1));

            var p = new StackPanel(); if (_deck) p.Children.Add(_nome);
            p.Children.Add(cima); p.Children.Add(_barra); p.Children.Add(baixo);
            Child = p;
        }

        static TextBlock Miudo() => Cores.Pintar(new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center }, TextBlock.ForegroundProperty, Tokens.TextoFraco);

        void Pular(int d)
        {
            // perto do começo volta à anterior; no meio da música, "anterior" a recomeça
            bool recomeca = d < 0 && _c.Medidor.Posicao > 3;
            if (_deck)
            {
                if (!recomeca && _c.Vizinho(d) is > 0 and var n) _v.TocarBotao(_c, n, _c.Tocando); else _v.Recomecar(_c);
                return;
            }
            if (!recomeca && !_c.Pular(d, true)) return;
            _v.Recomecar(_c);
        }

        void Andar(double segundos)
        {
            double dur = _c.Medidor.Duracao;
            if (dur > 0) _v.IrPara(_c, Math.Clamp(_barra.Ponto + segundos, 0, dur));
            Andar();
        }

        void AtualizarDeck()
        {
            var b = _c.BotaoDaVez == 0 ? null : _c.Botao(_c.BotaoDaVez);
            _nome.Text = b?.Nome ?? "Nenhum botão tocado"; _nome.ToolTip = b == null ? null : Path.GetFileName(b.Audio);
            _nome.Opacity = b == null ? 0.6 : 1;
            _tocar.IsEnabled = b != null;
            _antes.IsEnabled = _depois.IsEnabled = _c.Vizinho(1) != 0;
        }

        public void Atualizar()
        {
            ((TextBlock)_tocar.Content).Text = _c.Tocando ? Icone.Pausar : Icone.Tocar;
            _tocar.ToolTip = _c.Tocando ? "Pausar" : "Tocar";
            if (_deck) { AtualizarDeck(); Andar(); return; }
            int n = _c.Lista.Count;
            Visibility = _c.Fonte == FonteVirtual.Arquivo && _c.Arquivo != null ? Visibility.Visible : Visibility.Collapsed;
            _depois.IsEnabled = n > 1;
            _faixa.Text = $"{Math.Max(1, _c.Faixa + 1)} de {Math.Max(1, n)}";
            _faixa.ToolTip = n > 1 ? "Faixa da lista" : null;
            Andar();
        }

        public void Andar()
        {
            if (Visibility != Visibility.Visible) return;
            double dur = _c.Medidor.Duracao;
            _barra.Andar(_c.Medidor.Posicao, dur);
            if (_deck && _recua.IsEnabled != dur > 0) _recua.IsEnabled = _avanca.IsEnabled = dur > 0;
            Escrever(_passou, Relogio(_barra.Ponto)); Escrever(_total, dur > 0 ? Relogio(dur) : "");
        }

        static void Escrever(TextBlock t, string s) { if (t.Text != s) t.Text = s; }

        internal static string Relogio(double s)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, s));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
        }
    }
}
