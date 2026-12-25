using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// O projeto na tela, com zoom e arraste. Quem desenha é o mesmo motor da exportação, fora da linha da interface e só no pedaço à vista: um
    /// quadro rápido enquanto a pessoa mexe e o definitivo quando ela para. 100% é um pixel do projeto em um pixel do monitor.
    /// </summary>
    sealed class PhotoCanvas : Border
    {
        const double Margem = 28, EmBaixo = 54; const double Menor = 0.02, Maior = 32;
        readonly UtiloFotosViewModel _m; readonly Pintura _tela; readonly TextBlock _porcento; readonly Border _pilula, _selos; readonly Button _vazio; readonly System.Windows.Controls.Primitives.ToggleButton _comparar;
        readonly DispatcherTimer _assenta = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(110) }, _segura = new() { Interval = TimeSpan.FromMilliseconds(260) };
        readonly Stopwatch _relogio = new(); double _s = 1, _x, _y, _paraS = 1, _antes; (double X, double Y, Point P)? _ancora; bool _anda, _ajustado = true, _parado;

        public CanvasEditor Editor { get; }
        public event Action PedirArquivo, Automatico;
        public event Action<string> Problema;
        /// <summary>O quadro definitivo chegou: hora das miniaturas e do histograma.</summary>
        public event Action Assentou;

        public PhotoCanvas(UtiloFotosViewModel m)
        {
            _m = m; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Focusable = true; FocusVisualStyle = null; Cores.Pintar(this, BackgroundProperty, Color.FromArgb(0x40, 0, 0, 1)); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _tela = new Pintura(this); Editor = new CanvasEditor(m, this);

            _porcento = Kit.Fixos(new TextBlock { FontSize = 12, Width = 46, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            Button B(string g, string dica, Action faz, double tam = 12) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(g, tam), dica, faz); b.Width = b.Height = 28; return b; }
            Button T(string t, string dica, Action faz) { var b = Peca.Botao("PilulaCurta", t, dica, faz); b.Height = 26; b.Margin = new Thickness(2, 0, 2, 0); return b; }
            _comparar = Dicas.Comparar(Kit.Chave("ChaveIcone", Desenhos.Comparar(), null, _ => { })); _comparar.Width = _comparar.Height = 28; Comparador();
            var varinha = Dicas.Automatico(B(null, null, () => Automatico?.Invoke())); varinha.Content = Desenhos.Varinha();
            var esquerda = B("\uE7AD", "Girar 90° para a esquerda", () => Virar(-1), 13); ((TextBlock)esquerda.Content).RenderTransformOrigin = new Point(0.5, 0.5); ((TextBlock)esquerda.Content).RenderTransform = new ScaleTransform(-1, 1);
            _pilula = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(4, 3, 4, 3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed,
                Child = Kit.Fila(_comparar, Risco(), T("Ajustar", "Mostrar o projeto inteiro (Ctrl+0)", () => Ajustar()), T("100%", "Tamanho real: um pixel da foto em um do monitor (Ctrl+1)", () => Zoom(Cem)), B("\uE738", "Afastar (Ctrl+roda do mouse)", () => Aproximar(1 / 1.25), 11), _porcento, B(Icone.Mais, "Aproximar (Ctrl+roda do mouse)", () => Aproximar(1.25), 11), Risco(),
                    esquerda, B("\uE7AD", "Girar 90° para a direita", () => Virar(1), 13), Risco(), varinha) };
            Cores.Pintar(_pilula, BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(_pilula, BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

            _selos = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Margin = new Thickness(10), VerticalAlignment = VerticalAlignment.Top, Child = new Grid { Children = { Selo("Antes", HorizontalAlignment.Left), Selo("Depois", HorizontalAlignment.Right) } } };
            var icone = Cores.Pintar(Kit.Glifo("\uEB9F", 44), TextBlock.ForegroundProperty, Tokens.Acento); icone.Margin = new Thickness(0, 0, 0, 16);
            var frase = new TextBlock { Text = "Arraste uma ou mais fotos aqui\nou clique para abrir", FontSize = 15, TextAlignment = TextAlignment.Center, LineHeight = 22 };
            var abre = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = new TextBlock { Text = "Abrir foto", FontSize = 12.5, FontWeight = FontWeights.SemiBold } };
            Cores.Pintar(abre, BackgroundProperty, Tokens.Acento); Cores.Pintar((TextBlock)abre.Child, TextBlock.ForegroundProperty, Color.FromRgb(0, 0, 0));
            _vazio = Kit.Botao("ZonaDeSoltar", new StackPanel { Children = { icone, frase, abre } }, null, () => PedirArquivo?.Invoke()); _vazio.Margin = new Thickness(Tokens.Respiro);

            Child = new Grid { ClipToBounds = true, Children = { _tela, Editor, _selos, _pilula, _vazio } };
            SmoothWheel.SetOwnWheel(this, true); _assenta.Tick += (_, __) => { _assenta.Stop(); Pedir(true); };
            SizeChanged += (_, __) => { if (_ajustado) Ajustar(false); else Situar(); }; IsVisibleChanged += (_, __) => { if (!IsVisible) Parado(); };
            _m.Mudou += a => { bool abriu = a.Tela.W <= 0 && _m.Aberto; if (abriu || !_m.Aberto) _tela.Esquecer(); Mostras(); if (abriu || a.Tela != _m.Atual.Tela && _ajustado) Ajustar(false); else Situar(); };
            _m.Escolheu += () => { if (_m.Mao == Mao.Recortar && _comparar.IsChecked == true) { _comparar.IsChecked = false; } Mostras(); Situar(); };
            Mostras();
        }

        static Border Risco() => Cores.Pintar(new Border { Width = 1, Height = 16, Margin = new Thickness(5, 0, 5, 0) }, BackgroundProperty, Tokens.Divisor);
        static Border Selo(string t, HorizontalAlignment onde) { var b = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 3, 9, 4), HorizontalAlignment = onde, Background = Tokens.Pincel(Color.FromArgb(0xB8, 0x20, 0x20, 0x20)), Child = new TextBlock { Text = t, FontSize = 11.5, Foreground = Brushes.White } }; return b; }
        void Mostras() { bool ha = _m.Aberto; _vazio.Visibility = Peca.Se(!ha); _pilula.Visibility = Peca.Se(ha); _selos.Visibility = Peca.Se(ha && (Dividida || _espiando)); ((Grid)_selos.Child).Children[1].Visibility = Peca.Se(!_espiando); }
        void Virar(int para) { if (_m.Camada == null && _m.Atual.Camadas.Count == 1) _m.Escolher(_m.Atual.Camadas[0].Id); if (_m.Camada == null) Problema?.Invoke("Escolha a moldura que vai girar."); else if (_m.Camada.Presa) Problema?.Invoke("Esta moldura está travada. Destrave para girar."); else _m.Virar(para); }
        public void Soltando(bool sim) { _vazio.Tag = sim ? "soltar" : null; }

        // ------------------------------------------------ antes e depois ------------------------------------------------

        bool _espiando; double _corte = 0.5;
        public bool Dividida => _comparar.IsChecked == true && _m.Mao != Mao.Recortar;
        /// <summary>Clique: liga e desliga a tela dividida. Segurar: a foto original inteira, até soltar.</summary>
        void Comparador()
        {
            _segura.Tick += (_, __) => { _segura.Stop(); Espiar(true); };
            _comparar.PreviewMouseLeftButtonDown += (_, __) => _segura.Start();
            _comparar.PreviewMouseLeftButtonUp += (_, e) => { _segura.Stop(); if (!_espiando) return; Espiar(false); e.Handled = true; _comparar.ReleaseMouseCapture(); };
            _comparar.LostMouseCapture += (_, __) => { _segura.Stop(); if (_espiando) Espiar(false); }; _comparar.Click += (_, __) => { _corte = 0.5; Mostras(); Situar(); };
        }
        /// <summary>Divide a tela agora: o original de um lado e o que acabou de ser feito do outro.</summary>
        public void Comparar() { if (_m.Mao == Mao.Recortar) return; _comparar.IsChecked = true; _corte = 0.5; Mostras(); Situar(); }
        void Espiar(bool sim) { _espiando = sim; Mostras(); Situar(); }
        /// <summary>O x da linha que divide a tela, ou nulo.</summary>
        public double? Linha => Dividida && !_espiando && _m.Aberto ? NaTela(_m.Atual.Tela) is var r ? Math.Clamp(r.X, 0, Vw) + _corte * (Math.Clamp(r.Right, 0, Vw) - Math.Clamp(r.X, 0, Vw)) : null : null;
        public void MoverLinha(double x) { var r = NaTela(_m.Atual.Tela); double a = Math.Clamp(r.X, 0, Vw), b = Math.Clamp(r.Right, 0, Vw); _corte = b - a < 1 ? 0.5 : Math.Clamp((x - a) / (b - a), 0, 1); _tela.InvalidateVisual(); Editor.InvalidateVisual(); }

        // ------------------------------------------------ medidas ------------------------------------------------

        double Vw => Math.Max(1, _tela.ActualWidth); double Vh => Math.Max(1, _tela.ActualHeight);
        double Densidade() => PresentationSource.FromVisual(this) == null ? 1 : Math.Max(0.5, (PointToScreen(new Point(1000, 0)) - PointToScreen(new Point(0, 0))).X / 1000);
        double Cem => 1 / Densidade();
        public double Escala => _s;
        public Point NaTela(Ponto p) => new((p.X - _x) * _s, (p.Y - _y) * _s);
        public Rect NaTela(Caixa c) => new((c.X - _x) * _s, (c.Y - _y) * _s, c.W * _s, c.H * _s);
        public Ponto NoProjeto(Point p) => new(p.X / _s + _x, p.Y / _s + _y);
        Caixa Area() => _m.SemRecorte() is { } c ? c.Contorno() : _m.Atual.Tela;

        // ------------------------------------------------ andar ------------------------------------------------

        public void Rolar(double dx, double dy) { if (!_m.Aberto) return; _ancora = null; _paraS = _s; _ajustado = false; _x += dx / _s; _y += dy / _s; Prender(); Situar(); }
        /// <summary>Sempre sobra um pedaço do projeto à vista.</summary>
        void Prender() { var t = Area(); double f = 80 / _s; _x = Math.Clamp(_x, t.X - Vw / _s + f, t.Direita - f); _y = Math.Clamp(_y, t.Y - Vh / _s + f, t.Embaixo - f); }
        public void Zoom(double s, Point? onde = null) { if (!_m.Aberto) return; _ajustado = false; _paraS = Math.Clamp(s, Menor * Cem, Maior * Cem); var p = onde ?? new Point(Vw / 2, Vh / 2); var w = NoProjeto(p); _ancora = (w.X, w.Y, p); Animar(); }
        /// <summary>Um pixel da foto em um do monitor.</summary>
        public void Cheio() => Zoom(Cem);
        public void Aproximar(double k) => Zoom((_ancora == null ? _s : _paraS) * k);
        public void Ajustar(bool suave = true)
        {
            if (!_m.Aberto || Vw < 40) return; var t = Area(); double s = Math.Clamp(Math.Min((Vw - 2 * Margem) / t.W, (Vh - Margem - EmBaixo - 8) / t.H), Menor * Cem, Maior * Cem);
            _paraS = s; _ancora = (t.X + t.W / 2, t.Y + t.H / 2, new Point(Vw / 2, (Vh + Margem - EmBaixo) / 2)); if (suave && IsVisible) Animar(); else { _s = s; Ancorar(); _ancora = null; Situar(); } _ajustado = true;
        }
        void Ancorar() { if (_ancora is not { } a) return; _x = a.X - a.P.X / _s; _y = a.Y - a.P.Y / _s; if (!_ajustado) Prender(); }
        void Animar() { if (_anda) return; _anda = true; _relogio.Restart(); _antes = 0; CompositionTarget.Rendering += Quadro; }
        void Parado() { if (!_anda) return; _anda = false; CompositionTarget.Rendering -= Quadro; }
        void Quadro(object o, EventArgs e)
        {
            // uma exceção daqui pararia o desenho do Utilo inteiro
            try
            {
                double agora = _relogio.Elapsed.TotalMilliseconds, dt = Math.Clamp(agora - _antes, 1, 50); _antes = agora; if (_ancora == null) { Parado(); return; }
                _s *= Math.Pow(_paraS / _s, 1 - Math.Exp(-dt / 60)); bool fim = Math.Abs(_s / _paraS - 1) < 0.0015; if (fim) _s = _paraS; Ancorar(); if (fim) { _ancora = null; Parado(); }
                Situar();
            }
            catch (Exception ex) { Falha.Registrar(ex); Parado(); }
        }

        // ------------------------------------------------ desenhar ------------------------------------------------

        /// <summary>Algo mudou: a imagem que há acompanha a vista já, e uma nova é pedida.</summary>
        void Situar()
        {
            if (!_m.Aberto) { _tela.InvalidateVisual(); Editor.InvalidateVisual(); return; }
            // no pixel exato: a 100% cada pixel da foto cai em um do monitor
            if (!_anda) { double k = _s * Densidade(); _x = Math.Round(_x * k) / k; _y = Math.Round(_y * k) / k; }
            _porcento.Text = Math.Round(_s / Cem * 100) + "%"; _tela.InvalidateVisual(); Editor.InvalidateVisual(); Pedir(false); _assenta.Stop(); _assenta.Start();
        }

        sealed record Pedaco(BitmapSource Imagem, Caixa Lugar, Composicao De, double Escala, bool Fino);
        Pedaco _depois, _original, _inteira; bool _trabalhando, _fino, _outra; int _reduz = 2; CancellationTokenSource _corta;

        /// <summary>Um pedido por vez; os que chegam no meio viram um só, com o que houver de mais novo.</summary>
        async void Pedir(bool fino)
        {
            if (_parado || !_m.Aberto || !IsVisible) return; _outra = true; _fino = fino; if (_trabalhando) { if (!fino) _corta?.Cancel(); return; }
            _trabalhando = true;
            try
            {
                while (_outra && !_parado && _m.Aberto)
                {
                    _outra = false; bool f = _fino; var c = _corta = new CancellationTokenSource();
                    try { await Desenhar(f, f ? c.Token : default); } catch (OperationCanceledException) { } finally { _corta = null; c.Dispose(); }
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); Problema?.Invoke(ex is ErroDeFoto or OutOfMemoryException ? (ex as ErroDeFoto)?.Message ?? "Falta memória para mostrar este projeto. Feche outros programas." : "Não deu para desenhar o projeto. O motivo ficou no registro do Utilo."); }
            finally { _trabalhando = false; }
        }

        readonly CacheDeCamadas _cache = new();
        async Task Desenhar(bool fino, CancellationToken t)
        {
            var comp = _m.Atual; var area = comp.Tela; string mascara = _m.MascaraId != null && Editor.MostrarMascara ? _m.MascaraId : null; if (_m.SemRecorte() is { } r) { area = r.Contorno(); comp = comp with { Tela = area, Camadas = new(r) }; }
            double d = Densidade(), k = _s * d / (fino ? 1 : _reduz); var v = new Rect(_x, _y, Vw / _s, Vh / _s); v.Intersect(new Rect(area.X, area.Y, area.W, area.H)); if (v.IsEmpty) return;
            // a borda do pedaço cai num pixel inteiro do monitor
            double x0 = _x + Math.Floor((v.X - _x) * k + 1e-6) / k, y0 = _y + Math.Floor((v.Y - _y) * k + 1e-6) / k; int w = Math.Max(1, (int)Math.Ceiling((v.Right - x0) * k - 1e-6)), h = Math.Max(1, (int)Math.Ceiling((v.Bottom - y0) * k - 1e-6)); if ((long)w * h > 40_000_000) return;
            var vista = new Vista(x0, y0, k); var lugar = new Caixa(x0, y0, w / k, h / k); bool antes = (Dividida || _espiando) && _m.Rascunho == null; var original = antes ? comp.SemEdicoes() : null;
            if (_depois is not { } p || p.Lugar != lugar || p.Fino != fino || p.Escala != k || !ReferenceEquals(p.De, comp) || mascara != _mascaraFeita)
            {
                var tempo = Stopwatch.StartNew(); var b = await Task.Run(() => Imagem(Compositor.Compor(comp, vista, w, h, fino, _m.Apoio, t, _cache, mascara), w, h), t); if (_parado) return;
                // o rápido procura o menor bloco que ainda anda a uns 50 quadros por segundo
                if (!fino) { double ms = tempo.Elapsed.TotalMilliseconds; if (ms > 26 && _reduz < 4) _reduz++; else if (ms < 5 && _reduz > 1) _reduz--; }
                _depois = new(b, lugar, comp, k, fino); _mascaraFeita = mascara; _tela.InvalidateVisual();
            }
            if (antes && (_original is not { } q || q.Lugar != lugar || q.Escala != k || !q.De.Equals(original))) { var b = await Task.Run(() => Imagem(Compositor.Compor(original, vista, w, h, fino, _m.Apoio, t), w, h), t); if (_parado) return; _original = new(b, lugar, original, k, fino); _tela.InvalidateVisual(); }
            if (!fino) return;
            // uma pequena do projeto inteiro, para o que entra na vista enquanto ela anda
            if (_inteira == null || !ReferenceEquals(_inteira.De, comp))
            {
                double e = Math.Min(1, 640 / Math.Max(area.W, area.H)); int iw = Math.Max(1, (int)(area.W * e)), ih = Math.Max(1, (int)(area.H * e)); var b = await Task.Run(() => Imagem(Compositor.Compor(comp, new Vista(area.X, area.Y, e), iw, ih, false, _m.Apoio, t), iw, ih), t);
                if (_parado) return; _inteira = new(b, new(area.X, area.Y, iw / e, ih / e), comp, e, true); _tela.InvalidateVisual();
            }
            Assentou?.Invoke();
        }
        string _mascaraFeita;

        public static BitmapSource Imagem(System.Numerics.Vector4[] p, int w, int h) { var v = new byte[w * h * 4]; Compositor.ParaTela(p, w, h, v); var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, v, w * 4); b.Freeze(); return b; }

        /// <summary>O xadrez, a imagem do pedaço à vista e, na tela dividida, a original por cima da metade da esquerda.</summary>
        sealed class Pintura : FrameworkElement
        {
            readonly PhotoCanvas _d; public Pintura(PhotoCanvas d) { _d = d; ClipToBounds = true; }
            public void Esquecer(bool tudo = true) { _d._depois = _d._original = null; if (tudo) _d._inteira = null; _d._cache.Limpar(); InvalidateVisual(); }
            protected override void OnRender(DrawingContext g)
            {
                if (!_d._m.Aberto) return; var r = _d.NaTela(_d.Area()); var visivel = Rect.Intersect(r, new Rect(RenderSize)); if (visivel.IsEmpty) return;
                g.PushClip(new RectangleGeometry(visivel)); g.DrawRectangle(Xadrez.Pincel, null, visivel); bool recorta = _d._m.Rascunho != null;
                bool so = _d._espiando && !recorta; if (!so) { if (_d._depois is not { } q || !Cobre(q)) Uma(g, _d._inteira); Uma(g, _d._depois); }
                if (so) Uma(g, _d._original); else if (_d.Linha is { } x && !recorta) { var e = Rect.Intersect(visivel, new Rect(0, 0, Math.Max(0, x), ActualHeight)); if (!e.IsEmpty) { g.PushClip(new RectangleGeometry(e)); g.DrawRectangle(Xadrez.Pincel, null, e); Uma(g, _d._original); g.Pop(); } }
                g.Pop();
            }
            bool Cobre(Pedaco p) { var t = Rect.Intersect(_d.NaTela(_d.Area()), new Rect(RenderSize)); var q = _d.NaTela(p.Lugar); q.Inflate(1, 1); return q.Contains(t); }
            void Uma(DrawingContext g, Pedaco p)
            {
                if (p == null) return;
                // de perto, os pixels aparecem; de longe, lisa
                double k = _d._s * _d.Densidade(); RenderOptions.SetBitmapScalingMode(this, Math.Abs(p.Escala - k) < 1e-9 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear); g.DrawImage(p.Imagem, _d.NaTela(p.Lugar));
            }
        }

        // ------------------------------------------------ ciclo de vida ------------------------------------------------

        /// <summary>Há o que ver: nenhum projeto aberto, ou a imagem dele já desenhada, nem que seja a pequena.</summary>
        public bool Pronto => !_m.Aberto || _depois != null || _inteira != null;
        /// <summary>
        /// A janela sumiu: nada continua rodando e as imagens saem da memória. Fica só a pequena (1 MB): ao voltar, a foto está lá desde o
        /// primeiro quadro, e a definitiva entra por cima.
        /// </summary>
        public void Parar() { _parado = true; Parado(); _assenta.Stop(); _segura.Stop(); _espiando = false; _corta?.Cancel(); Editor.Desistir(); _tela.Esquecer(false); }
        public void Voltar() { _parado = false; if (!_m.Aberto) return; if (_ajustado) Ajustar(false); else Situar(); }
        public void Repintar() { _tela.InvalidateVisual(); Editor.InvalidateVisual(); }
        public void Atualizar() => Situar();

        // ------------------------------------------------ mouse ------------------------------------------------

        bool _espaco; Point? _arrasta;
        public bool ComEspaco => _espaco;
        public void Espaco(bool sim) { if (_espaco == sim) return; _espaco = sim; if (!sim && _arrasta != null && Mouse.MiddleButton != MouseButtonState.Pressed) SoltarMao(); Editor.Ponteiro(); }
        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e); if (!_m.Aberto) return; e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) Zoom((_ancora == null ? _s : _paraS) * Math.Pow(1.2, e.Delta / 120.0), e.GetPosition(_tela)); else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Rolar(-e.Delta * 0.8, 0); else Rolar(0, -e.Delta * 0.8);
        }
        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e); if (!_m.Aberto || _pilula.IsMouseOver) return; if (e.ChangedButton != MouseButton.Middle && !(e.ChangedButton == MouseButton.Left && _espaco)) return; e.Handled = true; Agarrar(e);
        }
        /// <summary>Daqui até soltar, o mouse arrasta a vista e não o que está nela.</summary>
        public void Agarrar(MouseEventArgs e) { _arrasta = e.GetPosition(this); CaptureMouse(); Cursor = Cursors.ScrollAll; }
        protected override void OnPreviewMouseMove(MouseEventArgs e) { base.OnPreviewMouseMove(e); if (_arrasta is not { } de) return; var p = e.GetPosition(this); _arrasta = p; e.Handled = true; Rolar(de.X - p.X, de.Y - p.Y); }
        protected override void OnPreviewMouseUp(MouseButtonEventArgs e) { base.OnPreviewMouseUp(e); if (_arrasta != null) { e.Handled = true; SoltarMao(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (_arrasta != null && Mouse.Captured != this) { _arrasta = null; Cursor = null; } }
        void SoltarMao() { _arrasta = null; Cursor = null; ReleaseMouseCapture(); }
    }

    /// <summary>O quadriculado de trás do que é transparente, no tom do tema.</summary>
    static class Xadrez
    {
        static Brush _p; static bool _claro;
        public static Brush Pincel { get { if (_p == null || _claro != Cores.Claro) { _claro = Cores.Claro; _p = Fazer(); } return _p; } }
        static Brush Fazer()
        {
            Color a = Cores.Claro ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x3A, 0x3A, 0x3A), b = Cores.Claro ? Color.FromRgb(0xE4, 0xE4, 0xE4) : Color.FromRgb(0x2C, 0x2C, 0x2C);
            var g = new DrawingGroup { Children = { new GeometryDrawing(Tokens.Pincel(a), null, new RectangleGeometry(new Rect(0, 0, 16, 16))), new GeometryDrawing(Tokens.Pincel(b), null, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 8, 8)), new RectangleGeometry(new Rect(8, 8, 8, 8)) } }) } };
            var p = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute }; p.Freeze(); return p;
        }
    }
}
