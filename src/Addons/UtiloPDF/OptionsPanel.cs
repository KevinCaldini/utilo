using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// Em cima, à direita: as opções da ferramenta na mão ou do objeto escolhido. Só é montado de novo quando muda o tipo; o resto dos ajustes
    /// passa pelos controles que já estão lá.
    /// </summary>
    sealed class OptionsPanel : Border
    {
        readonly UtiloPdfViewModel _m;
        readonly TextBlock _titulo = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly RadioDemo _demo = new();
        readonly ContentControl _dentro = new() { Focusable = false };
        readonly List<Action> _situar = new();
        (Tipo?, bool Objeto, bool Captura, bool Aberto)? _montado;
        bool _quieto;

        public event Action<string> Problema;

        public OptionsPanel(UtiloPdfViewModel m)
        {
            _m = m; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _titulo.Margin = new Thickness(14, 0, 8, 0); var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(_titulo); _demo.Botao.Margin = new Thickness(0, 0, Tokens.Respiro, 0); topo.Children.Add(Kit.Em(_demo.Botao, 1)); topo.Children.Add(_demo.Cartao);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(topo); g.Children.Add(Kit.Em(_dentro, 0, 1)); Child = g;
            _m.Escolheu += Atualizar; _m.EstiloMudou += Valores; _m.Mudou += _ => Atualizar(); Atualizar();
        }

        public static string Nome(Tipo t) => t switch
        {
            Tipo.Lapis => "Lápis", Tipo.Retangulo => "Retângulo", Tipo.Arredondado => "Ret. arredondado", Tipo.Circulo => "Círculo", Tipo.Linha => "Linha", Tipo.Tarja => "Tarja", Tipo.Texto => "Texto", Tipo.Anotacao => "Anotação", Tipo.Imagem => "Assinatura",
            Tipo.CampoTexto => "Input box", Tipo.CampoLista => "Dropdown", Tipo.CampoMarcar => "Caixa de seleção", Tipo.CampoOpcao => "Botão de opção", Tipo.CampoArea => "Área de texto", Tipo.CampoMultipla => "Lista múltipla", Tipo.CampoData => "Campo de data", _ => "Botão de ação",
        };

        Estilo E => _m.Estilo;
        Campo C => _m.Escolhido?.C ?? _m.CampoDe(_m.Alvo ?? Tipo.CampoTexto);

        void Atualizar()
        {
            var agora = (_m.Alvo, _m.Escolhido != null, _m.Capturando, _m.Aberto);
            if (_montado != agora) { _montado = agora; Montar(); }
            Valores();
        }
        /// <summary>A unidade mudou nas Configurações: os números são outros.</summary>
        public void Refazer() { _montado = null; Atualizar(); }

        void Valores()
        {
            _demo.Botao.Visibility = Peca.Se(_m.Alvo == Tipo.CampoOpcao); Ajustes();
        }
        void Ajustes() { if (_m.Alvo == null) return; _quieto = true; try { foreach (var a in _situar) a(); } finally { _quieto = false; } }

        void Montar()
        {
            _situar.Clear(); Suspensa.Fechar();
            if (_m.Alvo is not { } t)
            {
                _titulo.Text = _m.Capturando ? "Opções — Capturar fonte" : "Opções";
                var x = Peca.Fraco(_m.Capturando ? "Clique num texto do PDF." : _m.Aberto ? "Escolha uma ferramenta embaixo ou clique num objeto da página." : "Abra um PDF para começar."); x.Margin = new Thickness(14, Tokens.Respiro, 14, 0); x.VerticalAlignment = VerticalAlignment.Top; _dentro.Content = x;
                return;
            }
            _titulo.Text = "Opções — " + Nome(t);
            var l = new List<UIElement>(); bool campo = t >= Tipo.CampoTexto;
            if (_m.Escolhido != null) { l.Add(Acoes()); l.Add(Tamanho(t)); }
            if (t != Tipo.Imagem) l.Add(Padroes(t));
            if (campo) l.Add(DoCampo(t));
            if (t == Tipo.Lapis) l.Add(Peca.Cartao(Peca.Titulo("Pincel"), Partes("Pincel", 2, e => e.Pincel, (e, v) => e with { Pincel = v }, (Pincel.Solido, "Sólido"), (Pincel.Caligrafia, "Caligrafia"), (Pincel.Spray, "Spray"), (Pincel.Oleo, "Óleo"))));
            if (campo && t is not (Tipo.CampoMarcar or Tipo.CampoOpcao) || t is Tipo.Texto or Tipo.Anotacao) l.Add(Letra(t));
            if (t is Tipo.CampoMarcar or Tipo.CampoOpcao) l.Add(Peca.Cartao(Peca.Titulo("Marca"), Partes("Marca", 3, e => e.Marca, (e, v) => e with { Marca = v }, (Marca.Check, "Check"), (Marca.Ponto, "Ponto"), (Marca.X, "X"))));
            if (t != Tipo.Imagem) l.Add(Cor(t));
            if (t is not (Tipo.Tarja or Tipo.Texto or Tipo.Imagem)) l.Add(Traco(t));
            if (t == Tipo.Tarja) l.Add(Peca.Cartao(Peca.Fraco("O que a tarja cobre é apagado de verdade ao salvar: a página vira imagem e o texto dela deixa de existir no arquivo.")));
            _dentro.Content = Rolavel.De(Peca.Pagina(l.ToArray()));
        }

        // ---------------- peças ----------------

        static FrameworkElement Com(FrameworkElement el, double cima) { el.Margin = new Thickness(0, cima, 0, 0); return el; }
        static TextBlock Rotulo(string t) { var x = Peca.Titulo(t); x.FontWeight = FontWeights.Normal; x.Margin = new Thickness(0, 10, 0, 5); return x; }
        static Button Icone_(string g, string dica, Action faz) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(g, 13), dica, faz); b.Width = b.Height = 30; b.Margin = new Thickness(0, 0, 2, 0); return b; }

        Border Partes<T>(string grupo, int colunas, Func<Estilo, T> le, Func<Estilo, T, Estilo> poe, params (T, string)[] itens)
        {
            var b = Peca.Partes<T>("Pdf." + grupo, colunas, v => _m.MudarEstilo(grupo, e => poe(e, v)), itens.Select(i => (i.Item1, i.Item2, (Func<RadioButton, RadioButton>)null)).ToArray());
            _situar.Add(() => Peca.Marcar(b, le(E))); return b;
        }

        /// <summary>Uma medida: a barra e, ao lado do nome, o número que também se digita.</summary>
        FrameworkElement Barra(string nome, double ate, double passo, Func<Estilo, double> le, Func<Estilo, double, Estilo> poe)
        {
            var s = Kit.Estilo(new Slider { Minimum = 0, Maximum = ate, SmallChange = passo, LargeChange = ate / 20, TickFrequency = passo, IsSnapToTickEnabled = true, Margin = new Thickness(-1, 4, -1, 0) }, "Deslizante");
            var n = Numero(v => { _m.MudarEstilo(nome, e => poe(e, Math.Clamp(v, 0, 400))); });
            s.ValueChanged += (_, e) => { if (!_quieto) { _m.MudarEstilo(nome, x => poe(x, e.NewValue)); } };
            _situar.Add(() => { s.Value = Math.Min(ate, le(E)); Escrever(n, Medida.Numero(le(E))); });
            var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }); topo.Children.Add(Kit.Em(Kit.Fila(n, Unidade_()), 1));
            return new StackPanel { Children = { topo, s } };
        }
        static TextBlock Unidade_() { var u = Peca.Fraco(UtiloPdfSettings.Valor.Unidade == Unidade.Pixels ? "px" : "pt"); u.VerticalAlignment = VerticalAlignment.Center; u.Margin = new Thickness(6, 0, 0, 0); return u; }

        TextBox Numero(Action<double> mudou)
        {
            var t = Kit.Estilo(new TextBox { Width = 52, Height = 26, MaxLength = 6, FontSize = 12, Padding = new Thickness(7, 2, 4, 3), TextAlignment = TextAlignment.Right }, "FieldBox");
            t.TextChanged += (_, __) => { if (!_quieto && Medida.Ler(t.Text) is { } v && v >= 0) mudou(v); };
            t.PreviewKeyDown += (_, e) => { if (e.Key is not (Key.Up or Key.Down) || Medida.Ler(t.Text) is not { } v) return; e.Handled = true; t.Text = Medida.Numero(Math.Max(0, v + (e.Key == Key.Up ? 1 : -1))); t.SelectAll(); };
            t.GotKeyboardFocus += (_, __) => t.Dispatcher.BeginInvoke(t.SelectAll); t.LostKeyboardFocus += (_, __) => Valores();
            return t;
        }
        /// <summary>A caixa em que a pessoa está digitando fica como ela escreveu.</summary>
        static void Escrever(TextBox t, string v) { if (!t.IsKeyboardFocused && t.Text != (v ??= "")) t.Text = v; }

        TextBox Texto(string dica, int alto, Func<string> le, Action<string> poe)
        {
            var t = Kit.Estilo(new TextBox { Tag = dica, MaxLength = alto > 1 ? 4000 : 200 }, alto > 1 ? "MultiBox" : "FieldBox"); if (alto > 1) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.VerticalContentAlignment = VerticalAlignment.Top; t.Height = 22 + alto * 16; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
            t.TextChanged += (_, __) => { if (!_quieto) poe(t.Text); }; t.LostKeyboardFocus += (_, __) => Valores();
            _situar.Add(() => Escrever(t, le())); return t;
        }

        // ---------------- cartões ----------------

        FrameworkElement Acoes()
        {
            var lixo = Icone_(Icone.Lixeira, "Excluir (Delete)", _m.Tirar); _situar.Add(() => lixo.IsEnabled = _m.Escolhido?.Preso != true);
            var f = Kit.Fila(Icone_("\uE746", "Trazer para a frente", () => _m.Ordem(true)), Icone_("\uE747", "Enviar para trás", () => _m.Ordem(false)), Icone_(Icone.Copiar, "Duplicar (Ctrl+D)", () => _m.Duplicar(_m.Escolhido)), lixo);
            var trava = UtiloPdfTooltips.Cadeado(Kit.Chave("ChaveIcone", null, null, _ => _m.Travar())); trava.Width = trava.Height = 30;
            _situar.Add(() => { bool preso = _m.Escolhido?.Preso == true; trava.IsChecked = preso; trava.Content = Kit.Glifo(preso ? "\uE72E" : "\uE785", 13); });
            var g = Kit.Colunas("*", "Auto"); g.Children.Add(f); g.Children.Add(Kit.Em(trava, 1));
            var b = Peca.Cartao(g); b.Padding = new Thickness(6, 4, 6, 4); return b;
        }

        // ---- tamanho ----

        /// <summary>Largura e altura exatas. Só valem ao terminar de digitar: no meio do número, "120" passaria por 1 e por 12.</summary>
        FrameworkElement Tamanho(Tipo t)
        {
            TextBox Medida_(bool largura)
            {
                TextBox c = null; string havia = null;
                double Agora() => _m.Escolhido is { } i && _m.Folha is { } f ? largura ? i.W * f.W : i.H * f.H : 0;
                void Usar()
                {
                    if (_quieto || c.Text == havia || Medida.Ler(c.Text) is not { } v || v <= 0 || _m.Escolhido is not { Preso: false } i || _m.Folha is not { } f) return;
                    var r = Forma.Caixa(i, f); _m.MudarItem(i, Forma.Dimensionar(i, f, largura ? v : r.Width, largura ? r.Height : v), "tamanho"); havia = c.Text = Medida.Numero(Agora());
                }
                c = Kit.Estilo(new TextBox { Height = 32, MaxLength = 7, FontSize = 12, Padding = new Thickness(8, 2, 28, 3) }, "FieldBox"); System.Windows.Documents.Typography.SetNumeralAlignment(c, FontNumeralAlignment.Tabular);
                c.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter) { e.Handled = true; Usar(); c.SelectAll(); }
                    else if (e.Key is Key.Up or Key.Down && Medida.Ler(c.Text) != null) { e.Handled = true; c.Text = Medida.Numero(Math.Max(0, Agora()) + (e.Key == Key.Up ? 1 : -1) * Medida.Ler("1").Value); Usar(); c.SelectAll(); }
                };
                c.GotKeyboardFocus += (_, __) => { havia = c.Text; c.Dispatcher.BeginInvoke(c.SelectAll); }; c.LostKeyboardFocus += (_, __) => { Usar(); Valores(); };
                _situar.Add(() => { Escrever(c, Medida.Numero(Agora())); c.IsEnabled = _m.Escolhido?.Preso != true; }); return c;
            }
            // duas metades iguais, da mesma ponta à outra que as listas de baixo; a unidade fica dentro da caixa, à direita
            FrameworkElement Par(string nome, bool largura)
            {
                var u = Unidade_(); u.HorizontalAlignment = HorizontalAlignment.Right; u.Margin = new Thickness(0, 0, 10, 1); u.IsHitTestVisible = false;
                return new StackPanel { Children = { new TextBlock { Text = nome, FontSize = 12 }, Com(new Grid { Children = { Medida_(largura), u } }, 5) } };
            }
            var g = Kit.Colunas("*", "8", "*"); g.Children.Add(Par("Largura", true)); g.Children.Add(Kit.Em(Par("Altura", false), 2));
            return Peca.Cartao(g);
        }

        // ---- padrões ----

        FrameworkElement Padroes(Tipo t)
        {
            var nome = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }; Button lista = null, guarda = null;
            var novo = Kit.Estilo(new TextBox { Tag = "Nome do padrão", MaxLength = 40 }, "FieldBox"); var criar = Kit.Colunas("*", "8", "Auto"); var ok = Peca.Botao("BotaoLargo", "Salvar", null, () => Guardar()); ok.MinWidth = 68;
            criar.Children.Add(novo); criar.Children.Add(Kit.Em(ok, 2)); criar.Margin = new Thickness(0, 8, 0, 0); criar.Visibility = Visibility.Collapsed;
            void Guardar()
            {
                var n = novo.Text.Trim(); if (n == "") return;
                PresetStore.Guardar(t, new Padrao { Nome = n, Estilo = E, Campo = t >= Tipo.CampoTexto ? C with { Nome = "", Marcado = false } : null, Texto = t == Tipo.CampoBotao ? _m.Escolhido?.Texto : null });
                criar.Visibility = Visibility.Collapsed; Valores();
            }
            novo.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Guardar(); } else if (e.Key == Key.Escape) { e.Handled = true; criar.Visibility = Visibility.Collapsed; } };
            lista = Kit.Botao("Caixa", nome, null, () => Suspensa.Abrir(lista, lista.ActualWidth + 38, s => Listar(s, t)));
            guarda = UtiloPdfTooltips.GuardarPadrao(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Salvar, 13), null, () => { bool abre = criar.Visibility != Visibility.Visible; criar.Visibility = Peca.Se(abre); if (!abre) return; novo.Text = "Padrão " + (PresetStore.De(t).Count + 1); Dispatcher.BeginInvoke(() => { novo.Focus(); novo.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input); })); guarda.Width = guarda.Height = 30;
            var g = Kit.Colunas("*", "8", "30"); g.Children.Add(lista); g.Children.Add(Kit.Em(guarda, 2));
            _situar.Add(() => nome.Text = PresetStore.De(t).FirstOrDefault(p => p.Estilo == E)?.Nome ?? (PresetStore.De(t).Count == 0 ? "Nenhum salvo" : "Personalizado"));
            return Peca.Cartao(Peca.Titulo("Padrão"), g, criar);
        }

        void Listar(Suspensa s, Tipo t)
        {
            s.Limpar(); s.Item("De fábrica", E == Estilo.De(t), () => _m.Aplicar(new Padrao { Estilo = Estilo.De(t) }));
            foreach (var p in PresetStore.De(t))
            {
                var nome = new InlineName { Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false }; nome.Rotulo.Text = p.Nome; nome.Mudou += n => { PresetStore.Renomear(t, p, n); Listar(s, t); Valores(); };
                var linha = Kit.Botao("LinhaMenu", new TextBlock(), null, () => { if (nome.Editando) return; Suspensa.Fechar(); _m.Aplicar(p); }); if (p.Estilo == E) linha.Tag = "on";
                var l = Icone_(Icone.Lapis, "Renomear", () => { nome.IsHitTestVisible = true; nome.Editar(); }); var x = Icone_(Icone.Lixeira, "Excluir", () => { PresetStore.Excluir(t, p); Listar(s, t); Valores(); }); l.Width = l.Height = x.Width = x.Height = 26;
                var g = Kit.Colunas("*", "Auto"); var botoes = Kit.Fila(l, x); botoes.Margin = new Thickness(0, 0, 30, 0); Grid.SetColumnSpan(linha, 2); g.Children.Add(linha); g.Children.Add(nome); g.Children.Add(Kit.Em(botoes, 1)); s.Por(g);
            }
        }

        // ---- cores ----

        FrameworkElement Cor(Tipo t)
        {
            var quais = t switch
            {
                Tipo.Lapis or Tipo.Linha => new[] { 0 }, Tipo.Tarja => new[] { 1 }, Tipo.Texto => new[] { 2 },
                Tipo.Retangulo or Tipo.Arredondado or Tipo.Circulo => new[] { 0, 1 }, _ => new[] { 2, 1, 0 },
            };
            bool marcador = t is Tipo.CampoMarcar or Tipo.CampoOpcao; string N(int q) => q == 0 ? "Borda" : q == 1 ? "Fundo" : marcador ? "Marcador" : "Texto";
            string Inteiro(int q) => quais.Length == 1 && q != 2 ? "Cor" : q == 0 ? "Cor da borda" : q == 1 ? "Cor de fundo" : marcador ? "Cor do marcador" : "Cor do texto";
            var titulo = Peca.Titulo(""); var onde = new ContentControl { Focusable = false }; int vez = quais[0]; ColorPickerPopup p = null;
            string Le() => vez switch { 0 => E.Traco, 1 => E.Fundo, _ => E.Letra };
            void Usar(int q)
            {
                vez = q; titulo.Text = Inteiro(q); p = new ColorPickerPopup(q != 2 && t is not (Tipo.Tarja or Tipo.Lapis or Tipo.Linha)); p.Por(Le());
                p.Mudou += c => _m.MudarEstilo("cor" + q, e => q switch { 0 => e with { Traco = c, Espessura = c != null && e.Espessura == 0 ? 1 : e.Espessura }, 1 => e with { Fundo = c }, _ => e with { Letra = c } }); onde.Content = p;
            }
            _situar.Add(() => p?.Por(Le())); Usar(vez);
            if (quais.Length == 1) return Peca.Cartao(titulo, onde);
            var abas = Peca.Partes<int>("Pdf.Cor", quais.Length, Usar, quais.Select(q => (q, N(q), (Func<RadioButton, RadioButton>)null)).ToArray()); Peca.Marcar(abas, vez); abas.Margin = new Thickness(0, 0, 0, 10);
            return Peca.Cartao(abas, titulo, onde);
        }

        // ---- traço e cantos ----

        FrameworkElement Traco(Tipo t)
        {
            var c = new List<UIElement> { Barra("Espessura", t == Tipo.Lapis ? 40 : 20, 0.5, e => e.Espessura, (e, v) => e with { Espessura = Math.Min(60, v) }) };
            if (t is Tipo.Arredondado or Tipo.Anotacao)
            {
                c.Add(Com(Barra("Raio", 100, 1, e => e.Raio, (e, v) => e with { Raio = v }), 10));
                var trava = Peca.Interruptor("Raio fixo", true, v => _m.MudarEstilo(null, e => e with { RaioFixo = v }), out var linha); UtiloPdfTooltips.Trava(linha); c.Add(Com(linha, 6)); _situar.Add(() => trava.IsChecked = E.RaioFixo);
            }
            if (t == Tipo.Linha) { var seta = Peca.Interruptor("Seta na ponta", false, v => _m.MudarEstilo(null, e => e with { Seta = v }), out var linha); c.Add(Com(linha, 8)); _situar.Add(() => seta.IsChecked = E.Seta); }
            return Peca.Cartao(c.ToArray());
        }

        // ---- letra ----

        FrameworkElement Letra(Tipo t)
        {
            var nome = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }; Button fonte = null;
            fonte = Kit.Botao("Caixa", nome, null, () => Suspensa.Abrir(fonte, fonte.ActualWidth, s =>
            {
                foreach (var f in Base14.Familias)
                {
                    s.Titulo(f);
                    foreach (var (n, i, q) in new[] { (false, false, "Normal"), (true, false, "Negrito"), (false, true, "Itálico"), (true, true, "Negrito itálico") })
                    {
                        var g = Kit.Colunas("*", "Auto"); var letra = Base14.NaTela(f); var peso = n ? FontWeights.Bold : FontWeights.Normal; var jeito = i ? FontStyles.Italic : FontStyles.Normal;
                        g.Children.Add(new TextBlock { Text = q, FontFamily = letra, FontWeight = peso, FontStyle = jeito, FontSize = 13 }); g.Children.Add(Kit.Em(new TextBlock { Text = "Aa Bb", FontFamily = letra, FontWeight = peso, FontStyle = jeito, FontSize = 13, Opacity = 0.7 }, 1));
                        var b = Kit.Botao("LinhaMenu", g, null, () => { Suspensa.Fechar(); _m.MudarEstilo(null, e => e with { Fonte = f, Negrito = n, Italico = i }); }); b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                        if (E.Fonte == f && E.Negrito == n && E.Italico == i) b.Tag = "on"; s.Por(b);
                    }
                }
            }));
            _situar.Add(() => { nome.Text = E.Fonte; nome.FontFamily = Base14.NaTela(E.Fonte); nome.FontWeight = E.Negrito ? FontWeights.Bold : FontWeights.Normal; nome.FontStyle = E.Italico ? FontStyles.Italic : FontStyles.Normal; });
            var corpo = Numero(v => { if (v >= 4) _m.MudarEstilo("corpo", e => e with { Corpo = Math.Min(200, v) }); }); _situar.Add(() => Escrever(corpo, Medida.Numero(E.Corpo)));
            ToggleButton K(string g, string dica, Func<Estilo, bool> le, Func<Estilo, bool, Estilo> poe) { var b = Kit.Chave("ChaveIcone", Kit.Glifo(g, 13), dica, v => _m.MudarEstilo(null, e => poe(e, v))); b.Width = b.Height = 28; _situar.Add(() => b.IsChecked = le(E)); return b; }
            var linha = Kit.Colunas("Auto", "Auto", "*", "Auto"); linha.Margin = new Thickness(0, 8, 0, 0);
            linha.Children.Add(corpo); linha.Children.Add(Kit.Em(Unidade_(), 1));
            var botoes = Kit.Fila(K("\uE8DD", "Negrito", e => e.Negrito, (e, v) => e with { Negrito = v }), K("\uE8DB", "Itálico", e => e.Italico, (e, v) => e with { Italico = v }));
            if (t is Tipo.Texto or Tipo.Anotacao or Tipo.CampoTexto or Tipo.CampoArea or Tipo.CampoData or Tipo.CampoBotao)
            {
                var risco = new Border { Width = 1, Height = 16, Margin = new Thickness(6, 0, 6, 0) }; Cores.Pintar(risco, BackgroundProperty, Tokens.Divisor); botoes.Children.Add(risco);
                foreach (var (a, g, d) in new[] { (Alinhar.Esquerda, "\uE8E4", "Alinhar à esquerda"), (Alinhar.Centro, "\uE8E3", "Centralizar"), (Alinhar.Direita, "\uE8E2", "Alinhar à direita") }) botoes.Children.Add(K(g, d, e => e.Alinhar == a, (e, _) => e with { Alinhar = a }));
            }
            linha.Children.Add(Kit.Em(botoes, 3));
            return Peca.Cartao(Peca.Titulo("Fonte"), fonte, linha);
        }

        // ---- campos ----

        FrameworkElement DoCampo(Tipo t)
        {
            var c = new List<UIElement>(); bool objeto = _m.Escolhido != null;
            void Mudar(string k, Func<Campo, Campo> f) => _m.MudarCampo(k, f);
            FrameworkElement Chave(string nome, Func<Campo, bool> le, Func<Campo, bool, Campo> poe) { var x = Peca.Interruptor(nome, false, v => Mudar(null, z => poe(z, v)), out var l); _situar.Add(() => x.IsChecked = le(C)); return l; }
            if (objeto)
            {
                c.Add(Peca.Titulo(t == Tipo.CampoOpcao ? "Nome da opção" : "Nome do campo"));
                c.Add(Texto("Nome", 1, () => C.Nome, v =>
                {
                    v = v.Trim(); if (v == "" || v == C.Nome) return;
                    // dois campos com o mesmo nome dividiriam o valor: o que um recebe apareceria no outro
                    if (_m.Atual.Folhas.SelectMany(f => f.Itens).Any(i => i.Id != _m.ItemId && i.C?.Nome == v && i.C.Grupo == C.Grupo)) { Problema?.Invoke("Já existe um campo chamado “" + v + "”."); return; }
                    Mudar("nome", x => x with { Nome = v });
                }));
            }
            if (t == Tipo.CampoOpcao) { c.Add(Rotulo("Grupo")); c.Add(UtiloPdfTooltips.Grupo(Texto("Grupo 1", 1, () => C.Grupo == "" ? "Grupo 1" : C.Grupo, v => { if (v.Trim() != "") Mudar("grupo", x => x with { Grupo = v.Trim() }); }))); }
            if (t == Tipo.CampoBotao)
            {
                if (objeto) { c.Add(Rotulo("Texto do botão")); c.Add(Texto("Botão", 1, () => _m.Escolhido?.Texto, v => { if (_m.Escolhido is { } i) _m.MudarItem(i, i with { Texto = v }, "rotulo"); })); }
                c.Add(Rotulo("Ao clicar")); var a = Peca.Partes<AcaoDoBotao>("Pdf.Acao", 3, v => Mudar(null, x => x with { Acao = v }), (AcaoDoBotao.Limpar, "Limpar", null), (AcaoDoBotao.Imprimir, "Imprimir", null), (AcaoDoBotao.Abrir, "Abrir URL", null)); c.Add(a);
                var url = Texto("https://", 1, () => C.Endereco, v => Mudar("url", x => x with { Endereco = v.Trim() })); url.Margin = new Thickness(0, 8, 0, 0); c.Add(url); _situar.Add(() => { Peca.Marcar(a, C.Acao); url.Visibility = Peca.Se(C.Acao == AcaoDoBotao.Abrir); });
            }
            if (t is Tipo.CampoLista or Tipo.CampoMultipla) { c.Add(Rotulo("Itens")); c.Add(UtiloPdfTooltips.Itens(Texto("Um por linha", 4, () => E.Itens, v => _m.MudarEstilo("itens", e => e with { Itens = v })))); }
            if (t == Tipo.CampoData)
            {
                c.Add(Rotulo("Formato")); var nome = new TextBlock(); Button b = null; var formatos = new[] { "dd/MM/yyyy", "dd/MM/yy", "yyyy-MM-dd", "MM/yyyy" };
                b = Kit.Botao("Caixa", nome, null, () => Suspensa.Abrir(b, b.ActualWidth, s => { foreach (var f in formatos) s.Item(DateTime.Today.ToString(f, Medida.Portugues), E.Formato == f, () => _m.MudarEstilo(null, e => e with { Formato = f }), f.Replace('y', 'a').ToLowerInvariant()); })); c.Add(b);
                _situar.Add(() => nome.Text = (E.Formato ?? formatos[0]).Replace('y', 'a').ToLowerInvariant());
            }
            if (t is Tipo.CampoTexto or Tipo.CampoArea or Tipo.CampoLista or Tipo.CampoMultipla or Tipo.CampoData) { c.Add(Rotulo("Valor inicial")); c.Add(Texto("Vazio", t == Tipo.CampoArea ? 3 : 1, () => C.Valor, v => Mudar("valor", x => x with { Valor = v }))); }
            c.Add(Rotulo("Dica ao passar o mouse")); c.Add(UtiloPdfTooltips.Dica(Texto("Nenhuma", 1, () => C.Dica, v => Mudar("dica", x => x with { Dica = v }))));
            if (objeto && t is Tipo.CampoMarcar or Tipo.CampoOpcao) c.Add(Com(Chave("Já vem marcado", x => x.Marcado, (x, v) => x with { Marcado = v }), 8));
            if (t != Tipo.CampoBotao) { c.Add(UtiloPdfTooltips.Obrigatorio(Com(Chave("Obrigatório", x => x.Obrigatorio, (x, v) => x with { Obrigatorio = v }), 6))); c.Add(UtiloPdfTooltips.SoLeitura(Chave("Somente leitura", x => x.SoLeitura, (x, v) => x with { SoLeitura = v }))); }
            else c.Add(UtiloPdfTooltips.Imprime(Com(Chave("Aparece ao imprimir", x => x.Imprime, (x, v) => x with { Imprime = v }), 6)));
            if (c[0] is FrameworkElement p) p.Margin = new Thickness(p.Margin.Left, 0, p.Margin.Right, p.Margin.Bottom);
            return Peca.Cartao(c.ToArray());
        }
    }
}
