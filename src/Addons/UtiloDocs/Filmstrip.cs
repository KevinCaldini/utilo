using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// A tira de páginas, só com duas ou mais: setas, "3 / 12" e as miniaturas com os pontinhos do que já foi feito. As miniaturas são feitas uma
    /// de cada vez, pequenas, fora da linha da interface, começando pelas que estão à vista; as que saem de vista nem existem.
    /// </summary>
    sealed class Filmstrip : Border
    {
        const double Lado = 76, Vao = 8, AlturaDaFoto = 64;
        const int Pixels = 220, Guardadas = 160;

        readonly UtiloDocsViewModel _m;
        readonly Canvas _faixa = new() { Height = AlturaDaFoto + 12, HorizontalAlignment = HorizontalAlignment.Left };
        readonly ScrollViewer _rola;
        readonly TextBlock _conta;
        readonly Button _antes, _depois;
        readonly Dictionary<Pagina, Celula> _vivas = new();
        readonly Dictionary<Pagina, BitmapSource> _fotos = new();
        readonly HashSet<Pagina> _velhas = new();
        CancellationTokenSource _fim;
        bool _fazendo;

        public event Action<Pagina> Remover;

        public Filmstrip(UtiloDocsViewModel m)
        {
            _m = m;
            CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Padding = new Thickness(Tokens.Respiro); Visibility = Visibility.Collapsed;
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _antes = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Antes, 12), "Página anterior (seta para a esquerda)", () => _m.Andar(-1));
            _depois = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Depois, 12), "Próxima página (seta para a direita)", () => _m.Andar(1));
            _conta = Kit.Fixos(new TextBlock { FontSize = 12, MinWidth = 52, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var controles = Kit.Fila(_antes, _conta, _depois); controles.Margin = new Thickness(0, 0, 10, 0);
            // a roda anda para os lados: a tira tem um andar só
            _rola = new ScrollViewer { Content = _faixa, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, CanContentScroll = false };
            Kit.Estilo(_rola, "OverlayScroll8");
            _rola.PreviewMouseWheel += (_, e) => { e.Handled = true; Rolar(_para + (e.Delta > 0 ? -1 : 1) * 2 * (Lado + Vao)); };
            _rola.ScrollChanged += (_, __) => Realizar();
            var g = Kit.Colunas("Auto", "*"); g.Children.Add(controles); g.Children.Add(Kit.Em(_rola, 1));
            Child = g;
            _m.FilaMudou += Refazer; _m.TrocouDePagina += Trocou; _m.Mudou += Mudou;
            IsVisibleChanged += (_, __) => { if (IsVisible) Realizar(); };
        }

        // ---------------- fila ----------------

        void Refazer()
        {
            Visibility = Peca.Se(_m.Paginas.Count > 1);
            var ha = _m.Paginas.ToHashSet();
            foreach (var p in _fotos.Keys.Where(p => !ha.Contains(p)).ToList()) _fotos.Remove(p);
            foreach (var (p, c) in _vivas.Where(x => !ha.Contains(x.Key)).ToList()) { _faixa.Children.Remove(c); _vivas.Remove(p); }
            _velhas.RemoveWhere(p => !ha.Contains(p));
            _faixa.Width = Math.Max(0, _m.Paginas.Count * (Lado + Vao) - Vao);
            Trocou(); Realizar();
        }

        void Trocou()
        {
            int i = _m.Indice, n = _m.Paginas.Count;
            _conta.Text = $"{i + 1} / {n}"; _antes.IsEnabled = i > 0; _depois.IsEnabled = i < n - 1;
            foreach (var (p, c) in _vivas) c.Atual = p == _m.Atual;
            if (i >= 0 && n > 1) Dispatcher.BeginInvoke(() => Rolar(i * (Lado + Vao) + Lado / 2 - _rola.ViewportWidth / 2), DispatcherPriority.Loaded);
        }

        void Mudou(Pagina p) { if (p != null && _vivas.TryGetValue(p, out var c)) c.Situar(); if (p != null && p != _m.Atual) { _velhas.Add(p); Fazer(); } }

        /// <summary>A página à vista acabou de ficar pronta: a miniatura sai da mesma imagem, sem abrir o arquivo de novo.</summary>
        public void Pronta(Pagina p, Quadro q)
        {
            var b = q.Niveis[^1];
            _velhas.Remove(p); Guardar(p, b.PixelWidth <= 512 ? b : q.Para(Pixels));
            if (_vivas.TryGetValue(p, out var c)) c.Situar();
        }

        void Guardar(Pagina p, BitmapSource b)
        {
            _fotos[p] = b;
            if (_vivas.TryGetValue(p, out var c)) c.Foto = b;
            // pasta com centenas de fotos: as mais longe da vista saem primeiro
            while (_fotos.Count > Guardadas) _fotos.Remove(_fotos.Keys.Where(x => !_vivas.ContainsKey(x)).DefaultIfEmpty(_fotos.Keys.First()).First());
        }

        // ---------------- rolar ----------------

        double _para;
        static readonly DependencyProperty OndeProperty = DependencyProperty.Register("Onde", typeof(double), typeof(Filmstrip), new PropertyMetadata(0.0, (o, e) => ((Filmstrip)o)._rola.ScrollToHorizontalOffset((double)e.NewValue)));

        void Rolar(double x)
        {
            _para = Math.Clamp(x, 0, Math.Max(0, _faixa.Width - _rola.ViewportWidth));
            BeginAnimation(OndeProperty, new System.Windows.Media.Animation.DoubleAnimation(_rola.HorizontalOffset, _para, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }

        /// <summary>Só as miniaturas à vista (e uma de folga de cada lado) existem.</summary>
        void Realizar()
        {
            if (Visibility != Visibility.Visible || _rola.ViewportWidth <= 0) return;
            int de = Math.Max(0, (int)(_rola.HorizontalOffset / (Lado + Vao)) - 1), ate = Math.Min(_m.Paginas.Count - 1, (int)((_rola.HorizontalOffset + _rola.ViewportWidth) / (Lado + Vao)) + 1);
            var quer = new HashSet<Pagina>();
            for (int i = de; i <= ate; i++)
            {
                var p = _m.Paginas[i]; quer.Add(p);
                if (!_vivas.TryGetValue(p, out var c))
                {
                    c = new Celula(p) { Atual = p == _m.Atual, Foto = _fotos.GetValueOrDefault(p) };
                    c.Ir += () => _m.Ir(p); c.Mover += l => _m.Mover(p, l); c.Tirar += () => Remover?.Invoke(p);
                    _vivas[p] = c; _faixa.Children.Add(c);
                }
                c.Pontas(i > 0, i < _m.Paginas.Count - 1);
                Canvas.SetLeft(c, i * (Lado + Vao));
            }
            foreach (var (p, c) in _vivas.Where(x => !quer.Contains(x.Key)).ToList()) { _faixa.Children.Remove(c); _vivas.Remove(p); }
            Fazer();
        }

        // ---------------- miniaturas ----------------

        async void Fazer()
        {
            if (_fazendo || !IsVisible) return;
            _fazendo = true; var c = _fim ??= new CancellationTokenSource();
            try
            {
                // a página da vez é a do pipeline: abrir o arquivo dela aqui seria trabalho dobrado
                while (!c.IsCancellationRequested && _vivas.Keys.OrderBy(p => Math.Abs(_m.Paginas.ToList().IndexOf(p) - _m.Indice)).FirstOrDefault(p => p != _m.Atual && p.Erro == null && (!_fotos.ContainsKey(p) || _velhas.Contains(p))) is { } p)
                {
                    _velhas.Remove(p);
                    try { var b = await DocumentPipeline.Miniatura(p, Pixels, c.Token); if (!c.IsCancellationRequested) Guardar(p, b); }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { p.Erro = DocumentLoader.Traduzir(ex, p.Arquivo); }
                    if (_vivas.TryGetValue(p, out var v)) v.Situar();
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _fazendo = false; }
            if (c.IsCancellationRequested && _fim == c) { _fim = null; c.Dispose(); }
        }

        /// <summary>A janela sumiu: nenhuma miniatura fica na memória.</summary>
        public void Parar()
        {
            _fim?.Cancel(); _fim = null;
            _fotos.Clear(); _vivas.Clear(); _faixa.Children.Clear();
        }

        /// <summary>De volta à vista.</summary>
        public void Voltar() => Dispatcher.BeginInvoke(Realizar, DispatcherPriority.Loaded);

        // ---------------- uma miniatura ----------------

        sealed class Celula : Grid
        {
            readonly Pagina _p;
            readonly Button _b;
            readonly Image _i = new() { Stretch = Stretch.Uniform };
            readonly TextBlock _erro = Kit.Glifo("\uE7BA", 18);
            readonly StackPanel _pontos = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3), IsHitTestVisible = false };
            readonly Border _botoes;
            readonly Button _esq, _dir;

            public event Action Ir, Tirar;
            public event Action<int> Mover;

            public Celula(Pagina p)
            {
                _p = p; Width = Lado; Height = AlturaDaFoto + 12;
                RenderOptions.SetBitmapScalingMode(_i, BitmapScalingMode.HighQuality);
                Cores.Pintar(_erro, TextBlock.ForegroundProperty, Color.FromRgb(0xF2, 0xC6, 0x61));
                _b = Kit.Botao("Miniatura", new Grid { Children = { _i, _erro } }, null, () => Ir?.Invoke());
                Children.Add(_b); Children.Add(_pontos);
                Button B(string g, double t, string dica, Action faz) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(g, t), dica, faz); b.Width = 20; b.Height = 20; return b; }
                _esq = B(Icone.Antes, 8, "Passar para antes", () => Mover?.Invoke(-1)); _dir = B(Icone.Depois, 8, "Passar para depois", () => Mover?.Invoke(1));
                _botoes = new Border { CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0), Opacity = 0, IsHitTestVisible = false, Child = Kit.Fila(_esq, B(Icone.Fechar, 8, "Tirar da fila", () => Tirar?.Invoke()), _dir) };
                Cores.Pintar(_botoes, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C));
                Children.Add(_botoes);
                MouseEnter += (_, __) => Surgir(true); MouseLeave += (_, __) => Surgir(false);
                Situar();
            }

            void Surgir(bool sim)
            {
                _botoes.IsHitTestVisible = sim;
                _botoes.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(sim ? 1 : 0, Hover.Duracao) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
            }

            public bool Atual { set => _b.Tag = value ? "on" : null; }
            public BitmapSource Foto { set => _i.Source = value; }
            public void Pontas(bool antes, bool depois) { _esq.IsEnabled = antes; _dir.IsEnabled = depois; }

            /// <summary>Um pontinho para cada coisa feita: azul alinhada, verde texto lido, roxo assinada.</summary>
            public void Situar()
            {
                bool lida = _p.Leitura != null || _p.TextoEditado != null, assinada = _p.Selos.Count > 0;
                _pontos.Children.Clear();
                void Ponto(bool sim, Color c) { if (sim) _pontos.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = Tokens.Pincel(c), Margin = new Thickness(1.5, 0, 1.5, 0) }); }
                Ponto(_p.Alinhada, Color.FromRgb(0x2F, 0x9B, 0xFF)); Ponto(lida, Color.FromRgb(0x3F, 0xB9, 0x6B)); Ponto(assinada, Color.FromRgb(0xA5, 0x6B, 0xE8));
                _erro.Visibility = Peca.Se(_p.Erro != null);
                if (_p.Erro != null) _b.ToolTip = Kit.Dica(_p.Nome, _p.Erro); else UtiloDocsTooltips.Situacao(_b, _p.Alinhada, lida, assinada, _p.Nome);
            }
        }
    }
}
