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
    /// Um botão do deck: a imagem, o texto (por cima dela, numa faixa escura) e o contorno azul enquanto toca. Clique toca, clique
    /// direito configura.
    /// </summary>
    sealed class BotaoNaGrade : Button
    {
        const double Raio = 5;      // por dentro da borda de 1 px do botão, que tem raio 6
        readonly Grid _g = new();
        readonly Border _toca;
        BotaoDoDeck _b;
        double _aceso;

        public int Numero { get; }

        public BotaoNaGrade(int numero, Action<int> tocar, Action<int> editar)
        {
            Numero = numero;
            Kit.Estilo(this, "BotaoDoDeck");
            _toca = new Border { CornerRadius = new CornerRadius(Raio + 1), BorderThickness = new Thickness(2), Opacity = 0, IsHitTestVisible = false };
            Cores.Pintar(_toca, Border.BorderBrushProperty, Tokens.Acento); Cores.Pintar(_toca, Border.BackgroundProperty, Color.FromArgb(0x1F, 0x4C, 0xC2, 0xFF));
            Content = new Grid { Children = { _g, _toca } };
            Click += (_, __) => tocar(Numero);
            MouseRightButtonUp += (_, e) => { e.Handled = true; editar(Numero); };
        }

        /// <summary>Acerta com o botão guardado. "Aceso": 1 tocando, menos se pausado, 0 fora da vez.</summary>
        public void Acertar(BotaoDoDeck b, double aceso)
        {
            if (aceso != _aceso)
            {
                _aceso = aceso;
                _toca.BeginAnimation(OpacityProperty, new DoubleAnimation(aceso, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            if (b == _b) return;
            _b = b;
            Tag = b.Vazio ? "vazio" : null;
            ToolTip = b.Vazio ? "Clique direito para configurar" : b.Audio == null ? b.Nome + "\nSem áudio: clique direito para configurar" : b.Nome;
            if (b.Imagem != null && ImagensDoDeck.Pronta(b.Imagem) == null) { Desenhar(null); _ = Esperar(b); }
            else Desenhar(ImagensDoDeck.Pronta(b.Imagem));
        }

        async System.Threading.Tasks.Task Esperar(BotaoDoDeck b)
        {
            var i = await ImagensDoDeck.Ler(b.Imagem);
            if (b == _b && i != null) Desenhar(i);     // sem ela, fica o texto
        }

        void Desenhar(ImagensDoDeck.Imagem i)
        {
            _g.Children.Clear();
            if (_b.Vazio) { var mais = Kit.Glifo(Icone.Mais, 14); mais.Opacity = 0.45; _g.Children.Add(mais); return; }
            // sem texto escrito, a imagem fala sozinha; sem as duas coisas, o nome do arquivo
            string texto = i == null ? _b.Nome : _b.Texto;
            if (i != null)
            {
                var q = Quadro(i, Raio, 8);
                // desenho recortado: sobe um pouco para não ficar atrás da faixa do texto
                if (texto != null && i.Vazada) q.Margin = new Thickness(6, 5, 6, 27);
                _g.Children.Add(q);
            }
            if (texto == null) return;
            var t = new TextBlock
            {
                Text = texto, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 3, 7, 4),
            };
            if (i == null) { t.TextWrapping = TextWrapping.Wrap; _g.Children.Add(t); return; }
            // por cima da imagem a faixa é sempre escura e a letra sempre branca, nos dois temas
            t.Foreground = Brushes.White;
            _g.Children.Add(new Border { Background = Faixa, CornerRadius = new CornerRadius(0, 0, Raio, Raio), VerticalAlignment = VerticalAlignment.Bottom, Child = t });
        }

        static readonly Brush Faixa = Tokens.Pincel(Color.FromArgb(0xA6, 0, 0, 0));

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
