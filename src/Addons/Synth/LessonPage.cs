using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Vídeo tutorial: escolhe uma gravação ou um arquivo .mid e os sons, mostra como vai ficar e cria um .mp4 com a partitura, as notas caindo nas
    /// teclas e o som. A criação roda em outra linha e continua com a janela escondida.
    /// </summary>
    sealed class LessonPage : Pagina
    {
        const int Recentes = 12;
        readonly Button _musica, _sons, _maos, _criar, _cancelar;
        readonly CheckBox _partitura;
        readonly Border _foto = new() { CornerRadius = Tokens.Raio, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, _cheio;
        readonly Border _palco = new() { CornerRadius = Tokens.Raio, Background = ThemeKit.Fixa(new SolidColorBrush(LessonRenderer.Fundo)) };
        readonly Grid _quadro, _andando;
        readonly TextBlock _vazio, _frase;
        List<Gravacao> _gravacoes = new(); string _arquivo, _nome; int _vez; bool _pronta, _abrindoMaos;
        /// <summary>Os sons marcados: "t:3" é um timbre do Utilo e o resto, um dos que estão na lista de sons. Nulo: os que estão tocando.</summary>
        HashSet<string> _escolha;
        LessonVideo _video; Stopwatch _relogio;

        public LessonPage(UtiloSynthView v) : base(v)
        {
            _musica = Card.Caixa(null, ListarMusicas); _sons = Card.Caixa(null, ListarSons);
            var alto = Kit.Colunas("*", Tokens.Respiro.ToString(), "*"); alto.Margin = new Thickness(MusicCard.Lado, 0, MusicCard.Lado, 0);
            alto.Children.Add(Coluna("Música", null, _musica));
            alto.Children.Add(Kit.Em(Coluna("Sons", "Os sons que tocam a música no vídeo. Marque um ou mais.", _sons), 2));

            // só a chave liga e desliga: o nome e o vazio da linha não fazem nada
            _partitura = Peca.Interruptor("Mostrar partitura", P.VideoComPartitura, sim => { P.VideoComPartitura = sim; SynthSettings.Touch(); Refazer(); }, out var linha); linha.VerticalAlignment = VerticalAlignment.Center;
            var nomeDela = (TextBlock)((Grid)linha).Children[0]; nomeDela.Margin = new Thickness(0, 0, Tokens.Respiro, 0); nomeDela.TextWrapping = TextWrapping.NoWrap;
            _maos = Peca.Botao("BotaoLargo", "Editar mãos (Cores)", null, EditarMaos); _maos.Height = 32; _maos.HorizontalAlignment = HorizontalAlignment.Stretch;
            Kit.Dica(_maos, "Editar mãos (Cores)", "Mostra as notas caindo para você pintar quem toca cada uma (laranja é a mão esquerda e azul, a direita), mudar o tamanho, o lugar e a força delas, criar notas novas, excluir e escolher a velocidade. O vídeo usa o que você escolher.");
            ToolTipService.SetShowOnDisabled(_maos, true);
            // as mesmas duas metades das listas de cima: a partitura embaixo da Música, as mãos embaixo dos Sons
            var opcoes = Kit.Colunas("*", Tokens.Respiro.ToString(), "*"); opcoes.Margin = new Thickness(MusicCard.Lado, Card.Junto, MusicCard.Lado, 0);
            opcoes.Children.Add(linha); opcoes.Children.Add(Kit.Em(_maos, 2));

            RenderOptions.SetBitmapScalingMode(_foto, BitmapScalingMode.HighQuality);
            _vazio = Peca.Fraco("Escolha uma gravação sua ou um arquivo .mid."); _vazio.TextAlignment = TextAlignment.Center;
            _vazio.HorizontalAlignment = HorizontalAlignment.Center; _vazio.VerticalAlignment = VerticalAlignment.Center; _vazio.Margin = new Thickness(12, 0, 12, 0);
            // a prévia ocupa a linha inteira: o que sobra dos lados da imagem tem a mesma cor do fundo dela
            _quadro = new Grid { Margin = new Thickness(MusicCard.Lado, Card.Assunto, MusicCard.Lado, Card.Assunto), ClipToBounds = true, Children = { _palco, _vazio, _foto } };
            _quadro.SizeChanged += (_, _) => Caber();

            _criar = Peca.Botao("BotaoPrincipal", "Criar vídeo", null, Criar); _criar.Height = 32; _criar.HorizontalAlignment = HorizontalAlignment.Stretch;
            _frase = Kit.Fixos(Peca.Fraco()); _frase.TextWrapping = TextWrapping.NoWrap; _frase.TextTrimming = TextTrimming.CharacterEllipsis;
            _cheio = Cores.Pintar(new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }, BackgroundProperty, Tokens.Acento);
            var trilho = Cores.Pintar(new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 6, 0, 0), Child = _cheio }, BackgroundProperty, Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            _cancelar = Peca.Botao("BotaoLargo", "Cancelar", null, () => { _cancelar.IsEnabled = false; _video?.Cancelar(); }); _cancelar.Height = 32; _cancelar.Margin = new Thickness(Card.Assunto, 0, 0, 0);
            _andando = Kit.Colunas("*", "Auto"); _andando.Visibility = Visibility.Collapsed;
            _andando.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _frase, trilho } }); _andando.Children.Add(Kit.Em(_cancelar, 1));
            var pe = new Grid { Margin = new Thickness(MusicCard.Lado, 0, MusicCard.Lado, MusicCard.Lado), Children = { _criar, _andando } };

            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) RowDefinitions.Add(new RowDefinition { Height = h });
            Children.Add(alto); Children.Add(Kit.Em(opcoes, 0, 1)); Children.Add(Kit.Em(_quadro, 0, 2)); Children.Add(Kit.Em(pe, 0, 3));
            Atualizar();
        }

        static StackPanel Coluna(string nome, string explica, Button caixa) => new() { Children = { Card.Rotulo(nome, explica, 0), caixa } };

        /// <summary>A prévia tem sempre a proporção do vídeo, no maior tamanho que couber.</summary>
        void Caber()
        {
            double l = Math.Min(_quadro.ActualWidth, _quadro.ActualHeight * 16 / 9);
            _foto.Width = Math.Floor(l); _foto.Height = Math.Floor(l * 9 / 16);
        }

        // ---------------- escolher ----------------

        public async void Abrindo()
        {
            try { _gravacoes = (await Task.Run(MidiRecorderService.Listar)).Where(g => g.TemMid).Take(Recentes).ToList(); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>Uma gravação acabou de ser feita.</summary>
        public void Chegou(Gravacao g) { if (g.TemMid) _gravacoes.Insert(0, g); }

        void ListarMusicas(Suspensa s)
        {
            s.Item("Abrir arquivo .mid…", false, Abrir);
            var l = _gravacoes.Take(Recentes).ToList();
            if (l.Count > 0) s.Titulo("Suas gravações");
            foreach (var g in l) s.Item(RecorderPage.Quando(g.Quando), g.Mid == _arquivo, () => Escolher(g.Mid, "Gravação de " + g.Quando.ToString("dd-MM HH'h'mm")), Kit.Relogio(g.Segundos));
        }

        void Abrir()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Abrir música", Filter = "Músicas MIDI (*.mid;*.midi)|*.mid;*.midi" };
            if (P.PastaDeMusicas is { } p) d.InitialDirectory = p;
            if (V.Dialogo(d)) Escolher(d.FileName, Path.GetFileNameWithoutExtension(d.FileName));
        }

        /// <summary>Lê a música e desenha um quadro dela, numa linha de fundo.</summary>
        async void Escolher(string arquivo, string nome)
        {
            // a mesma música com outra partitura ou outras mãos: a imagem de antes fica até a nova chegar
            int vez = ++_vez; bool mesma = arquivo == _arquivo && _pronta, partitura = P.VideoComPartitura;
            _arquivo = arquivo; _nome = nome; if (!mesma) { _pronta = false; _foto.Background = null; _vazio.Text = "Lendo a música…"; }
            Atualizar();
            string erro = null; BitmapSource b = null;
            try
            {
                b = await Task.Run(() =>
                {
                    var (_, r, _) = LessonVideo.Ler(arquivo, partitura);
                    using (r) return r.Foto(r.Quadro(r.Zero + r.Antes + 0.2));
                });
            }
            catch (SemSom ex) { erro = ex.Message; }
            catch (Exception ex) { Falha.Registrar(ex); erro = "Não deu para ler este arquivo .mid."; }
            if (vez != _vez) return;
            if (b == null) { _arquivo = _nome = null; _pronta = false; _vazio.Text = erro; Atualizar(); return; }
            _pronta = true; _foto.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill };
            Atualizar();
        }

        void Refazer() { if (_arquivo != null) Escolher(_arquivo, _nome); }

        // ---------------- as mãos ----------------

        async void EditarMaos()
        {
            if (!_pronta || _video != null || _abrindoMaos) return;
            _abrindoMaos = true; string arquivo = _arquivo, nome = _nome;
            try
            {
                // o editor toca com o que está marcado em Sons, como está agora
                var sons = Escolhidos().ConvertAll(i => i.Copia()); foreach (var i in sons) if (i.Origem == OrigemDoSom.Plugin) await V.Motor.GuardarPlugin(i.Id);
                var lida = await Task.Run(() => LessonVideo.Ler(arquivo, false, true));
                if (arquivo != _arquivo || !IsVisible) lida.Quadros.Dispose();
                else V.Guiar(new HandEditor(V, arquivo, nome, lida, sons, guardou => { if (guardou && arquivo == _arquivo) Refazer(); }));
            }
            catch (SemSom ex) { V.Dizer(ex.Message, true); }
            catch (Exception ex) { Falha.Registrar(ex); V.Dizer("Não deu para abrir as notas desta música.", true); }
            _abrindoMaos = false;
        }

        // no Modo Simples a lista de sons do avançado está guardada, não tocando
        static List<Instrumento> Tocando => P.Avancado ? P.Sons : new();
        static bool DoUtilo(int t) => Tocando.Exists(i => i.Origem == OrigemDoSom.Utilo && i.Timbre == t);

        List<Instrumento> Escolhidos()
        {
            // quem está no mudo também fica calado no vídeo
            if (_escolha == null) return Tocando.Count > 0 ? Tocando.Where(i => !i.Mudo).ToList() : new() { new Instrumento { Nome = Timbres.Nomes[0] } };
            var l = Tocando.Where(i => !i.Mudo && _escolha.Contains(i.Id)).ToList();
            for (int t = 0; t < Timbres.Nomes.Length; t++) if (_escolha.Contains("t:" + t) && !DoUtilo(t)) l.Add(new Instrumento { Timbre = t, Nome = Timbres.Nomes[t] });
            return l;
        }

        void ListarSons(Suspensa s)
        {
            _escolha ??= Escolhidos().Select(i => Tocando.Contains(i) ? i.Id : "t:" + i.Timbre).ToHashSet();
            void Linha(string chave, string nome) => s.Marcar(null, nome, _escolha.Contains(chave), sim => { if (sim) _escolha.Add(chave); else _escolha.Remove(chave); Atualizar(); });
            if (Tocando.Count > 0) { s.Titulo("Tocando agora"); foreach (var i in Tocando) if (i.Mudo) s.Marcar(null, i.Nome ?? "Som", false, _ => { }, "No mudo", false); else Linha(i.Id, i.Nome ?? "Som"); s.Titulo("Sons do Utilo"); }
            for (int t = 0; t < Timbres.Nomes.Length; t++) if (!DoUtilo(t)) Linha("t:" + t, Timbres.Nomes[t]);
        }

        // ---------------- criar ----------------

        public bool Criando => _video != null;

        async void Criar()
        {
            if (_video != null || !_pronta || Escolhidos() is not { Count: > 0 } sons) return;
            if (V.Motor.Gravando) { V.Dizer("Pare de gravar para criar o vídeo.", true); return; }
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Salvar vídeo", Filter = "Vídeo MP4 (*.mp4)|*.mp4", DefaultExt = "mp4", AddExtension = true, FileName = _nome + " - tutorial", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) };
            if (!V.Dialogo(d)) return;
            string destino = d.FileName, nome = Path.GetFileName(destino);
            try
            {
                // o vídeo leva o som como ele está agora, também o que foi mexido dentro do plugin
                foreach (var i in sons) if (i.Origem == OrigemDoSom.Plugin) await V.Motor.GuardarPlugin(i.Id);
                if (_video != null) return;
                _relogio = Stopwatch.StartNew(); _cancelar.IsEnabled = true;
                _video = LessonVideo.Atual = new LessonVideo(_arquivo, sons.ConvertAll(i => i.Copia()), destino, P.VideoComPartitura);
                Atualizar(); V.Compassar();
                await _video.Pronto;
                V.Dizer("Vídeo pronto: " + nome, false, "Mostrar na pasta", () => Externo.Mostrar(destino));
            }
            catch (OperationCanceledException) { V.Dizer("O vídeo foi cancelado."); }
            catch (SemSom ex) { V.Dizer(ex.Message, true); }
            catch (Exception ex) { Falha.Registrar(ex); V.Dizer("O vídeo não foi criado.", true); }
            _video = LessonVideo.Atual = null; Atualizar(); V.Compassar();
        }

        // ---------------- à vista ----------------

        public void Atualizar()
        {
            Card.Escrever(_musica, _nome ?? "Escolher música"); _musica.ToolTip = _nome;
            var l = Escolhidos(); Card.Escrever(_sons, l.Count switch { 0 => "Escolher sons", 1 => l[0].Nome ?? "Som", var n => n + " sons juntos" });
            _vazio.Visibility = Peca.Se(!_pronta); _foto.Visibility = _palco.Visibility = Peca.Se(_pronta);
            bool cria = _video != null;
            _criar.Visibility = cria ? Visibility.Hidden : Visibility.Visible; _andando.Visibility = Peca.Se(cria); _musica.IsEnabled = _sons.IsEnabled = _partitura.IsEnabled = !cria; _maos.IsEnabled = _pronta && !cria;
            _criar.IsEnabled = _pronta && l.Count > 0;
            Andar();
        }

        public void Andar()
        {
            if (_video is not { } v) return;
            double q = v.Andamento; _cheio.Width = Math.Max(0, ((FrameworkElement)_cheio.Parent).ActualWidth * q);
            double falta = q > 0.2 ? _relogio.Elapsed.TotalSeconds * (1 - q) / q : -1;
            _frase.Text = v.Cancelado ? "Cancelando…" : (v.NoSom ? "Preparando o som" : $"Criando o vídeo: {q * 100:0}%") + (falta >= 60 ? $", faltam {Math.Ceiling(falta / 60):0} min" : falta >= 0 ? ", falta menos de 1 min" : "");
        }
    }
}
