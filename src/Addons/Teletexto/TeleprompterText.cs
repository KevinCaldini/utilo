using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// O texto do teleprompter e o movimento dele. A linha que se lê fica sempre na mesma altura, perto do alto (embaixo da webcam), e o texto sobe por ela. As linhas são
    /// desenhadas uma vez; andar só muda o deslocamento delas, e o relógio dos quadros só existe enquanto há movimento.
    /// </summary>
    sealed class TeleprompterText : Grid
    {
        /// <summary>Altura de cada linha de texto, em relação à letra.</summary>
        const double Entrelinha = 1.4;
        /// <summary>Quanto leva para chegar à velocidade e para parar (ms): nunca um tranco.</summary>
        const double Arranque = 220, Freada = 380;

        readonly Canvas _palco = new() { ClipToBounds = true };
        readonly StackPanel _pilha = new();
        readonly TranslateTransform _lugar = new();
        readonly ScaleTransform _espelho = new();
        readonly Border _marca;
        readonly double[] _ritmo;
        double[] _topos = Array.Empty<double>();
        double _altura, _pos, _roda, _forca, _velocidade, _letra, _margem;
        bool _anda, _ouvindoQuadros; TimeSpan _antes;

        /// <summary>Chegou ao fim do roteiro.</summary>
        public event Action Terminou;

        public TeleprompterText(Conteudo c, string midia)
        {
            ScriptDocument.ComImagens(this, midia);
            _ritmo = Ritmo.PorLinha(c.Linhas.Select(l => (l.Vel, l.Aberta)).ToList());
            TextOptions.SetTextHintingMode(_pilha, TextHintingMode.Animated); TextOptions.SetTextRenderingMode(_pilha, TextRenderingMode.Grayscale);
            _pilha.RenderTransform = _lugar; RenderTransform = _espelho; RenderTransformOrigin = new Point(.5, .5);
            foreach (var l in c.Linhas) _pilha.Children.Add(Montar(l));
            _palco.Children.Add(_pilha);
            _marca = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = Peca.Cor(Parada) };
            Children.Add(_palco); Children.Add(_marca);
            SizeChanged += (_, __) => Medir();
            _pilha.SizeChanged += (_, __) => Lugares();
        }

        const string Parada = "#8A8A8A";

        static FrameworkElement Montar(Linha l)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Peca.Cor("#FFFFFF") };
            foreach (var p in l.T) t.Inlines.Add(ScriptDocument.Montar(p));
            return l.Cor == null ? t : new Border { Child = t, Background = ScriptDocument.Destaque(l.Cor), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(-6, 0, -6, 0) };
        }

        /// <summary>Letra, margens, velocidade e espelho: tudo muda com ele andando, sem perder a linha em que se está.</summary>
        public void Aplicar(Ajustes a)
        {
            _velocidade = a.Velocidade; _espelho.ScaleX = a.Espelhar ? -1 : 1;
            if (_letra == a.Letra && _margem == a.Margem) return;
            _letra = a.Letra; _margem = a.Margem;
            TextBlock.SetFontSize(_pilha, _letra); TextBlock.SetLineHeight(_pilha, _letra * Entrelinha);
            _marca.Height = _letra * 1.1;
            Medir();
        }

        double Leitura => Math.Max(10, ActualHeight * .22);

        void Medir()
        {
            if (ActualWidth <= 0) return;
            double m = Math.Max(14, ActualWidth * _margem / 100);
            Canvas.SetLeft(_pilha, m); _pilha.Width = Math.Max(40, ActualWidth - 2 * m);
            foreach (FrameworkElement l in _pilha.Children)
                foreach (var i in ((l as TextBlock) ?? (TextBlock)((Border)l).Child).Inlines.OfType<InlineUIContainer>()) ((FrameworkElement)i.Child).MaxWidth = _pilha.Width;
            _marca.Margin = new Thickness(Math.Max(3, m - 12), Leitura + _letra * (Entrelinha - 1.1) / 2, 0, 0);
            Por();
        }

        /// <summary>As linhas mudaram de altura (letra, margem, tamanho da janela): continua no mesmo ponto da mesma linha.</summary>
        void Lugares()
        {
            int i = Atual; double dentro = _topos.Length == 0 ? 0 : (_pos - _topos[i]) / Math.Max(1, Alto(i));
            _topos = new double[_pilha.Children.Count]; double y = 0;
            for (int k = 0; k < _topos.Length; k++) { _topos[k] = y; y += ((FrameworkElement)_pilha.Children[k]).ActualHeight; }
            _altura = y;
            if (_topos.Length > 0) _pos = _topos[i] + dentro * Alto(i);
            Por();
        }

        double Alto(int i) => (i + 1 < _topos.Length ? _topos[i + 1] : _altura) - _topos[i];

        /// <summary>A linha do roteiro que está sendo lida.</summary>
        public int Atual
        {
            get
            {
                if (_topos.Length == 0) return 0;
                int i = Array.BinarySearch(_topos, _pos + _letra * .5);
                return Math.Clamp(i >= 0 ? i : ~i - 1, 0, _topos.Length - 1);
            }
        }

        /// <summary>O último ponto: a última linha do texto na altura da leitura.</summary>
        double Fim => Math.Max(0, _altura - _letra * Entrelinha);
        public bool NoFim => _pos >= Fim - .5;
        public double Pos => _pos;
        /// <summary>Pixels por segundo agora: as linhas por minuto da velocidade padrão, vezes o que a linha lida pede.</summary>
        public double PorSegundo => _ritmo.Length == 0 ? 0 : _velocidade / 60 * _letra * Entrelinha * _ritmo[Atual];

        void Por() { _pos = Math.Clamp(_pos, 0, Fim); _lugar.Y = Leitura - _pos; }

        // ---------------- movimento ----------------

        public void Andar(bool sim)
        {
            if (_anda == sim) return;
            _anda = sim;
            Hover.Fundo(_marca, Peca.Cor(sim ? "#4CC2FF" : Parada));
            Quadros(true);
        }

        public void AoComeco() { _roda = 0; _forca = 0; _pos = 0; Por(); }

        /// <summary>A roda do mouse com ele parado: desliza até lá.</summary>
        public void Rolar(double quanto)
        {
            _roda = Math.Clamp(_pos + _roda + quanto, 0, Fim) - _pos;
            Quadros(true);
        }

        /// <summary>Fechou ou se escondeu: nada continua andando.</summary>
        public void Parar() { _anda = false; _forca = _roda = 0; Quadros(false); }

        void Quadros(bool sim)
        {
            if (sim == _ouvindoQuadros) return;
            _ouvindoQuadros = sim; _antes = TimeSpan.Zero;
            if (sim) CompositionTarget.Rendering += Quadro; else CompositionTarget.Rendering -= Quadro;
        }

        void Quadro(object s, EventArgs e)
        {
            // uma exceção aqui pararia o desenho de todas as janelas do Utilo
            try
            {
                var agora = ((RenderingEventArgs)e).RenderingTime;
                if (_antes == TimeSpan.Zero) { _antes = agora; return; }
                double ms = Math.Min(100, (agora - _antes).TotalMilliseconds);
                if (ms <= 0) return;
                _antes = agora;
                Passo(ms);
            }
            catch (Exception ex) { Falha.Registrar(ex); Parar(); }
        }

        void Passo(double ms)
        {
            _forca = _anda ? Math.Min(1, _forca + ms / Arranque) : Math.Max(0, _forca - ms / Freada);
            double f = _forca * _forca * (3 - 2 * _forca);      // começa e termina devagar
            _pos += PorSegundo * f * ms / 1000;
            if (_roda != 0)
            {
                double d = Math.Abs(_roda) < .5 ? _roda : _roda * (1 - Math.Exp(-ms / 70));
                _pos += d; _roda -= d;
            }
            Por();
            if (_anda && NoFim) { Andar(false); _forca = 0; Terminou?.Invoke(); }
            if (!_anda && _forca == 0 && _roda == 0) Quadros(false);
        }
    }
}
