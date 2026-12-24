using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A configuração de um botão do deck, no lugar da grade e do tamanho dela: o visual (texto, imagem e cor) com a prévia ao lado, e o
    /// áudio. Cada mudança já vale e já é guardada; Concluir ou Esc só voltam para a grade. A cor personalizada é uma segunda página,
    /// no mesmo lugar.
    /// </summary>
    sealed class EditorDoBotao : Grid
    {
        const double Alto = 28, Vao = 6, Grupo = 11, LarguraDaPrevia = 104;
        readonly SoundView _v; readonly Canal _c; readonly Action _fechar;
        readonly Palco _paginas = new();
        readonly Grid _ficha;
        readonly BotaoNaGrade _previa, _previaDaCor;
        readonly Border _miniatura;
        readonly TextBox _texto;
        readonly TextBlock _arquivo, _imagemDiz, _aviso;
        readonly Button _escolheImagem, _tiraImagem, _escolheAudio, _testa, _tiraAudio, _limpa, _semCor, _outraCor;
        readonly CoresProntas _prontas;
        readonly Border _bolinha;
        readonly TextBlock _testar = Kit.Meio("Testar");
        Grid _paginaDaCor; SeletorDeCor _seletor;
        BotaoDoDeck _b;
        Window _janela;
        bool _escrevendo, _copiaImagem, _copiaAudio;
        string _corPendente;

        public int Numero { get; }

        public EditorDoBotao(SoundView v, Canal c, int numero, Action fechar)
        {
            _v = v; _c = c; Numero = numero; _fechar = fechar;
            _previa = Previa(); _previaDaCor = Previa();

            // ---- visual: texto e imagem, com a prévia à direita dos dois ----
            _texto = Kit.Estilo(new TextBox { Height = Alto, MaxLength = Canal.MaxTexto, Tag = "Sem texto", FontSize = 12.5, Padding = new Thickness(8, 3, 8, 4) }, "FieldBox");
            _texto.TextChanged += (_, __) => { if (!_escrevendo) Guardar(_b with { Texto = Canal.Limpo(_texto.Text, Canal.MaxTexto) }); };
            _texto.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _fechar(); } };

            _miniatura = new Border { Width = Alto, Height = Alto, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
            Cores.Pintar(_miniatura, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(_miniatura, Border.BorderBrushProperty, Tokens.CartaoBorda);
            _imagemDiz = Fraco();
            _escolheImagem = B("Escolher", EscolherImagem); _tiraImagem = B("Remover", () => Guardar(_b with { Imagem = null }));
            var imagem = Kit.Colunas("Auto", "*", "Auto");
            imagem.Children.Add(_miniatura); imagem.Children.Add(Kit.Em(_imagemDiz, 1)); imagem.Children.Add(Kit.Em(Kit.Fila(_escolheImagem, _tiraImagem), 2));

            var visual = Kit.Colunas("*", LarguraDaPrevia.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var campos = new StackPanel();
            campos.Children.Add(Linha("Texto", _texto, 0)); campos.Children.Add(Linha("Imagem", imagem, Vao));
            visual.Children.Add(campos);
            _previa.Margin = new Thickness(10, 0, 0, 0);
            visual.Children.Add(Kit.Em(_previa, 1));

            // ---- cor ----
            _prontas = new CoresProntas(x => Guardar(_b with { Cor = CorDoBotao.Texto(x) }));
            _semCor = B("Padrão", () => Guardar(_b with { Cor = null })); _semCor.ToolTip = "Voltar para a cor padrão";
            _bolinha = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            _outraCor = Kit.Botao("Pill", Kit.Fila(_bolinha, Kit.Meio("Personalizada")), null, () => Personalizar(true));
            foreach (var b in new[] { _semCor, _outraCor }) { b.Height = 24; b.Margin = new Thickness(0, b == _semCor ? 0 : 3, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; }
            var cor = Kit.Colunas("Auto", "14", "*");
            cor.Children.Add(_prontas); cor.Children.Add(Kit.Em(new StackPanel { Children = { _semCor, _outraCor }, VerticalAlignment = VerticalAlignment.Center }, 2));

            // ---- áudio ----
            _arquivo = Fraco();
            _escolheAudio = B("Escolher", EscolherAudio);
            _testa = Kit.Botao("Pill", _testar, null, Testar); _testa.Height = Alto; _testa.MinWidth = 62; _testa.Margin = new Thickness(Vao, 0, 0, 0);
            _tiraAudio = B("Remover", () => Guardar(_b with { Audio = null }));
            var audio = Kit.Colunas("*", "Auto");
            audio.Children.Add(_arquivo); audio.Children.Add(Kit.Em(Kit.Fila(_escolheAudio, _testa, _tiraAudio), 1));

            // ---- rodapé ----
            _limpa = B("Limpar botão", () => Guardar(new BotaoDoDeck(Numero))); _limpa.Margin = default;
            _aviso = Kit.Texto("", "Aviso"); _aviso.Tag = "atencao"; _aviso.VerticalAlignment = VerticalAlignment.Center; _aviso.HorizontalAlignment = HorizontalAlignment.Right;
            var rodape = Kit.Colunas("Auto", "12", "*");
            rodape.Children.Add(_limpa); rodape.Children.Add(Kit.Em(_aviso, 2));

            _ficha = Pagina(Cabecalho(Kit.Meio($"Botão #{numero}")), new StackPanel
            {
                Children = { visual, Linha("Cor", cor, Grupo), Linha("Áudio", audio, Grupo) },
            }, rodape);
            _paginas.Trocar(_ficha, 0);
            Children.Add(_paginas);
            Background = Brushes.Transparent;
            Loaded += (_, __) => { if (_janela == null && (_janela = Window.GetWindow(this)) != null) _janela.PreviewKeyDown += Tecla; };
            Atualizar();
        }

        // ---------------- peças ----------------

        static Button B(string texto, Action clique) { var b = Kit.Botao("Pill", Kit.Meio(texto), null, clique); b.Height = Alto; b.Margin = new Thickness(Vao, 0, 0, 0); return b; }
        static TextBlock Fraco() => Cores.Pintar(new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
        BotaoNaGrade Previa() => new(Numero, _ => { }, _ => { }) { IsHitTestVisible = false };

        /// <summary>O título na esquerda e Concluir na direita: igual nas duas páginas.</summary>
        Grid Cabecalho(params UIElement[] titulo)
        {
            foreach (var t in titulo.OfType<TextBlock>()) { t.FontSize = 14; t.FontWeight = FontWeights.SemiBold; }
            var pronto = Kit.Botao("AccentPill", Kit.Meio("Concluir"), null, _fechar); pronto.Height = Alto;
            var g = Kit.Colunas("*", "Auto");
            g.Children.Add(Kit.Fila(titulo)); g.Children.Add(Kit.Em(pronto, 1));
            return g;
        }

        /// <summary>O cabeçalho em cima, o rodapé embaixo e o meio no que sobra.</summary>
        static Grid Pagina(UIElement cabecalho, FrameworkElement meio, UIElement rodape)
        {
            var g = new Grid { Background = Brushes.Transparent };
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            if (rodape != null) meio.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(cabecalho); g.Children.Add(Kit.Em(meio, 0, 1));
            if (rodape != null) g.Children.Add(Kit.Em(rodape, 0, 2));
            return g;
        }

        static Grid Linha(string nome, UIElement controle, double cima)
        {
            var g = Kit.Colunas("60", "*"); g.Margin = new Thickness(0, cima, 0, 0);
            g.Children.Add(new TextBlock { Text = nome, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(Kit.Em(controle, 1));
            return g;
        }

        // ---------------- teclado ----------------

        /// <summary>Saiu da tela: para de ouvir o teclado da janela.</summary>
        public void Soltar() { LevarCor(); if (_janela != null) { _janela.PreviewKeyDown -= Tecla; _janela = null; } }

        void Tecla(object s, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || !IsVisible || MenuDeContexto.Aberto) return;
            // digitando o valor de um dial ou outro título, o Esc é de quem está com o teclado
            if (Keyboard.FocusedElement is DialBase or TextBox && !IsAncestorOf((DependencyObject)Keyboard.FocusedElement)) return;
            e.Handled = true;
            if (NaCor) Personalizar(false); else _fechar();
        }

        // ---------------- cor personalizada ----------------

        bool NaCor => _paginaDaCor != null && _paginas.Atual == _paginaDaCor;

        void Personalizar(bool sim)
        {
            if (!sim) { LevarCor(); _paginas.Trocar(_ficha, -1); Atualizar(); return; }
            if (_paginaDaCor == null)
            {
                _seletor = new SeletorDeCor(_previaDaCor) { Margin = new Thickness(0, 10, 0, 0) };
                _seletor.Mudou += Arrastou;
                var volta = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Voltar, 12), "Voltar", () => Personalizar(false)); volta.Margin = new Thickness(-6, 0, 6, 0);
                _paginaDaCor = Pagina(Cabecalho(volta, Kit.Meio("Cor personalizada")), _seletor, null);
            }
            _seletor.Por(CorDoBotao.Ler(_b.Cor) ?? CorDoBotao.Prontas[9].Cor);
            _previaDaCor.Acertar(_b, 0);
            _paginas.Trocar(_paginaDaCor, 1);
        }

        /// <summary>A prévia acompanha cada movimento; o botão é guardado quando a tela tem um respiro, com a última cor.</summary>
        void Arrastou(Color c)
        {
            bool espera = _corPendente != null;
            _corPendente = CorDoBotao.Texto(c);
            _previaDaCor.Acertar(_b with { Cor = _corPendente }, 0);
            if (!espera) Dispatcher.BeginInvoke(LevarCor, DispatcherPriority.Background);
        }

        void LevarCor()
        {
            if (_corPendente is not { } cor) return;
            _corPendente = null;
            Guardar(_c.Botao(Numero) with { Cor = cor });
        }

        // ---------------- arquivos ----------------

        void Guardar(BotaoDoDeck b) { if (b == _b) return; _aviso.Text = ""; _v.PorBotao(_c, b); }

        async void EscolherImagem()
        {
            try
            {
                var f = new Microsoft.Win32.OpenFileDialog { Title = $"Imagem do botão {Numero}", Filter = ImagensDoDeck.Filtro, CheckFileExists = true };
                if (_v.Dialogo(f) != true) return;
                Copiando(imagem: true);
                var g = await MidiaDoDeck.GuardarImagem(f.FileName);
                _copiaImagem = false;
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
                if (!FonteArquivo.Aceita(f.FileName)) { _aviso.Text = "Só áudio: mp3, wav, flac, ogg ou m4a"; return; }
                Copiando(imagem: false);
                var g = await MidiaDoDeck.GuardarAudio(f.FileName);
                _copiaAudio = false;
                Receber(g, b => b with { Audio = g.Caminho, AudioNome = g.Nome });
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        void Copiando(bool imagem)
        {
            _aviso.Text = "";
            if (imagem) _copiaImagem = true; else _copiaAudio = true;
            _b = null; Atualizar();
        }

        /// <summary>
        /// A cópia terminou: só agora o botão troca de arquivo, então um erro nunca tira o que já funcionava. Vale também se o editor já
        /// fechou; se o deck foi apagado nesse meio tempo, a cópia também é.
        /// </summary>
        void Receber(MidiaDoDeck.Guardado g, Func<BotaoDoDeck, BotaoDoDeck> f)
        {
            if (g.Erro == null)
            {
                bool vale = Store.Mesa.Achar(_c.Id) == _c;
                if (vale) _v.PorBotao(_c, f(_c.Botao(Numero)));
                MidiaDoDeck.Chegou(g);
                if (!vale) MidiaDoDeck.Soltar(g.Caminho);
            }
            _b = null; Atualizar();
            _aviso.Text = g.Erro ?? "";
        }

        // ---------------- estado ----------------

        bool Tocando => _c.Tocando && _c.BotaoDaVez == Numero;
        void Testar() { if (Tocando) _v.Tocar(_c, false); else _v.TocarBotao(_c, Numero); }

        public void Atualizar()
        {
            _testar.Text = Tocando ? "Parar" : "Testar";
            var b = _c.Botao(Numero);
            _previa.Acertar(b, 0);
            if (b == _b) return;
            bool outra = _b?.Imagem != b.Imagem || _b == null;
            _b = b;
            if (Canal.Limpo(_texto.Text, Canal.MaxTexto) != b.Texto) { _escrevendo = true; _texto.Text = b.Texto ?? ""; _escrevendo = false; }
            var cor = CorDoBotao.Ler(b.Cor);
            bool pronta = _prontas.Marcar(cor), minha = cor != null && !pronta;
            _bolinha.Background = minha ? Tokens.Pincel(cor.Value) : Arco;
            _outraCor.Tag = minha ? "on" : null;

            bool sumiu = MidiaDoDeck.Sumiu(b.Audio);
            Dizer(_arquivo, _copiaAudio ? "Copiando…" : sumiu ? "Arquivo não encontrado" : b.Arquivo ?? "Nenhum", sumiu && !_copiaAudio);
            _arquivo.ToolTip = b.Arquivo;
            sumiu = MidiaDoDeck.Sumiu(b.Imagem);
            Dizer(_imagemDiz, _copiaImagem ? "Copiando…" : sumiu ? "Arquivo não encontrado" : b.Imagem == null ? "Nenhuma" : b.ImagemNome ?? "Imagem", sumiu && !_copiaImagem);
            _imagemDiz.ToolTip = b.Imagem == null ? null : b.ImagemNome;

            _escolheImagem.IsEnabled = !_copiaImagem; _escolheAudio.IsEnabled = !_copiaAudio;
            _tiraImagem.Visibility = b.Imagem == null ? Visibility.Collapsed : Visibility.Visible; _tiraImagem.IsEnabled = !_copiaImagem;
            _testa.Visibility = _tiraAudio.Visibility = b.Audio == null ? Visibility.Collapsed : Visibility.Visible; _tiraAudio.IsEnabled = !_copiaAudio;
            _semCor.IsEnabled = b.Cor != null;
            _limpa.IsEnabled = !b.Vazio && !_copiaImagem && !_copiaAudio;
            if (outra) _ = Mostrar(b);
        }

        /// <summary>O que o "Personalizada" mostra enquanto a cor não é uma dela: as cores em volta da roda.</summary>
        static readonly Brush Arco = Roda();
        static Brush Roda()
        {
            var b = new LinearGradientBrush(new GradientStopCollection(new[] { 0, 45, 130, 200, 270, 320 }.Select((m, i) => new GradientStop(CorDoBotao.DeHsb(m, 0.72, 0.95), i / 5.0))), 45);
            b.Freeze();
            return b;
        }

        static void Dizer(TextBlock t, string texto, bool atencao) { t.Text = texto; Cores.Pintar(t, TextBlock.ForegroundProperty, atencao ? Color.FromRgb(0xF2, 0xC6, 0x61) : Tokens.TextoFraco); }

        async Task Mostrar(BotaoDoDeck b)
        {
            var i = b.Imagem == null ? null : await ImagensDoDeck.Ler(b.Imagem);
            if (_b?.Imagem != b.Imagem) return;
            _miniatura.Child = i == null ? null : BotaoNaGrade.Quadro(i, 3, 2);
            _miniatura.Visibility = b.Imagem == null ? Visibility.Collapsed : Visibility.Visible;
            if (b.Imagem != null && i == null) MidiaDoDeck.Marcar(b.Imagem);
        }
    }
}
