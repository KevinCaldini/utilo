using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// A tela: cabeçalho e três colunas (projeto, versões e molduras | a foto | opções e gavetas), com 8 px na borda e entre os cartões. É a mesma
    /// na janela acoplada e na solta. Abrir, exportar, a IA e fechar estão em UtiloFotosView.Files.cs.
    /// </summary>
    sealed partial class UtiloFotosView : Grid
    {
        const double LarguraMinima = 1080, AlturaMinima = 640, LarguraBoa = 1460, AlturaBoa = 1000, VaoDosBotoes = 2, Esquerda = 272, Direita = 312;
        /// <summary>O véu das perguntas vai até os cantos de baixo da janela.</summary>
        public static readonly CornerRadius CantosDeBaixo = new(0, 0, 8, 8);

        readonly UtiloFotosWindow _j; readonly UtiloFotosViewModel _m = new(); readonly LayerThumbs _minis; readonly PhotoCanvas _canvas; readonly FilePanel _projeto; readonly VersionsPanel _versoes; readonly MoldurasPanel _molduras; readonly OptionsPanel _opcoes; readonly DrawersPanel _gavetas;
        readonly NoticeBar _recado = new(); readonly SettingsDrawer _configuracoes = new(); readonly ToggleButton _configurar, _fixar, _soltar; readonly CheckBox _avancado; InnerDialog _dialogo; Tutorial _tutorial; bool _parada;
        static Preferencias P => UtiloFotosSettings.Valor;

        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de soltar as imagens.</summary>
        public bool Trocando { get; set; }

        public UtiloFotosView(UtiloFotosWindow j)
        {
            _j = j; Cores.Vestir(this); UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true; RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) }); RowDefinitions.Add(new RowDefinition());
            _minis = new LayerThumbs(_m); _canvas = new PhotoCanvas(_m); _projeto = new FilePanel(_m); _versoes = new VersionsPanel(_m); _molduras = new MoldurasPanel(_m, _minis); _opcoes = new OptionsPanel(_m, _minis); _gavetas = new DrawersPanel(_m, _minis, _canvas.Editor);

            // ---- cabeçalho: modo, tutorial e engrenagem | ícone e nome | botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent; cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _avancado = Dicas.Avancado(Kit.Estilo(new CheckBox { Content = "Modo avançado", VerticalAlignment = VerticalAlignment.Center }, "ChaveDeModo")); _avancado.Click += (_, __) => { P.Avancado = _avancado.IsChecked == true; UtiloFotosSettings.Touch(); Modo(); };
            var tocar = Icone.TocarNoCirculo(); tocar.Margin = new Thickness(0, 0, 8, 0); var ajuda = Kit.Botao("BotaoDoCabecalho", Kit.Fila(tocar, Kit.Meio("Tutorial")), "Assistir ao tutorial em vídeo do Utilo Fotos", () => Ajudar(true));
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", Gaveta); _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho");
            var esquerda = Kit.Fila(_avancado, ajuda, _configurar); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); ajuda.Margin = _configurar.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var icone = Cores.Pintar(Kit.Glifo("\uEB9F", 18), TextBlock.ForegroundProperty, Tokens.Acento); icone.Name = "HeadIcon"; icone.Width = 18; var titulo = Kit.Texto("Utilo Fotos", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold; var meio = Kit.Fila(icone, titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; UtiloFotosSettings.Touch(); _j.Fixar(sim); Janela(); }); _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(_fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", FecharJanela));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0); direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0); cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            // a janela é transparente nos cantos: o que chega até eles acompanha a curva
            var faixa = new Border { Child = cab, CornerRadius = new CornerRadius(8, 8, 0, 0), BorderThickness = new Thickness(0, 0, 0, 1) }; Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)); Children.Add(Cores.Pintar(new Border { Child = faixa, CornerRadius = new CornerRadius(8, 8, 0, 0) }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- as três colunas ----
            var pilha = new Grid(); foreach (var h in new[] { GridLength.Auto, new GridLength(Tokens.Respiro), new GridLength(1, GridUnitType.Star), new GridLength(Tokens.Respiro), new GridLength(2.6, GridUnitType.Star) }) pilha.RowDefinitions.Add(new RowDefinition { Height = h }); pilha.Children.Add(_projeto); pilha.Children.Add(Kit.Em(_versoes, 0, 2)); pilha.Children.Add(Kit.Em(_molduras, 0, 4));
            static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture); var colunas = Kit.Colunas(N(Esquerda), "8", "*", "8", N(Direita)); colunas.Margin = new Thickness(Tokens.Respiro); _recado.Margin = new Thickness(16, 0, 16, 62);      // acima da pílula do zoom
            colunas.Children.Add(pilha); colunas.Children.Add(Kit.Em(new Grid { Children = { _canvas, _recado } }, 2)); colunas.Children.Add(Kit.Em(new SplitColumn(_opcoes, _gavetas), 4)); _configuracoes.Fechou += () => _configurar.IsChecked = false; Children.Add(Kit.Em(new Grid { ClipToBounds = true, Children = { colunas, _configuracoes } }, 0, 1));
            // um clique fora fecha a gaveta
            colunas.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };
            // um clique fora de uma caixa a solta, em qualquer lugar da janela, e o que foi digitado vale
            PreviewMouseDown += (_, e) => { if (Keyboard.FocusedElement is TextBox t && IsAncestorOf(t) && !(e.OriginalSource is DependencyObject o && Dentro(o, t))) _canvas.Focus(); };
            Ligar(); Kit.FecharDicas(this); Cores.Mudou += _canvas.Repintar; Regua.Largou += _m.Historico.Fechar; Modo(); Janela();
        }

        static bool Dentro(DependencyObject o, TextBox t) { for (; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o)) if (o == t || o is TextBoxBase) return true; return false; }

        void Ligar()
        {
            void Erro(string t) => _recado.Dizer(t, true); _projeto.Remover += Remover; _projeto.Exportar += Exportar; _molduras.PedirFoto += EscolherFotos; _molduras.Criar += Criar;
            _canvas.PedirArquivo += EscolherFotos; _canvas.Automatico += Automatico; _canvas.Problema += Erro; _canvas.Assentou += _gavetas.Filtros_.Assentou; _canvas.Editor.Diz += Erro; _canvas.Editor.EditarTexto += id => { _m.Escolher(id); _opcoes.EscreverTexto(); };
            _gavetas.Texto.NovoTexto += () => { Criar(TipoDeCamada.Texto); _opcoes.EscreverTexto(); }; _gavetas.Filtros_.Importar += ImportarLut; _gavetas.IA.Rodar += (q, n) => Inteligencia(q, n); _gavetas.IA.Fundo += Fundo; _gavetas.IA.FotoDeFundo += FotoDeFundo; _gavetas.Texto.FundoComIA += () => { _m.Pegar(Mao.Mover); DrawersPanel.Abrir(_gavetas.IA); }; _configuracoes.MudouIA += _gavetas.IA.Trocou; _gavetas.IA.Problema += Erro;
            _configuracoes.EscolherPasta = () => Pasta("Pasta para exportar", P.Pasta); _configuracoes.MudouModo += Modo; _configuracoes.MudaramMolduras += _molduras.ModoMudou; _configuracoes.MudaramPadroes += _opcoes.Refazer; _configuracoes.MudouDesfazer += () => _m.Historico.Limite = P.MaxDesfazer;
            _configuracoes.LimparMiniaturas += () => { _minis.Limpar(); _gavetas.Filtros_.Soltar(); _molduras.ModoMudou(); _gavetas.Filtros_.Assentou(); _recado.Dizer("Miniaturas apagadas da memória.", false); };
        }

        // ---------------- janela ----------------

        /// <summary>Simples ou avançado: nada do que foi feito some, só o que aparece muda.</summary>
        void Modo() { _avancado.IsChecked = P.Avancado; _gavetas.Avancado(); _opcoes.Refazer(); if (_configuracoes.Aberta) _configuracoes.Atualizar(); }

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            _fixar.IsChecked = P.Fixado; _fixar.Content = Kit.Glifo(P.Fixado ? Icone.AlfinetePreso : Icone.Alfinete); _fixar.ToolTip = P.Fixado ? "Soltar do topo" : "Fixar no topo"; _soltar.IsChecked = _j.Solta; _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>Em janelas pequenas (resolução baixa ou escala alta) tudo diminui por igual; em monitores grandes cresce um pouco.</summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima)); if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35); LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
        }

        /// <summary>A foto (ou a tela de abrir) já está desenhada: a janela pode aparecer.</summary>
        public bool Pronta => _canvas.Pronto;

        /// <summary>De volta à vista: o projeto continua onde estava e as imagens são feitas de novo.</summary>
        public void Mostrada() { if (!_parada) return; _parada = false; _minis.Voltar(); _canvas.Voltar(); _molduras.ModoMudou(); _opcoes.Refazer(); _gavetas.Parar(false); _gavetas.Filtros_.Assentou(); }

        /// <summary>A janela sumiu: nenhuma foto, animação ou linha de trabalho fica na memória. O projeto continua, e uma exportação em andamento termina.</summary>
        public void Escondida()
        {
            if (Trocando) return; Suspensa.Fechar(); MenuDeContexto.Fechar(); Espaco(false); if (_configuracoes.Aberta) Gaveta(false); if (_tutorial != null) Ajudar(false); _parada = true; _canvas.Parar(); _minis.Parar(); _gavetas.Parar(true); _gavetas.Filtros_.Soltar(); if (_ocupado == null) SoltarMemoria();
        }
        void SoltarMemoria() { _m.Fotos.SoltarPixels(); _m.Apoio.Limpar(); GC.Collect(2, GCCollectionMode.Optimized, false); }

        public void Soltar() { Cores.Mudou -= _canvas.Repintar; Regua.Largou -= _m.Historico.Fechar; _ocupado?.Cancel(); _abre?.Cancel(); _gavetas.IA.Soltar(); _configuracoes.Soltar(); _canvas.Parar(); _minis.Parar(); _gavetas.Parar(true); _tutorial?.Soltar(); _m.Fotos.Dispose(); }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }

        /// <summary>Janela de escolher arquivo: enquanto aberta, o painel não desce.</summary>
        bool Dialogo(Microsoft.Win32.CommonDialog d) { var w = _j.Atual; w.Hold++; try { return d.ShowDialog(w) == true; } finally { w.Hold--; w.Activate(); } }

        /// <summary>Uma pergunta por cima da tela, uma de cada vez.</summary>
        async Task<string> Perguntar(InnerDialog d)
        {
            if (_dialogo != null) return null; Suspensa.Fechar(); _canvas.Editor.Desistir(); if (_configuracoes.Aberta) Gaveta(false); _dialogo = d; SetRow(d, 1); Children.Add(d); try { return await d.Resultado; } finally { _dialogo = null; }
        }

        /// <summary>O vídeo que explica o Utilo Fotos: entra pela direita por cima da tela e sai por onde veio.</summary>
        void Ajudar(bool sim)
        {
            if (sim == (_tutorial != null)) return; Suspensa.Fechar(); if (sim) Gaveta(false); var t = _tutorial ?? new Tutorial(() => Ajudar(false), "Como usar o Utilo Fotos", "fotos-tutorial.mp4"); _tutorial = sim ? t : null; t.IsHitTestVisible = sim; if (sim) { SetRow(t, 1); Children.Add(t); }
            double w = Math.Max(1, ActualWidth); var move = new TranslateTransform(sim ? w : 0, 0); t.RenderTransform = move; var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            // fechado antes de a entrada terminar: o vídeo nem começa
            a.Completed += (_, __) => { if (!sim) { t.Soltar(); Children.Remove(t); } else if (_tutorial == t) t.Tocar(); }; move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        // ---------------- teclado ----------------

        public void Espaco(bool sim) => _canvas.Espaco(sim);

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k, ModifierKeys m, bool repetida, bool emTexto)
        {
            if (_tutorial != null) { if (k != Key.Escape) return false; Ajudar(false); return true; } if (_dialogo != null) { if (k != Key.Escape) return false; _dialogo.Sair(null); return true; }
            bool ha = _m.Aberto, ctrl = m == ModifierKeys.Control, voltar = ctrl && k is Key.Z or Key.Y && ctrl || m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.Z;
            if (emTexto && ctrl && k is Key.C or Key.V or Key.X or Key.A or Key.D && ctrl && emTexto) return false;
            if (emTexto && voltar && Keyboard.FocusedElement is TextBox caixa)
            {
                // dentro de uma caixa, desfazer e refazer são os dela; sem nada a voltar, são os do projeto
                bool refaz = k == Key.Y || m.HasFlag(ModifierKeys.Shift); if (refaz ? caixa.CanRedo : caixa.CanUndo) { if (refaz) caixa.Redo(); else caixa.Undo(); return true; }
            }
            if (voltar) { if (k == Key.Y || m.HasFlag(ModifierKeys.Shift)) _m.Refazer(); else _m.Desfazer(); return true; }
            if (ctrl) switch (k)
            {
                case Key.O: if (!repetida) EscolherFotos(); return true;
                case Key.E: if (ha && !repetida) Exportar(null); return true;
                case Key.S: if (ha && !repetida) { _m.GuardarVersao(); _recado.Dizer("Versão guardada.", false); } return true;
                case Key.D or Key.J: if (_m.CamadaId != null) _m.Duplicar(_m.CamadaId); return true;
                case Key.D0 or Key.NumPad0: _canvas.Ajustar(); return true;
                case Key.D1 or Key.NumPad1: _canvas.Cheio(); return true;
                case Key.OemPlus or Key.Add: _canvas.Aproximar(1.25); return true;
                case Key.OemMinus or Key.Subtract: _canvas.Aproximar(1 / 1.25); return true;
                default: return false;
            }
            if (k == Key.Escape)
            {
                if (MenuDeContexto.Aberto) { MenuDeContexto.Fechar(); return true; } if (_molduras.Desistir() || _canvas.Editor.Desistir()) return true; if (_configuracoes.Aberta) { Gaveta(false); return true; } if (emTexto) { Keyboard.ClearFocus(); _canvas.Focus(); return true; }
                if (_m.Mao != Mao.Mover) { _m.Pegar(Mao.Mover); return true; } if (_m.CamadaId != null) { _m.Escolher(null); return true; } return false;
            }
            if (emTexto || !ha) return false;
            if (k is Key.Left or Key.Right or Key.Up or Key.Down && m is ModifierKeys.None or ModifierKeys.Shift && k is Key.Left or Key.Right or Key.Up or Key.Down && _m.Mao == Mao.Mover && _m.Camada is { } c)
            {
                if (c.Presa) return true; double p = m == ModifierKeys.Shift ? 10 : 1, x = k == Key.Left ? -p : k == Key.Right ? p : 0, y = k == Key.Up ? -p : k == Key.Down ? p : 0; _m.Mudar("seta", a => a with { X = a.X + x, Y = a.Y + y }); return true;
            }
            if (m != ModifierKeys.None) return false;
            switch (k)
            {
                case Key.Space: Espaco(true); return true;
                case Key.Enter: if (_m.Mao == Mao.Recortar) { _m.AplicarRecorte(); return true; } if (_m.Mao == Mao.Apagador && _m.Apagar.Count > 0) { Inteligencia(Modulo.Apagador, 1); return true; } return false;
                case Key.Delete or Key.Back: if (_m.Camada is not { } d) return false; if (!_m.Excluir(d.Id)) _recado.Dizer("Esta moldura está com o cadeado fechado.", true); return true;
                case Key.OemOpenBrackets or Key.OemCloseBrackets: _canvas.Editor.Pincel = Math.Clamp(_canvas.Editor.Pincel * (k == Key.OemOpenBrackets ? 0.85 : 1 / 0.85), 0.01, 0.4); _gavetas.Situar(); _canvas.Editor.InvalidateVisual(); return true;
                default: return false;
            }
        }
    }
}
