using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Editor de mãos do vídeo tutorial: as mesmas notas caindo do vídeo, sem a partitura, em que se pinta com o mouse quem toca cada uma. Laranja é a
    /// esquerda e azul, a direita. Os quadros saem do <see cref="LessonRenderer"/>, numa linha de fundo; a interface só os mostra. Nada é guardado
    /// antes de Aplicar e voltar.
    /// </summary>
    sealed class HandEditor : Border
    {
        enum Pincel { Esquerda, Direita, Alternar }
        const double Aparece = 1.6;      // quanto antes da primeira nota a tela começa, em segundos
        const int L = LessonRenderer.Largura, A = LessonRenderer.Altura;

        readonly UtiloSynthView _v; readonly string _arquivo; readonly LessonRenderer _r; readonly Licao _l; readonly Action<bool> _acabou;
        readonly bool[] _maos, _antes;
        readonly WriteableBitmap _tela = new(L, A, 96, 96, PixelFormats.Bgr32, null); readonly uint[] _px = new uint[L * A];
        readonly Border _quadro = new() { CornerRadius = Tokens.Raio, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Pen };
        readonly Grid _lugar; readonly Border _pinceis; readonly Button _tocar, _desfazer, _restaurar, _voltar, _aplicar; readonly TextBlock _tempo, _conta;
        readonly BarraDeTempo _barra = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Card.Assunto, 0, Card.Assunto, 0) };
        Pincel _com = Pincel.Esquerda;

        /// <param name="acabou">Saiu. Verdadeiro: as mãos novas estão guardadas.</param>
        public HandEditor(UtiloSynthView v, string arquivo, string nome, LessonRenderer r, Licao l, Action<bool> acabou)
        {
            _v = v; _arquivo = arquivo; _r = r; _l = l; _acabou = acabou; _maos = l.Notas.Select(n => n.Direita).ToArray(); _antes = (bool[])_maos.Clone();
            _s = l.Comeco - Aparece;
            CornerRadius = new CornerRadius(0, 0, 8, 8); Focusable = true; FocusVisualStyle = null; Padding = new Thickness(Tokens.Respiro);
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida);

            _desfazer = Kit.Botao("BotaoIcone", Kit.Glifo("\uE7A7", 14), "Desfazer (Ctrl+Z)", Desfazer);
            _restaurar = Peca.Botao("BotaoLargo", "Restaurar automático", "Volta todas as notas para a mão que o Utilo escolheu", Restaurar);
            _voltar = Peca.Botao("BotaoLargo", "Voltar", null, () => Fechar(false)); _aplicar = Peca.Botao("BotaoPrincipal", "Aplicar e voltar", "Guarda as mãos desta música e volta para o vídeo", Aplicar);
            foreach (var b in new[] { _restaurar, _voltar, _aplicar }) { b.Height = 32; b.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); }
            var nomeDela = Peca.Fraco(nome); nomeDela.VerticalAlignment = VerticalAlignment.Center; nomeDela.TextWrapping = TextWrapping.NoWrap; nomeDela.TextTrimming = TextTrimming.CharacterEllipsis; nomeDela.Margin = new Thickness(10, 1, 0, 0);
            var topo = Kit.Colunas("Auto", "*", "Auto"); topo.MinHeight = 32; topo.Margin = new Thickness(8, 0, 0, Tokens.Respiro);
            topo.Children.Add(Kit.Fila(new TextBlock { Text = "Editar mãos", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                Card.Info("Editar mãos", "Escolha uma mão e clique nas notas, ou passe o mouse apertado por cima delas. O botão direito troca a mão de uma nota só. Espaço toca e pausa, e as setas andam um segundo.")));
            topo.Children.Add(Kit.Em(nomeDela, 1)); topo.Children.Add(Kit.Em(Kit.Fila(_desfazer, _restaurar, _voltar, _aplicar), 2));

            RenderOptions.SetBitmapScalingMode(_quadro, BitmapScalingMode.Linear);
            _quadro.Background = new ImageBrush(_tela) { Stretch = Stretch.Fill };
            _lugar = new Grid { Children = { _quadro } };
            _lugar.SizeChanged += (_, _) => { double l = Math.Min(_lugar.ActualWidth, _lugar.ActualHeight * L / A); _quadro.Width = Math.Floor(l); _quadro.Height = Math.Floor(l * A / L); };

            _pinceis = Peca.Partes<Pincel>("Mao", 3, p => { _com = p; Marcar(); }, (Pincel.Esquerda, "Mão esquerda", null), (Pincel.Direita, "Mão direita", null),
                (Pincel.Alternar, "Alternar", b => Kit.Dica(b, "Alternar", "Cada nota em que você clica troca de mão.")));
            _pinceis.Width = 360;
            foreach (RadioButton b in ((Panel)_pinceis.Child).Children)
                if ((Pincel)b.Tag != Pincel.Alternar) b.Content = Kit.Fila(new Ellipse { Width = 10, Height = 10, StrokeThickness = 1, Stroke = ThemeKit.Fixa(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0))), Fill = ThemeKit.Fixa(new SolidColorBrush(LessonRenderer.CorDa((Pincel)b.Tag == Pincel.Direita))), Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center }, Kit.Meio((string)b.Content));
            _tocar = Kit.Botao("BotaoLargo", Kit.Glifo(Icone.Tocar, 14), null, () => Tocar(!_tocando)); _tocar.Width = _tocar.Height = 32; _tocar.Margin = new Thickness(Card.Assunto, 0, 0, 0);
            _tempo = Kit.Fixos(Peca.Fraco()); _tempo.VerticalAlignment = VerticalAlignment.Center; _conta = Kit.Fixos(Peca.Fraco()); _conta.VerticalAlignment = VerticalAlignment.Center; _conta.Margin = new Thickness(Card.Assunto, 0, 0, 0);
            _barra.Passou += x => { _arrastando = true; Ir(x + _r.Zero, false); }; _barra.Ir += x => { _arrastando = false; Ir(x + _r.Zero, true); };
            var pe = Kit.Colunas("Auto", "Auto", "*", "Auto", "Auto"); pe.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            pe.Children.Add(_pinceis); pe.Children.Add(Kit.Em(_tocar, 1)); pe.Children.Add(Kit.Em(_barra, 2)); pe.Children.Add(Kit.Em(_tempo, 3)); pe.Children.Add(Kit.Em(_conta, 4));

            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(topo); g.Children.Add(Kit.Em(_lugar, 0, 1)); g.Children.Add(Kit.Em(pe, 0, 2));
            Child = g;
            _quadro.MouseLeftButtonDown += Apertou; _quadro.MouseMove += Mexeu; _quadro.MouseLeftButtonUp += (_, _) => _quadro.ReleaseMouseCapture(); _quadro.LostMouseCapture += (_, _) => Soltou();
            _quadro.MouseRightButtonDown += (_, e) => { e.Handled = true; if (_traco != null) return; int b = Embaixo(e.GetPosition(_quadro)); if (b < 0) return; _traco = new(); Pintar(b, !_r.DaDireita(b)); Soltou(); };
            _quadro.MouseLeave += (_, _) => { if (_sob >= 0) { _sob = -1; Sujar(); } };
            Loaded += (_, _) => { Focus(); Sujar(); };
            Unloaded += (_, _) => Parar();
            Kit.FecharDicas(this);
            Marcar(); Conferir();
        }

        void Marcar() => Peca.Marcar(_pinceis, _com);

        // ---------------- pintar ----------------

        readonly List<List<(int Bloco, bool Antes)>> _feitos = new(); List<(int Bloco, bool Antes)> _traco; readonly HashSet<int> _passou = new();
        Point _onde; int _sob = -1;

        Point NoVideo(Point p) => new(p.X * L / Math.Max(1, _quadro.ActualWidth), p.Y * A / Math.Max(1, _quadro.ActualHeight));
        int Embaixo(Point p) { var v = NoVideo(p); return _r.Achar(Quadro, v.X, v.Y); }

        void Apertou(object o, MouseButtonEventArgs e)
        {
            e.Handled = true; Focus(); _traco = new(); _passou.Clear(); _onde = e.GetPosition(_quadro);
            if (!_quadro.CaptureMouse()) { _traco = null; return; }
            Passar(_onde);
        }

        void Mexeu(object o, MouseEventArgs e)
        {
            var p = e.GetPosition(_quadro);
            if (_traco != null)
            {
                // o mouse pula vários pontos entre um aviso e outro: o caminho inteiro é pintado
                var d = p - _onde; int n = Math.Max(1, (int)(d.Length / 4));
                for (int i = 1; i <= n; i++) Passar(_onde + d * i / n);
            }
            _onde = p; Apontar();
        }

        void Apontar() { int b = _quadro.IsMouseOver ? Embaixo(_onde) : -1; if (b != _sob) { _sob = b; Sujar(); } }

        void Passar(Point p)
        {
            int b = Embaixo(p); if (b < 0) return;
            if (_com == Pincel.Alternar) { if (_passou.Add(b)) Pintar(b, !_r.DaDireita(b)); } else Pintar(b, _com == Pincel.Direita);
        }

        void Pintar(int bloco, bool direita)
        {
            bool era = _r.DaDireita(bloco); if (era == direita) return;
            _traco.Add((bloco, era)); Por(bloco, direita);
        }

        void Por(int bloco, bool direita) { _r.Trocar(bloco, direita); foreach (int n in _r.Notas(bloco)) _maos[n] = direita; Sujar(); }

        void Soltou() { if (_traco is { Count: > 0 } t) _feitos.Add(t); _traco = null; Conferir(); }

        void Desfazer()
        {
            if (_traco != null || _feitos.Count == 0) return;
            var t = _feitos[^1]; _feitos.RemoveAt(_feitos.Count - 1);
            for (int i = t.Count - 1; i >= 0; i--) Por(t[i].Bloco, t[i].Antes);
            Conferir();
        }

        void Restaurar()
        {
            _traco = new();
            for (int b = 0; b < _r.Blocos; b++) Pintar(b, _l.Automatico[_r.Notas(b).First()]);
            Soltou();
        }

        bool Mudou => !_maos.AsSpan().SequenceEqual(_antes);

        void Conferir()
        {
            _desfazer.IsEnabled = _feitos.Count > 0; _restaurar.IsEnabled = !_maos.AsSpan().SequenceEqual(_l.Automatico);
            ((TextBlock)_voltar.Content).Text = Mudou ? "Descartar alterações" : "Voltar";
            int n = 0; for (int i = 0; i < _maos.Length; i++) if (_maos[i] != _l.Automatico[i]) n++;
            _conta.Text = n switch { 0 => "", 1 => "1 nota mudada", _ => n + " notas mudadas" }; _conta.Visibility = Peca.Se(n > 0);
        }

        // ---------------- sair ----------------

        void Aplicar()
        {
            var d = new Dictionary<int, bool>(); for (int i = 0; i < _maos.Length; i++) if (_maos[i] != _l.Automatico[i]) d[i] = _maos[i];
            try { HandOverrides.Guardar(_arquivo, _maos.Length, d); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); _v.Dizer("Não deu para guardar as mãos desta música.", true); return; }
            Fechar(true);
        }

        /// <summary>O Esc: só sai sem nada a perder.</summary>
        public void Sair() { if (Mudou) _v.Dizer("Aplique ou descarte as mudanças para voltar."); else Fechar(false); }

        bool _fechado;
        void Fechar(bool guardou) { if (_fechado) return; _fechado = true; Parar(); _v.FecharGuia(); _acabou(guardou); _r.Dispose(); }

        // ---------------- tocar ----------------

        double _s; bool _tocando, _arrastando; MidiPlayer _som; bool _pedindo, _semSom; readonly Stopwatch _relogio = new(); double _desde;
        double Fim => _l.Fim + 1;
        int Quadro => Math.Clamp((int)Math.Round((_s - _r.Zero) * LessonRenderer.PorSegundo), 0, _r.Quadros - 1);

        void Tocar(bool sim)
        {
            if (sim == _tocando) return;
            if (sim && _v.Motor.Gravando) { _v.Dizer("Pare de gravar para ouvir a música aqui.", true); return; }
            _tocando = sim;
            if (sim) { if (_s >= Fim - 0.05) _s = _l.Comeco - Aparece; _semSom = false; _desde = _s; _relogio.Restart(); Sujar(); } else Calar();
            ((TextBlock)_tocar.Content).Text = sim ? Icone.Pausar : Icone.Tocar; _tocar.ToolTip = sim ? "Pausar (Espaço)" : "Tocar (Espaço)";
        }

        /// <summary>A janela vai sumir, ou o editor: nada fica tocando nem desenhando.</summary>
        public void Parar() { Tocar(false); CompositionTarget.Rendering -= Andar; _andando = false; }

        void Calar() { var m = _som; _som = null; _relogio.Stop(); if (m != null && _v.Motor.Musica == m) { _v.Motor.PararMusica(); _v.Atualizar(); } }

        /// <param name="som">Falso: o mouse ainda está arrastando a barra, e só a imagem acompanha.</param>
        void Ir(double s, bool som)
        {
            Calar(); _s = Math.Clamp(s, _r.Zero, Fim); _desde = _s;
            if (_tocando && som) _relogio.Restart();
            Sujar();
        }

        async void PedirSom()
        {
            if (_pedindo) return;
            _pedindo = true;
            try
            {
                var m = await _v.Motor.TocarMusica(_arquivo, Destino.Pc, null, Math.Max(0, _s));
                if (m == null) _semSom = true;
                else if (!_tocando || _arrastando || Math.Abs(m.Posicao - _s) > 0.7) { if (_v.Motor.Musica == m) _v.Motor.PararMusica(); }
                else { _som = m; m.Ir(Math.Max(0, _s)); _v.Atualizar(); }
            }
            catch (SemSom ex) { _semSom = true; _v.Dizer(ex.Message); }      // sem uma saída aberta as notas caem do mesmo jeito
            catch (Exception ex) { _semSom = true; Falha.Registrar(ex); }
            _pedindo = false;
        }

        // ---------------- os quadros ----------------

        bool _andando, _sujo, _desenhando;

        void Sujar() { _sujo = true; if (_andando || !IsLoaded) return; _andando = true; CompositionTarget.Rendering += Andar; }

        void Andar(object o, EventArgs e)
        {
            // nenhuma exceção sai daqui: pararia o desenho do Utilo inteiro
            try
            {
                if (_tocando && !_arrastando)
                {
                    if (_som != null && _v.Motor.Musica != _som) { _som = null; if (_s < _l.Fim - 0.3) { Tocar(false); } else { _semSom = true; _desde = _s; _relogio.Restart(); } }
                    if (_tocando)
                    {
                        _s = _som is { Acabou: false } m ? m.Posicao : _desde + _relogio.Elapsed.TotalSeconds;
                        if (_som == null && !_semSom && !_pedindo && _s >= 0 && _s < _l.Fim) PedirSom();
                        if (_s >= Fim) { _s = Fim; Tocar(false); }
                        // parado em cima, o pincel apertado pinta as notas que vão passando por ele
                        if (_traco != null) Passar(_onde);
                        Apontar();
                    }
                    _sujo = true;
                }
                if (_desenhando) return;
                if (!_sujo) { CompositionTarget.Rendering -= Andar; _andando = false; return; }
                _sujo = false; _desenhando = true; int q = Quadro, sob = _sob;
                _barra.Andar(_s - _r.Zero, Fim - _r.Zero); _tempo.Text = Kit.Relogio(Math.Max(0, _s)) + " de " + Kit.Relogio(_l.Fim);
                Task.Run(() => _r.Desenhar(q, _px, sob)).ContinueWith(t => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
                {
                    _desenhando = false;
                    if (t.Exception != null) { Falha.Registrar(t.Exception.InnerException); return; }
                    _tela.WritePixels(new Int32Rect(0, 0, L, A), _px, L * 4, 0);
                }));
            }
            catch (Exception ex) { Falha.Registrar(ex); Parar(); }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) Desfazer();
            else if (Keyboard.Modifiers != ModifierKeys.None) return;
            else if (e.Key == Key.Space) { if (!e.IsRepeat) Tocar(!_tocando); }
            else if (e.Key is Key.Left or Key.Right) Ir(_s + (e.Key == Key.Left ? -1 : 1), true);
            else return;
            e.Handled = true;
        }
    }
}
