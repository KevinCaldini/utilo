using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// A tela: cabeçalho e três colunas (documento e páginas | a página | opções e gavetas), com 8 px na borda e entre os cartões. É a mesma na
    /// janela acoplada e na solta. Abrir, salvar e fechar estão em UtiloPdfView.Files.cs.
    /// </summary>
    sealed partial class UtiloPdfView : Grid
    {
        const double LarguraMinima = 1080, AlturaMinima = 640, LarguraBoa = 1460, AlturaBoa = 1000;
        const double VaoDosBotoes = 2, Esquerda = 272, Direita = 312;
        public static readonly Color Vermelho = Color.FromRgb(0xE8, 0x5D, 0x54);

        readonly UtiloPdfWindow _j; readonly UtiloPdfViewModel _m = new(); readonly PageImages _imagens; readonly PdfViewport _vista;
        readonly DocumentPanel _documento; readonly PagesPanel _paginas; readonly OptionsPanel _opcoes; readonly DrawersPanel _gavetas;
        readonly NoticeBar _recado = new(); readonly SettingsDrawer _configuracoes = new(); readonly ToggleButton _configurar, _fixar, _soltar;
        InnerDialog _dialogo; SignatureDialog _nova; Tutorial _tutorial; Item _copiado; bool _parada;

        static Preferencias P => UtiloPdfSettings.Valor;

        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de soltar as imagens.</summary>
        public bool Trocando { get; set; }
        public bool EsperandoArquivo => !_m.Aberto;

        public UtiloPdfView(UtiloPdfWindow j)
        {
            _j = j; Cores.Vestir(this); UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) }); RowDefinitions.Add(new RowDefinition());
            _imagens = new PageImages(() => _m.Sessao); _vista = new PdfViewport(_m, _imagens); _documento = new DocumentPanel(_m, _imagens); _paginas = new PagesPanel(_m, _imagens); _opcoes = new OptionsPanel(_m); _gavetas = new DrawersPanel(_m);

            // ---- cabeçalho: tutorial e engrenagem | ícone e nome | botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", Gaveta); _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho"); 
            var ajuda = Tutorial.Botao("Utilo PDF", "pdf-tutorial.mp4", () => Ajudar(true)); ajuda.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            var esquerda = Kit.Fila(ajuda, _configurar); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var icone = Cores.Pintar(Kit.Glifo("\uEA90", 18), TextBlock.ForegroundProperty, Vermelho); icone.Name = "HeadIcon"; icone.Width = 18;
            var titulo = Kit.Texto("Utilo PDF", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold; var meio = Kit.Fila(icone, titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; UtiloPdfSettings.Touch(); _j.Fixar(sim); Janela(); }); _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(_fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", FecharJanela));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0); direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            // a janela é transparente nos cantos: o que chega até eles acompanha a curva
            var faixa = new Border { Child = cab, CornerRadius = new CornerRadius(8, 8, 0, 0), BorderThickness = new Thickness(0, 0, 0, 1) }; Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Bordas.Divisor);
            Children.Add(Cores.Pintar(new Border { Child = faixa, CornerRadius = new CornerRadius(8, 8, 0, 0) }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- as três colunas, com 8 px dos quatro lados e entre os cartões; a gaveta passa por cima ----
            static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var colunas = Kit.Colunas(N(Esquerda), "8", "*", "8", N(Direita)); colunas.Margin = new Thickness(Tokens.Respiro);
            _recado.Margin = new Thickness(16, 0, 16, 62);      // acima da pílula do zoom
            colunas.Children.Add(Metades(_documento, _paginas)); colunas.Children.Add(Kit.Em(new Grid { Children = { _vista, _recado } }, 2)); colunas.Children.Add(Kit.Em(new SplitColumn(_opcoes, _gavetas), 4));
            _configuracoes.Fechou += () => _configurar.IsChecked = false;
            Children.Add(Kit.Em(new Grid { ClipToBounds = true, Children = { colunas, _configuracoes } }, 0, 1));
            // um clique fora fecha a gaveta
            colunas.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };

            // um clique fora de uma caixa de texto a solta, em qualquer lugar da janela; a de escrever na página se resolve sozinha
            PreviewMouseDown += (_, e) => { if (Keyboard.FocusedElement is TextBox t && IsAncestorOf(t) && !_vista.Editor.EhCaixa(t) && !(e.OriginalSource is DependencyObject o && Dentro(o, t))) _vista.Focus(); };

            Ligar(); Kit.FecharDicas(this); Cores.Mudou += Repintar; Janela();
        }

        /// <summary>O véu das perguntas vai até os cantos de baixo da janela.</summary>
        public static readonly CornerRadius CantosDeBaixo = new(0, 0, 8, 8);

        static bool Dentro(DependencyObject o, TextBox t)
        {
            for (; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o)) if (o == t || o is TextBoxBase) return true;
            return false;
        }

        /// <summary>Duas metades iguais, uma em cima da outra.</summary>
        static Grid Metades(UIElement a, UIElement b)
        {
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.Respiro) }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(a); g.Children.Add(Kit.Em(b, 0, 2)); return g;
        }

        void Ligar()
        {
            _documento.Salvar += b => Suspensa.Abrir(b, 248, s => { s.LetraNormal(); s.Item("Salvar arquivo único", false, () => SalvarUnico(), icone: Kit.Glifo("\uEA90", 14)); s.Item("Salvar cada folha separadamente", false, SalvarSeparado, icone: Kit.Glifo(Icone.Copiar, 14)); });
            _documento.Remover += Remover; _documento.Descartar += Descartar; _documento.NovoRascunho += NovoRascunho; _documento.ExcluirRascunho += r => DraftSnapshotStore.Apagar(new[] { r }); _documento.NomeDoRascunho += r => { if (r.NoDisco) Gravar(r); };
            _paginas.Mais += EscolherArquivos; _paginas.Excluir += Excluir;
            _vista.PedirArquivo += EscolherArquivos; _vista.Recuperar += Recuperar; _vista.Editor.Capturou += Capturou;
            _opcoes.Problema += t => _recado.Dizer(t, true);
            _gavetas.NovaAssinatura += NovaAssinatura; _gavetas.Assinar += Assinar; _gavetas.Proteger += Proteger; _gavetas.Fundo += Fundo;
            _configuracoes.EscolherPasta = () => Pasta("Pasta para salvar", P.Pasta); _configuracoes.MudouUnidade += _opcoes.Refazer; _configuracoes.MudouPaginas += _paginas.ModoMudou; _configuracoes.MudouRascunhos += MudouRascunhos; _configuracoes.MudaramPadroes += _opcoes.Refazer; _configuracoes.MudaramAssinaturas += _gavetas.Listar;
            _configuracoes.LimparMiniaturas += () => { _imagens.LimparMinis(); _paginas.ModoMudou(); _recado.Dizer("Miniaturas apagadas da memória.", false); };
        }

        // ---------------- janela ----------------

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            _fixar.IsChecked = P.Fixado; _fixar.Content = Kit.Glifo(P.Fixado ? Icone.AlfinetePreso : Icone.Alfinete); _fixar.ToolTip = P.Fixado ? "Soltar do topo" : "Fixar no topo";
            _soltar.IsChecked = _j.Solta; _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>Em janelas pequenas (resolução baixa ou escala alta) tudo diminui por igual; em monitores grandes cresce um pouco.</summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima)); if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
        }

        /// <summary>O documento (ou a tela de abrir) já está desenhado: a janela pode aparecer.</summary>
        public bool Pronta => _vista.Pronto;

        /// <summary>De volta à vista: o documento continua onde estava e as imagens são feitas de novo.</summary>
        public void Mostrada()
        {
            if (_parada) { _parada = false; _imagens.Voltar(); _vista.Voltar(); _paginas.Voltar(); _documento.Listar(); }
            if (!_m.Aberto) ProcurarSobras();
        }

        /// <summary>
        /// A janela sumiu: nenhuma imagem, animação ou linha de trabalho fica, e a pdfium devolve a memória dela. O documento e as alterações por
        /// salvar continuam, e um salvamento em andamento termina.
        /// </summary>
        public void Escondida()
        {
            if (Trocando) return;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); Espaco(false); if (_configuracoes.Aberta) Gaveta(false);
            if (_tutorial is { } t) { _tutorial = null; t.Soltar(); Children.Remove(t); }
            _parada = true; _vista.Parar(); _paginas.Parar(); _imagens.Parar(); SignatureService.SoltarImagens(); Midia.SoltarTelas();
            if (_exporta == null) _m.Sessao.SoltarNativos();
            GC.Collect(2, GCCollectionMode.Optimized, false);
        }

        public void Soltar() { Cores.Mudou -= Repintar; _exporta?.Cancel(); _abre?.Cancel(); _tutorial?.Soltar(); _vista.Parar(); _paginas.Parar(); _imagens.Parar(); _m.Sessao.Dispose(); Midia.Esvaziar(); }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }
        void Repintar() => _vista.Repintar();

        /// <summary>O vídeo que explica o Utilo PDF: entra pela direita por cima da tela e sai por onde veio.</summary>
        void Ajudar(bool sim)
        {
            if (sim == (_tutorial != null)) return;
            Suspensa.Fechar(); if (sim) { _vista.Editor.Concluir(); Gaveta(false); }
            var t = _tutorial ?? new Tutorial(() => Ajudar(false), "Como usar o Utilo PDF", "pdf-tutorial.mp4");
            _tutorial = sim ? t : null; t.IsHitTestVisible = sim;
            if (sim) { SetRow(t, 1); Children.Add(t); }
            double w = Math.Max(1, ActualWidth); var move = new TranslateTransform(sim ? w : 0, 0); t.RenderTransform = move;
            var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            // fechado antes de a entrada terminar: o vídeo nem começa
            a.Completed += (_, __) => { if (!sim) { t.Soltar(); Children.Remove(t); } else if (_tutorial == t) t.Tocar(); };
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        /// <summary>Janela de escolher arquivo: enquanto aberta, o painel não desce.</summary>
        bool Dialogo(Microsoft.Win32.CommonDialog d) { var w = _j.Atual; w.Hold++; try { return d.ShowDialog(w) == true; } finally { w.Hold--; w.Activate(); } }

        /// <summary>Uma pergunta por cima da tela, uma de cada vez.</summary>
        async System.Threading.Tasks.Task<string> Perguntar(InnerDialog d)
        {
            if (_dialogo != null || _nova != null) return null; Ajudar(false);
            Suspensa.Fechar(); _vista.Editor.Desistir(); if (_configuracoes.Aberta) Gaveta(false);
            _dialogo = d; SetRow(d, 1); Children.Add(d);
            try { return await d.Resultado; } finally { _dialogo = null; }
        }

        // ---------------- ferramentas ----------------

        async void Capturou(Folha f, double x, double y)
        {
            try
            {
                if (_m.Sessao.De(f.Origem) is not { } o) return; var s = _m.Sessao;
                var (achada, texto) = await System.Threading.Tasks.Task.Run(() => PdfFontInspectorService.Em(s, o, f.Indice, x, y));
                if (!_m.Capturando) return;
                if (!texto) { _m.Capturar(false); _recado.Dizer("Esta página é uma imagem, sem texto para capturar. O Utilo Docs reconhece o texto de páginas escaneadas.", true); return; }
                if (achada == null) { _recado.Dizer("Não há texto neste ponto. Clique em cima de uma palavra.", true); return; }
                double corpo = achada.Corpo * f.Lugar().K; _m.Pegar(Tipo.Texto); _m.MudarEstilo(null, e => e with { Fonte = achada.Familia, Corpo = corpo, Negrito = achada.Negrito, Italico = achada.Italico, Letra = achada.Cor });
                _recado.Dizer($"{achada.Nome}, {Medida.Escrever(corpo)}: usando {achada.Familia}. Clique na página para escrever.", false);
            }
            catch (ObjectDisposedException) { }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para ler a fonte desta página.", true); }
        }

        async void NovaAssinatura()
        {
            if (_nova != null || _dialogo != null) return;
            var d = _nova = new SignatureDialog(() => Arquivo("Imagem da assinatura", "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif")); ((Border)d.Children[0]).CornerRadius = CantosDeBaixo; SetRow(d, 1); Children.Add(d);
            try { if (await d.Resultado is { } a) { _gavetas.Listar(); if (_m.Aberto) Assinar(a); } } finally { _nova = null; }
        }

        /// <summary>A assinatura entra no meio da parte à vista da página da vez, com a data embaixo se pedida.</summary>
        void Assinar(Assinatura a)
        {
            if (_m.Folha is not { } f) return;
            double w = 0.28, h = w * f.W / a.Aspecto / f.H; if (h > 0.2) { w *= 0.2 / h; h = 0.2; }
            var p = _vista.Em(new Point(_vista.ActualWidth / 2, _vista.ActualHeight / 2)); double x = Math.Clamp((p.I == _m.Indice ? Math.Clamp(p.U, 0, 1) : 0.5) - w / 2, 0, 1 - w), y = Math.Clamp((p.I == _m.Indice ? Math.Clamp(p.V, 0, 1) : 0.75) - h / 2, 0, 1 - h - 0.03);
            var i = _m.Por(f.Id, new Item { Tipo = Tipo.Imagem, X = x, Y = y, W = w, H = h, Imagem = Midia.Guardar(a.Png), E = Estilo.De(Tipo.Imagem) });
            if (_gavetas.ComData) { _m.Por(f.Id, new Item { Tipo = Tipo.Texto, Livre = true, X = x, Y = y + h + 0.004, Texto = DateTime.Today.ToString("dd/MM/yyyy"), E = Estilo.De(Tipo.Texto) with { Corpo = 10 } }, false); _m.Escolher(f.Id, i.Id); }
        }

        async void Proteger() { if (!_m.Aberto) return; var d = new ProtectDialog(_m.Senha); if (await Perguntar(d) != null) _m.Senha = d.Escolha; }

        async void Fundo()
        {
            if (!_m.Aberto) return;
            var d = new WatermarkDialog(_m, _imagens, pdf => Arquivo(pdf ? "PDF de fundo" : "Imagem de fundo", pdf ? "PDF|*.pdf" : "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif"), a => _m.Sessao.Abrir(a, null, default));
            if (await Perguntar(d) != null) _m.PorFundo(d.Escolha, d.Todas);
        }

        void Excluir(string folha) { if (_m.Excluir(folha)) _recado.Dizer("Página excluída.", false, "Desfazer", _m.DesfazerUltima); else _recado.Dizer("Um PDF precisa de pelo menos uma página.", true); }

        // ---------------- teclado ----------------

        public void Espaco(bool sim) => _vista.Espaco(sim);

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k, ModifierKeys m, bool repetida, bool emTexto)
        {
            if (_nova != null) { if (k == Key.Escape) { _nova.Sair(null); return true; } if (k == Key.Z && m == ModifierKeys.Control && !emTexto) { _nova.Desfazer(); return true; } return false; }
            if (_dialogo != null) { if (k != Key.Escape) return false; _dialogo.Sair(null); return true; }
            if (_tutorial != null) { if (k != Key.Escape) return false; Ajudar(false); return true; }
            bool ha = _m.Aberto; var ctrl = m == ModifierKeys.Control;
            if (emTexto && ctrl && k is Key.C or Key.V or Key.D) return false;
            if (emTexto && (ctrl && k is Key.Z or Key.Y || m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.Z) && Keyboard.FocusedElement is TextBox caixa)
            {
                // dentro de uma caixa, desfazer e refazer são os dela; numa caixa das opções sem nada a voltar, são os do documento
                bool refaz = k == Key.Y || m.HasFlag(ModifierKeys.Shift);
                if (!_opcoes.IsAncestorOf(caixa) || (refaz ? caixa.CanRedo : caixa.CanUndo)) { if (refaz) caixa.Redo(); else caixa.Undo(); return true; }
            }
            if (ctrl || m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.Z)
                switch (k)
                {
                    case Key.O: if (!repetida) EscolherArquivos(); return true;
                    case Key.S: if (ha && !repetida) { _vista.Editor.Concluir(); SalvarUnico(); } return true;
                    case Key.Z: if (m.HasFlag(ModifierKeys.Shift)) _m.Refazer(); else _m.Desfazer(); return true;
                    case Key.Y: _m.Refazer(); return true;
                    case Key.D0 or Key.NumPad0: _vista.Ajustar(); return true;
                    case Key.D1 or Key.NumPad1: _vista.Zoom(PdfViewport.Cem); return true;
                    case Key.OemPlus or Key.Add: _vista.Aproximar(1.25); return true;
                    case Key.OemMinus or Key.Subtract: _vista.Aproximar(1 / 1.25); return true;
                    case Key.D: _m.Duplicar(_m.Escolhido); return true;
                    case Key.C: if (_m.Escolhido is { } c) { _copiado = c; return true; } return false;
                    case Key.V: if (ha && _copiado != null) { _m.Duplicar(_copiado); return true; } return false;
                    default: return false;
                }
            if (k == Key.Escape)
            {
                if (MenuDeContexto.Aberto) { MenuDeContexto.Fechar(); return true; }
                if (_paginas.Desistir() || _gavetas.Desistir() || _vista.Editor.Desistir()) return true;
                if (_configuracoes.Aberta) { Gaveta(false); return true; }
                if (emTexto) { Keyboard.ClearFocus(); _vista.Focus(); return true; }
                if (_m.Ferramenta != null || _m.Capturando) { _m.Pegar(null); return true; }
                if (_m.ItemId != null) { _m.Escolher(_m.FolhaId, null); return true; }
                if (_m.Marcada != null) { _m.Marcar(null); return true; }
                return false;
            }
            if (emTexto || !ha) return false;
            if (k is Key.Left or Key.Right or Key.Up or Key.Down && _m.Escolhido is { } i && m is ModifierKeys.None or ModifierKeys.Shift)
            {
                if (i.Preso) return true;
                double p = m == ModifierKeys.Shift ? 10 : 1; var f = _m.Folha; double x = k == Key.Left ? -p : k == Key.Right ? p : 0, y = k == Key.Up ? -p : k == Key.Down ? p : 0;
                _m.MudarItem(i, i with { X = Math.Clamp(i.X + x / f.W, -i.W * 0.8, 1 - i.W * 0.2), Y = Math.Clamp(i.Y + y / f.H, -i.H * 0.8, 1 - i.H * 0.2) }, "seta"); return true;
            }
            if (m != ModifierKeys.None) return false;
            switch (k)
            {
                case Key.Space: Espaco(true); return true;
                case Key.Delete or Key.Back: if (_m.Escolhido == null) return false; _m.Tirar(); return true;
                case Key.PageDown or Key.PageUp: int n = _m.Indice + (k == Key.PageDown ? 1 : -1); if (n >= 0 && n < _m.Atual.Folhas.Length) _m.Ir(_m.Atual.Folhas[n].Id); return true;
                case Key.Home: _m.Ir(_m.Atual.Folhas[0].Id); return true;
                case Key.End: _m.Ir(_m.Atual.Folhas[^1].Id); return true;
                case Key.Down: _vista.Rolar(80); return true;
                case Key.Up: _vista.Rolar(-80); return true;
                default: return false;
            }
        }
    }
}
