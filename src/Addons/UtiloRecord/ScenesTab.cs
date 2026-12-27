using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>Aba Cenas: a lista de cenas e o que cada uma mostra.</summary>
    sealed class BlocoDasCenas : Bloco
    {
        readonly UtiloRecordView _v; readonly StackPanel _lista = new() { Margin = new Thickness(-4, 0, -4, 0) }; readonly TextBox _nome; readonly FrameworkElement _campoNome; readonly CheckBox _tela, _cam, _cheia; readonly FrameworkElement _opcoes, _linhaCheia;

        public BlocoDasCenas(UtiloRecordView v)
        {
            _v = v;
            _nome = Pecas.Texto(t => Escolhas.Mudar(a => a.Atual.Nome = string.IsNullOrWhiteSpace(t) ? "Cena" : t.Trim()), 24); _campoNome = Pecas.Campo("Nome", _nome, null, true);
            _tela = Pecas.Chave("Mostrar a tela", x => Escolhas.Mudar(a => { a.Atual.Tela = x; if (!x && !a.Atual.Cam) { a.Atual.Cam = true; a.WebcamLigada = true; } }), out var l1);
            _cam = Pecas.Chave("Mostrar a webcam", x => Escolhas.Mudar(a => { a.Atual.Cam = x; if (x) a.WebcamLigada = true; else a.Atual.Tela = true; }), out var l2);
            _cheia = Pecas.Chave("Webcam na imagem inteira", x => Escolhas.Mudar(a =>
            {
                var c = a.Atual; c.CamCheia = x; if (!x && c.W >= 0.99) { var m = a.Cenas.First(y => y.Id == "ambas"); (c.X, c.Y, c.W, c.H) = (m.X, m.Y, m.W, m.H); }
            }), out _linhaCheia);
            _opcoes = Pecas.Grupo(_campoNome, l1, l2, _linhaCheia); _opcoes.Margin = new Thickness(0, 10, 0, 0);
            var nova = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Mais, "Nova cena", 12), "Copia a cena atual para você mudar", () => { var c = Cenas.Nova(); _nome.Dispatcher.BeginInvoke(() => { _nome.Focus(); _nome.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Background); }); nova.Margin = new Thickness(0, 8, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Cenas"), _lista, nova, _opcoes);
        }

        public override void Atualizar()
        {
            _lista.Children.Clear();
            foreach (var c in A.Cenas)
            {
                var g = Kit.Colunas("*", "Auto"); g.Children.Add(new TextBlock { Text = c.Nome, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var b = Kit.Estilo(new Button { Content = g, Tag = c.Id == A.CenaAtual ? "on" : null }, "LinhaDaLista"); b.Click += (_, __) => Cenas.Ir(c.Id);
                if (!c.Pronta)
                {
                    // irmão da linha, nunca filho dela: um botão dentro de outro dispara os dois
                    var x = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 12), "Excluir cena", () => Cenas.Excluir(c)); x.HorizontalAlignment = HorizontalAlignment.Right; x.Width = x.Height = 28; x.Margin = new Thickness(0, 0, 3, 0);
                    _lista.Children.Add(new Grid { Children = { b, x } }); g.Margin = new Thickness(0, 0, 30, 0);
                }
                else _lista.Children.Add(b);
            }
            var atual = A.Atual; _opcoes.Visibility = Peca.Se(!atual.Pronta); if (!_nome.IsKeyboardFocused) _nome.Text = atual.Nome;
            _tela.IsChecked = atual.Tela; _cam.IsChecked = atual.Cam; _cheia.IsChecked = atual.CamCheia; _linhaCheia.Visibility = Peca.Se(atual.Cam);
        }
    }

    /// <summary>Como uma cena vira a outra.</summary>
    sealed class BlocoDaTransicao : Bloco
    {
        static readonly (string Id, string Glifo)[] Todas = { ("suave", "\uE706"), ("deslizar", "\uE76C"), ("vidro", "\uEB42"), ("zoom", "\uE8A3"), ("corte", "\uE8C6"), ("arquivo", "\uE714") };
        readonly UtiloRecordView _v; readonly UniformGrid _grade = new() { Columns = 3, Margin = new Thickness(-4, -4, -4, 0) }; readonly Slider _tempo, _corte; readonly FrameworkElement _caixaTempo, _caixaCorte; readonly Button _arquivo;

        public BlocoDaTransicao(UtiloRecordView v)
        {
            _v = v;
            foreach (var (id, g) in Todas) { var b = BlocoDaWebcam.Quadrinho(Kit.Glifo(g, 17), Nomes.DaTransicao(id)); b.DataContext = id; b.Click += (_, __) => Escolher(id); _grade.Children.Add(b); }
            _tempo = Peca.Barra("Duração", 100, 2000, x => Escolhas.Mudar(a => a.TransicaoMs = (int)Math.Round(x / 50) * 50, false), out _caixaTempo, x => Math.Round(x / 50) * 50 + " ms");
            _corte = Peca.Barra("Ponto de corte", 0, 5000, x => Escolhas.Mudar(a => a.CorteMs = (int)Math.Round(x / 50) * 50, false), out _caixaCorte, x => Math.Round(x / 50) * 50 + " ms");
            Kit.Dica(_caixaCorte, "Ponto de corte", "O instante do vídeo em que a cena de baixo troca. Escolha a hora em que a animação cobre a tela inteira.");
            _arquivo = Kit.Botao("BotaoLargo", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, "WebM com transparência ou GIF", Trazer); _arquivo.Margin = new Thickness(0, 8, 0, 0);
            _caixaTempo.Margin = _caixaCorte.Margin = new Thickness(0, 10, 0, 0);
            var ver = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Tocar, "Testar a transição", 12), "Troca de cena agora", Cenas.Alternar); ver.Margin = new Thickness(0, 10, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Transição"), _grade, _arquivo, _caixaTempo, _caixaCorte, ver);
        }

        void Escolher(string id) { if (id == "arquivo" && A.TransicaoArquivo == null) Trazer(); else Escolhas.Mudar(a => a.Transicao = id); }
        void Trazer() { var x = _v.Arquivo("Escolher transição", "Transições|*.webm;*.gif;*.mov"); if (x != null) Escolhas.Mudar(a => { a.TransicaoArquivo = x; a.Transicao = "arquivo"; }); }

        public override void Atualizar()
        {
            foreach (Button b in _grade.Children) b.Tag = Equals(b.DataContext, A.Transicao) ? "on" : null;
            bool arq = A.Transicao == "arquivo"; _caixaTempo.Visibility = Peca.Se(!arq && A.Transicao != "corte"); _caixaCorte.Visibility = _arquivo.Visibility = Peca.Se(arq);
            ((TextBlock)_arquivo.Content).Text = A.TransicaoArquivo == null ? "Escolher arquivo…" : Path.GetFileName(A.TransicaoArquivo);
            if (!_tempo.IsMouseCaptureWithin) Peca.Por(_tempo, A.TransicaoMs); if (!_corte.IsMouseCaptureWithin) Peca.Por(_corte, A.CorteMs);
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
            _fundo = Pecas.Chave("Fundo atrás do texto", x => { if (_c == null) return; _c.Fundo = x; Redesenhar(_c); }, out var l);
            _prontas = new CoresProntas(c => Colorir(c)); _livre = new SeletorDeCor(_amostra) { Height = 158, Margin = new Thickness(0, 10, 0, 0) }; _livre.Mudou += c => { if (!_quieto) Colorir(c, true); };
            _amostra.Height = 26; _amostra.Width = double.NaN;
            _doTexto = Pecas.Grupo(_texto, l, Pecas.Campo("Cor", Pecas.Grupo(_prontas, _livre)));
            _op = Peca.Barra("Opacidade", 5, 100, x => { if (_c == null) return; Escolhas.Mudar(_ => _c.Opacidade = x / 100, false); }, out _caixaOp, x => Math.Round(x) + "%");
            _forca = Peca.Barra("Força do desfoque", 20, 100, x => { if (_c == null) return; Escolhas.Mudar(_ => _c.Forca = x / 100, false); }, out _caixaForca, x => Math.Round(x) + "%");
            _caixaOp.Margin = _caixaForca.Margin = new Thickness(0, 12, 0, 0);
            _opcoes = Pecas.Grupo(_doTexto, _caixaOp, _caixaForca); _opcoes.Margin = new Thickness(0, 10, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Textos, imagens e desfoque"), _nada, _lista, botoes, _opcoes);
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
            _liga = Pecas.Chave("Zoom no clique", x => Escolhas.Mudar(a => a.ZoomNoClique = x), out var l); l.Margin = default;
            _forca = Peca.Barra("Intensidade", 120, 300, x => Escolhas.Mudar(a => a.ZoomForca = Math.Round(x / 10) / 10, false), out _caixa, x => (Math.Round(x / 10) / 10).ToString("0.0") + "x"); _caixa.Margin = new Thickness(0, 10, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Zoom automático"), l, _caixa);
        }
        public override void Atualizar() { _liga.IsChecked = A.ZoomNoClique; _caixa.Visibility = Peca.Se(A.ZoomNoClique); if (!_forca.IsMouseCaptureWithin) Peca.Por(_forca, A.ZoomForca * 100); }
    }
}
