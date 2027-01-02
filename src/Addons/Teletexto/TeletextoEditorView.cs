using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// O editor de um roteiro: o nome, a formatação e o texto com a margem dos números. Clicar numa linha, ou escolher várias, abre o cartão da velocidade e do destaque ao
    /// lado dela. Tudo se guarda sozinho, menos num roteiro novo: ele só passa a existir no Salvar.
    /// </summary>
    sealed class TeletextoEditorView : Pagina
    {
        const string Formato = "Utilo.Teletexto.Linhas";        // o que se copia daqui, com a formatação
        internal const double AltoDaLinha = 23, CorpoDaLetra = 14;
        readonly TeletextoView _v; readonly Roteiro _r;
        readonly RichTextBox _t; readonly MargemDeLinhas _margem = new(); readonly ScrollViewer _rola; readonly Canvas _camada = new();
        readonly TextBox _nome; readonly Button _favorito, _iniciar, _voltar, _cancelar, _salvar;
        readonly ToggleButton _negrito, _italico, _sublinhado;
        readonly DispatcherTimer _guarda = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) }, _abre = new() { Interval = TimeSpan.FromMilliseconds(170) };
        CartaoDaLinha _cartao; (int De, int Ate) _pedido; Popup _cores;
        bool _mudou, _medir, _marcando, _carregando, _novo;

        public TeletextoEditorView(TeletextoView v, Roteiro r, bool novo = false)
        {
            _v = v; _r = r; _novo = novo;
            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) RowDefinitions.Add(new RowDefinition { Height = h });

            // ---- nome | favorito, iniciar (no rascunho: voltar, ou cancelar e salvar) ----
            var topo = Peca.Colunas("*", "Auto"); topo.Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro);
            _nome = new TextBox { Text = r.Nome, MaxLength = 120, Height = 30, FontWeight = FontWeights.SemiBold, Padding = new Thickness(10, 3, 10, 4), VerticalContentAlignment = VerticalAlignment.Center }; _nome.SetResourceReference(StyleProperty, "FieldBox");
            System.Windows.Automation.AutomationProperties.SetName(_nome, "Nome do roteiro");
            void Nomear() { if (_novo) return; TeletextoStore.Renomear(_r, _nome.Text); _nome.Text = _r.Nome; }
            _nome.LostKeyboardFocus += (_, __) => Nomear(); _nome.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Down) { e.Handled = true; _t.Focus(); } };
            topo.Children.Add(_nome);
            var acoes = new StackPanel { Orientation = Orientation.Horizontal }; topo.Children.Add(Peca.Na(acoes, 1));
            Button B(Button b) { b.Height = 30; b.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); acoes.Children.Add(b); return b; }
            _favorito = B(Pecas.Discreto("\uE734", "Favoritar", () => { TeletextoStore.Favoritar(_r); Estado(); })); _favorito.Width = 30;
            _iniciar = B(PecasDoPainel.Botao("Iniciar", "\uE768", Iniciar, "AccentPill")); _iniciar.ToolTip = "Abrir o teleprompter (F5)";
            _voltar = B(PecasDoPainel.Botao("Voltar", null, v.Voltar, "Pill")); _cancelar = B(PecasDoPainel.Botao("Cancelar", null, v.Voltar, "Pill")); _salvar = B(PecasDoPainel.Botao("Salvar", null, Salvar, "AccentPill"));
            Children.Add(topo);

            // ---- o texto ----
            _t = new RichTextBox { FontSize = CorpoDaLetra, AcceptsReturn = true, AcceptsTab = false, AllowDrop = true, FocusVisualStyle = null, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _t.SetResourceReference(StyleProperty, "Editor"); System.Windows.Automation.AutomationProperties.SetName(_t, "Texto do roteiro");
            ScriptDocument.ComImagens(_t, TeletextoStore.Midia(r.Id));
            var c = TeletextoStore.Ler(r.Id); TeletextoStore.VarrerImagens(r.Id, c);
            _carregando = true; var doc = ScriptDocument.Montar(c); doc.LineHeight = AltoDaLinha; _t.Document = doc; _carregando = false;
            _margem.SetBinding(MargemDeLinhas.TintaProperty, new System.Windows.Data.Binding("Foreground") { Source = _t });
            _margem.Escolheu += (de, ate) => { Escolher(de, ate); Abrir(de, ate); };
            var pagina = Peca.Colunas("Auto", "*"); pagina.Children.Add(_margem); pagina.Children.Add(Peca.Na(_t, 1));
            _rola = Pecas.Rolagem(pagina, Tokens.Respiro);
            pagina.RequestBringIntoView += Seguir;
            _rola.SizeChanged += (_, __) => _t.MinHeight = Math.Max(0, _rola.ActualHeight - 2 * Tokens.Respiro);
            _rola.ScrollChanged += (_, e) => { if (e.VerticalChange != 0 && _cartao != null && !_marcando) FecharCartao(); };
            var folha = new Border { Child = _rola, Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao, Background = Peca.Cor("#0FFFFFFF") };
            SetRow(folha, 2); Children.Add(folha);

            // ---- formatação ----
            var barra = new StackPanel { Orientation = Orientation.Horizontal };
            _negrito = Formatar("\uE8DD", "Negrito (Ctrl+B)", EditingCommands.ToggleBold); _italico = Formatar("\uE8DB", "Itálico (Ctrl+I)", EditingCommands.ToggleItalic); _sublinhado = Formatar("\uE8DC", "Sublinhado (Ctrl+U)", EditingCommands.ToggleUnderline);
            foreach (var b in new[] { _negrito, _italico, _sublinhado }) barra.Children.Add(b);
            void Risco() => barra.Children.Add(new Border { Width = 1, Margin = new Thickness(6, 5, 6, 5), Risco = Bordas.Divisor });
            Button Acao(string glifo, string dica, Action a) { var b = Peca.BotaoDeIcone(glifo, 14, dica, a); b.Width = 32; b.Height = 28; System.Windows.Automation.AutomationProperties.SetName(b, dica); barra.Children.Add(b); return b; }
            Risco();
            Button letra = null, destaque = null;
            letra = Acao("\uE8D3", "Cor do texto", () => Colorir(letra, TextElement.ForegroundProperty, "Cor padrão")); destaque = Acao("\uE7E6", "Destaque do texto", () => Colorir(destaque, TextElement.BackgroundProperty, "Sem destaque"));
            Risco();
            Acao("\uE8B9", "Inserir imagem", EscolherImagem);
            Acao("\uEC4A", "Velocidade e destaque da linha", () => { var (de, ate) = LinhasEscolhidas(); Abrir(de, ate); });
            var caixa = new Border { Child = barra, Height = 36, Padding = new Thickness(3), Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao, Background = Peca.Cor("#0FFFFFFF") };
            SetRow(caixa, 1); Children.Add(caixa);

            // por cima de tudo desta página, mas nunca das abas: a página começa embaixo delas
            SetRowSpan(_camada, 3); Children.Add(_camada);

            _nome.TextChanged += (_, __) => Botao();
            Ligar(); Estado(); Botao();
            Loaded += (_, __) => { Medir(); if (c.Linhas.Count == 0) { _nome.Focus(); _nome.SelectAll(); } else _t.Focus(); };
        }

        static ToggleButton Formatar(string glifo, string dica, RoutedUICommand comando)
        {
            var t = PecasDoPainel.Glifo(glifo, 14);
            var b = new ToggleButton { Content = t, ToolTip = dica, Cursor = Cursors.Hand, Tag = comando };
            b.SetResourceReference(StyleProperty, "Formatar"); System.Windows.Automation.AutomationProperties.SetName(b, dica);
            return b;
        }

        /// <summary>Comandos da caixa de texto que um roteiro não tem: alinhar, listas, tamanho de letra, recuo.</summary>
        static readonly HashSet<ICommand> Fora = new()
        {
            EditingCommands.AlignCenter, EditingCommands.AlignJustify, EditingCommands.AlignLeft, EditingCommands.AlignRight, EditingCommands.ToggleBullets, EditingCommands.ToggleNumbering,
            EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize, EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript, EditingCommands.IncreaseIndentation, EditingCommands.DecreaseIndentation,
        };

        void Ligar()
        {
            foreach (var b in new[] { _negrito, _italico, _sublinhado }) b.Click += (_, __) => { _t.Focus(); ((RoutedUICommand)b.Tag).Execute(null, _t); Botoes(); };
            CommandManager.AddPreviewExecutedHandler(_t, (_, e) =>
            {
                if (Fora.Contains(e.Command)) e.Handled = true;
                else if (e.Command == EditingCommands.EnterLineBreak) { e.Handled = true; EditingCommands.EnterParagraphBreak.Execute(null, _t); }
                else if (e.Command == ApplicationCommands.Copy || e.Command == ApplicationCommands.Cut) { e.Handled = true; Copiar(e.Command == ApplicationCommands.Cut); }
                else if (e.Command == ApplicationCommands.Paste) { e.Handled = true; Colar(Clipboard.GetDataObject()); }
            });
            // arrastar um pedaço de texto levaria a formatação do WPF, com a cor do tema de agora presa nele
            DataObject.AddCopyingHandler(_t, (_, e) => { if (e.IsDragDrop) e.CancelCommand(); });
            _t.PreviewDragOver += (_, e) => { e.Effects = Imagens(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            _t.PreviewDrop += (_, e) => { e.Handled = true; if (_t.GetPositionFromPoint(e.GetPosition(_t), true) is { } onde) _t.CaretPosition = onde; foreach (var a in Imagens(e.Data)) PorImagem(a); };

            _t.TextChanged += (_, __) => { if (_carregando) return; _mudou = true; _guarda.Stop(); _guarda.Start(); if (!_marcando) FecharCartao(); Medir(); Botao(); };
            _t.SizeChanged += (_, __) => Medir();
            _t.SelectionChanged += (_, __) => { Botoes(); if (_cartao == null && !_margem.IsMouseCaptured) { var (de, ate) = LinhasEscolhidas(); _margem.Realcar(de, ate); } };
            _guarda.Tick += (_, __) => Guardar();

            // o cartão espera um instante: no segundo clique de um duplo clique ele nem chega a aparecer
            _abre.Tick += (_, __) => { _abre.Stop(); Abrir(_pedido.De, _pedido.Ate); };
            _t.PreviewMouseLeftButtonDown += (_, __) => { _abre.Stop(); FecharCartao(); };
            _t.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
            {
                if (e.ClickCount > 1 || _margem.Em(e.GetPosition(_t).Y) < 0) return;
                var (de, ate) = LinhasEscolhidas();
                // um pedaço escolhido dentro de uma linha é para formatar, não para mudar a linha
                if (de == ate && !_t.Selection.IsEmpty) return;
                _pedido = (de, ate); _abre.Start();
            }), true);
            _t.PreviewMouseRightButtonUp += (_, e) => { if (ImagemEm(e.GetPosition(_t)) is { } i) { e.Handled = true; MenuDaImagem(i); } };
            PreviewKeyDown += (_, e) => { _abre.Stop(); if (e.Key == Key.F5) { e.Handled = true; if (!_novo) Iniciar(); } };
            PreviewMouseDown += (_, e) => { if (_cartao != null && !_cartao.IsMouseOver && e.OriginalSource is DependencyObject) FecharCartao(); };
        }

        // ---------------- guardar ----------------

        /// <summary>Um roteiro novo com alguma coisa escrita, ou com outro nome: sair sem salvar perderia algo.</summary>
        public bool Sujo => _novo && (_nome.Text.Trim() != _r.Nome || Linhas() is var p && (p.Length > 1 || p.Any(l => ScriptDocument.Ler(l) != default || ScriptDocument.Ler(l, l.ContentStart, l.ContentEnd).T.Count > 0)));

        void Botao()
        {
            bool sujo = Sujo;
            static void V(UIElement e, bool sim) => e.Visibility = sim ? Visibility.Visible : Visibility.Collapsed;
            V(_favorito, !_novo); V(_iniciar, !_novo); V(_voltar, _novo && !sujo); V(_cancelar, sujo); V(_salvar, sujo);
        }

        void Salvar()
        {
            FecharCartao(); _guarda.Stop(); _mudou = _novo = false;
            TeletextoStore.Salvar(_r, _nome.Text, ScriptDocument.Ler(_t.Document));
            _nome.Text = _r.Nome; Botao(); _v.Salvou(_r); _t.Focus();
        }

        /// <summary>Saiu do editor sem salvar o roteiro novo. Esconder o painel não passa por aqui: o rascunho espera a volta.</summary>
        public void Descartar() { if (_novo) TeletextoStore.Descartar(_r); }

        void Guardar()
        {
            _guarda.Stop();
            // rascunho, ou excluído com o editor aberto: não passa a existir
            if (!_mudou || TeletextoStore.Roteiro(_r.Id) != _r) return;
            _mudou = false; TeletextoStore.GravarTexto(_r, ScriptDocument.Ler(_t.Document));
        }

        public override void Sair()
        {
            _abre.Stop(); FecharCartao(); if (_cores != null) _cores.IsOpen = false;
            if (_nome.IsKeyboardFocused && TeletextoStore.Roteiro(_r.Id) == _r) TeletextoStore.Renomear(_r, _nome.Text);
            Guardar();
        }

        public override bool Escapar() { if (_cores != null) { _cores.IsOpen = false; return true; } if (_cartao == null) return false; FecharCartao(); return true; }

        void Iniciar() { FecharCartao(); Guardar(); _v.Iniciar(_r, ScriptDocument.Ler(_t.Document)); }

        void Estado()
        {
            void Um(Button b, bool sim, string g, string aceso, string dica, string tirar)
            {
                var t = (TextBlock)b.Content; t.Text = sim ? aceso : g; b.ToolTip = sim ? tirar : dica; System.Windows.Automation.AutomationProperties.SetName(b, (string)b.ToolTip);
                if (sim) Hover.Texto(t, Peca.Cor("#4CC2FF")); else t.ClearValue(TextBlock.ForegroundProperty);
            }
            Um(_favorito, _r.Favorito, "\uE734", "\uE735", "Favoritar", "Tirar dos Favoritos");
        }

        // ---------------- linhas ----------------

        Paragraph[] Linhas() => _t.Document.Blocks.OfType<Paragraph>().ToArray();

        /// <summary>A altura de cada linha depois do próximo desenho, uma vez só para uma série de mudanças.</summary>
        void Medir()
        {
            if (_medir) return;
            _medir = true;
            Dispatcher.BeginInvoke(() =>
            {
                _medir = false;
                if (!_t.IsLoaded || _t.ActualWidth < 1) return;
                var p = Linhas(); var topos = new double[p.Length + 1];
                // o retângulo do cursor é só da altura da letra, com a folga da linha toda embaixo: dividida em cima e embaixo, a letra fica no meio da luz da margem (a primeira linha começa acima do zero)
                static double Sobra(Rect r) => Math.Max(0, (AltoDaLinha - r.Height) / 2);
                for (int i = 0; i < p.Length; i++)
                {
                    Rect a = p[i].ContentStart.GetCharacterRect(LogicalDirection.Forward), b = p[i].ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                    if (!a.IsEmpty) topos[i] = Math.Max(i > 0 ? topos[i - 1] : -AltoDaLinha, a.Top - Sobra(a));
                    topos[i + 1] = Math.Max(topos[i], b.IsEmpty ? topos[i] + AltoDaLinha : b.Bottom + Sobra(b));
                }
                _margem.Por(topos, Array.ConvertAll(p, ScriptDocument.Ler));
                var (de, ate) = _cartao != null ? (_cartao.De, _cartao.Ate) : LinhasEscolhidas(); _margem.Realcar(de, ate);
            }, DispatcherPriority.Loaded);
        }

        (int De, int Ate) LinhasEscolhidas()
        {
            var p = Linhas(); var s = _t.Selection;
            int de = Array.IndexOf(p, s.Start.Paragraph), ate = Array.IndexOf(p, s.End.Paragraph);
            if (de < 0) de = ate < 0 ? p.Length - 1 : ate; if (ate < de) ate = de;
            // a seleção que só encosta no começo da linha de baixo não conta com ela
            if (ate > de && s.End.CompareTo(p[ate].ContentStart) <= 0) ate--;
            return (Math.Max(0, de), Math.Max(0, ate));
        }

        void Escolher(int de, int ate)
        {
            var p = Linhas(); if (ate >= p.Length) return;
            _t.Focus();
            if (de == ate) _t.CaretPosition = p[de].ContentEnd; else _t.Selection.Select(p[de].ContentStart, p[ate].ContentEnd);
        }

        /// <summary>A página acompanha o cursor com a linha inteira à vista: o pedido do WPF o deixaria debaixo do recorte de 8 px. Ganhar o foco não mexe na rolagem.</summary>
        void Seguir(object s, RequestBringIntoViewEventArgs e)
        {
            e.Handled = true;
            if (e.TargetRect.IsEmpty || e.TargetObject is not Visual v || !v.IsDescendantOf(_rola)) return;
            var r = v.TransformToAncestor(_rola).TransformBounds(e.TargetRect); const double folga = Tokens.Respiro + 6;
            double d = r.Top < folga ? r.Top - folga : r.Bottom > _rola.ActualHeight - folga ? r.Bottom - _rola.ActualHeight + folga : 0;
            if (d != 0) _rola.ScrollToVerticalOffset(_rola.VerticalOffset + d);
        }

        // ---------------- o cartão da linha ----------------

        void Abrir(int de, int ate)
        {
            FecharCartao();
            var p = Linhas(); if (!IsLoaded || p.Length == 0 || ate >= p.Length || ate >= _margem.Linhas) return;
            var c = _cartao = new CartaoDaLinha(Array.ConvertAll(p, ScriptDocument.Ler), de, ate, TeletextoStore.Ajustes.Velocidade, Marcar);
            c.Fechar += FecharCartao; c.Intervalo += () => _margem.Realcar(c.De, c.Ate);
            _camada.Children.Add(c); c.Measure(new Size(CartaoDaLinha.Largura, double.PositiveInfinity));
            double alto = c.DesiredSize.Height, topo = _margem.TranslatePoint(new Point(0, _margem.Onde(de).Topo), _camada).Y, fim = _margem.TranslatePoint(new Point(0, _margem.Onde(ate).Base), _camada).Y;
            // a linha pode estar só em parte à vista: vale o que aparece dela
            double janela = _rola.TranslatePoint(default, _camada).Y; topo = Math.Clamp(topo, janela, janela + _rola.ActualHeight); fim = Math.Clamp(fim, janela, janela + _rola.ActualHeight);
            var (y, cima) = ContasDoCartao.Lugar(topo, fim, alto, _camada.ActualHeight - Tokens.Respiro);
            Canvas.SetTop(c, Math.Round(y)); Canvas.SetLeft(c, Math.Min(_margem.TranslatePoint(new Point(_margem.ActualWidth, 0), _camada).X, _camada.ActualWidth - CartaoDaLinha.Largura - Tokens.Respiro));
            _margem.Realcar(c.De, c.Ate); c.Entrar(cima);
        }

        void FecharCartao()
        {
            if (_cartao is not { } c) return;
            c.Terminar(); _cartao = null; _camada.Children.Remove(c);
            var (de, ate) = LinhasEscolhidas(); _margem.Realcar(de, ate);
        }

        void Marcar(Marca[] marcas)
        {
            var p = Linhas(); if (p.Length != marcas.Length) return;
            _marcando = true; _t.BeginChange();
            try { for (int i = 0; i < p.Length; i++) ScriptDocument.Marcar(p[i], marcas[i]); }
            finally { _t.EndChange(); _marcando = false; }
            Medir();
        }

        // ---------------- formatação ----------------

        void Botoes()
        {
            var s = _t.Selection;
            _negrito.IsChecked = s.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= 600;
            _italico.IsChecked = s.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle i && i != FontStyles.Normal;
            _sublinhado.IsChecked = s.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection { Count: > 0 };
        }

        /// <summary>As cores embaixo do botão. Sem nada escolhido, a cor vale para a palavra do cursor.</summary>
        void Colorir(Button botao, DependencyProperty q, string tirar)
        {
            FecharCartao();
            if (_t.Selection.IsEmpty) EscolherPalavra();
            bool letra = q == TextElement.ForegroundProperty;
            var s = new StackPanel { Width = 300 };
            var popup = _cores = SemSombra.Vestir(new Popup { PlacementTarget = botao, Placement = PlacementMode.Bottom, VerticalOffset = 6, AllowsTransparency = true, StaysOpen = false });
            string nova = null;
            var espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            void Aplicar() { espera.Stop(); if (nova == null) return; _t.Selection.ApplyPropertyValue(q, letra ? ScriptDocument.Letra(nova) : ScriptDocument.Destaque(nova)); nova = null; }
            espera.Tick += (_, __) => Aplicar();
            var atual = ScriptDocument.Texto(_t.Selection.GetPropertyValue(q) as Brush);
            s.Children.Add(new CoresDoPerfil(Paleta.De(atual), cor => { nova = Paleta.Texto(cor); espera.Stop(); espera.Start(); }));
            var limpar = PecasDoPainel.Botao(tirar, "\uE75C", () => { nova = null; espera.Stop(); _t.BeginChange(); try { ScriptDocument.Limpar(_t.Selection, q); } finally { _t.EndChange(); } popup.IsOpen = false; }); limpar.Margin = new Thickness(0, 12, 0, 0); limpar.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(limpar);
            var caixa = new Border { Child = s, Padding = new Thickness(12), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#2C2C2C"), UseLayoutRounding = true, SnapsToDevicePixels = true };
            caixa.Resources.MergedDictionaries.Add(TeletextoView.Tema());
            TextElement.SetForeground(caixa, Peca.Cor("#F2F2F2")); TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            caixa.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; } };      // com o foco numa caixa de dentro
            popup.Closed += (_, __) => { Aplicar(); if (_cores == popup) _cores = null; _t.Focus(); };
            popup.Child = caixa; popup.IsOpen = true;
        }

        void EscolherPalavra()
        {
            if (_t.CaretPosition.Paragraph is not { } p) return;
            TextPointer a = _t.CaretPosition, b = a;
            static bool Letra(TextPointer t, LogicalDirection d) => t.GetTextInRun(d) is { Length: > 0 } s && !char.IsWhiteSpace(d == LogicalDirection.Forward ? s[0] : s[^1]);
            while (Letra(a, LogicalDirection.Backward)) a = a.GetPositionAtOffset(-1);
            while (Letra(b, LogicalDirection.Forward)) b = b.GetPositionAtOffset(1);
            _t.Selection.Select(a, b);
        }

        // ---------------- copiar e colar ----------------

        sealed class Copia { public string De { get; set; } public List<Linha> Linhas { get; set; } }

        void Copiar(bool recortar)
        {
            if (_t.Selection.IsEmpty) return;
            var linhas = ScriptDocument.Recortar(_t.Selection);
            var d = new DataObject(); d.SetText(ScriptDocument.TextoDe(linhas)); d.SetData(Formato, JsonSerializer.Serialize(new Copia { De = _r.Id, Linhas = linhas }));
            try { Clipboard.SetDataObject(d, true); }
            // outro programa está com a área de transferência: nada foi copiado, então nada é recortado
            catch (System.Runtime.InteropServices.COMException ex) { Falha.Registrar(ex); return; }
            if (recortar) _t.Selection.Text = "";
        }

        void Colar(IDataObject d)
        {
            try
            {
                if (d?.GetDataPresent(Formato) == true && d.GetData(Formato) is string json && JsonSerializer.Deserialize<Copia>(json) is { Linhas: { } linhas } c)
                {
                    foreach (var l in linhas) l.T.RemoveAll(t => t.Img != null && Path.GetFileName(t.Img) != t.Img);      // a área de transferência é de todos: só nomes, nunca caminhos
                    if (c.De != _r.Id) foreach (var t in linhas.SelectMany(l => l.T).Where(t => t.Img != null)) TrazerImagem(c.De, t);
                    ScriptDocument.Inserir(_t, linhas);
                }
                else if (Imagens(d) is { Length: > 0 } arquivos) foreach (var a in arquivos) PorImagem(a);
                else if (d?.GetDataPresent(DataFormats.UnicodeText) == true && d.GetData(DataFormats.UnicodeText) is string texto) ScriptDocument.Inserir(_t, ScriptDocument.DeTexto(texto));
                else if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } foto)
                {
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(foto)); using var m = new MemoryStream(); png.Save(m); PorImagem(m.ToArray(), ".png");
                }
                _t.CaretPosition.Paragraph?.BringIntoView();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { Falha.Registrar(ex); }
        }

        // ---------------- imagens ----------------

        static string[] Imagens(IDataObject d) => d?.GetDataPresent(DataFormats.FileDrop) == true && d.GetData(DataFormats.FileDrop) is string[] a ? a.Where(TeletextoStore.EhImagem).ToArray() : Array.Empty<string>();

        void EscolherImagem()
        {
            var w = Window.GetWindow(this) as PanelWindow;
            var f = new Microsoft.Win32.OpenFileDialog { Title = "Inserir imagem", Filter = TeletextoStore.FiltroDeImagens, Multiselect = true };
            if (w != null) w.Hold++;
            try { if (f.ShowDialog(w) == true) foreach (var a in f.FileNames) PorImagem(a); }
            finally { if (w != null) w.Hold--; }
            _t.Focus();
        }

        void PorImagem(string arquivo)
        {
            try { PorImagem(File.ReadAllBytes(arquivo), Path.GetExtension(arquivo)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

        void PorImagem(byte[] dados, string tipo) => ScriptDocument.Inserir(_t, new[] { new Linha { T = { new Trecho { Img = TeletextoStore.GuardarImagem(_r.Id, dados, tipo), L = ScriptDocument.LarguraDaImagem } } } });

        /// <summary>Colada de outro roteiro: a imagem vem junto, para um não depender do outro.</summary>
        void TrazerImagem(string de, Trecho t)
        {
            if (de == null || de.Length != 32 || !de.All(char.IsAsciiHexDigit)) return;
            var f = Path.Combine(TeletextoStore.Midia(de), t.Img);
            if (File.Exists(f)) t.Img = TeletextoStore.GuardarImagem(_r.Id, File.ReadAllBytes(f), Path.GetExtension(f));
        }

        InlineUIContainer ImagemEm(Point p)
        {
            InlineUIContainer achada = null;
            foreach (var l in Linhas()) foreach (var i in l.Inlines.OfType<InlineUIContainer>())
                if (i.Child is Image { IsLoaded: true } im && new Rect(im.TranslatePoint(default, _t), im.RenderSize).Contains(p)) achada = i;
            return achada;
        }

        void MenuDaImagem(InlineUIContainer i)
        {
            MenuDeContexto.Item T(string nome, double l) => new("\uE91B", nome, () => { ((Image)i.Child).Width = l; _mudou = true; _guarda.Stop(); _guarda.Start(); Medir(); }, ((Image)i.Child).Width != l);
            MenuDeContexto.Abrir(_t, new[] { T("Pequena", 110), T("Média", ScriptDocument.LarguraDaImagem), T("Grande", 330), new MenuDeContexto.Item(Simbolo.Lixeira, "Excluir imagem", () => i.SiblingInlines.Remove(i), true, true) });
        }
    }
}
