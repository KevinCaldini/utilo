using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A configuração de um botão do deck, no lugar da grade e do tamanho dela, em três blocos: o visual (com a prévia), a cor e o áudio.
    /// Tudo é rascunho: o botão guardado só muda em Concluir. Os arquivos escolhidos já são copiados, mas ficam reservados até o fim, e os
    /// que o botão não usar são apagados. A cor personalizada é uma segunda página, no mesmo lugar.
    /// </summary>
    sealed class EditorDoBotao : Grid
    {
        const double Alto = 28, Vao = 8;
        readonly SoundView _v; readonly Canal _c; readonly Action _fechar; readonly Action<string> _recado;
        readonly Palco _paginas = new();
        readonly Grid _ficha;
        readonly BotaoNaGrade _previa, _previaDaCor;
        readonly TextBox _texto;
        readonly TextBlock _arquivo = Fraco(), _imagemDiz = Fraco(), _titulo = Kit.Meio(""), _testar = Kit.Meio("Testar"), _escolher = Kit.Meio("");
        readonly Button _escolheImagem, _tiraImagem, _escolheAudio, _testa, _tiraAudio, _limpa, _semCor, _outraCor;
        readonly CoresProntas _prontas;
        readonly Border _bolinha;
        readonly List<Comandos> _comandos = new();
        readonly List<MidiaDoDeck.Guardado> _novos = new();
        Grid _paginaDaCor; SeletorDeCor _seletor;
        BotaoDoDeck _salvo, _b;         // como está guardado e como ficou na edição
        Window _janela;
        bool _escrevendo, _copiaImagem, _copiaAudio, _fechado, _testando;
        int _vezDeAntes;

        public int Numero { get; }
        /// <summary>Há algo para guardar? Desfazer à mão volta a dar falso.</summary>
        public bool Mudado => _b != _salvo;

        /// <param name="recado">Mostra um aviso na linha de situação do cartão.</param>
        public EditorDoBotao(SoundView v, Canal c, int numero, Action fechar, Action<string> recado)
        {
            _v = v; _c = c; Numero = numero; _fechar = fechar; _recado = recado;
            _salvo = _b = c.Botao(numero);
            _previa = Previa(); _previaDaCor = Previa();

            // ---- visual: a prévia, o texto e a imagem ----
            _texto = Kit.Estilo(new TextBox { Height = Alto, MaxLength = Canal.MaxTexto, Tag = "Texto do botão", FontSize = 12.5, Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(0, Vao, 0, 6) }, "FieldBox");
            _texto.TextChanged += (_, __) => { if (!_escrevendo) Mudar(_b with { Texto = Canal.Limpo(_texto.Text, Canal.MaxTexto) }); };
            _texto.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; if (Mudado) Concluir(); else Sair(); } };
            _escolheImagem = B(_escolher, EscolherImagem);
            _tiraImagem = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Tirar, 11), "Remover imagem", () => Mudar(_b with { Imagem = null })); _tiraImagem.Margin = new Thickness(4, 0, 0, 0);
            var imagem = Kit.Colunas("*", "Auto");
            imagem.Children.Add(_escolheImagem); imagem.Children.Add(Kit.Em(_tiraImagem, 1));
            var visual = Linhas("*", "Auto", "Auto");
            visual.Children.Add(_previa); visual.Children.Add(Kit.Em(_texto, 0, 1)); visual.Children.Add(Kit.Em(imagem, 0, 2));

            // ---- cor ----
            _prontas = new CoresProntas(x => Mudar(_b with { Cor = CorDoBotao.Texto(x) })) { VerticalAlignment = VerticalAlignment.Top };
            _semCor = B(Kit.Meio("Padrão"), () => Mudar(_b with { Cor = null })); _semCor.ToolTip = "Voltar para a cor padrão";
            _bolinha = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            _outraCor = B(Kit.Fila(_bolinha, Kit.Meio("Personalizada")), () => Personalizar(true));
            var quais = Kit.Colunas("2*", "6", "3*"); quais.VerticalAlignment = VerticalAlignment.Bottom;
            quais.Children.Add(_semCor); quais.Children.Add(Kit.Em(_outraCor, 2));
            var cor = new Grid { Children = { _prontas, quais } };

            // ---- áudio ----
            _escolheAudio = B(Kit.Meio("Escolher"), EscolherAudio); _testa = B(_testar, Testar); _tiraAudio = B(Kit.Meio("Remover"), () => Mudar(_b with { Audio = null }));
            var audio = Kit.Colunas("*", "6", "*", "6", "*");
            audio.Children.Add(_escolheAudio); audio.Children.Add(Kit.Em(_testa, 2)); audio.Children.Add(Kit.Em(_tiraAudio, 4));

            // ---- os blocos: o visual à esquerda, com o "Limpar botão" no canto embaixo dele, e a cor e o áudio à direita ----
            _limpa = Kit.Botao("BotaoTexto", Kit.Meio("Limpar botão"), "Tirar o texto, a imagem, a cor e o áudio", () => Mudar(new BotaoDoDeck(Numero)));
            _limpa.HorizontalAlignment = HorizontalAlignment.Left; _limpa.Margin = new Thickness(0, 6, 0, 0);
            var esquerda = Linhas("*", "Auto");
            esquerda.Children.Add(Bloco("Visual", _imagemDiz, visual)); esquerda.Children.Add(Kit.Em(_limpa, 0, 1));
            var direita = Linhas("*", Vao.ToString(System.Globalization.CultureInfo.InvariantCulture), "Auto");
            direita.Children.Add(Bloco("Cor do botão", null, cor)); direita.Children.Add(Kit.Em(Bloco("Áudio", _arquivo, audio), 0, 2));
            var blocos = Kit.Colunas("*", "8", "250"); blocos.Margin = new Thickness(0, Vao, 0, 0);
            blocos.Children.Add(esquerda); blocos.Children.Add(Kit.Em(direita, 2));

            _ficha = Pagina(blocos, _titulo);
            _paginas.Trocar(_ficha, 0);
            Children.Add(_paginas);
            Background = Brushes.Transparent;
            // a tela muda de janela ao soltar e ao acoplar, e o editor vai junto
            Loaded += (_, __) => Ouvir(Window.GetWindow(this));
            Mostrar();
        }

        // ---------------- peças ----------------

        static Button B(UIElement conteudo, Action clique) { var b = Kit.Botao("PilulaCurta", conteudo, null, clique); b.Height = Alto; return b; }
        static TextBlock Fraco() => Cores.Pintar(new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
        BotaoNaGrade Previa() => new(Numero, _ => { }, _ => { }) { IsHitTestVisible = false };

        static Grid Linhas(params string[] alturas)
        {
            var g = new Grid();
            var c = new GridLengthConverter();
            foreach (var h in alturas) g.RowDefinitions.Add(new RowDefinition { Height = (GridLength)c.ConvertFromInvariantString(h) });
            return g;
        }

        /// <summary>Um quadro com o nome em cima, o que está escolhido na ponta dele e o conteúdo no resto da altura.</summary>
        static Border Bloco(string nome, TextBlock escolhido, UIElement conteudo)
        {
            var topo = Kit.Colunas("Auto", "*"); topo.Height = 16; topo.Margin = new Thickness(0, 0, 0, Vao);
            topo.Children.Add(new TextBlock { Text = nome, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            if (escolhido != null) { escolhido.Margin = new Thickness(10, 0, 0, 0); topo.Children.Add(Kit.Em(escolhido, 1)); }
            var g = Linhas("Auto", "*");
            g.Children.Add(topo); g.Children.Add(Kit.Em(conteudo, 0, 1));
            var b = new Border { Child = g, Padding = new Thickness(10, 9, 10, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
            Cores.Pintar(b, Border.BackgroundProperty, Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)); Cores.Pintar(b, Border.BorderBrushProperty, Tokens.CartaoBorda);
            return b;
        }

        /// <summary>O título na esquerda e os comandos na direita, iguais nas duas páginas, e o meio no que sobra.</summary>
        Grid Pagina(UIElement meio, params UIElement[] titulo)
        {
            foreach (var t in titulo.OfType<TextBlock>()) { t.FontSize = 14; t.FontWeight = FontWeights.SemiBold; }
            var comandos = new Comandos(Sair, Descartar, Concluir);
            _comandos.Add(comandos);
            var cab = Kit.Colunas("*", "Auto");
            cab.Children.Add(Kit.Fila(titulo)); cab.Children.Add(Kit.Em(comandos, 1));
            var g = Linhas("Auto", "*"); g.Background = Brushes.Transparent;
            g.Children.Add(cab); g.Children.Add(Kit.Em(meio, 0, 1));
            return g;
        }

        /// <summary>Sem mudança, só Sair. Com mudança, Descartar alterações e Concluir no lugar dele.</summary>
        sealed class Comandos : Grid
        {
            readonly Button _sair, _concluir;
            readonly StackPanel _mudou;
            bool? _sujo;

            public Comandos(Action sair, Action descartar, Action concluir)
            {
                _sair = Kit.Botao("Pill", Kit.Meio("Sair"), null, sair);
                var fora = Kit.Botao("BotaoDescartar", ComIcone(Icone.Lixeira, "Descartar alterações"), null, descartar);
                _concluir = Kit.Botao("AccentPill", ComIcone(Icone.Salvar, "Concluir"), null, concluir);
                foreach (var b in new[] { _sair, fora, _concluir }) b.Height = Alto;
                _concluir.Margin = new Thickness(6, 0, 0, 0);
                _mudou = Kit.Fila(fora, _concluir);
                _sair.HorizontalAlignment = HorizontalAlignment.Right;
                Children.Add(_sair); Children.Add(_mudou);
            }

            static StackPanel ComIcone(string glifo, string texto) { var i = Kit.Glifo(glifo, 13); i.Margin = new Thickness(0, 0, 7, 0); return Kit.Fila(i, Kit.Meio(texto)); }

            /// <param name="pode">Falso: um arquivo ainda está sendo copiado.</param>
            public void Mostrar(bool sujo, bool pode)
            {
                _concluir.IsEnabled = pode; _concluir.Opacity = pode ? 1 : 0.5;
                if (sujo == _sujo) return;
                bool suave = _sujo != null;
                _sujo = sujo;
                _sair.Visibility = sujo ? Visibility.Collapsed : Visibility.Visible; _mudou.Visibility = sujo ? Visibility.Visible : Visibility.Collapsed;
                if (suave) (sujo ? (UIElement)_mudou : _sair).BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        // ---------------- sair ----------------

        void Sair() => _fechar();
        void Descartar() => _fechar();

        void Concluir()
        {
            if (_copiaImagem || _copiaAudio) return;
            PararTeste();
            if (Mudado) _v.PorBotao(_c, _b);
            _fechar();
        }

        /// <summary>
        /// Saiu da tela de vez. O que não foi guardado se perde aqui: o teste para, e das cópias novas só ficam as que algum botão usa.
        /// </summary>
        public void Soltar()
        {
            if (_fechado) return;
            _fechado = true;
            PararTeste();
            Ouvir(null);
            foreach (var g in _novos) { MidiaDoDeck.Chegou(g); MidiaDoDeck.Soltar(g.Caminho); }
            _novos.Clear();
        }

        // ---------------- teclado ----------------

        void Ouvir(Window w)
        {
            if (_fechado) w = null;
            if (w == _janela) return;
            if (_janela != null) _janela.PreviewKeyDown -= Tecla;
            _janela = w;
            if (_janela != null) _janela.PreviewKeyDown += Tecla;
        }

        void Tecla(object s, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || !IsVisible || MenuDeContexto.Aberto) return;
            // digitando o valor de um dial ou outro título, o Esc é de quem está com o teclado
            if (Keyboard.FocusedElement is DialBase or TextBox && !IsAncestorOf((DependencyObject)Keyboard.FocusedElement)) return;
            e.Handled = true;
            // o Esc nunca joga fora o que foi mudado
            if (NaCor) Personalizar(false); else if (!Mudado) Sair(); else _recado("Conclua ou descarte as alterações para sair");
        }

        // ---------------- cor personalizada ----------------

        bool NaCor => _paginaDaCor != null && _paginas.Atual == _paginaDaCor;

        void Personalizar(bool sim)
        {
            if (!sim) { _paginas.Trocar(_ficha, -1); return; }
            if (_paginaDaCor == null)
            {
                _seletor = new SeletorDeCor(_previaDaCor) { Margin = new Thickness(0, 10, 0, 0) };
                _seletor.Mudou += c => Mudar(_b with { Cor = CorDoBotao.Texto(c) });
                var volta = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Voltar, 12), "Voltar", () => Personalizar(false)); volta.Margin = new Thickness(-6, 0, 6, 0);
                _paginaDaCor = Pagina(_seletor, volta, Kit.Meio("Cor personalizada"));
            }
            _seletor.Por(CorDoBotao.Ler(_b.Cor) ?? CorDoBotao.Prontas[9].Cor);
            Mostrar();
            _paginas.Trocar(_paginaDaCor, 1);
        }

        // ---------------- arquivos ----------------

        async void EscolherImagem()
        {
            try
            {
                var f = new Microsoft.Win32.OpenFileDialog { Title = $"Imagem do botão {Numero}", Filter = ImagensDoDeck.Filtro, CheckFileExists = true };
                if (_v.Dialogo(f) != true) return;
                Copiando(imagem: true, true);
                var g = await MidiaDoDeck.GuardarImagem(f.FileName);
                Copiando(imagem: true, false);
                Receber(g, b => b with { Imagem = g.Caminho, ImagemNome = g.Nome });
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        async void EscolherAudio()
        {
            try
            {
                var f = new Microsoft.Win32.OpenFileDialog
                {
                    Title = $"Áudio do botão {Numero}", CheckFileExists = true,
                    Filter = "Áudio (mp3, wav, flac, ogg, m4a)|" + string.Join(";", FonteArquivo.Extensoes.Select(x => "*" + x)),
                };
                if (_v.Dialogo(f) != true) return;
                // o nome pode ser digitado à mão na caixa do Windows, fora do filtro
                if (!FonteArquivo.Aceita(f.FileName)) { _recado("Só áudio: mp3, wav, flac, ogg ou m4a"); return; }
                Copiando(imagem: false, true);
                var g = await MidiaDoDeck.GuardarAudio(f.FileName);
                Copiando(imagem: false, false);
                Receber(g, b => b with { Audio = g.Caminho, AudioNome = g.Nome });
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        void Copiando(bool imagem, bool sim)
        {
            if (imagem) _copiaImagem = sim; else _copiaAudio = sim;
            Mostrar();
        }

        /// <summary>
        /// A cópia terminou: só agora o rascunho troca de arquivo, então um erro nunca tira o que já funcionava. Se o editor já fechou, a
        /// cópia é apagada.
        /// </summary>
        void Receber(MidiaDoDeck.Guardado g, Func<BotaoDoDeck, BotaoDoDeck> f)
        {
            if (g.Erro != null) { if (!_fechado) _recado(g.Erro); return; }
            if (_fechado) { MidiaDoDeck.Chegou(g); MidiaDoDeck.Soltar(g.Caminho); return; }
            _novos.Add(g);
            MidiaDoDeck.Apareceu(g.Caminho);
            Mudar(f(_b));
        }

        // ---------------- testar ----------------

        bool Tocando => _c.Tocando && _c.BotaoDaVez == Numero && _c.Arquivo == _b.Audio;

        void Testar()
        {
            if (Tocando) { _v.Tocar(_c, false); return; }
            if (!_testando) { _testando = true; _vezDeAntes = _c.BotaoDaVez; }
            _v.TocarArquivo(_c, Numero, _b.Audio, true);
        }

        /// <summary>O som do teste para, e o player volta ao botão que mostrava antes dele.</summary>
        public void PararTeste()
        {
            if (!_testando) return;
            _testando = false;
            if (_c.BotaoDaVez != Numero) return;       // já tocaram outro botão
            _c.Tocando = false;
            var antes = _c.Botao(_vezDeAntes);
            _v.TocarArquivo(_c, antes.Audio == null ? 0 : antes.Numero, antes.Audio, false);
        }

        // ---------------- estado ----------------

        void Mudar(BotaoDoDeck b)
        {
            b = b.Limpo();
            if (b == _b) return;
            if (b.Audio != _b.Audio) PararTeste();
            _b = b;
            Mostrar();
        }

        /// <summary>O motor ou outro cartão mexeu em alguma coisa.</summary>
        public void Atualizar()
        {
            var agora = _c.Botao(Numero);
            if (agora != _salvo)
            {
                // o botão guardado mudou por fora (a mesma mesa em Favoritos, a migração): o que não foi mexido aqui acompanha
                var velho = _salvo;
                _salvo = agora;
                _b = (agora with
                {
                    Texto = _b.Texto == velho.Texto ? agora.Texto : _b.Texto, Cor = _b.Cor == velho.Cor ? agora.Cor : _b.Cor,
                    Imagem = _b.Imagem == velho.Imagem ? agora.Imagem : _b.Imagem, ImagemNome = _b.Imagem == velho.Imagem ? agora.ImagemNome : _b.ImagemNome,
                    Audio = _b.Audio == velho.Audio ? agora.Audio : _b.Audio, AudioNome = _b.Audio == velho.Audio ? agora.AudioNome : _b.AudioNome,
                }).Limpo();
            }
            Mostrar();
        }

        void Mostrar()
        {
            var b = _b;
            _titulo.Text = (_salvo.Vazio ? "Novo botão #" : "Botão #") + Numero;
            _testar.Text = Tocando ? "Parar" : "Testar";
            foreach (var x in _comandos) x.Mostrar(Mudado, !_copiaImagem && !_copiaAudio);
            _previa.Acertar(b, 0); _previaDaCor.Acertar(b, 0);
            if (Canal.Limpo(_texto.Text, Canal.MaxTexto) != b.Texto) { _escrevendo = true; _texto.Text = b.Texto ?? ""; _escrevendo = false; }

            var cor = CorDoBotao.Ler(b.Cor);
            bool minha = !_prontas.Marcar(cor) && cor != null;
            _bolinha.Background = minha ? Tokens.Pincel(cor.Value) : Arco;
            _outraCor.Tag = minha ? "on" : null;
            _semCor.IsEnabled = b.Cor != null;

            Dizer(_arquivo, _copiaAudio, b.Audio, b.Arquivo, "Sem áudio");
            Dizer(_imagemDiz, _copiaImagem, b.Imagem, b.ImagemNome ?? "Imagem", "Sem imagem");
            _escolher.Text = b.Imagem == null ? "Escolher imagem" : "Trocar imagem";
            _escolheImagem.IsEnabled = _tiraImagem.IsEnabled = !_copiaImagem; _escolheAudio.IsEnabled = _tiraAudio.IsEnabled = !_copiaAudio;
            _tiraImagem.Visibility = b.Imagem == null ? Visibility.Collapsed : Visibility.Visible;
            _testa.Visibility = _tiraAudio.Visibility = b.Audio == null ? Visibility.Collapsed : Visibility.Visible;
            SetColumnSpan(_escolheAudio, b.Audio == null ? 5 : 1);
            // só para quem já existe; um botão novo não tem o que limpar
            _limpa.Visibility = _salvo.Vazio ? Visibility.Collapsed : Visibility.Visible;
            _limpa.IsEnabled = !b.Vazio && !_copiaImagem && !_copiaAudio;
        }

        /// <summary>O que o "Personalizada" mostra enquanto a cor não é uma dela: as cores em volta da roda.</summary>
        static readonly Brush Arco = Roda();
        static Brush Roda()
        {
            var b = new LinearGradientBrush(new GradientStopCollection(new[] { 0, 45, 130, 200, 270, 320 }.Select((m, i) => new GradientStop(CorDoBotao.DeHsb(m, 0.72, 0.95), i / 5.0))), 45);
            b.Freeze();
            return b;
        }

        static void Dizer(TextBlock t, bool copiando, string caminho, string nome, string nada)
        {
            bool sumiu = !copiando && MidiaDoDeck.Sumiu(caminho);
            t.Text = copiando ? "Copiando…" : sumiu ? "Arquivo não encontrado" : caminho == null ? nada : nome;
            t.ToolTip = caminho == null ? null : nome;
            Cores.Pintar(t, TextBlock.ForegroundProperty, sumiu ? Color.FromRgb(0xF2, 0xC6, 0x61) : Tokens.TextoFraco);
        }
    }
}
