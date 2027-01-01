using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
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
    /// Editor de mãos do vídeo tutorial: as mesmas notas caindo do vídeo, sem a partitura, em que se pinta com o mouse quem toca cada uma (laranja é a
    /// esquerda e azul, a direita), se exclui uma nota e se muda onde ela começa e acaba. Toca com os sons escolhidos para o vídeo. Os quadros saem do <see cref="LessonRenderer"/>, numa linha de fundo; a interface só os mostra. Nada é guardado
    /// antes de Aplicar e voltar.
    /// </summary>
    sealed class HandEditor : Border
    {
        enum Pincel { Escolher, Esquerda, Direita, Alternar }
        const double Aparece = 1.6;      // quanto antes da primeira nota a tela começa, em segundos
        const double MaisCurta = 0.05, Vao = 0.02, Encaixe = 0.025, MaisLonga = 30;      // em segundos
        const int L = LessonRenderer.Largura, A = LessonRenderer.Altura;

        readonly UtiloSynthView _v; readonly string _arquivo; readonly LessonRenderer _r; readonly Licao _l; readonly Action<bool> _acabou;
        readonly Musica _musica; readonly List<Instrumento> _sons; readonly CancellationTokenSource _fim = new();
        readonly NotaDaLicao[] _notas, _antes;
        readonly WriteableBitmap _tela = new(L, A, 96, 96, PixelFormats.Bgr32, null); readonly uint[] _px = new uint[L * A];
        readonly Border _quadro = new() { CornerRadius = Tokens.Raio, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Grid _lugar; readonly Border _pinceis; readonly Button _tocar, _excluir, _desfazer, _restaurar, _voltar, _aplicar; readonly TextBlock _tempo, _conta;
        readonly BarraDeTempo _barra = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Card.Assunto, 0, Card.Assunto, 0) };
        Pincel _com = Pincel.Escolher;

        /// <param name="sons">Os escolhidos em Sons: só eles tocam aqui, e nada da tela muda.</param>
        /// <param name="acabou">Saiu. Verdadeiro: as mudanças estão guardadas.</param>
        public HandEditor(UtiloSynthView v, string arquivo, string nome, (Musica Musica, LessonRenderer Quadros, Licao Licao) lida, List<Instrumento> sons, Action<bool> acabou)
        {
            _v = v; _arquivo = arquivo; (_musica, _r, _l) = lida; _sons = sons; _acabou = acabou; _notas = _l.Notas.ToArray(); _antes = (NotaDaLicao[])_notas.Clone();
            _s = _l.Comeco - Aparece;
            CornerRadius = new CornerRadius(0, 0, 8, 8); Focusable = true; FocusVisualStyle = null; Padding = new Thickness(Tokens.Respiro);
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida);

            _excluir = Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Lixeira, 14), "Excluir nota (Delete)", () => Excluir(_sel)); ToolTipService.SetShowOnDisabled(_excluir, true);
            _desfazer = Kit.Botao("BotaoIcone", Kit.Glifo("\uE7A7", 14), "Desfazer (Ctrl+Z)", Desfazer); _desfazer.Margin = new Thickness(4, 0, 0, 0);
            _restaurar = Peca.Botao("BotaoLargo", "Restaurar", "Volta as cores, os tamanhos ou as notas excluídas ao que eram no começo", Restaurar);
            _voltar = Peca.Botao("BotaoLargo", "Voltar", null, () => Fechar(false)); _aplicar = Peca.Botao("BotaoPrincipal", "Aplicar e voltar", "Guarda as mudanças desta música e volta para o vídeo", Aplicar);
            foreach (var b in new[] { _restaurar, _voltar, _aplicar }) { b.Height = 32; b.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); }
            var nomeDela = Peca.Fraco(nome); nomeDela.VerticalAlignment = VerticalAlignment.Center; nomeDela.TextWrapping = TextWrapping.NoWrap; nomeDela.TextTrimming = TextTrimming.CharacterEllipsis; nomeDela.Margin = new Thickness(10, 1, 0, 0);
            var topo = Kit.Colunas("Auto", "*", "Auto"); topo.MinHeight = 32; topo.Margin = new Thickness(8, 0, 0, Tokens.Respiro);
            topo.Children.Add(Kit.Fila(new TextBlock { Text = "Editar mãos", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                Card.Info("Editar mãos", "O que você muda aqui vale para o vídeo. O arquivo da música não é alterado.",
                    "Cores: escolha uma mão e clique nas notas, ou passe o mouse apertado por cima delas.", "Tamanho: arraste a borda de cima ou de baixo de uma nota. O cinza mostra o tamanho original, e a linha azul tracejada, onde ela acabava.",
                    "Excluir: clique na nota e aperte Delete. O botão direito mostra as mesmas ações.", "Espaço toca e pausa, e as setas andam um segundo.")));
            topo.Children.Add(Kit.Em(nomeDela, 1)); topo.Children.Add(Kit.Em(Kit.Fila(_excluir, _desfazer, _restaurar, _voltar, _aplicar), 2));

            RenderOptions.SetBitmapScalingMode(_quadro, BitmapScalingMode.Linear);
            _quadro.Background = new ImageBrush(_tela) { Stretch = Stretch.Fill };
            _lugar = new Grid { Children = { _quadro } };
            _lugar.SizeChanged += (_, _) => { double l = Math.Min(_lugar.ActualWidth, _lugar.ActualHeight * L / A); _quadro.Width = Math.Floor(l); _quadro.Height = Math.Floor(l * A / L); };

            _pinceis = Peca.Partes<Pincel>("Mao", 4, p => { _com = p; Marcar(); Apontar(); }, (Pincel.Escolher, "Selecionar", b => Kit.Dica(b, "Selecionar", "Clica numa nota sem mudar a cor dela, para excluir.")), (Pincel.Esquerda, "Mão esquerda", null), (Pincel.Direita, "Mão direita", null),
                (Pincel.Alternar, "Alternar", b => Kit.Dica(b, "Alternar", "Cada nota em que você clica troca de mão.")));
            _pinceis.Width = 500;
            foreach (RadioButton b in ((Panel)_pinceis.Child).Children)
                if ((Pincel)b.Tag is Pincel.Esquerda or Pincel.Direita) b.Content = Kit.Fila(new Ellipse { Width = 10, Height = 10, StrokeThickness = 1, Stroke = ThemeKit.Fixa(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0))), Fill = ThemeKit.Fixa(new SolidColorBrush(LessonRenderer.CorDa((Pincel)b.Tag == Pincel.Direita))), Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center }, Kit.Meio((string)b.Content));
            _tocar = Kit.Botao("BotaoLargo", Kit.Glifo(Icone.Tocar, 14), null, () => Tocar(!_tocando)); _tocar.Width = _tocar.Height = 32; _tocar.Margin = new Thickness(Card.Assunto, 0, 0, 0);
            _tempo = Kit.Fixos(Peca.Fraco()); _tempo.VerticalAlignment = VerticalAlignment.Center; _conta = Kit.Fixos(Peca.Fraco()); _conta.VerticalAlignment = VerticalAlignment.Center; _conta.Margin = new Thickness(Card.Assunto, 0, 0, 0);
            _barra.Passou += x => { _arrastando = true; Ir(x + _r.Zero, false); }; _barra.Ir += x => { _arrastando = false; Ir(x + _r.Zero, true); };
            var pe = Kit.Colunas("Auto", "Auto", "*", "Auto", "Auto"); pe.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            pe.Children.Add(_pinceis); pe.Children.Add(Kit.Em(_tocar, 1)); pe.Children.Add(Kit.Em(_barra, 2)); pe.Children.Add(Kit.Em(_tempo, 3)); pe.Children.Add(Kit.Em(_conta, 4));

            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(topo); g.Children.Add(Kit.Em(_lugar, 0, 1)); g.Children.Add(Kit.Em(pe, 0, 2));
            Child = g;
            _quadro.MouseLeftButtonDown += Apertou; _quadro.MouseMove += Mexeu; _quadro.MouseLeftButtonUp += (_, _) => _quadro.ReleaseMouseCapture(); _quadro.LostMouseCapture += (_, _) => Soltou();
            _quadro.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(Embaixo(e.GetPosition(_quadro))); };
            _quadro.MouseLeave += (_, _) => { if (_sob >= 0) { _sob = -1; Sujar(); } };
            Loaded += (_, _) => { Focus(); Sujar(); Abrir(); };
            Unloaded += (_, _) => Parar();
            Kit.FecharDicas(this);
            Marcar(); Conferir();
        }

        void Marcar() => Peca.Marcar(_pinceis, _com);

        // ---------------- mudar ----------------

        // cada passo do desfazer guarda como estavam as notas em que ele mexeu
        readonly List<List<(int Nota, NotaDaLicao Antes)>> _feitos = new(); List<(int Nota, NotaDaLicao Antes)> _passo; readonly HashSet<int> _passou = new();
        Point _onde; int _sob = -1, _sel = -1, _beirada; double _menor, _maior; bool _outraCena;

        Point NoVideo(Point p) => new(p.X * L / Math.Max(1, _quadro.ActualWidth), p.Y * A / Math.Max(1, _quadro.ActualHeight));
        int Embaixo(Point p) { Acertar(); var v = NoVideo(p); return _r.Achar(Quadro, v.X, v.Y); }

        /// <summary>A cena acompanha as notas: refeita uma vez só, por mais que elas tenham mudado.</summary>
        void Acertar() { if (!_outraCena) return; _outraCena = false; _r.Montar(_notas); }

        void Mudar(int nota, Func<NotaDaLicao, NotaDaLicao> f)
        {
            Acertar();
            foreach (int n in _r.Notas(nota))
            {
                var x = f(_notas[n]); if (x == _notas[n]) continue;
                if (!_passo.Exists(p => p.Nota == n)) _passo.Add((n, _notas[n]));
                _notas[n] = x; _outraCena = true;
            }
            Sujar();
        }

        /// <summary>Um passo inteiro, de uma vez.</summary>
        void Fazer(Action f) { if (_passo != null) return; _passo = new(); f(); Soltou(); }

        void Apertou(object o, MouseButtonEventArgs e)
        {
            e.Handled = true; Focus(); _passou.Clear(); _onde = e.GetPosition(_quadro); int b = Embaixo(_onde), beirada = Beirada(b);
            if (_passo != null || !_quadro.CaptureMouse()) return;
            _passo = new(); Escolher(b);
            if (beirada != 0) { Tocar(false); _beirada = beirada; Limites(b); } else Passar(_onde);
        }

        void Mexeu(object o, MouseEventArgs e)
        {
            var p = e.GetPosition(_quadro);
            if (_passo != null && _beirada != 0) { _onde = p; Esticar(); return; }
            if (_passo != null)
            {
                // o mouse pula vários pontos entre um aviso e outro: o caminho inteiro é pintado
                var d = p - _onde; int n = Math.Max(1, (int)(d.Length / 4));
                for (int i = 1; i <= n; i++) Passar(_onde + d * i / n);
            }
            _onde = p; Apontar();
        }

        int Beirada(int nota) => nota < 0 ? 0 : _r.Beirada(Quadro, nota, NoVideo(_onde).Y);

        void Apontar()
        {
            if (_beirada != 0) return;
            int b = _quadro.IsMouseOver ? Embaixo(_onde) : -1; if (b != _sob) { _sob = b; Sujar(); }
            _quadro.Cursor = Beirada(b) != 0 ? Cursors.SizeNS : _com == Pincel.Escolher ? b >= 0 ? Cursors.Hand : Cursors.Arrow : Cursors.Pen;
        }

        void Escolher(int nota) { if (_sel == nota) return; _sel = nota; _excluir.IsEnabled = nota >= 0; Sujar(); }

        void Passar(Point p)
        {
            if (_com == Pincel.Escolher) return;
            int b = Embaixo(p); if (b < 0 || _com == Pincel.Alternar && !_passou.Add(b)) return;
            bool direita = _com == Pincel.Alternar ? !_notas[b].Direita : _com == Pincel.Direita;
            Mudar(b, n => n with { Direita = direita });
        }

        // ---- o começo e o fim ----

        /// <summary>Até onde a beirada pode ir: a nota não some, e não entra na vizinha da mesma tecla.</summary>
        void Limites(int nota)
        {
            var n = _notas[nota]; var dela = _r.Notas(nota).ToHashSet(); double antes = 0, depois = Math.Max(n.Ate, _l.Originais[nota].Ate) + MaisLonga;
            for (int i = 0; i < _notas.Length; i++)
            {
                var x = _notas[i]; if (x.Fora || x.Tecla != n.Tecla || dela.Contains(i)) continue;
                if (x.De > n.De) depois = Math.Min(depois, x.De - Vao); else antes = Math.Max(antes, x.Ate + Vao);
            }
            (_menor, _maior) = _beirada > 0 ? (n.De + MaisCurta, Math.Max(depois, n.De + MaisCurta)) : (Math.Min(antes, n.De), n.Ate - MaisCurta);
        }

        void Esticar()
        {
            double t = _r.Instante(Quadro, NoVideo(_onde).Y); bool fim = _beirada > 0;
            Mudar(_sel, n =>
            {
                // perto do tamanho original, a beirada encaixa nele
                var o = _l.Originais[_sel]; double v = Math.Abs(t - (fim ? o.Ate : o.De)) < Encaixe ? fim ? o.Ate : o.De : t;
                v = Math.Clamp(v, Math.Min(_menor, _maior), _maior);
                return fim ? n with { Ate = v } : n with { De = v };
            });
        }

        // ---- excluir, desfazer e restaurar ----

        void Excluir(int nota)
        {
            if (nota < 0 || _passo != null) return;
            if (_notas.Count(n => !n.Fora) <= _r.Notas(nota).Count) { _v.Dizer("A música precisa de pelo menos uma nota."); return; }
            Fazer(() => Mudar(nota, n => n with { Fora = true }));
        }

        void Menu(int nota)
        {
            if (_passo != null || nota < 0) return;
            Escolher(nota); bool outra = _r.Notas(nota).Exists(n => !_notas[n].MesmoTamanho(_l.Originais[n]));
            MenuDeContexto.Abrir(_quadro, new MenuDeContexto.Item[]
            {
                new("\uE8AB", _notas[nota].Direita ? "Passar para a mão esquerda" : "Passar para a mão direita", () => Fazer(() => { bool d = !_notas[nota].Direita; Mudar(nota, n => n with { Direita = d }); })),
                new("\uE7A7", "Tamanho original", () => Fazer(() => NoTamanho(nota)), outra),
                new(Icone.Lixeira, "Excluir nota", () => Excluir(nota), true, true),
            });
        }

        void NoTamanho(int nota) { foreach (int i in _r.Notas(nota)) Voltar(i, n => n with { De = _l.Originais[i].De, Ate = _l.Originais[i].Ate }); }

        /// <summary>Muda uma nota só, também a que está fora da cena.</summary>
        void Voltar(int i, Func<NotaDaLicao, NotaDaLicao> f) { var x = f(_notas[i]); if (x == _notas[i]) return; _passo.Add((i, _notas[i])); _notas[i] = x; _outraCena = true; Sujar(); }

        void Soltou() { if (_passo is { Count: > 0 } t) { _feitos.Add(t); Mudaram(t); } _passo = null; _beirada = 0; Conferir(); Apontar(); }

        void Desfazer()
        {
            if (_passo != null || _feitos.Count == 0) return;
            var t = _feitos[^1]; _feitos.RemoveAt(_feitos.Count - 1); var desfeito = t.ConvertAll(x => (x.Nota, _notas[x.Nota]));
            foreach (var (n, antes) in t) _notas[n] = antes;
            _outraCena = true; Mudaram(desfeito); Sujar(); Conferir();
        }

        /// <summary>O que se ouve mudou: tocando, a música continua dali já com as notas novas.</summary>
        void Mudaram(List<(int Nota, NotaDaLicao Antes)> t) { if (_tocando && t.Exists(x => x.Antes.Fora != _notas[x.Nota].Fora || !x.Antes.MesmoTamanho(_notas[x.Nota]))) Ir(_s, true); }

        void Restaurar()
        {
            void Todas(Func<NotaDaLicao, NotaDaLicao, NotaDaLicao> f) => Fazer(() => { for (int i = 0; i < _notas.Length; i++) { var o = _l.Originais[i]; Voltar(i, n => f(n, o)); } });
            bool Ha(Func<NotaDaLicao, NotaDaLicao, bool> f) { for (int i = 0; i < _notas.Length; i++) if (f(_notas[i], _l.Originais[i])) return true; return false; }
            MenuDeContexto.Abrir(_restaurar, new MenuDeContexto.Item[]
            {
                new("\uE790", "Cores automáticas", () => Todas((n, o) => n with { Direita = o.Direita }), Ha((n, o) => n.Direita != o.Direita)),
                new("\uE7A7", "Tamanho original das notas", () => Todas((n, o) => n with { De = o.De, Ate = o.Ate }), Ha((n, o) => !n.MesmoTamanho(o))),
                new(Icone.Lixeira, "Notas excluídas", () => Todas((n, o) => n with { Fora = false }), Ha((n, o) => n.Fora)),
            }, false);
        }

        bool Mudou => !_notas.AsSpan().SequenceEqual(_antes);

        void Conferir()
        {
            _desfazer.IsEnabled = _feitos.Count > 0; _restaurar.IsEnabled = !_notas.AsSpan().SequenceEqual(_l.Originais);
            if (_sel >= 0 && _notas[_sel].Fora) Escolher(-1);
            _excluir.IsEnabled = _sel >= 0;
            ((TextBlock)_voltar.Content).Text = Mudou ? "Descartar alterações" : "Voltar";
            int fora = _notas.Count(n => n.Fora), n = 0; for (int i = 0; i < _notas.Length; i++) if (!_notas[i].Fora && _notas[i] != _l.Originais[i]) n++;
            var partes = new List<string>(); if (n > 0) partes.Add(n == 1 ? "1 nota mudada" : n + " notas mudadas"); if (fora > 0) partes.Add(fora == 1 ? "1 excluída" : fora + " excluídas");
            _conta.Text = string.Join(", ", partes); _conta.Visibility = Peca.Se(partes.Count > 0);
        }

        // ---------------- sair ----------------

        void Aplicar()
        {
            try { HandOverrides.Guardar(_arquivo, _notas.Length, Edicoes.Entre(_l.Originais, _notas)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); _v.Dizer("Não deu para guardar as mudanças desta música.", true); return; }
            Fechar(true);
        }

        /// <summary>O Esc: só sai sem nada a perder.</summary>
        public void Sair() { if (Mudou) _v.Dizer("Aplique ou descarte as mudanças para voltar."); else Fechar(false); }

        bool _fechado;
        void Fechar(bool guardou) { if (_fechado) return; _fechado = true; Parar(); _fim.Cancel(); _v.Motor.FecharAParte(); MenuDeContexto.Fechar(); _v.FecharGuia(); _acabou(guardou); _r.Dispose(); }

        // ---------------- tocar ----------------

        double _s; bool _tocando, _arrastando; MidiPlayer _som; bool _pedindo, _semSom; readonly Stopwatch _relogio = new(); double _desde; Task _abrindo;
        double Acaba => _notas.Max(n => n.Fora ? 0 : n.Ate);
        double Fim => Acaba + 1;
        int Quadro => Math.Max(0, (int)Math.Round((_s - _r.Zero) * LessonRenderer.PorSegundo));

        void Tocar(bool sim)
        {
            if (sim == _tocando) return;
            if (sim && _v.Motor.Gravando) { _v.Dizer("Pare de gravar para ouvir a música aqui.", true); return; }
            _tocando = sim;
            if (sim) { if (_s >= Fim - 0.05) _s = _l.Comeco - Aparece; _semSom = false; _desde = _s; _relogio.Reset(); Abrir(); Sujar(); } else Calar();
            ((TextBlock)_tocar.Content).Text = sim ? Icone.Pausar : Icone.Tocar; _tocar.ToolTip = sim ? "Pausar (Espaço)" : "Tocar (Espaço)";
        }

        /// <summary>Abre os sons escolhidos para o vídeo, à parte dos da tela. Um plugin demora alguns segundos: as notas só começam a cair com ele pronto.</summary>
        async void Abrir()
        {
            try
            {
                if (_abrindo is not { IsCompleted: false }) _abrindo = Task.Run(() => _v.Motor.AbrirAParte(_sons, _fim.Token));
                await _abrindo;
            }
            catch (OperationCanceledException) { return; }
            catch (SemSom ex) { if (_tocando) { _semSom = true; _v.Dizer(ex.Message); } }
            catch (Exception ex) { _semSom = true; Falha.Registrar(ex); }
            if (_tocando && !_relogio.IsRunning) { _desde = _s; _relogio.Restart(); }
            Sujar();
        }

        /// <summary>A janela vai sumir, ou o editor: nada fica tocando nem desenhando.</summary>
        public void Parar() { Tocar(false); CompositionTarget.Rendering -= Andar; _andando = false; }

        void Calar() { var m = _som; _som = null; _relogio.Stop(); if (m != null && _v.Motor.Musica == m) { _v.Motor.PararMusica(); _v.Atualizar(); } }

        /// <param name="som">Falso: o mouse ainda está arrastando a barra, e só a imagem acompanha.</param>
        void Ir(double s, bool som)
        {
            Calar(); _s = Math.Clamp(s, _r.Zero, Fim); _desde = _s;
            if (_tocando && som && _abrindo is { IsCompleted: true }) _relogio.Restart();
            Sujar();
        }

        async void PedirSom()
        {
            if (_pedindo) return;
            _pedindo = true;
            try
            {
                var m = await _v.Motor.TocarMusica(_arquivo, Destino.Pc, null, Math.Max(0, _s), _l.Soar(_musica, _notas));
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
                    if (_som != null && _v.Motor.Musica != _som) { _som = null; if (_s < Acaba - 0.3) { Tocar(false); } else { _semSom = true; _desde = _s; _relogio.Restart(); } }
                    if (_tocando)
                    {
                        _s = _som is { Acabou: false } m ? m.Posicao : _desde + _relogio.Elapsed.TotalSeconds;
                        if (_som == null && !_semSom && !_pedindo && _relogio.IsRunning && _s >= 0 && _s < Acaba) PedirSom();
                        if (_s >= Fim) { _s = Fim; Tocar(false); }
                        // parado em cima, o pincel apertado pinta as notas que vão passando por ele
                        if (_passo != null) Passar(_onde);
                        Apontar();
                    }
                    _sujo = true;
                }
                if (_desenhando) return;
                if (!_sujo) { CompositionTarget.Rendering -= Andar; _andando = false; return; }
                _sujo = false; _desenhando = true; Acertar(); int q = Quadro, sob = _sob, sel = _sel;
                _barra.Andar(_s - _r.Zero, Fim - _r.Zero); _tempo.Text = _tocando && _abrindo is { IsCompleted: false } ? "Abrindo os sons…" : Kit.Relogio(Math.Max(0, _s)) + " de " + Kit.Relogio(Acaba);
                Task.Run(() => _r.Desenhar(q, _px, sob, sel)).ContinueWith(t => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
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
            else if (e.Key == Key.Delete) Excluir(_sel);
            else if (e.Key == Key.Space) { if (!e.IsRepeat) Tocar(!_tocando); }
            else if (e.Key is Key.Left or Key.Right) Ir(_s + (e.Key == Key.Left ? -1 : 1), true);
            else return;
            e.Handled = true;
        }
    }
}
