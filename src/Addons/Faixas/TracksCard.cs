using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>O cartão grande: à espera de uma música, separando, ou a linha do tempo com as faixas.</summary>
    sealed class TracksCard : ContentControl
    {
        const double Coluna = 244, AlturaDaRegua = 42, AlturaDaRolagem = 14, Fim = 12;
        readonly Palco _palco = new();
        readonly Button _solta;
        readonly Grid _separando = new(), _mesa = new();
        readonly TextBlock _nome, _etapa, _porCento, _tempo;
        readonly Border _andamento;
        readonly Grid _trilho;
        readonly Grid _colunas = new(), _ondas = new();
        readonly ScrollBar _rolagem;
        readonly Ponteiro _ponteiro;
        readonly List<TrackRow> _linhas = new();
        bool _acertando;
        Musica _m;

        public Vista Vista { get; } = new();
        public TimelineRulerControl Regua { get; }

        public event Action PedirArquivo, Cancelar, Mudou;
        public event Action<Trilha> Baixar;
        /// <summary>Uma faixa foi cortada ou arrastada (verdadeiro: soltou o mouse).</summary>
        public event Action<bool> Editou;

        public TracksCard()
        {
            Kit.Estilo(this, "SoundCard");

            // ---- 1: à espera ----
            var nota = Kit.Glifo("\uE8D6", 34); Cores.Pintar(nota, TextBlock.ForegroundProperty, Tokens.Acento);
            var espera = new StackPanel { Margin = new Thickness(24) };
            espera.Children.Add(nota);
            espera.Children.Add(new TextBlock { Text = "Arraste sua música aqui (MP3, WAV, FLAC, OGG, M4A) ou clique para selecionar", FontSize = 14, Margin = new Thickness(0, 14, 0, 0), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            _solta = Kit.Botao("Soltador", espera, null, () => PedirArquivo?.Invoke()); _solta.Margin = new Thickness(16);

            // ---- 2: separando ----
            _nome = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 520 };
            _porCento = Kit.Fixos(new TextBlock { FontSize = 28, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 10) });
            _andamento = Cores.Pintar(new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }, Border.BackgroundProperty, Tokens.Acento);
            _trilho = new Grid { Width = 420, Height = 4 };
            _trilho.Children.Add(Cores.Pintar(new Border { CornerRadius = new CornerRadius(2) }, Border.BackgroundProperty, Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF))); _trilho.Children.Add(_andamento);
            _etapa = Cores.Pintar(new TextBlock { FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 16) }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
            var cancela = Kit.Botao("Pill", Kit.Meio("Cancelar"), null, () => Cancelar?.Invoke()); cancela.HorizontalAlignment = HorizontalAlignment.Center;
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24) };
            foreach (var x in new UIElement[] { _nome, _porCento, _trilho, _etapa, cancela }) p.Children.Add(x);
            _separando.Children.Add(p);

            // ---- 3: a linha do tempo ----
            _mesa.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Coluna) });
            _mesa.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            _mesa.ColumnDefinitions.Add(new ColumnDefinition());
            _mesa.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Fim) });
            _mesa.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AlturaDaRegua) });
            _mesa.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            _mesa.RowDefinitions.Add(new RowDefinition());
            _mesa.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AlturaDaRolagem) });
            _tempo = Kit.Fixos(new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            Regua = new TimelineRulerControl(Vista);
            _ponteiro = new Ponteiro();
            _rolagem = Kit.Estilo(new ScrollBar { Orientation = Orientation.Horizontal, Focusable = false, VerticalAlignment = VerticalAlignment.Center }, "ThinScrollH");
            _rolagem.Scroll += (_, e) => { if (!_acertando) Vista.Rolar(e.NewValue); Rolou?.Invoke(); };
            var h = Kit.Divisor(); Grid.SetColumnSpan(h, 4);
            var vert = Cores.Pintar(new Border { Width = 1 }, Border.BackgroundProperty, Tokens.Divisor); Grid.SetRowSpan(vert, 4);
            _mesa.Children.Add(_tempo); _mesa.Children.Add(Kit.Em(h, 0, 1)); _mesa.Children.Add(Kit.Em(vert, 1));
            _mesa.Children.Add(Kit.Em(_colunas, 0, 2)); _mesa.Children.Add(Kit.Em(_ondas, 2, 2));
            _mesa.Children.Add(Kit.Em(_ponteiro, 2, 2)); _mesa.Children.Add(Kit.Em(Regua, 2)); _mesa.Children.Add(Kit.Em(_rolagem, 2, 3));
            // Ctrl + roda aproxima. A roda sozinha segue o caminho dela
            foreach (var el in new UIElement[] { _ondas, Regua }) el.PreviewMouseWheel += Roda;
            _ondas.SizeChanged += (_, __) => Medir();
            Vista.Mudou += Acertar;

            Content = _palco;
            _palco.Trocar(_solta, 0);
        }

        /// <summary>A pessoa mexeu na rolagem ou no zoom.</summary>
        public event Action Rolou;

        void Roda(object s, MouseWheelEventArgs e)
        {
            if (_m == null || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) return;
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) Vista.Zoom(Math.Pow(1.25, e.Delta / 120.0), e.GetPosition(_ondas).X);
            else Vista.Rolar(Vista.Inicio - e.Delta / 120.0 * 90 / Vista.Px);
            Rolou?.Invoke();
        }

        void Medir() { if (_m != null) Vista.Medir(_ondas.ActualWidth, _m.Extensao); }

        void Acertar()
        {
            _acertando = true;
            _rolagem.Maximum = Vista.MaiorInicio; _rolagem.ViewportSize = Vista.Visiveis; _rolagem.LargeChange = Vista.Visiveis * 0.9; _rolagem.SmallChange = Vista.Visiveis * 0.1;
            _rolagem.Value = Vista.Inicio;
            _rolagem.Visibility = Vista.Rola ? Visibility.Visible : Visibility.Hidden;
            _acertando = false;
            Apontar(_ponto);
        }

        // ---------------- estados ----------------

        public void Esperar() { Largar(); _palco.Trocar(_solta, _palco.Atual == _solta ? 0 : -1); }

        public void Separando(string nome) { _nome.Text = nome; Andar("", 0); _palco.Trocar(_separando, _palco.Atual == _mesa ? -1 : 1); }

        public void Andar(string etapa, double parte)
        {
            _etapa.Text = etapa; _porCento.Text = Math.Floor(Math.Clamp(parte, 0, 1) * 100) + "%";
            _andamento.Width = _trilho.Width * Math.Clamp(parte, 0, 1);
        }

        /// <summary>Volta para as faixas que já estavam abertas (a separação nova foi cancelada).</summary>
        public void Voltar() { if (_m == null) Esperar(); else _palco.Trocar(_mesa, 1); }

        void Largar()
        {
            foreach (var l in _linhas) l.Onda.Soltar();
            _linhas.Clear(); _colunas.Children.Clear(); _colunas.RowDefinitions.Clear(); _ondas.Children.Clear(); _ondas.RowDefinitions.Clear();
            _m = null;
        }

        public void Abrir(Musica m)
        {
            Largar();
            _m = m;
            double aumento = Math.Clamp(0.95 / Math.Max(0.05, m.Trilhas.Max(t => t.Onda.Maior)), 0.6, 4);
            int i = 0;
            foreach (var t in m.Trilhas)
            {
                var l = new TrackRow(t, Vista); l.Onda.Aumento = aumento;
                _colunas.RowDefinitions.Add(new RowDefinition()); _ondas.RowDefinitions.Add(new RowDefinition());
                if (i > 0) { var a = Kit.Divisor(); a.VerticalAlignment = VerticalAlignment.Top; _colunas.Children.Add(Kit.Em(a, 0, i)); var b = Kit.Divisor(); b.VerticalAlignment = VerticalAlignment.Top; _ondas.Children.Add(Kit.Em(b, 0, i)); }
                _colunas.Children.Add(Kit.Em(l.Coluna, 0, i)); _ondas.Children.Add(Kit.Em(l.Onda, 0, i));
                l.Escolheu += () => Escolher(l);
                l.Baixar += () => Baixar?.Invoke(t);
                l.Mudou += () => { Soando(); Mudou?.Invoke(); };
                l.Onda.Editou += fim => { if (fim) Medir(); Editou?.Invoke(fim); };
                _linhas.Add(l); i++;
            }
            Soando();
            _palco.Trocar(_mesa, 1);
            Medir(); Vista.Inteira();
        }

        void Escolher(TrackRow qual) { foreach (var l in _linhas) l.Escolher(l == qual); }
        void Soando() { foreach (var l in _linhas) l.Onda.Ouve = _m.Ouve(l.T); }

        /// <summary>Os números das faixas mudaram por fora (Reset).</summary>
        public void Atualizar() { foreach (var l in _linhas) { l.Atualizar(); l.Onda.Refazer(); } if (_m != null) Soando(); Medir(); }

        /// <summary>Esc: larga um arrasto no meio.</summary>
        public bool Desistir() => _linhas.Any(l => l.Onda.Desistir());

        // ---------------- ponteiro ----------------

        long _ponto;
        public void Apontar(long quadro)
        {
            _ponto = quadro;
            double x = Vista.X(quadro);
            _ponteiro.Por(x); Regua.Apontar(x);
            var t = Tempo.Texto(quadro);
            if (_tempo.Text != t) _tempo.Text = t;
        }

        public void Trecho(long a, long b) { Regua.A = a; Regua.B = b; Regua.InvalidateVisual(); }

        public void Repintar() { foreach (var l in _linhas) l.Repintar(); Regua.Repintar(); _ponteiro.Repintar(); }

        /// <summary>O risco do ponteiro por cima das ondas: um elemento só, movido, sem redesenhar nada embaixo. Não pega o mouse.</summary>
        sealed class Ponteiro : Grid
        {
            readonly System.Windows.Shapes.Rectangle _r = new() { Width = 1.5, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = new TranslateTransform() };
            public Ponteiro() { IsHitTestVisible = false; ClipToBounds = true; Children.Add(_r); Repintar(); }
            public void Repintar() => _r.Fill = Tokens.Pincel(Paleta.Ponteiro);
            public void Por(double x) => ((TranslateTransform)_r.RenderTransform).X = x - 0.75;
        }
    }
}
