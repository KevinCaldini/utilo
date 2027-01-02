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
    /// Editor de mãos do vídeo tutorial: as mesmas notas caindo do vídeo, sem a partitura, em que se muda quem toca cada uma (laranja é a esquerda e azul, a
    /// direita), o lugar, o tamanho e a força, se exclui e se cria. Duas notas da mesma tecla nunca se sobrepõem. Toca com os sons escolhidos para o vídeo. Os
    /// quadros saem do <see cref="LessonRenderer"/>, numa linha de fundo; a interface só os mostra. Nada é guardado antes de Aplicar e voltar.
    /// </summary>
    sealed class HandEditor : Border
    {
        enum Pincel { Escolher, Alternar, Adicionar }
        /// <summary>O que o mouse apertado está fazendo com a nota.</summary>
        enum Gesto { Nada, Pegou, Mover, Comeco, Fim }
        const double Aparece = 1.6;      // quanto antes da primeira nota a tela começa, em segundos
        const double MaisCurta = 0.05, Encaixe = 0.025, MaisLonga = 30, NotaNova = 1, Giro = 0.5;      // em segundos
        const int L = LessonRenderer.Largura, A = LessonRenderer.Altura;

        readonly UtiloSynthView _v; readonly string _arquivo; readonly LessonRenderer _r; readonly Licao _l; readonly Action<bool> _acabou;
        readonly Musica _musica; readonly List<Instrumento> _sons; readonly CancellationTokenSource _fim = new();
        /// <summary>As do arquivo, na ordem dele, e depois as criadas aqui. Nenhuma sai da lista: a excluída só fica de fora.</summary>
        readonly List<NotaDaLicao> _notas; readonly NotaDaLicao[] _antes; double _vel; readonly double _velAntes;
        readonly WriteableBitmap _tela = new(L, A, 96, 96, PixelFormats.Bgr32, null); readonly uint[] _px = new uint[L * A];
        readonly Border _quadro = new() { CornerRadius = Tokens.Raio };
        readonly Grid _lugar; readonly Border _pinceis; readonly Button _tocar, _desfazer, _restaurar, _voltar, _aplicar, _velocidade, _mudadas; readonly TextBlock _tempo; readonly System.Windows.Shapes.Path _toca = Icone.TocarOuPausar();
        readonly NoteCard _ficha = new(); readonly ChangesPanel _lista; readonly Grid _tudo; Question _pergunta;
        readonly BarraDeTempo _barra = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Card.Assunto, 0, Card.Assunto, 0) };
        Pincel _com = Pincel.Escolher;

        /// <param name="sons">Os escolhidos em Sons: só eles tocam aqui, e nada da tela muda.</param>
        /// <param name="acabou">Saiu. Verdadeiro: as mudanças estão guardadas.</param>
        public HandEditor(UtiloSynthView v, string arquivo, string nome, (Musica Musica, LessonRenderer Quadros, Licao Licao) lida, List<Instrumento> sons, Action<bool> acabou)
        {
            _v = v; _arquivo = arquivo; (_musica, _r, _l) = lida; _sons = sons; _acabou = acabou; _notas = _l.Notas.ToList(); _antes = _notas.ToArray(); _vel = _velAntes = _l.Velocidade;
            _s = _olho = _alvo = _l.Comeco - Aparece;
            CornerRadius = new CornerRadius(0, 0, 8, 8); Focusable = true; FocusVisualStyle = null;
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida);

            _desfazer = Kit.Botao("BotaoIcone", Kit.Glifo(Simbolo.Desfazer, 14), "Desfazer (Ctrl+Z)", Desfazer);
            _restaurar = Peca.Botao("BotaoLargo", "Restaurar", "Volta todas as notas ao que são no arquivo, e a velocidade a 1x", Restaurar);
            _voltar = Peca.Botao("BotaoLargo", "Voltar", null, Sair); _aplicar = Peca.Botao("BotaoDeAplicar", "Aplicar e voltar", "Guarda as mudanças desta música e volta para o vídeo", Aplicar); ToolTipService.SetShowOnDisabled(_aplicar, true);
            foreach (var b in new[] { _restaurar, _voltar, _aplicar }) { b.Height = 32; b.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); }
            var nomeDela = Peca.Fraco(nome); nomeDela.VerticalAlignment = VerticalAlignment.Center; nomeDela.TextWrapping = TextWrapping.NoWrap; nomeDela.TextTrimming = TextTrimming.CharacterEllipsis; nomeDela.Margin = new Thickness(10, 1, 0, 0);
            var topo = Kit.Colunas("Auto", "*", "Auto"); topo.MinHeight = 32; topo.Margin = new Thickness(8, 0, 0, Tokens.Respiro);
            topo.Children.Add(Kit.Fila(new TextBlock { Text = "Editar mãos", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                Card.Info("Editar mãos", "O que você muda aqui vale para o vídeo. O arquivo da música não é alterado.",
                    "Selecionar: clique numa nota para ver e mudar a mão, o tempo e a força dela.", "Lugar e tamanho: arraste a nota pelo meio para cima ou para baixo, ou pela borda para encurtar e estender. O cinza mostra o original, e a linha azul tracejada, onde ela acabava.",
                    "Alternar: cada nota em que você clica troca de mão.", "Adicionar: clique numa tecla do piano. A nota nova nasce em cima dela, e outro clique na mesma tecla empilha mais uma.", "A roda do mouse anda pela música, também com uma nota na mão. Espaço toca de onde a música está.")));
            topo.Children.Add(Kit.Em(nomeDela, 1)); topo.Children.Add(Kit.Em(Kit.Fila(_desfazer, _restaurar, _voltar, _aplicar), 2));

            RenderOptions.SetBitmapScalingMode(_quadro, BitmapScalingMode.Linear);
            _quadro.Background = new ImageBrush(_tela) { Stretch = Stretch.Fill };
            _lista = new ChangesPanel(Contar, MostrarNota, i => Desfaz(i, _ => _l.Original(i, _notas[i] with { Fora = true }), true));
            // o cartão e a lista ficam dentro da área das notas, a 8 das beiradas dela
            var area = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { _quadro, _ficha, _lista } };
            _lugar = new Grid { Children = { area } };
            _lugar.SizeChanged += (_, _) => { double l = Math.Min(_lugar.ActualWidth, _lugar.ActualHeight * L / A); area.Width = Math.Floor(l); area.Height = Math.Floor(l * A / L); _ficha.MaxHeight = Math.Max(0, area.Height * LessonRenderer.AltoDasTeclas - 2 * Tokens.Respiro); _lista.MaxHeight = Math.Max(0, area.Height - 2 * Tokens.Respiro); };

            _pinceis = Peca.Partes<Pincel>("Mao", 3, p => { _com = p; Marcar(); Apontar(); }, (Pincel.Escolher, "Selecionar", b => Kit.Dica(b, "Selecionar", "Clique numa nota para ver e mudar o que ela tem. Arraste pelo meio para mudar de lugar e pela borda para mudar o tamanho.")),
                (Pincel.Alternar, "Alternar", b => Kit.Dica(b, "Alternar", "Cada nota em que você clica troca de mão: laranja é a esquerda e azul, a direita.")),
                (Pincel.Adicionar, "Adicionar", b => Kit.Dica(b, "Adicionar", "Clique numa tecla do piano: uma nota de 1 segundo nasce em cima dela. Outro clique na mesma tecla empilha mais uma.")));
            _pinceis.Width = 360;
            foreach (RadioButton b in ((Panel)_pinceis.Child).Children)
                if ((Pincel)b.Tag == Pincel.Alternar) { var esquerda = NoteCard.Bolinha(false); esquerda.Margin = new Thickness(8, 1, 4, 0); var direita = NoteCard.Bolinha(true); direita.Margin = new Thickness(0, 1, 0, 0); b.Content = Kit.Fila(Kit.Meio("Alternar"), esquerda, direita); }
            _tocar = Kit.Botao("BotaoDeIcone", _toca, "Tocar (Espaço)", () => Tocar(!_tocando)); _tocar.Width = _tocar.Height = 32; _tocar.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            _tempo = Kit.Fixos(Peca.Fraco()); _tempo.VerticalAlignment = VerticalAlignment.Center; _tempo.TextWrapping = TextWrapping.NoWrap;
            _velocidade = Card.Caixa(null, ListarVelocidades); _velocidade.Width = 78; _velocidade.Margin = new Thickness(Card.Assunto, 0, 0, 0);
            Kit.Dica(_velocidade, "Velocidade", "A velocidade da música aqui e também no vídeo final: em 0,5x ele sai com a metade da velocidade e o dobro do tempo. As notas não mudam de altura.");
            _mudadas = Peca.Botao("BotaoLargo", "", "Ver o que mudou em cada nota", () => { if (_lista.Aberto) _lista.Fechar(); else _lista.Mostrar(Mudadas()); }); _mudadas.Height = 32; _mudadas.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            _barra.Passou += x => { _arrastando = true; Ir(x + _r.Zero, false); }; _barra.Ir += x => { _arrastando = false; Ir(x + _r.Zero, true); };
            var pe = Kit.Colunas("Auto", "Auto", "*", "Auto", "Auto", "Auto"); pe.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            pe.Children.Add(_pinceis); pe.Children.Add(Kit.Em(_tocar, 1)); pe.Children.Add(Kit.Em(_barra, 2)); pe.Children.Add(Kit.Em(_tempo, 3)); pe.Children.Add(Kit.Em(_velocidade, 4)); pe.Children.Add(Kit.Em(_mudadas, 5));

            _ficha.Mao = d => DaFicha(n => n with { Direita = d }); _ficha.Forca = f => { int forca = NoteCard.ForcaDa(f, DoArquivo(_sel)); DaFicha(n => n with { Forca = forca }); }; _ficha.Excluir = () => Excluir(_sel);
            _ficha.VoltarMao = () => DoOriginal((n, o) => n with { Direita = o.Direita }); _ficha.VoltarTempo = () => NoTempo(_sel); _ficha.VoltarForca = () => DoOriginal((n, o) => n with { Forca = o.Forca });

            var g = new Grid { Margin = new Thickness(Tokens.Respiro) }; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(topo); g.Children.Add(Kit.Em(_lugar, 0, 1)); g.Children.Add(Kit.Em(pe, 0, 2));
            Child = _tudo = new Grid { Children = { g } };
            // um clique fora fecha a lista das mudadas
            g.PreviewMouseLeftButtonDown += (_, e) => { if (_lista.Aberto && !_lista.IsMouseOver && !_mudadas.IsMouseOver) _lista.Fechar(); };
            _quadro.MouseLeftButtonDown += Apertou; _quadro.MouseMove += Mexeu; _quadro.MouseLeftButtonUp += (_, _) => _quadro.ReleaseMouseCapture(); _quadro.LostMouseCapture += (_, _) => Soltou();
            _quadro.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(Embaixo(e.GetPosition(_quadro))); };
            _quadro.MouseLeave += (_, _) => { if (_sob >= 0) { _sob = -1; Sujar(); } };
            Loaded += (_, _) => { Focus(); Sujar(); Abrir(); };
            Unloaded += (_, _) => Parar();
            MouseWheel += (_, e) => { e.Handled = true; if (_pergunta == null) Rodar(e.Delta); };
            Kit.FecharDicas(this);
            Marcar(); Conferir();
        }

        void Marcar() => Peca.Marcar(_pinceis, _com);

        // ---------------- mudar ----------------

        /// <summary>Um passo do desfazer: como estavam as notas em que ele mexeu, e a velocidade.</summary>
        sealed record Feito(List<(int Nota, NotaDaLicao Antes)> Notas, double Vel);
        readonly List<Feito> _feitos = new(); List<(int Nota, NotaDaLicao Antes)> _passo; double _velDoPasso; readonly HashSet<int> _passou = new();
        Point _onde; int _sob = -1, _sel = -1; double _menor, _maior, _pega; bool _outraCena; Gesto _gesto; List<int> _grupo = new();

        bool DaMusica(int i) => i < _l.Originais.Length;
        /// <summary>Como a nota veio do arquivo (nulo: foi criada aqui).</summary>
        NotaDaLicao? DoArquivo(int i) => DaMusica(i) ? _l.Originais[i] : null;
        bool EstaMudada(int i) => DoArquivo(i) is { } o ? _notas[i] != o : !_notas[i].Fora;
        List<int> Mudadas() => Enumerable.Range(0, _notas.Count).Where(EstaMudada).OrderBy(i => _notas[i].De).ToList();

        Point NoVideo(Point p) => new(p.X * L / Math.Max(1, _quadro.ActualWidth), p.Y * A / Math.Max(1, _quadro.ActualHeight));
        int Embaixo(Point p) { Acertar(); var v = NoVideo(p); return _r.Achar(Quadro, v.X, v.Y); }

        /// <summary>A cena acompanha as notas: refeita uma vez só, por mais que elas tenham mudado.</summary>
        void Acertar() { if (!_outraCena) return; _outraCena = false; _r.Montar(_notas); }

        void Mudar(int nota, Func<NotaDaLicao, NotaDaLicao> f)
        {
            Acertar();
            foreach (int n in _gesto != Gesto.Nada ? _grupo : _r.Notas(nota))
            {
                var x = f(_notas[n]); if (x == _notas[n]) continue;
                if (!_passo.Exists(p => p.Nota == n)) _passo.Add((n, _notas[n]));
                _notas[n] = x; _outraCena = true;
            }
            Ficha(); Sujar();
        }

        /// <summary>Um passo inteiro, de uma vez.</summary>
        void Fazer(Action f) { if (_passo != null) return; Comecar(); f(); Soltou(); }
        void Comecar() { _passo = new(); _velDoPasso = _vel; }

        void Apertou(object o, MouseButtonEventArgs e)
        {
            e.Handled = true; Focus(); _passou.Clear(); _onde = e.GetPosition(_quadro); if (_passo != null) return;
            var v = NoVideo(_onde); if (_com == Pincel.Adicionar && _r.Tecla(v.X, v.Y) is >= 0 and var t) { Criar(t); return; }
            int b = Embaixo(_onde), beirada = Beirada(b);
            if (!_quadro.CaptureMouse()) return;
            Comecar(); Escolher(b);
            if (b < 0 || _com == Pincel.Alternar && beirada == 0) { Passar(_onde); return; }
            if (v.Y >= LessonRenderer.AltoDasTeclas * A) return;
            _grupo = _r.Notas(b); _pega = _r.Instante(Quadro, v.Y) - _notas[b].De; _apertou = _onde.Y;
            _gesto = beirada > 0 ? Gesto.Fim : beirada < 0 ? Gesto.Comeco : Gesto.Pegou;
            if (beirada != 0) { Tocar(false); Limites(b); }
        }
        double _apertou;

        void Mexeu(object o, MouseEventArgs e)
        {
            var p = e.GetPosition(_quadro);
            if (_passo != null && _gesto != Gesto.Nada) { _onde = p; Levar(); return; }
            if (_passo != null)
            {
                // o mouse pula vários pontos entre um aviso e outro: o caminho inteiro é pintado
                var d = p - _onde; int n = Math.Max(1, (int)(d.Length / 4));
                for (int i = 1; i <= n; i++) Passar(_onde + d * i / n);
            }
            _onde = p; Apontar();
        }

        /// <summary>A nota na mão acompanha o mouse, também quando é a música que anda por baixo dele, na roda.</summary>
        void Levar()
        {
            if (_gesto is Gesto.Comeco or Gesto.Fim) { Esticar(); return; }
            // um clique com a mão tremendo não move nada
            if (_gesto == Gesto.Pegou) { if (Math.Abs(_onde.Y - _apertou) < 4 && Math.Abs(_alvo - _olho) < 0.01) return; _gesto = Gesto.Mover; Tocar(false); }
            var n = _notas[_sel]; double quer = _r.Instante(Quadro, NoVideo(_onde).Y) - _pega; if (DoArquivo(_sel) is { } o && Math.Abs(quer - o.De) < Encaixe) quer = o.De;
            double anda = Licao.Livre(_notas, n.Tecla, quer, n.Dura, _grupo, false) - n.De;
            Mudar(_sel, x => DoArquivo(_sel) is { } y && Math.Abs(x.De + anda - y.De) < 1e-9 && Math.Abs(x.Dura - y.Dura) < 1e-9 ? x with { De = y.De, Ate = y.Ate } : x with { De = x.De + anda, Ate = x.Ate + anda });
        }

        int Beirada(int nota) => nota < 0 ? 0 : _r.Beirada(Quadro, nota, NoVideo(_onde).Y);

        void Apontar()
        {
            if (_gesto != Gesto.Nada) return;
            int b = _quadro.IsMouseOver ? Embaixo(_onde) : -1; if (b != _sob) { _sob = b; Sujar(); }
            var v = NoVideo(_onde);
            _quadro.Cursor = _com == Pincel.Adicionar && _r.Tecla(v.X, v.Y) >= 0 ? Cursors.Cross : Beirada(b) != 0 ? Cursors.SizeNS : _com == Pincel.Alternar ? Cursors.Pen : b >= 0 ? Cursors.Hand : Cursors.Arrow;
        }

        void Escolher(int nota) { if (_sel == nota) return; _sel = nota; Ficha(); Sujar(); }

        void Ficha()
        {
            if (_sel < 0) { _ficha.Visibility = Visibility.Collapsed; return; }
            var n = _notas[_sel]; _ficha.Mostrar(_l.Falado(n.Tecla), n, DoArquivo(_sel), _r.Meio(n.Tecla) < 0.5);
        }
        void DaFicha(Func<NotaDaLicao, NotaDaLicao> f) { if (_sel >= 0) Fazer(() => Mudar(_sel, f)); }
        void DoOriginal(Func<NotaDaLicao, NotaDaLicao, NotaDaLicao> f) { if (_sel >= 0) Fazer(() => { foreach (int i in _r.Notas(_sel)) if (DoArquivo(i) is { } o) Voltar(i, n => f(n, o)); }); }

        // ---- criar e achar lugar ----

        /// <summary>Uma nota de 1 segundo logo em cima da tecla, ou em cima das que já estão lá.</summary>
        void Criar(int tecla)
        {
            double de = Licao.Livre(_notas, tecla, Math.Max(0, _r.Instante(Quadro, LessonRenderer.AltoDasTeclas * A)), NotaNova, null, true); int i = _notas.Count;
            var n = new NotaDaLicao(de, de + NotaNova, tecla, tecla >= 60, (SynthSettings.Valor.Niveis ?? NiveisDeForca.DeFabrica).DaFaixa(1));
            Fazer(() => { _notas.Add(n with { Fora = true }); _passo.Add((i, _notas[i])); _notas[i] = n; _outraCena = true; });
            Escolher(i);
            // antes do começo da música não há nota: a tela vai até ele, para a nova ficar rente à tecla. Empilhando, ela sobe junto com a pilha
            if (!_tocando && _alvo < 0) { _alvo = 0; Sujar(); }
            double cabe = LessonRenderer.AltoDasTeclas * A / 240 - 0.3; if (!_tocando && n.Ate > _alvo + cabe) { _alvo = n.Ate - cabe; Sujar(); }
        }

        /// <summary>Voltando ao lugar do original, ela cairia em cima de uma nota mudada ou criada.</summary>
        bool Ocupado(int i, NotaDaLicao n)
        {
            for (int j = 0; j < _notas.Count; j++)
                if (j != i && _notas[j] is { Fora: false } x && x.Tecla == n.Tecla && x.De < n.Ate && n.De < x.Ate && !(DoArquivo(j) is { } o && o.MesmoTamanho(x))) return true;
            return false;
        }

        /// <summary>Uma nota só volta atrás, se o lugar dela estiver livre.</summary>
        void Desfaz(int i, Func<NotaDaLicao, NotaDaLicao> f, bool daLista)
        {
            var n = f(_notas[i]); if (!n.Fora && Ocupado(i, n)) { _v.Dizer("Outra nota desta tecla já está nesse lugar. Mova ou exclua a outra primeiro."); return; }
            Fazer(() => Voltar(i, _ => n)); if (daLista) _lista.Mostrar(Mudadas());
        }

        // ---- a lista das mudadas ----

        (string, string) Contar(int i)
        {
            var n = _notas[i]; string nome = _l.Falado(n.Tecla) + "  •  " + Kit.Relogio(n.De);
            if (DoArquivo(i) is not { } o) return (nome, "Nota nova, " + NoteCard.Dura(n.Dura));
            if (n.Fora) return (nome, "Excluída");
            var p = new List<string>();
            if (n.Direita != o.Direita) p.Add(NoteCard.NomeDaMao(o.Direita) + " → " + NoteCard.NomeDaMao(n.Direita).ToLower(DialBase.PtBr));
            if (Math.Abs(n.De - o.De) > 0.005) p.Add("Começa " + NoteCard.Quando(o.De) + " → " + NoteCard.Quando(n.De));
            if (Math.Abs(n.Dura - o.Dura) > 0.005) p.Add("Dura " + NoteCard.Dura(o.Dura) + " → " + NoteCard.Dura(n.Dura));
            if (n.Forca != o.Forca) p.Add("Força " + NoteCard.Faixa(o.Forca).ToLower(DialBase.PtBr) + " → " + NoteCard.Faixa(n.Forca).ToLower(DialBase.PtBr));
            return (nome, string.Join("\n", p));
        }

        void MostrarNota(int i) { Tocar(false); _alvo = Math.Clamp(_notas[i].De - 1, _r.Zero, Ultimo); Escolher(_notas[i].Fora ? -1 : i); Sujar(); }

        // ---- a velocidade ----

        static string Vezes(double v) => v.ToString("0.##", DialBase.PtBr) + "x";
        void ListarVelocidades(Suspensa s) { s.ParaCima(); foreach (double v in Edicoes.Velocidades) s.Item(Vezes(v), v == _vel, () => Fazer(() => _vel = v)); }


        void Passar(Point p)
        {
            if (_com != Pincel.Alternar) return;
            int b = Embaixo(p); if (b < 0 || !_passou.Add(b)) return;
            bool direita = !_notas[b].Direita;
            Mudar(b, n => n with { Direita = direita });
        }

        // ---- o começo e o fim ----

        /// <summary>Até onde a beirada pode ir: a nota não some, e não entra na vizinha da mesma tecla.</summary>
        void Limites(int nota)
        {
            var n = _notas[nota]; var dela = _r.Notas(nota).ToHashSet(); double antes = 0, depois = Math.Max(n.Ate, _l.Original(nota, n).Ate) + MaisLonga;
            for (int i = 0; i < _notas.Count; i++)
            {
                var x = _notas[i]; if (x.Fora || x.Tecla != n.Tecla || dela.Contains(i)) continue;
                if (x.De > n.De) depois = Math.Min(depois, x.De - Licao.Vao); else antes = Math.Max(antes, x.Ate + Licao.Vao);
            }
            (_menor, _maior) = _gesto == Gesto.Fim ? (n.De + MaisCurta, Math.Max(depois, n.De + MaisCurta)) : (Math.Min(antes, n.De), n.Ate - MaisCurta);
        }

        void Esticar()
        {
            double t = _r.Instante(Quadro, NoVideo(_onde).Y); bool fim = _gesto == Gesto.Fim;
            Mudar(_sel, n =>
            {
                // perto do tamanho original, a beirada encaixa nele
                var o = _l.Original(_sel, n); double v = Math.Abs(t - (fim ? o.Ate : o.De)) < Encaixe && DaMusica(_sel) ? fim ? o.Ate : o.De : t;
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
            Escolher(nota); bool outra = _r.Notas(nota).Exists(n => !_notas[n].MesmoTamanho(_l.Original(n, _notas[n])));
            MenuDeContexto.Abrir(_quadro, new MenuDeContexto.Item[]
            {
                new("\uE8AB", _notas[nota].Direita ? "Passar para a mão esquerda" : "Passar para a mão direita", () => Fazer(() => { bool d = !_notas[nota].Direita; Mudar(nota, n => n with { Direita = d }); })),
                new(Simbolo.Desfazer, "Tempo original", () => NoTempo(nota), outra),
                new(Icone.Lixeira, "Excluir nota", () => Excluir(nota), true, true),
            });
        }

        void NoTempo(int nota) { if (nota >= 0 && DoArquivo(nota) is { } o) Desfaz(nota, n => n with { De = o.De, Ate = o.Ate }, false); }

        /// <summary>Muda uma nota só, também a que está fora da cena.</summary>
        void Voltar(int i, Func<NotaDaLicao, NotaDaLicao> f) { var x = f(_notas[i]); if (x == _notas[i]) return; _passo.Add((i, _notas[i])); _notas[i] = x; _outraCena = true; Ficha(); Sujar(); }

        void Soltou()
        {
            if (_passo is { } t && (t.Count > 0 || _vel != _velDoPasso)) { _feitos.Add(new(t, _velDoPasso)); Mudaram(t, _vel != _velDoPasso); }
            _passo = null; _gesto = Gesto.Nada; Conferir(); Apontar();
        }

        void Desfazer()
        {
            if (_passo != null || _feitos.Count == 0) return;
            var t = _feitos[^1]; _feitos.RemoveAt(_feitos.Count - 1); var desfeito = t.Notas.ConvertAll(x => (x.Nota, _notas[x.Nota])); bool outra = _vel != t.Vel;
            foreach (var (n, antes) in t.Notas) _notas[n] = antes;
            _vel = t.Vel; _outraCena = true; Mudaram(desfeito, outra); Sujar(); Conferir(); if (_lista.Aberto) _lista.Mostrar(Mudadas());
        }

        /// <summary>O que se ouve mudou: tocando, a música continua dali já com as notas novas.</summary>
        void Mudaram(List<(int Nota, NotaDaLicao Antes)> t, bool velocidade) { if (_tocando && (velocidade || t.Exists(x => x.Antes with { Direita = false } != _notas[x.Nota] with { Direita = false }))) Ir(_s, true); }

        void Perguntar(string titulo, string texto, string acao, bool perde, Action faz)
        {
            if (_pergunta != null) return;
            Tocar(false); _lista.Fechar(); Suspensa.Fechar(); MenuDeContexto.Fechar();
            _pergunta = new Question(titulo, texto, acao, perde, faz); _pergunta.Fechou += () => { _pergunta = null; Focus(); }; _tudo.Children.Add(_pergunta);
        }

        string OQueMudou() { int n = Mudadas().Count; var p = new List<string>(); if (n > 0) p.Add(ChangesPanel.Quantas(n)); if (_vel != 1) p.Add("velocidade " + Vezes(_vel)); return string.Join(" e ", p); }

        void Restaurar() => Perguntar("Restaurar tudo?", $"Todas as mudanças desta música ({OQueMudou()}) voltam ao que está no arquivo, e as notas criadas saem. Enquanto você não sair daqui, Ctrl+Z traz tudo de volta.", "Restaurar tudo", true, () => Fazer(() =>
        {
            for (int i = 0; i < _notas.Count; i++) { int q = i; Voltar(i, n => DoArquivo(q) ?? n with { Fora = true }); }
            _vel = 1;
        }));

        /// <summary>Diferente do que está guardado. Uma nota criada e excluída aqui mesmo não conta.</summary>
        bool Mudou
        {
            get
            {
                if (_vel != _velAntes) return true;
                for (int i = 0; i < _notas.Count; i++) if (i < _antes.Length ? _notas[i] != _antes[i] && !(_notas[i].Fora && _antes[i].Fora) : !_notas[i].Fora) return true;
                return false;
            }
        }

        void Conferir()
        {
            int n = Mudadas().Count;
            _desfazer.IsEnabled = _feitos.Count > 0; _restaurar.IsEnabled = n > 0 || _vel != 1; _aplicar.IsEnabled = Mudou;
            if (_sel >= 0 && _notas[_sel].Fora) Escolher(-1); else Ficha();
            ((TextBlock)_mudadas.Content).Text = ChangesPanel.Quantas(n); _mudadas.Visibility = Peca.Se(n > 0); Card.Escrever(_velocidade, Vezes(_vel));
        }

        // ---------------- sair ----------------

        void Aplicar() => Perguntar("Aplicar as mudanças?", (OQueMudou() is { Length: > 0 } q ? "O vídeo tutorial passa a usar: " + q + "." : "O vídeo tutorial volta a usar a música como está no arquivo.") + " O arquivo da música não é alterado.", "Aplicar e voltar", false, () =>
        {
            try { HandOverrides.Guardar(_arquivo, _l.Originais.Length, Edicoes.Entre(_l.Originais, _notas, _vel)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); _v.Dizer("Não deu para guardar as mudanças desta música.", true); return; }
            Fechar(true);
        });

        /// <summary>O Voltar e o Esc, que antes fecha o que estiver aberto por cima. Com algo a perder, pergunta.</summary>
        public void Sair()
        {
            if (_pergunta != null) { _pergunta.Sair(); return; }
            if (_lista.Aberto) { _lista.Fechar(); return; }
            if (!Mudou) { Fechar(false); return; }
            Perguntar("Descartar as mudanças?", "O que você mudou desde que abriu o editor se perde, e o vídeo continua como estava.", "Descartar e voltar", true, () => Fechar(false));
        }

        bool _fechado;
        void Fechar(bool guardou) { if (_fechado) return; _fechado = true; Parar(); _fim.Cancel(); _v.Motor.FecharAParte(); MenuDeContexto.Fechar(); _v.FecharGuia(); _acabou(guardou); _r.Dispose(); }

        // ---------------- tocar ----------------

        /// <summary>Onde a música está, onde a tela está e para onde ela vai: a roda do mouse só mexe na tela.</summary>
        double _s, _olho, _alvo; readonly Stopwatch _passada = new(); bool _tocando, _arrastando; MidiPlayer _som; bool _pedindo, _semSom; readonly Stopwatch _relogio = new(); double _desde; Task _abrindo;
        double Acaba => _notas.Max(n => n.Fora ? 0 : n.Ate);
        double Fim => Acaba + 1;
        /// <summary>Até onde a roda sobe: sobra lugar depois da última nota.</summary>
        double Ultimo => Acaba + 5;
        int Quadro => _r.Quadro(_olho);

        /// <summary>A roda anda pela música sem tirar a posição do lugar. Tocando, ela pausa: dali em diante quem manda na tela é a mão.</summary>
        void Rodar(int delta) { Tocar(false); _alvo = Math.Clamp(_alvo + delta / 120.0 * Giro, _r.Zero, Ultimo); Sujar(); }

        /// <summary>A tela chega onde a roda pediu em uns 200 ms, desacelerando. Falso: já chegou.</summary>
        bool Aproximar()
        {
            double falta = _alvo - _olho, dt = Math.Min(0.05, _passada.Elapsed.TotalSeconds); _passada.Restart(); if (falta == 0) return false;
            _olho = Math.Abs(falta) < 0.004 ? _alvo : _olho + falta * (1 - Math.Exp(-dt / 0.06));
            if (_passo != null && _gesto != Gesto.Nada) Levar(); else Apontar();
            return true;
        }

        void Tocar(bool sim)
        {
            if (sim == _tocando) return;
            if (sim && _v.Motor.Gravando) { _v.Dizer("Pare de gravar para ouvir a música aqui.", true); return; }
            _tocando = sim;
            if (sim) { if (_s >= Fim - 0.05) _s = _l.Comeco - Aparece; _olho = _alvo = _s; _semSom = false; _desde = _s; _relogio.Reset(); Abrir(); Sujar(); } else Calar();
            Icone.Tocando(_toca, sim); _tocar.ToolTip = sim ? "Pausar (Espaço)" : "Tocar (Espaço)";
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
            Calar(); _s = _olho = _alvo = Math.Clamp(s, _r.Zero, Fim); _desde = _s;
            if (_tocando && som && _abrindo is { IsCompleted: true }) _relogio.Restart();
            Sujar();
        }

        async void PedirSom()
        {
            if (_pedindo) return;
            _pedindo = true; double vel = _vel;
            try
            {
                var m = await _v.Motor.TocarMusica(_arquivo, Destino.Pc, null, Math.Max(0, _s) / _vel, _l.Soar(_musica, _notas).NaVelocidade(_vel));
                if (m == null) _semSom = true;
                else if (!_tocando || _arrastando || vel != _vel || Math.Abs(m.Posicao * vel - _s) > 0.7 * vel) { if (_v.Motor.Musica == m) _v.Motor.PararMusica(); }
                else { _som = m; m.Ir(Math.Max(0, _s) / vel); _v.Atualizar(); }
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
                        _s = _som is { Acabou: false } m ? m.Posicao * _vel : _desde + _relogio.Elapsed.TotalSeconds * _vel; _olho = _alvo = _s;
                        if (_som == null && !_semSom && !_pedindo && _relogio.IsRunning && _s >= 0 && _s < Acaba) PedirSom();
                        if (_s >= Fim) { _s = Fim; Tocar(false); }
                        // parado em cima, o pincel apertado pinta as notas que vão passando por ele
                        if (_passo != null && _gesto == Gesto.Nada) Passar(_onde);
                        Apontar();
                    }
                    _sujo = true;
                }
                else if (Aproximar()) _sujo = true;
                if (_desenhando) return;
                if (!_sujo) { CompositionTarget.Rendering -= Andar; _andando = false; return; }
                _sujo = false; _desenhando = true; Acertar(); int q = Quadro, sob = _sob, sel = _sel;
                _barra.Andar(_s - _r.Zero, Fim - _r.Zero); _tempo.Text = _tocando && _abrindo is { IsCompleted: false } ? "Abrindo os sons…" : Kit.Relogio(Math.Clamp(_s, 0, Acaba)) + " de " + Kit.Relogio(Acaba) + (Math.Abs(_alvo - _s) > 0.05 ? "  •  vendo " + Kit.Relogio(Math.Max(0, _olho)) : "");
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
            base.OnPreviewKeyDown(e); if (_pergunta != null) return;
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
