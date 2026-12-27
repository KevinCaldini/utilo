using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Aba Cenas: tudo da cena escolhida num cartão só, em partes: o que ela mostra, o fundo, como ela entra e o atalho que a chama. Escolher outra cena, em
    /// cima da prévia, troca o que está aqui.
    /// </summary>
    sealed class BlocoDaCena : Bloco
    {
        static readonly (string Cor, string Nome)[] Fundos = { ("#000000", "Preto"), ("#1C1C1E", "Grafite"), ("#3A3A3C", "Cinza"), ("#FFFFFF", "Branco"), ("#10243E", "Azul"), ("#2B1A3F", "Roxo"), ("#00B140", "Verde de recorte") };
        readonly UtiloRecordView _v; readonly TextBlock _titulo; readonly TextBox _nome; readonly FrameworkElement _campoNome, _linhaTela, _linhaCam, _linhaCheia, _daTela; readonly Button _excluir, _encher;
        readonly CheckBox _tela, _cam, _cheia; readonly SeletorDeFonte _fonte; readonly StackPanel _fundos = new() { Orientation = Orientation.Horizontal }; readonly ParteDaTransicao _entrada; readonly CaixaDeAtalho _atalho;

        public BlocoDaCena(UtiloRecordView v)
        {
            _v = v;
            _titulo = Peca.Titulo(""); _titulo.FontSize = 13.5; _titulo.Margin = default; _titulo.VerticalAlignment = VerticalAlignment.Center; _titulo.TextTrimming = TextTrimming.CharacterEllipsis;
            _excluir = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 13), "Excluir esta cena", () => Cenas.Excluir(A.Atual)); _excluir.Width = _excluir.Height = 28;
            var topo = Kit.Colunas("*", "Auto"); topo.MinHeight = 28; topo.Margin = new Thickness(0, 0, 0, 8); topo.Children.Add(_titulo); topo.Children.Add(Kit.Em(_excluir, 1));

            _nome = Pecas.Texto(t => Escolhas.Mudar(a => a.Atual.Nome = string.IsNullOrWhiteSpace(t) ? "Cena" : t.Trim()), 24); _campoNome = Pecas.Campo("Nome", _nome, null, true); _campoNome.Margin = new Thickness(0, 0, 0, 8);
            _tela = Pecas.Chave("Mostrar a tela", x => Escolhas.Mudar(a => { a.Atual.Tela = x; if (!x && !a.Atual.Cam) { a.Atual.Cam = true; a.WebcamLigada = true; } }), out _linhaTela, Pecas.Info("Mostrar a tela", "A tela, a janela ou a região que esta cena grava. Na prévia, arraste para mover e puxe um canto para mudar o tamanho."));
            _fonte = new SeletorDeFonte(v, true); _fonte.Margin = new Thickness(0, 6, 0, 4);
            _encher = Kit.Botao("BotaoLargo", Peca.ComIcone("\uE9A6", "Voltar a ocupar a imagem toda", 13), null, () => Escolhas.Mudar(a => a.Atual.LugarDaTela.Encher())); _encher.Margin = new Thickness(0, 4, 0, 4);
            _daTela = Pecas.Grupo(_fonte, _encher);
            _cam = Pecas.Chave("Mostrar a webcam", x => Escolhas.Mudar(a => { a.Atual.Cam = x; if (x) a.WebcamLigada = true; else a.Atual.Tela = true; }), out _linhaCam, Pecas.Info("Mostrar a webcam", "Só diz se esta cena mostra a webcam. Ela continua ligada nas outras."));
            _cheia = Pecas.Chave("Webcam na imagem inteira", x => Escolhas.Mudar(a =>
            {
                var c = a.Atual; c.CamCheia = x; if (!x && c.W >= 0.99) { var m = a.Cenas.First(y => y.Id == "ambas"); (c.X, c.Y, c.W, c.H) = (m.X, m.Y, m.W, m.H); }
            }), out _linhaCheia, Pecas.Info("Webcam na imagem inteira", "A webcam ocupa tudo, sem máscara, por cima da tela."));
            foreach (var (cor, nome) in Fundos) _fundos.Children.Add(Bolinha(cor, nome));
            _entrada = new ParteDaTransicao(v); _atalho = new CaixaDeAtalho("", 200);
            var ir = Kit.Colunas("*", "Auto"); ir.Children.Add(Pecas.Nome("Ir para esta cena")); ir.Children.Add(Kit.Em(_atalho, 1));

            Cartao = Peca.Cartao(topo, _campoNome, _linhaTela, _daTela, _linhaCam, _linhaCheia,
                Pecas.Parte("Fundo", Pecas.Info("Fundo", "A cor que aparece em volta da tela quando ela não ocupa a imagem toda."), _fundos),
                Pecas.Parte("Como esta cena entra", Pecas.Info("Como esta cena entra", "A animação que toca quando você vem de outra cena para esta. Cada cena tem a dela."), _entrada),
                Pecas.Parte("Atalho global", Pecas.Info("Atalho global", "Troca para esta cena de qualquer programa, também no meio da gravação, com a animação dela."), ir));
        }

        /// <summary>Uma cor de fundo: é dado, e não tema. O anel azul marca a escolhida.</summary>
        static Border Bolinha(string cor, string nome)
        {
            var dentro = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Background = Tokens.Pincel((Color)ColorConverter.ConvertFromString(cor)) };
            Cores.Pintar(dentro, Border.BorderBrushProperty, Bordas.Destaque);
            var b = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Padding = new Thickness(2), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = nome, Tag = cor, Margin = new Thickness(0, 0, 6, 0), Child = dentro };
            b.MouseEnter += (_, __) => Hover.Fundo(b, Tokens.Pincel(Cores.Da(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)))); b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.Transparent);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Escolhas.Mudar(a => a.Atual.Fundo = cor); };
            return b;
        }

        /// <summary>A cena acabou de nascer: o nome já pode ser escrito.</summary>
        public void Nomear() => _nome.Dispatcher.BeginInvoke(() => { _nome.Focus(); _nome.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Background);

        public override void Atualizar()
        {
            var c = A.Atual; bool minha = !c.Pronta; _titulo.Text = c.Nome; _excluir.Visibility = _campoNome.Visibility = _linhaTela.Visibility = _linhaCam.Visibility = Peca.Se(minha);
            if (!_nome.IsKeyboardFocused) _nome.Text = c.Nome;
            _tela.IsChecked = c.Tela; _cam.IsChecked = c.Cam; _cheia.IsChecked = c.CamCheia; _linhaCheia.Visibility = Peca.Se(minha && c.Cam);
            _daTela.Visibility = Peca.Se(c.Tela); _encher.Visibility = Peca.Se(!c.LugarDaTela.Cheio); if (c.Tela) _fonte.Atualizar();
            foreach (Border b in _fundos.Children) if (Equals(b.Tag, c.Fundo)) Cores.Pintar(b, Border.BorderBrushProperty, Tokens.Acento); else b.BorderBrush = Brushes.Transparent;
            _entrada.Atualizar(); _atalho.De(Atalhos.DaCena(c));
        }
    }

    /// <summary>A animação com que a cena entra, dentro do cartão dela.</summary>
    sealed class ParteDaTransicao : StackPanel
    {
        static readonly (string Id, string Glifo)[] Todas = { ("suave", "\uE706"), ("deslizar", "\uE76C"), ("vidro", "\uEB42"), ("zoom", "\uE8A3"), ("corte", "\uE8C6"), ("arquivo", "\uE714") };
        readonly UtiloRecordView _v; readonly UniformGrid _grade = new() { Columns = 3, Margin = new Thickness(-4, -4, -4, 0) }; readonly Slider _tempo, _corte; readonly FrameworkElement _caixaTempo, _caixaCorte; readonly Button _arquivo;
        static Ajustes A => Escolhas.A;

        public ParteDaTransicao(UtiloRecordView v)
        {
            _v = v;
            foreach (var (id, g) in Todas) { var b = BlocoDaWebcam.Quadrinho(Kit.Glifo(g, 17), Nomes.DaTransicao(id)); b.DataContext = id; b.Click += (_, __) => Escolher(id); _grade.Children.Add(b); }
            _tempo = Peca.Barra("Duração", 100, 2000, x => Escolhas.Mudar(a => a.Atual.TransicaoMs = (int)Math.Round(x / 50) * 50, false), out _caixaTempo, x => Math.Round(x / 50) * 50 + " ms");
            _corte = Peca.Barra("Ponto de corte", 0, 5000, x => Escolhas.Mudar(a => a.Atual.CorteMs = (int)Math.Round(x / 50) * 50, false), out _caixaCorte, x => Math.Round(x / 50) * 50 + " ms");
            Kit.Dica(_caixaCorte, "Ponto de corte", "O instante do vídeo em que a cena de baixo troca. Escolha a hora em que a animação cobre a tela inteira.");
            _arquivo = Kit.Botao("BotaoLargo", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, "WebM com transparência ou GIF", Trazer); _arquivo.Margin = new Thickness(0, 8, 0, 0);
            _caixaTempo.Margin = _caixaCorte.Margin = new Thickness(0, 10, 0, 0);
            var ver = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Tocar, "Ver na prévia", 12), "Mostra esta cena entrando, sem trocar nada", Ver); ver.Margin = new Thickness(0, 10, 0, 0);
            foreach (var x in new UIElement[] { _grade, _arquivo, _caixaTempo, _caixaCorte, ver }) Children.Add(x);
        }

        void Ver()
        {
            // a prévia e o vídeo são a mesma imagem: o ensaio apareceria na gravação
            if (Motor.Fase == Fase.Gravando) { _v.Dizer("Gravando, a animação aparece ao trocar de cena de verdade.", true); return; }
            Cenas.Ensaiar();
        }

        void Escolher(string id) { if (id == "arquivo" && A.Atual.TransicaoArquivo == null) { Trazer(); return; } Escolhas.Mudar(a => a.Atual.Transicao = id); if (Motor.Fase != Fase.Gravando && id != "corte") Cenas.Ensaiar(); }
        void Trazer() { var x = _v.Arquivo("Escolher transição", "Transições|*.webm;*.gif;*.mov"); if (x != null) Escolhas.Mudar(a => { a.Atual.TransicaoArquivo = x; a.Atual.Transicao = "arquivo"; }); }

        public void Atualizar()
        {
            var c = A.Atual; foreach (Button b in _grade.Children) b.Tag = Equals(b.DataContext, c.Transicao) ? "on" : null;
            bool arq = c.Transicao == "arquivo"; _caixaTempo.Visibility = Peca.Se(!arq && c.Transicao != "corte"); _caixaCorte.Visibility = _arquivo.Visibility = Peca.Se(arq);
            ((TextBlock)_arquivo.Content).Text = c.TransicaoArquivo == null ? "Escolher arquivo…" : Path.GetFileName(c.TransicaoArquivo);
            if (!_tempo.IsMouseCaptureWithin) Peca.Por(_tempo, c.TransicaoMs); if (!_corte.IsMouseCaptureWithin) Peca.Por(_corte, c.CorteMs);
        }
    }

    /// <summary>Textos, imagens e desfoques por cima da gravação, e as opções do que está escolhido na prévia.</summary>
    sealed class BlocoDasCamadas : Bloco
    {
        readonly UtiloRecordView _v; readonly StackPanel _lista = new() { Margin = new Thickness(-4, 0, -4, 0) }; readonly TextBlock _nada = Peca.Fraco("Nada por cima da imagem ainda.");
        readonly TextBox _texto; readonly FrameworkElement _doTexto, _caixaOp, _caixaForca, _opcoes; readonly Slider _op, _forca; readonly CheckBox _fundo; readonly Border _amostra = Pecas.Amostra(16);
        readonly CoresProntas _prontas; readonly SeletorDeCor _livre; Camada _c; bool _quieto;

        public BlocoDasCamadas(UtiloRecordView v)
        {
            _v = v;
            Button Mais(string glifo, string nome, string dica, Action faz) => Kit.Botao("BotaoLargo", Peca.ComIcone(glifo, nome, 13), dica, faz);
            var botoes = Kit.Colunas("*", "8", "*", "8", "*"); botoes.Margin = new Thickness(0, 8, 0, 0);
            botoes.Children.Add(Mais("\uE8D2", "Texto", "Escrever por cima da imagem", () => _v.Escolher(Camadas.Texto(_v.Proporcao).Id)));
            botoes.Children.Add(Kit.Em(Mais("\uEB9F", "Imagem", "Logotipo ou marca d'água: PNG, WebP, GIF ou WebM", () => { var x = _v.Arquivo("Escolher imagem", Camadas.Imagens); if (x != null) _v.Escolher(Camadas.Imagem(x, _v.Proporcao).Id); }), 2));
            botoes.Children.Add(Kit.Em(Mais("\uE727", "Desfoque", "Esconde senhas e dados: o que está embaixo não pode ser recuperado do vídeo", () => _v.Escolher(Camadas.Desfoque().Id)), 4));

            _texto = Pecas.Texto(t => { }, 300, true); _texto.TextChanged += (_, __) => { if (!_quieto && _c is { Tipo: "texto" } c) { c.Texto = _texto.Text; Redesenhar(c); } };
            _fundo = Pecas.Chave("Fundo atrás do texto", x => { if (_c == null) return; _c.Fundo = x; Redesenhar(_c); }, out var l, Pecas.Info("Fundo atrás do texto", "Uma faixa atrás das letras, para o texto ser lido por cima de qualquer imagem."));
            _prontas = new CoresProntas(c => Colorir(c)); _livre = new SeletorDeCor(_amostra) { Height = 158, Margin = new Thickness(0, 10, 0, 0) }; _livre.Mudou += c => { if (!_quieto) Colorir(c, true); };
            _amostra.Height = 26; _amostra.Width = double.NaN;
            _doTexto = Pecas.Grupo(_texto, l, Pecas.Campo("Cor", Pecas.Grupo(_prontas, _livre)));
            _op = Peca.Barra("Opacidade", 5, 100, x => { if (_c == null) return; Escolhas.Mudar(_ => _c.Opacidade = x / 100, false); }, out _caixaOp, x => Math.Round(x) + "%");
            _forca = Peca.Barra("Força do desfoque", 20, 100, x => { if (_c == null) return; Escolhas.Mudar(_ => _c.Forca = x / 100, false); }, out _caixaForca, x => Math.Round(x) + "%");
            _caixaOp.Margin = _caixaForca.Margin = new Thickness(0, 12, 0, 0);
            _opcoes = Pecas.Grupo(_doTexto, _caixaOp, _caixaForca); _opcoes.Margin = new Thickness(0, 10, 0, 0);
            Cartao = Peca.Cartao(Pecas.Titulo("Textos, imagens e desfoque", Pecas.Info("Textos, imagens e desfoque", "Ficam por cima da gravação, em todas as cenas. O olho esconde só na cena de agora. O desfoque é preso à tela gravada e anda junto com ela.")), _nada, _lista, botoes, _opcoes);
        }

        void Colorir(Color c, bool livre = false) { if (_c == null) return; _c.Cor = CorDoBotao.Texto(c); if (!livre) { _quieto = true; _livre.Por(c); _quieto = false; } _prontas.Marcar(c); _amostra.Background = Tokens.Pincel(c); Redesenhar(_c); }

        void Redesenhar(Camada c)
        {
            try { Camadas.Desenhar(c, _v.Proporcao); Escolhas.Mudar(_ => { }); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); _v.Dizer("Não foi possível preparar o texto. Veja se há espaço no disco.", true); }
        }

        public override void Atualizar()
        {
            _lista.Children.Clear(); _nada.Visibility = Peca.Se(A.Camadas.Count == 0); var cena = A.Atual;
            foreach (var c in Enumerable.Reverse(A.Camadas))
            {
                bool vista = c.Visivel && !cena.Ocultas.Contains(c.Id);
                var nome = c.Tipo == "texto" && !string.IsNullOrWhiteSpace(c.Texto) ? c.Texto.Trim().Replace("\r", "").Replace('\n', ' ') : c.Nome;
                var g = Kit.Colunas("Auto", "*"); var i = Kit.Glifo(c.Tipo switch { "texto" => "\uE8D2", "desfoque" => "\uE727", _ => "\uEB9F" }, 14); i.Margin = new Thickness(0, 0, 10, 0); g.Children.Add(i);
                g.Children.Add(Kit.Em(new TextBlock { Text = nome, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, 1)); g.Margin = new Thickness(0, 0, 60, 0); g.Opacity = vista ? 1 : 0.5;
                var b = Kit.Estilo(new Button { Content = g, Tag = c.Id == _v.Escolhido ? "on" : null }, "LinhaDaLista"); b.Click += (_, __) => _v.Escolher(c.Id);
                var olho = Kit.Botao("BotaoIcone", Kit.Glifo(vista ? "\uE7B3" : "\uED1A", 13), vista ? "Ocultar nesta cena" : "Mostrar nesta cena", () => Escolhas.Mudar(a => { c.Visivel = true; if (vista) a.Atual.Ocultas.Add(c.Id); else a.Atual.Ocultas.Remove(c.Id); }));
                var x = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 12), "Excluir", () => Camadas.Excluir(c)); olho.Width = olho.Height = x.Width = x.Height = 28;
                var f = Kit.Fila(olho, x); f.HorizontalAlignment = HorizontalAlignment.Right; f.Margin = new Thickness(0, 0, 3, 0);
                _lista.Children.Add(new Grid { Children = { b, f } });
            }
            var era = _c; _c = A.Camadas.FirstOrDefault(c => c.Id == _v.Escolhido); _opcoes.Visibility = Peca.Se(_c != null); if (_c == null) return;
            _doTexto.Visibility = Peca.Se(_c.Tipo == "texto"); _caixaOp.Visibility = Peca.Se(_c.Tipo != "desfoque"); _caixaForca.Visibility = Peca.Se(_c.Tipo == "desfoque");
            _quieto = true;
            if (_c.Tipo == "texto")
            {
                if (_texto.Text != _c.Texto) _texto.Text = _c.Texto; _fundo.IsChecked = _c.Fundo; var cor = CorDoBotao.Ler(_c.Cor) ?? Colors.White;
                if (era != _c) _livre.Por(cor); _prontas.Marcar(cor); _amostra.Background = Tokens.Pincel(cor);
            }
            _quieto = false;
            if (!_op.IsMouseCaptureWithin) Peca.Por(_op, _c.Opacidade * 100); if (!_forca.IsMouseCaptureWithin) Peca.Por(_forca, _c.Forca * 100);
        }
    }

    /// <summary>O quanto o zoom aproxima.</summary>
    sealed class BlocoDoZoom : Bloco
    {
        readonly CheckBox _liga; readonly Slider _forca; readonly FrameworkElement _caixa;
        public BlocoDoZoom()
        {
            _liga = Pecas.Chave("Zoom no clique", x => Escolhas.Mudar(a => a.ZoomNoClique = x), out var l, Pecas.Info("Zoom no clique", "A imagem se aproxima do ponto em que você clica e volta sozinha quando os cliques param.")); l.Margin = default;
            _forca = Peca.Barra("Intensidade", 120, 300, x => Escolhas.Mudar(a => a.ZoomForca = Math.Round(x / 10) / 10, false), out _caixa, x => (Math.Round(x / 10) / 10).ToString("0.0") + "x"); _caixa.Margin = new Thickness(0, 10, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Zoom automático"), l, _caixa);
        }
        public override void Atualizar() { _liga.IsChecked = A.ZoomNoClique; _caixa.Visibility = Peca.Se(A.ZoomNoClique); if (!_forca.IsMouseCaptureWithin) Peca.Por(_forca, A.ZoomForca * 100); }
    }
}
