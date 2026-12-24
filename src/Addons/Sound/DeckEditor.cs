using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A configuração de um botão do deck, no lugar da grade e do tamanho dela: imagem, texto e áudio. Cada mudança já vale e já é
    /// guardada; Concluir ou Esc só voltam para a grade.
    /// </summary>
    sealed class EditorDoBotao : Grid
    {
        const double Alto = 30, Vao = 6;
        readonly SoundView _v; readonly Canal _c; readonly Action _fechar;
        readonly Border _amostra;
        readonly TextBox _texto;
        readonly TextBlock _arquivo, _imagemDiz;
        readonly Button _tiraImagem, _testa, _tiraAudio, _limpa;
        readonly TextBlock _testar = Kit.Meio("Testar");
        BotaoDoDeck _b;
        Window _janela;
        bool _escrevendo;

        public int Numero { get; }

        public EditorDoBotao(SoundView v, Canal c, int numero, Action fechar)
        {
            _v = v; _c = c; Numero = numero; _fechar = fechar;
            Button B(string estilo, object texto, Action clique, double largura) { var b = Kit.Botao(estilo, texto is string t ? Kit.Meio(t) : texto, null, clique); b.Height = Alto; b.MinWidth = largura; b.Margin = new Thickness(Vao, 0, 0, 0); return b; }

            _limpa = B("Pill", "Limpar botão", () => Guardar(new BotaoDoDeck(Numero)), 0);
            var cab = Kit.Colunas("*", "Auto");
            cab.Children.Add(new TextBlock { Text = $"Configurar botão #{numero}", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            cab.Children.Add(Kit.Em(Kit.Fila(_limpa, B("AccentPill", "Concluir", _fechar, 84)), 1));

            _amostra = new Border { Width = Alto, Height = Alto, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
            Cores.Pintar(_amostra, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(_amostra, Border.BorderBrushProperty, Tokens.CartaoBorda);
            _imagemDiz = Fraco(""); _imagemDiz.Margin = new Thickness(10, 0, 0, 0);
            _tiraImagem = B("Pill", "Remover imagem", () => Guardar(_b with { Imagem = null }), 0);
            var imagem = Kit.Colunas("Auto", "*", "Auto");
            imagem.Children.Add(_amostra); imagem.Children.Add(Kit.Em(_imagemDiz, 1));
            imagem.Children.Add(Kit.Em(Kit.Fila(B("Pill", "Escolher imagem", EscolherImagem, 0), _tiraImagem), 2));

            _texto = Kit.Estilo(new TextBox { Height = Alto, MaxLength = Canal.MaxTexto, Tag = "Em branco, só a imagem aparece", FontSize = 12.5, Padding = new Thickness(8, 4, 8, 5) }, "FieldBox");
            _texto.TextChanged += (_, __) => { if (!_escrevendo) Guardar(_b with { Texto = Canal.Limpo(_texto.Text, Canal.MaxTexto) }); };
            _texto.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _fechar(); } };

            _arquivo = Fraco("");
            _testa = B("Pill", _testar, Testar, 70);
            _tiraAudio = B("Pill", "Remover áudio", () => Guardar(_b with { Audio = null }), 0);
            var audio = Kit.Colunas("*", "Auto");
            audio.Children.Add(_arquivo); audio.Children.Add(Kit.Em(Kit.Fila(B("Pill", "Escolher áudio", EscolherAudio, 0), _testa, _tiraAudio), 1));

            // o que sobrar de altura fica dividido entre as linhas
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }) RowDefinitions.Add(new RowDefinition { Height = h });
            Children.Add(cab);
            Children.Add(Kit.Em(Campo("Imagem (PNG)", imagem), 0, 1)); Children.Add(Kit.Em(Campo("Texto do botão", _texto), 0, 2)); Children.Add(Kit.Em(Campo("Arquivo de áudio", audio), 0, 3));
            Background = Brushes.Transparent;
            Loaded += (_, __) => { if (_janela == null && (_janela = Window.GetWindow(this)) != null) _janela.PreviewKeyDown += Tecla; };
            Atualizar();
        }

        /// <summary>Saiu da tela: para de ouvir o teclado da janela.</summary>
        public void Soltar() { if (_janela != null) { _janela.PreviewKeyDown -= Tecla; _janela = null; } }

        void Tecla(object s, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || !IsVisible) return;
            // digitando o valor de um dial ou outro título, o Esc é de quem está com o teclado
            if (Keyboard.FocusedElement is DialBase or TextBox && Keyboard.FocusedElement != _texto) return;
            e.Handled = true;
            _fechar();
        }

        static TextBlock Fraco(string t) => Cores.Pintar(new TextBlock { Text = t, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, TextBlock.ForegroundProperty, Tokens.TextoFraco);

        static StackPanel Campo(string nome, UIElement controle)
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            p.Children.Add(new TextBlock { Text = nome, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            p.Children.Add(controle);
            return p;
        }

        void Guardar(BotaoDoDeck b) { if (b != _b) _v.PorBotao(_c, b); }

        async void EscolherImagem()
        {
            try
            {
                var f = new Microsoft.Win32.OpenFileDialog { Title = $"Imagem do botão {Numero}", Filter = ImagensDoDeck.Filtro, CheckFileExists = true };
                if (_v.Dialogo(f) != true) return;
                if (await ImagensDoDeck.Guardar(f.FileName) is { } copia) Guardar(_c.Botao(Numero) with { Imagem = copia });
                else _imagemDiz.Text = "Não deu para abrir esta imagem";
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        void EscolherAudio()
        {
            var f = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Áudio do botão {Numero}", CheckFileExists = true,
                Filter = "Áudio (mp3, wav, flac, ogg, m4a)|" + string.Join(";", FonteArquivo.Extensoes.Select(x => "*" + x)),
            };
            if (_v.Dialogo(f) != true) return;
            // o nome pode ser digitado à mão na caixa do Windows, fora do filtro
            if (FonteArquivo.Aceita(f.FileName)) Guardar(_b with { Audio = f.FileName }); else _arquivo.Text = "Só áudio: mp3, wav, flac, ogg ou m4a";
        }

        bool Tocando => _c.Tocando && _c.BotaoDaVez == Numero;
        void Testar() { if (Tocando) _v.Tocar(_c, false); else _v.TocarBotao(_c, Numero); }

        public void Atualizar()
        {
            _testar.Text = Tocando ? "Parar" : "Testar";
            var b = _c.Botao(Numero);
            if (b == _b) return;
            bool outra = _b == null || _b.Imagem != b.Imagem;
            _b = b;
            if (Canal.Limpo(_texto.Text, Canal.MaxTexto) != b.Texto) { _escrevendo = true; _texto.Text = b.Texto ?? ""; _escrevendo = false; }
            _arquivo.Text = b.Audio == null ? "Nenhum" : Path.GetFileName(b.Audio); _arquivo.ToolTip = b.Audio;
            _tiraImagem.IsEnabled = b.Imagem != null; _testa.IsEnabled = _tiraAudio.IsEnabled = b.Audio != null; _limpa.IsEnabled = !b.Vazio;
            if (outra) _ = Mostrar(b);
        }

        async System.Threading.Tasks.Task Mostrar(BotaoDoDeck b)
        {
            _imagemDiz.Text = b.Imagem == null ? "Nenhuma" : "";
            var i = b.Imagem == null ? null : await ImagensDoDeck.Ler(b.Imagem);
            if (_b.Imagem != b.Imagem) return;
            _amostra.Child = i == null ? null : BotaoNaGrade.Quadro(i, 3, 2);
            if (b.Imagem != null && i == null) _imagemDiz.Text = "A imagem não foi encontrada";
        }
    }
}
