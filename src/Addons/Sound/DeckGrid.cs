using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Os botões do deck enchendo o lugar todo, do mesmo tamanho e com o mesmo vão. A divisão de cada quantidade é escolhida para o
    /// botão ficar perto de quadrado; em 14 e 22, que só dariam tiras finas, as linhas de um botão a menos ficam centralizadas.
    /// </summary>
    sealed class GradeDoDeck : Panel
    {
        const double Vao = 6;

        /// <summary>Quantos botões em cada linha.</summary>
        internal static int[] Linhas(int botoes) => botoes switch
        {
            2 => new[] { 2 },
            4 => new[] { 2, 2 },
            6 => new[] { 3, 3 },
            8 => new[] { 4, 4 },
            10 => new[] { 5, 5 },
            12 => new[] { 4, 4, 4 },
            14 => new[] { 5, 4, 5 },
            16 => new[] { 4, 4, 4, 4 },
            18 => new[] { 6, 6, 6 },
            20 => new[] { 5, 5, 5, 5 },
            22 => new[] { 5, 6, 6, 5 },
            _ => new[] { 6, 6, 6, 6 },
        };

        /// <summary>
        /// O botão ao lado (dx) ou na linha de cima ou de baixo (dy); 0: não há. Nas linhas de tamanhos diferentes (14 e 22) vale um dos dois
        /// que encostam nele, e o último da linha maior desce para o último da menor.
        /// </summary>
        internal static int Vizinho(int botoes, int numero, int dx, int dy)
        {
            var linhas = Linhas(botoes);
            int x = numero - 1, y = 0;
            while (x >= linhas[y]) x -= linhas[y++];
            if (y + dy < 0 || y + dy >= linhas.Length || x + dx < 0 || x + dx >= linhas[y]) return 0;
            return linhas.Take(y + dy).Sum() + Math.Min(x + dx, linhas[y + dy] - 1) + 1;
        }

        IEnumerable<Rect> Lugares(Size s)
        {
            var linhas = Linhas(InternalChildren.Count);
            int colunas = linhas.Max();
            double w = Math.Max(0, (s.Width - Vao * (colunas - 1)) / colunas), h = Math.Max(0, (s.Height - Vao * (linhas.Length - 1)) / linhas.Length);
            // as bordas caem em pixels inteiros: arredondando só o tamanho, a última linha passaria do lugar
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double P(double v) => Math.Round(v * k) / k;
            for (int y = 0; y < linhas.Length; y++)
            {
                double recuo = (colunas - linhas[y]) * (w + Vao) / 2;
                for (int x = 0; x < linhas[y]; x++) yield return new Rect(new Point(P(recuo + x * (w + Vao)), P(y * (h + Vao))), new Point(P(recuo + x * (w + Vao) + w), P(y * (h + Vao) + h)));
            }
        }

        protected override Size MeasureOverride(Size s)
        {
            if (InternalChildren.Count == 0) return default;
            var livre = new Size(double.IsInfinity(s.Width) ? 0 : s.Width, double.IsInfinity(s.Height) ? 0 : s.Height);
            foreach (var (c, r) in InternalChildren.Cast<UIElement>().Zip(Lugares(livre))) c.Measure(r.Size);
            return livre;
        }

        protected override Size ArrangeOverride(Size s)
        {
            if (InternalChildren.Count > 0) foreach (var (c, r) in InternalChildren.Cast<UIElement>().Zip(Lugares(s))) c.Arrange(r);
            return s;
        }
    }

    /// <summary>
    /// As setas por cima de um botão enquanto a pessoa organiza o deck: cada uma troca o botão com o vizinho daquele lado. Só aparecem
    /// as que têm para onde ir, e só em quem já foi configurado (um lugar vazio recebe, não anda).
    /// </summary>
    sealed class SetasDoBotao : Grid
    {
        static readonly (string Glifo, string Dica, int X, int Y)[] Lados = { (Icone.Cima, "Mover para cima", 0, -1), (Icone.Baixo, "Mover para baixo", 0, 1), (Icone.Antes, "Mover para a esquerda", -1, 0), (Icone.Depois, "Mover para a direita", 1, 0) };
        readonly Button[] _setas;
        readonly int[] _alvos = new int[Lados.Length];

        public SetasDoBotao(Action<int> trocarCom)
        {
            _setas = Lados.Select((l, i) =>
            {
                var b = Kit.Botao("SetaDeTroca", Kit.Glifo(l.Glifo, 9), l.Dica, () => trocarCom(_alvos[i]));
                b.HorizontalAlignment = l.X < 0 ? HorizontalAlignment.Left : l.X > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                b.VerticalAlignment = l.Y < 0 ? VerticalAlignment.Top : l.Y > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Center;
                Children.Add(b);
                return b;
            }).ToArray();
        }

        public void Acertar(int botoes, BotaoDoDeck b)
        {
            for (int i = 0; i < Lados.Length; i++)
            {
                _alvos[i] = b.Vazio ? 0 : GradeDoDeck.Vizinho(botoes, b.Numero, Lados[i].X, Lados[i].Y);
                _setas[i].Visibility = _alvos[i] == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }
    }

    /// <summary>
    /// Um botão do deck: a cor, a imagem por cima dela, o texto (sobre a imagem, numa faixa escura) e o contorno azul enquanto toca.
    /// Clique toca, clique direito abre o menu.
    /// </summary>
    sealed class BotaoNaGrade : Button
    {
        const double Raio = 7;      // por dentro da borda de 1 px do botão, que tem raio 8
        readonly Grid _g = new();
        readonly Border _toca, _cor, _sobre;
        BotaoDoDeck _b;
        bool _quebrado;
        double _aceso;
        Color? _fundo;

        public int Numero { get; }

        public BotaoNaGrade(int numero, Action<int> tocar, Action<int> menu)
        {
            Numero = numero;
            Kit.Estilo(this, "BotaoDoDeck");
            _toca = new Border { CornerRadius = new CornerRadius(Raio + 1), BorderThickness = new Thickness(2), Opacity = 0, IsHitTestVisible = false };
            _cor = new Border { CornerRadius = new CornerRadius(Raio) };
            _sobre = new Border { CornerRadius = new CornerRadius(Raio), Background = Brushes.Transparent, IsHitTestVisible = false };
            Content = new Grid { Children = { _cor, _g, _sobre, _toca } };
            // por cima de uma cor o véu do hover é o da letra dela: o branco de sempre não apareceria no amarelo
            MouseEnter += (_, __) => { if (_fundo is { } f) { var l = CorDoBotao.Letra(f); Hover.Fundo(_sobre, Tokens.Pincel(Color.FromArgb(0x1C, l.R, l.G, l.B))); } };
            MouseLeave += (_, __) => Hover.Fundo(_sobre, Brushes.Transparent);
            Click += (_, __) => tocar(Numero);
            MouseRightButtonUp += (_, e) => { e.Handled = true; menu(Numero); };
        }

        /// <summary>Acerta com o botão guardado. "Aceso": 1 tocando, menos se pausado, 0 fora da vez.</summary>
        public void Acertar(BotaoDoDeck b, double aceso)
        {
            if (aceso != _aceso)
            {
                _aceso = aceso;
                _toca.BeginAnimation(OpacityProperty, new DoubleAnimation(aceso, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            if (b == _b && b.Quebrado == _quebrado) return;
            _b = b; _quebrado = b.Quebrado;
            _fundo = CorDoBotao.Ler(b.Cor);
            _cor.Background = _fundo is { } f ? Tokens.Pincel(f) : null;
            // o azul some numa cor parecida com ele: ali o contorno é o da letra
            if (_fundo is { } c && CorDoBotao.Contraste(c, Cores.Da(Tokens.Acento)) < 1.7) _toca.BorderBrush = Tokens.Pincel(CorDoBotao.Letra(c));
            else Cores.Pintar(_toca, Border.BorderBrushProperty, Tokens.Acento);
            if (_fundo != null) _toca.Background = null; else Cores.Pintar(_toca, Border.BackgroundProperty, Color.FromArgb(0x1F, 0x4C, 0xC2, 0xFF));
            Tag = b.Vazio ? "vazio" : _fundo != null ? "cor" : null;
            const string Como = "Clique com o botão direito e escolha Editar";
            ToolTip = b.Vazio ? "Clique para adicionar" : MidiaDoDeck.Sumiu(b.Audio) ? b.Nome + "\nO áudio não foi encontrado. " + Como : b.Audio == null ? b.Nome + "\nSem áudio. " + Como : b.Nome;
            if (b.Imagem != null && ImagensDoDeck.Pronta(b.Imagem) == null) { Desenhar(null); _ = Esperar(b); }
            else Desenhar(ImagensDoDeck.Pronta(b.Imagem));
        }

        async System.Threading.Tasks.Task Esperar(BotaoDoDeck b)
        {
            var i = await ImagensDoDeck.Ler(b.Imagem);
            if (i == null) MidiaDoDeck.Marcar(b.Imagem);     // fica o texto, com o sinal de atenção
            else if (b == _b) Desenhar(i);
        }

        void Desenhar(ImagensDoDeck.Imagem i)
        {
            _g.Children.Clear();
            if (_b.Vazio) { var mais = Kit.Glifo(Icone.Mais, 14); mais.Opacity = 0.45; _g.Children.Add(mais); return; }
            // sem texto escrito, a imagem fala sozinha; sem as duas coisas, o nome do arquivo
            // e um botão só com a cor escolhida fica liso
            string texto = i != null || _b.Texto == null && _b.Imagem == null && _b.Audio == null ? _b.Texto : _b.Nome;
            if (i != null)
            {
                var q = Quadro(i, Raio, 8);
                // desenho recortado: sobe um pouco para não ficar atrás da faixa do texto
                if (texto != null && i.Vazada) q.Margin = new Thickness(6, 5, 6, 27);
                _g.Children.Add(q);
            }
            Escrever(texto, i);
            if (!_quebrado) return;
            var falta = Kit.Glifo("\uE7BA", 10); falta.Foreground = Atencao;
            _g.Children.Add(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = Faixa, Margin = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = falta });
        }

        void Escrever(string texto, ImagensDoDeck.Imagem i)
        {
            if (texto == null) return;
            var t = new TextBlock
            {
                Text = texto, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 3, 7, 4),
            };
            if (i == null) { t.TextWrapping = TextWrapping.Wrap; if (_fundo is { } f) t.Foreground = Tokens.Pincel(CorDoBotao.Letra(f)); _g.Children.Add(t); return; }
            // por cima da imagem a faixa é sempre escura e a letra sempre branca, nos dois temas
            t.Foreground = Brushes.White;
            _g.Children.Add(new Border { Background = Faixa, CornerRadius = new CornerRadius(0, 0, Raio, Raio), VerticalAlignment = VerticalAlignment.Bottom, Child = t });
        }

        static readonly Brush Faixa = Tokens.Pincel(Color.FromArgb(0xA6, 0, 0, 0)), Atencao = Tokens.Pincel(Color.FromRgb(0xF2, 0xC6, 0x61));

        /// <summary>A imagem com os cantos arredondados, sem esticar: as com transparência aparecem inteiras, as outras cobrem o lugar.</summary>
        internal static Border Quadro(ImagensDoDeck.Imagem i, double raio, double folga)
        {
            var p = new ImageBrush(i.Desenho) { Stretch = i.Vazada ? Stretch.Uniform : Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(p, BitmapScalingMode.HighQuality);
            p.Freeze();
            return new Border { CornerRadius = new CornerRadius(raio), Margin = new Thickness(i.Vazada ? folga : 0), Background = p };
        }
    }
}
