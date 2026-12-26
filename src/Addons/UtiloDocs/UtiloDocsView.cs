using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// A tela: cabeçalho, linha de ações, página, painel da ferramenta e tira de páginas, com 8 px na borda e entre os cartões. É a mesma na
    /// janela acoplada e na solta. Abrir e exportar estão em UtiloDocsView.Files.cs.
    /// </summary>
    sealed partial class UtiloDocsView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        const double LarguraMinima = 1010, AlturaMinima = 560, LarguraBoa = 1460, AlturaBoa = 774;
        const double VaoDosBotoes = 2;

        readonly UtiloDocsWindow _j;
        readonly UtiloDocsViewModel _m = new();
        readonly DocumentPipeline _linha = new();
        readonly ActionStrip _acoes = new();
        readonly DocumentViewport _vista = new();
        readonly InspectorDrawer _lado = new();
        readonly Filmstrip _tira;
        readonly NoticeBar _recado = new();
        readonly SettingsDrawer _configuracoes = new();
        readonly AlignPanel _alinhar;
        readonly OcrPanel _ocr;
        readonly SignPanel _assinar;
        readonly TextPanel _texto;
        readonly Grid _corpo = new() { ClipToBounds = true };
        readonly ToggleButton _configurar, _fixar, _soltar;
        Ferramenta _ferramenta;
        SignatureDialog _nova;
        QuestionDialog _pergunta;
        bool _escolhendo;

        static Preferencias P => UtiloDocsSettings.Valor;

        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de soltar as imagens.</summary>
        public bool Trocando { get; set; }
        public bool EsperandoArquivo => _m.Paginas.Count == 0;

        public UtiloDocsView(UtiloDocsWindow j)
        {
            _j = j;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) }); RowDefinitions.Add(new RowDefinition());
            _tira = new Filmstrip(_m); _alinhar = new AlignPanel(_m); _ocr = new OcrPanel(_m); _assinar = new SignPanel(_m, _vista.Resultado); _texto = new TextPanel(_m);

            // ---- cabeçalho: tutorial e engrenagem | ícone e nome | botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            var tocar = Icone.TocarNoCirculo(); tocar.Margin = new Thickness(0, 0, 8, 0);
            var ajuda = Kit.Botao("BotaoDoCabecalho", Kit.Fila(tocar, Kit.Meio("Tutorial")), "Assistir ao tutorial em vídeo do Utilo Docs", () => Ajudar(true));
            ((FrameworkElement)ajuda.Content).Height = 30;
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", Gaveta);
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho"); _configurar.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var esquerda = Kit.Fila(ajuda, _configurar); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var icone = Kit.Glifo("\uE8A5", 18); icone.Name = "HeadIcon"; icone.Width = 18;
            var titulo = Kit.Texto("Utilo Docs", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(icone, titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; UtiloDocsSettings.Touch(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(_fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            Children.Add(Cores.Pintar(new Border { Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- os cartões, com 8 px dos quatro lados e entre eles; a gaveta passa por cima ----
            var cartoes = new Grid { Margin = new Thickness(Tokens.Respiro) };
            foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) cartoes.RowDefinitions.Add(new RowDefinition { Height = h });
            var centro = Kit.Colunas("*", "Auto"); centro.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            var palco = new Grid { Children = { _vista, _recado } }; _recado.Margin = new Thickness(16, 0, 16, 14);
            centro.Children.Add(palco); centro.Children.Add(Kit.Em(_lado, 1));
            _tira.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            cartoes.Children.Add(_acoes); cartoes.Children.Add(Kit.Em(centro, 0, 1)); cartoes.Children.Add(Kit.Em(_tira, 0, 2));
            _configuracoes.Fechou += () => _configurar.IsChecked = false;
            _corpo.Children.Add(cartoes); _corpo.Children.Add(_configuracoes);
            Children.Add(Kit.Em(_corpo, 0, 1));
            // um clique fora fecha a gaveta
            cartoes.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };

            Ligar();
            Kit.FecharDicas(this);
            Cores.Mudou += Repintar;
            Janela(); Situar();
        }

        void Ligar()
        {
            _acoes.AbrirArquivo += EscolherArquivos; _acoes.RemoverArquivo += RemoverArquivo; _acoes.Exportar += MenuDeExportar;
            _acoes.Modo += m => { _vista.Modo = m; Situar(); };
            _acoes.Ferramenta += Usar; _lado.Fechou += () => Usar(Ferramenta.Nenhuma);
            _vista.PedirArquivo += EscolherArquivos; _vista.Girar += _m.Girar;
            _vista.TirarPagina += () => { if (_m.Atual is { } p) Remover(p); };
            _vista.Original.Mexeu += _m.Cantos;
            _vista.Resultado.Mudou += () => _m.Mexeram(_m.Atual); _vista.Resultado.Escolheu += _lado.Atualizar;
            _tira.Remover += Remover;

            _m.TrocouDePagina += () => { _vista.Mostrar(_m.Atual); _linha.Mostrar(_m.Atual); Situar(); _lado.Atualizar(); };
            _m.FilaMudou += () => { Situar(); _lado.Atualizar(); };
            _m.ImagemMudou += rapido => { _vista.Atualizar(); _linha.Refazer(rapido); if (!rapido) _lado.Atualizar(); };
            _m.Mudou += p => { if (p == _m.Atual) { _vista.Atualizar(); _lado.Atualizar(); } };

            _linha.Original += (p, q) => { if (p == _m.Atual) _vista.Chegou(q, null); };
            _linha.Resultado += (p, q, final) => { if (final) _tira.Pronta(p, q); if (p == _m.Atual) _vista.Chegou(null, q); };
            _linha.Procurou += _m.Mexeram;
            _linha.Falhou += p => { if (p == _m.Atual) _vista.Mostrar(p); _m.Mexeram(p); Situar(); };
            _linha.Ocupado += _vista.Ocupado;

            _alinhar.Detectar += Detectar; _alinhar.Resetar += () => { _m.Resetar(); _linha.Mostrar(_m.Atual); };
            _ocr.MostrarCaixas += sim => _vista.Resultado.MostrarPalavras = sim; _ocr.MostrarTabelas += _ => Situar();
            _assinar.PedirNova += NovaAssinatura;
            _texto.PedirLeitura += LerEsta;
            _configuracoes.EscolherPasta = PastaNova;
            _configuracoes.MudouIdioma += _ocr.Atualizar; _configuracoes.MudaramAssinaturas += _assinar.Listar;
        }

        // ---------------- janela ----------------

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            _fixar.IsChecked = P.Fixado;
            _fixar.Content = Kit.Glifo(P.Fixado ? Icone.AlfinetePreso : Icone.Alfinete);
            _fixar.ToolTip = P.Fixado ? "Soltar do topo" : "Fixar no topo";
            _soltar.IsChecked = _j.Solta;
            _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>Em janelas pequenas (resolução baixa ou escala alta) tudo diminui por igual; em monitores grandes cresce um pouco.</summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima));
            if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
        }

        /// <summary>De volta à vista: as páginas continuam onde estavam e as imagens são abertas de novo.</summary>
        public void Mostrada()
        {
            if (_linha.Pagina == _m.Atual) return;
            _vista.Mostrar(_m.Atual); _linha.Mostrar(_m.Atual); _tira.Voltar(); _lado.Atualizar();
        }

        /// <summary>
        /// A janela sumiu: nenhuma imagem, animação ou linha de trabalho fica. Páginas, cantos, textos e assinaturas postas continuam (pesam pouco),
        /// e uma leitura ou exportação pedida pela pessoa termina.
        /// </summary>
        public void Escondida()
        {
            if (Trocando) return;
            Suspensa.Fechar(); Espaco(false);
            _vista.Original.Desistir(); _vista.Resultado.Desistir();
            if (_configuracoes.Aberta) Gaveta(false);
            Ajudar(false); _pergunta?.Sair(null);
            _linha.Parar(); _vista.Parar(); _tira.Parar(); SignatureService.SoltarImagens();
            GC.Collect(2, GCCollectionMode.Optimized, false);
        }

        public void Soltar()
        {
            Cores.Mudou -= Repintar;
            _m.PararLeitura(); _exporta?.Cancel(); _abre?.Cancel();
            _tutorial?.Soltar();
            _linha.Parar(); _vista.Parar(); _tira.Parar();
        }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }
        void Repintar() { _vista.Original.InvalidateVisual(); _vista.Resultado.InvalidateVisual(); }

        /// <summary>Um cartão com uma pergunta ou a assinatura nova está por cima da tela.</summary>
        bool Perguntando => _nova != null || _pergunta != null;

        async System.Threading.Tasks.Task<string> Perguntar(QuestionDialog d)
        {
            _pergunta = d; SetRow(d, 1); Children.Add(d);
            try { return await d.Resultado; }
            finally { _pergunta = null; }
        }

        /// <summary>Janela de escolher arquivo: enquanto aberta, o painel não desce e nenhuma outra abre.</summary>
        bool Dialogo(Microsoft.Win32.CommonDialog d)
        {
            if (_escolhendo) return false;
            var w = _j.Atual;
            _escolhendo = true; w.Hold++;
            try { return d.ShowDialog(w) == true; }
            finally { w.Hold--; _escolhendo = false; w.Activate(); }
        }

        // ---------------- ferramentas ----------------

        void Situar()
        {
            _acoes.Mostrar(_vista.Modo, _ferramenta, _m.Paginas.Count > 0);
            _vista.Original.Editar = _ferramenta == Ferramenta.Alinhar;
            _vista.Resultado.MostrarTabelas = _ferramenta == Ferramenta.Ocr && P.DetectarTabelas;
            _vista.Resultado.MostrarPalavras = _ferramenta == Ferramenta.Ocr && _ocr.Caixas;
        }

        void Usar(Ferramenta f)
        {
            _ferramenta = f;
            // cada ferramenta com o lado em que ela trabalha à vista
            if (f == Ferramenta.Alinhar && _vista.Modo == Modo.Resultado) _vista.Modo = Modo.LadoALado;
            if (f is Ferramenta.Assinar or Ferramenta.Ocr && _vista.Modo == Modo.Original) _vista.Modo = Modo.Resultado;
            _lado.Mostrar(f switch { Ferramenta.Alinhar => _alinhar, Ferramenta.Ocr => _ocr, Ferramenta.Assinar => _assinar, Ferramenta.Texto => _texto, _ => (IPainel)null }, (int)f);
            Situar();
        }

        async void Detectar()
        {
            var p = _m.Atual; if (p == null) return;
            _alinhar.Procurando(true);
            try
            {
                bool achou = await _linha.ProcurarDeNovo();
                if (p != _m.Atual) return;
                _alinhar.Dizer(achou ? "Bordas encontradas." : "Nenhuma borda se destacou do fundo. Arraste os cantos azuis no Original.");
                _m.Cantos(true);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _alinhar.Procurando(false); }
        }

        async void LerEsta()
        {
            if (_m.Atual is not { } p) return;
            if (_ocr.Escolhido is not { } idioma) { Usar(Ferramenta.Ocr); return; }
            try { if (await _m.Ler(new[] { p }, idioma) is { } erro) _recado.Dizer(erro, true); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        async void NovaAssinatura()
        {
            if (Perguntando) return;
            var d = _nova = new SignatureDialog(ImagemDaAssinatura);
            SetRow(d, 1); Children.Add(d);
            try { if (await d.Resultado is { } a) { _assinar.Listar(); _assinar.Por(a); } }
            finally { _nova = null; }
        }

        // ---------------- teclado ----------------

        public void Espaco(bool sim) => _vista.Espaco(sim);

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k, ModifierKeys m, bool repetida, bool emTexto)
        {
            if (_pergunta != null) { if (k != Key.Escape) return false; _pergunta.Sair(null); return true; }
            if (_nova != null)
            {
                if (k == Key.Escape) { _nova.Sair(null); return true; }
                if (k == Key.Z && m == ModifierKeys.Control && !emTexto) { _nova.Desfazer(); return true; }
                return false;
            }
            if (_tutorial != null) { if (k != Key.Escape) return false; Ajudar(false); return true; }
            bool ha = _m.Atual != null;
            if (m == ModifierKeys.Control)
                switch (k)
                {
                    case Key.O: if (!repetida) EscolherArquivos(); return true;
                    case Key.S: if (ha && !repetida) ExportarDireto(); return true;
                    case Key.F: if (ha) { if (_ferramenta != Ferramenta.Texto) Usar(Ferramenta.Texto); _texto.FocarPesquisa(); } return true;
                    case Key.D0 or Key.NumPad0: _vista.Ajustar(); return true;
                    case Key.D1 or Key.NumPad1: _vista.Cem(); return true;
                    case Key.OemPlus or Key.Add: _vista.Aproximar(1.25); return true;
                    case Key.OemMinus or Key.Subtract: _vista.Aproximar(1 / 1.25); return true;
                    default: return false;
                }
            if (k == Key.Escape)
            {
                if (_vista.Original.Desistir() || _vista.Resultado.Desistir()) return true;
                if (_configuracoes.Aberta) { Gaveta(false); return true; }
                if (_vista.Resultado.Escolhido != null) { _vista.Resultado.Escolhido = null; return true; }
                if (emTexto) return false;
                if (_ferramenta != Ferramenta.Nenhuma) { Usar(Ferramenta.Nenhuma); return true; }
                return false;
            }
            if (emTexto || m != ModifierKeys.None) return false;
            switch (k)
            {
                case Key.Left: _m.Andar(-1); return true;
                case Key.Right: _m.Andar(1); return true;
                case Key.Space: if (ha) Espaco(true); return true;
                case Key.Delete: if (_vista.Resultado.Escolhido is { } s) { _vista.Resultado.Remover(s); return true; } return false;
                default: return false;
            }
        }

        // ---------------- ajuda ----------------

        Tutorial _tutorial;

        /// <summary>O vídeo que explica o Utilo Docs: entra pela direita por cima da tela e sai por onde veio.</summary>
        void Ajudar(bool sim)
        {
            if (sim == (_tutorial != null)) return;
            Suspensa.Fechar(); if (sim) Gaveta(false);
            var t = _tutorial ?? new Tutorial(() => Ajudar(false), "Como usar o Utilo Docs", "docs-tutorial.mp4");
            _tutorial = sim ? t : null;
            t.IsHitTestVisible = sim;
            if (sim) { SetRow(t, 1); Children.Add(t); }
            double w = Math.Max(1, ActualWidth);
            var move = new TranslateTransform(sim ? w : 0, 0); t.RenderTransform = move;
            var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            // fechada antes de a entrada terminar: o vídeo nem começa
            a.Completed += (_, __) => { if (!sim) { t.Soltar(); Children.Remove(t); } else if (_tutorial == t) t.Tocar(); };
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }
}
