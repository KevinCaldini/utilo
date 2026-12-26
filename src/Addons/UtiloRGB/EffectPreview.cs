using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// O compasso das prévias na tela: um timer só, em prioridade baixa, que existe enquanto alguma delas está se mexendo à vista.
    /// </summary>
    static class Compasso
    {
        static readonly List<Action> _quem = [];
        static DispatcherTimer _t;

        public static void Entrar(Action quadro)
        {
            if (_quem.Contains(quadro)) return;
            _quem.Add(quadro);
            if (_t == null) { _t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) }; _t.Tick += Bater; }
            _t.Start();
        }

        public static void Sair(Action quadro) { _quem.Remove(quadro); if (_quem.Count == 0) _t?.Stop(); }

        static void Bater(object s, EventArgs e)
        {
            for (int i = _quem.Count - 1; i >= 0; i--)
                try { _quem[i](); }
                catch (Exception ex) { Falha.Registrar(ex); _quem.RemoveAt(i); }
        }
    }

    /// <summary>
    /// Um efeito em miniatura: a mesma conta que vai para as luzes, numa imagem de poucos pontos esticada. Parada até alguém pedir para andar.
    /// </summary>
    sealed class EffectPreview : Border
    {
        // as da mesma medida dividem os pontos e o rascunho: só uma desenha por vez
        static readonly Dictionary<(int, int), (Ponto[] Pontos, uint[] Cores)> _medidas = [];
        static readonly Ponto[] _poucos = Pontos(8, 8);
        static Ponto[] Pontos(int w, int h) => Enumerable.Range(0, w * h).Select(i => new Ponto(i % w / (w - 1f), i / w / (h - 1f))).ToArray();

        readonly int _w, _h;
        readonly Ponto[] _pontos; readonly uint[] _cores;
        readonly WriteableBitmap _b;
        readonly Movimento _m; readonly double _ciclo, _parado; readonly uint[] _de;
        bool _anda;

        /// <param name="w">Quantos pontos de luz a prévia tem para o lado e para baixo ("h").</param>
        public EffectPreview(Movimento m, double ciclo, IEnumerable<string> cores, CornerRadius cantos, int w = 32, int h = 12)
        {
            _w = w; _h = h; _b = new(w, h, 96, 96, PixelFormats.Bgr32, null);
            if (!_medidas.TryGetValue((w, h), out var t)) _medidas[(w, h)] = t = (Pontos(w, h), new uint[w * h]);
            (_pontos, _cores) = t;
            _m = m; _ciclo = ciclo; _de = Tocador.Ler(cores); CornerRadius = cantos;
            _parado = Melhor();
            var p = new ImageBrush(_b) { Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(p, BitmapScalingMode.HighQuality);
            Background = p;
            Desenhar(_parado);
            IsVisibleChanged += (_, __) => Acertar();
        }

        /// <summary>Anda com o mouse em cima, ou quando é o efeito em uso.</summary>
        public bool Anda { get => _anda; set { if (_anda == value) return; _anda = value; Acertar(); } }

        void Acertar() { if (_anda && IsVisible) Compasso.Entrar(Quadro); else { Compasso.Sair(Quadro); if (!_anda) Desenhar(_parado); } }
        void Quadro() => Desenhar(RgbEffectEngine.Agora);

        void Desenhar(double ms)
        {
            RgbEffects.Pintar(_m, _pontos, _cores, ms, _ciclo, _de);
            for (int i = 0; i < _cores.Length; i++) { uint c = _cores[i]; _cores[i] = (c & 0xFF) << 16 | c & 0xFF00 | c >> 16 & 0xFF; }
            _b.WritePixels(new Int32Rect(0, 0, _w, _h), _cores, _w * 4, 0);
        }

        /// <summary>O instante que melhor mostra o efeito parado: com bastante luz e bastante diferença entre os pontos.</summary>
        double Melhor()
        {
            Span<uint> sai = stackalloc uint[_poucos.Length]; double qual = 0, maior = -1;
            for (int i = 0; i < 48; i++)
            {
                double ms = _ciclo * (2 + i * 0.17), soma = 0, soma2 = 0, lado = 0;
                RgbEffects.Pintar(_m, _poucos, sai, ms, _ciclo, _de);
                for (int k = 0; k < sai.Length; k++) { uint c = sai[k]; double v = Math.Max(c & 0xFF, Math.Max(c >> 8 & 0xFF, c >> 16 & 0xFF)) / 255.0; soma += v; soma2 += v * v; lado += v * _poucos[k].X; }
                double media = soma / sai.Length, nota = media * 0.5 + Math.Sqrt(Math.Max(0, soma2 / sai.Length - media * media)) * 1.3 - (soma > 0 ? Math.Abs(lado / soma - 0.5) * 0.7 : 0);      // e com a luz no meio, não saindo por um canto
                if (nota > maior) { maior = nota; qual = ms; }
            }
            return qual;
        }
    }

    /// <summary>A situação da conexão, no canto de cima das páginas.</summary>
    sealed class PilulaDoEstado : StackPanel
    {
        readonly System.Windows.Shapes.Ellipse _ponto = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) };
        readonly TextBlock _texto = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

        public PilulaDoEstado()
        {
            Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; Children.Add(_ponto); Children.Add(_texto);
            Sound.Cores.Pintar(_texto, TextBlock.ForegroundProperty, Tokens.TextoFraco);
        }

        public void Atualizar(Estado e)
        {
            _texto.Text = e.Situacao switch { Situacao.Pronto => "OpenRGB conectado", Situacao.SemPecas => "Nenhuma luz encontrada", Situacao.SemServidor => "OpenRGB fechado", _ => "Procurando o OpenRGB…" };
            _ponto.Fill = Tokens.Pincel(e.Situacao switch { Situacao.Pronto => Color.FromRgb(0x3F, 0xB9, 0x50), Situacao.SemPecas or Situacao.SemServidor => Color.FromRgb(0xE3, 0x9B, 0x1C), _ => Color.FromRgb(0x8A, 0x8A, 0x8A) });
        }
    }
}
