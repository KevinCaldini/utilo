using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// "Nova assinatura", dentro da própria janela: desenhar, digitar ou trazer uma imagem. Guardar no PC é escolha da pessoa; sem marcar, ela
    /// some quando o Utilo fecha. O papel é branco nos dois temas, como o do documento, para a tinta aparecer como vai sair.
    /// </summary>
    sealed class SignatureDialog : Grid
    {
        const double LarguraDoPapel = 512, AlturaDoPapel = 200;

        readonly Palco _palco = new() { Height = 262 };
        readonly Border _abas, _cartao;
        readonly CheckBox _guardar;
        readonly Button _usar;
        readonly TextBlock _erro;
        readonly InkCanvas _tinta;
        readonly Slider _grossura;
        readonly TextBox _nome;
        readonly UniformGrid _letras = new() { Columns = 2 };
        readonly Image _imagem = new() { Stretch = Stretch.Uniform, Margin = new Thickness(16) };
        readonly TextBlock _dizImagem;
        readonly List<Button> _voltas = new();
        readonly FrameworkElement[] _paginas;
        readonly TaskCompletionSource<Assinatura> _fim = new();
        readonly Func<string> _escolher;
        FontFamily _letra;
        Color _cor = SignatureService.Azul;
        byte[] _daImagem;
        int _aba;
        bool _fazendo, _saiu;

        /// <param name="escolher">Abre a janela de escolher arquivo e devolve o caminho (nulo: desistiu).</param>
        public SignatureDialog(Func<string> escolher)
        {
            _escolher = escolher;
            Children.Add(new Border { Background = Tokens.Pincel(Color.FromArgb(0x80, 0, 0, 0)) });

            _abas = Peca.Partes<int>("AbaDaAssinatura", 3, Aba, (0, "Desenhar", null), (1, "Digitar", null), (2, "Imagem", null));

            // ---- desenhar ----
            _tinta = new InkCanvas { Background = Brushes.Transparent, Cursor = Cursors.Pen, UseCustomCursor = true, Width = LarguraDoPapel, Height = AlturaDoPapel - 2, ClipToBounds = true };
            _tinta.DefaultDrawingAttributes = new DrawingAttributes { FitToCurve = true, IgnorePressure = false, StylusTip = StylusTip.Ellipse };
            _tinta.Strokes.StrokesChanged += (_, __) => Conferir();
            // linha de assinar, de leve: só na tela, nunca na assinatura
            var linha = new Border { Height = 1, Background = Tokens.Pincel(Color.FromRgb(0xD4, 0xD4, 0xD4)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 46), IsHitTestVisible = false };
            _grossura = Peca.Barra("Grossura", 1, 8, _ => Pena(), out var barra, v => v.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))); Peca.Por(_grossura, 3); barra.Width = 170;
            var volta = Peca.Botao("BotaoLargo", "Desfazer", "Desfazer o último traço (Ctrl+Z)", Desfazer); var limpa = Peca.Botao("BotaoLargo", "Limpar", null, () => _tinta.Strokes.Clear());
            volta.MinWidth = limpa.MinWidth = 78; limpa.Margin = new Thickness(8, 0, 0, 0); _voltas.Add(volta); _voltas.Add(limpa);
            var baixo = Kit.Colunas("Auto", "*", "Auto"); baixo.Margin = new Thickness(0, 10, 0, 0);
            var esq = Kit.Fila(Tintas(), barra); barra.Margin = new Thickness(18, 0, 0, 0);
            baixo.Children.Add(esq); baixo.Children.Add(Kit.Em(Kit.Fila(volta, limpa), 2));
            var desenhar = Empilhar(Papel(new Grid { Children = { linha, _tinta } }), baixo);

            // ---- digitar ----
            _nome = Kit.Estilo(new TextBox { Tag = "Seu nome", MaxLength = 60 }, "FieldBox");
            _nome.TextChanged += (_, __) => Letras();
            var topo = Kit.Colunas("*", "Auto"); var t2 = Tintas(); t2.Margin = new Thickness(14, 0, 0, 0);
            topo.Children.Add(_nome); topo.Children.Add(Kit.Em(t2, 1));
            _letras.Margin = new Thickness(-4, 8, -4, 0);
            var digitar = Empilhar(topo, _letras);

            // ---- imagem ----
            RenderOptions.SetBitmapScalingMode(_imagem, BitmapScalingMode.HighQuality);
            _dizImagem = new TextBlock { Text = "Foto ou imagem de uma assinatura no papel.\nO fundo sai sozinho.", TextAlignment = TextAlignment.Center, FontSize = 12.5, Foreground = Tokens.Pincel(Color.FromRgb(0x5A, 0x5A, 0x5A)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var pegar = Peca.Botao("BotaoLargo", "Escolher imagem", null, Importar); pegar.HorizontalAlignment = HorizontalAlignment.Left; pegar.MinWidth = 130; pegar.Margin = new Thickness(0, 10, 0, 0);
            var imagem = Empilhar(Papel(new Grid { Children = { _dizImagem, _imagem } }), pegar);
            _paginas = new FrameworkElement[] { desenhar, digitar, imagem };

            // ---- o cartão ----
            _guardar = Peca.Interruptor("Salvar assinatura neste PC", false, _ => { }, out var guarda);
            UtiloDocsTooltips.Guardar(guarda); guarda.HorizontalAlignment = HorizontalAlignment.Left;
            _erro = Kit.Estilo(new TextBlock { Tag = "atencao", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed }, "Aviso");
            _usar = Peca.Botao("BotaoPrincipal", "Usar assinatura", null, Usar); var sair = Peca.Botao("BotaoLargo", "Cancelar", null, () => Sair(null)); sair.MinWidth = 92; _usar.Margin = new Thickness(8, 0, 0, 0);
            var pe = Kit.Colunas("*", "Auto"); pe.Margin = new Thickness(0, 14, 0, 0); pe.Children.Add(guarda); pe.Children.Add(Kit.Em(Kit.Fila(sair, _usar), 1));
            _abas.Margin = new Thickness(0, 12, 0, 12);
            _cartao = new Border
            {
                Width = LarguraDoPapel + 34, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16),
                Child = Empilhar(new TextBlock { Text = "Nova assinatura", FontSize = 15, FontWeight = FontWeights.SemiBold }, _abas, _palco, _erro, pe), RenderTransform = new TranslateTransform(),
            };
            Cores.Pintar(_cartao, Border.BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(_cartao, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            Children.Add(_cartao);

            Pena(); Letras(); Peca.Marcar(_abas, 0); _palco.Trocar(_paginas[0], 0); Conferir();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            ((TranslateTransform)_cartao.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        }

        /// <summary>A assinatura feita, ou nulo se a pessoa desistiu.</summary>
        public Task<Assinatura> Resultado => _fim.Task;

        static StackPanel Empilhar(params UIElement[] o) { var s = new StackPanel(); foreach (var x in o) s.Children.Add(x); return s; }
        static Border Papel(UIElement dentro) { var b = new Border { Background = Brushes.White, Height = AlturaDoPapel, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = dentro }; return Cores.Pintar(b, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)); }

        // ---------------- cor e traço ----------------

        readonly List<(Border Aro, Color Cor)> _aros = new();

        StackPanel Tintas()
        {
            Border Bola(Color c, string nome)
            {
                var aro = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = nome, Margin = new Thickness(0, 0, 6, 0) };
                // borda clara em volta: o preto some no tema escuro
                aro.Child = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Tokens.Pincel(c), BorderBrush = Tokens.Pincel(Color.FromArgb(0x70, 0x90, 0x90, 0x90)), BorderThickness = new Thickness(1) };
                aro.MouseEnter += (_, __) => Hover.Fundo(aro, Tokens.Pincel(Color.FromArgb(0x30, 0x90, 0x90, 0x90))); aro.MouseLeave += (_, __) => Hover.Fundo(aro, Brushes.Transparent);
                aro.MouseLeftButtonUp += (_, __) => { _cor = c; Pena(); Letras(); };
                _aros.Add((aro, c));
                return aro;
            }
            return Kit.Fila(Bola(SignatureService.Azul, "Azul-escuro"), Bola(SignatureService.Preta, "Preto"));
        }

        void Pena()
        {
            foreach (var (aro, c) in _aros) if (c == _cor) Cores.Pintar(aro, Border.BorderBrushProperty, Tokens.Acento); else aro.BorderBrush = Brushes.Transparent;
            var a = _tinta.DefaultDrawingAttributes; a.Color = _cor; a.Width = a.Height = _grossura.Value;
            // o que já foi desenhado acompanha
            foreach (var t in _tinta.Strokes) { t.DrawingAttributes.Color = _cor; t.DrawingAttributes.Width = t.DrawingAttributes.Height = _grossura.Value; }
        }

        public void Desfazer() { if (_aba == 0 && _tinta.Strokes.Count > 0) _tinta.Strokes.RemoveAt(_tinta.Strokes.Count - 1); }

        // ---------------- letras ----------------

        void Letras()
        {
            var ha = SignatureService.Letras(); _letra ??= ha[0];
            var nome = _nome.Text.Trim();
            _letras.Children.Clear();
            foreach (var f in ha)
            {
                var t = new TextBlock { Text = nome == "" ? "Seu nome" : nome, FontFamily = f, FontSize = 26, Foreground = Tokens.Pincel(nome == "" ? Color.FromRgb(0xB4, 0xB4, 0xB4) : _cor), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
                bool esta = f.Source == _letra.Source;
                var b = new Border { Height = 92, CornerRadius = new CornerRadius(8), Background = Brushes.White, BorderThickness = new Thickness(esta ? 2 : 1), Margin = new Thickness(4), Child = t, Cursor = Cursors.Hand };
                Cores.Pintar(b, Border.BorderBrushProperty, esta ? Tokens.Acento : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
                b.MouseEnter += (_, __) => Hover.Fundo(b, SignPanel.PapelNoHover); b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.White);
                b.MouseLeftButtonUp += (_, __) => { _letra = f; Letras(); };
                _letras.Children.Add(b);
            }
            Conferir();
        }

        // ---------------- imagem ----------------

        async void Importar()
        {
            if (_escolher() is not { } arquivo) return;
            Erro(null); _daImagem = null; _imagem.Source = null; _dizImagem.Text = "Tirando o fundo..."; _dizImagem.Visibility = Visibility.Visible; Conferir();
            try
            {
                var png = await SignatureService.DaImagem(arquivo);
                if (png == null) { _dizImagem.Text = "Nenhum traço encontrado nesta imagem."; return; }
                _daImagem = png; _imagem.Source = SignatureService.Abrir(png); _dizImagem.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) { _dizImagem.Text = DocumentLoader.Traduzir(ex, arquivo); }
            finally { Conferir(); }
        }

        // ---------------- abas, usar e sair ----------------

        void Aba(int n)
        {
            if (n == _aba) return;
            _palco.Trocar(_paginas[n], Math.Sign(n - _aba)); _aba = n; Erro(null); Conferir();
            if (n == 1) Dispatcher.BeginInvoke(() => _nome.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }

        void Conferir()
        {
            if (_usar == null || _nome == null) return;
            foreach (var b in _voltas) b.IsEnabled = _tinta.Strokes.Count > 0;
            _usar.IsEnabled = !_fazendo && _aba switch { 0 => _tinta.Strokes.Count > 0, 1 => _nome.Text.Trim() != "", _ => _daImagem != null };
        }

        void Erro(string t) { _erro.Text = t ?? ""; _erro.Visibility = Peca.Se(t != null); }

        async void Usar()
        {
            if (!_usar.IsEnabled) return;
            _fazendo = true; Conferir();
            Assinatura a = null;
            try
            {
                var png = _aba switch { 0 => SignatureService.DosTracos(_tinta.Strokes), 1 => SignatureService.DoTexto(_nome.Text, _letra, _cor), _ => _daImagem };
                if (png == null) { Erro("A assinatura está vazia."); return; }
                a = SignatureService.Nova(png);
                if (_guardar.IsChecked == true) await SignatureService.Guardar(a);
                Sair(a);
            }
            catch (Exception ex)
            {
                // a cifra do Windows ou o disco falhou: a assinatura serve para agora, mas nada foi gravado
                Falha.Registrar(ex);
                if (a != null) SignatureService.Excluir(a);
                Erro("Não deu para guardar a assinatura no PC. Desmarque a opção para usar só desta vez."); _guardar.IsChecked = false;
            }
            finally { _fazendo = false; Conferir(); }
        }

        public void Sair(Assinatura a)
        {
            if (_saiu) return;
            _saiu = true; IsHitTestVisible = false;
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            some.Completed += (_, __) => (Parent as Panel)?.Children.Remove(this);
            BeginAnimation(OpacityProperty, some);
            _fim.TrySetResult(a);
        }
    }
}
