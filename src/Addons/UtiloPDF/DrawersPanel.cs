using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>Embaixo, à direita: as gavetas com as ferramentas de desenho, texto, formulário e assinatura, e as que valem para o documento.</summary>
    sealed class DrawersPanel : Border
    {
        readonly UtiloPdfViewModel _m;
        readonly Dictionary<Tipo, ToggleButton> _pecas = new(); readonly ToggleButton _captura, _proteger, _comprimir, _fundo;
        readonly TextBlock _nivel = Peca.Fraco(); readonly LayersPanel _camadas;
        readonly StackPanel _assinaturas = new(); readonly TextBlock _nada = Peca.Fraco("Nenhuma assinatura ainda."); readonly CheckBox _data;
        CancellationTokenSource _mede;

        public event Action NovaAssinatura, Proteger, Fundo;
        public event Action<Assinatura> Assinar;

        public DrawersPanel(UtiloPdfViewModel m)
        {
            _m = m; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _captura = UtiloPdfTooltips.Capturar(Peca3("\uEF3C", "Capturar fonte", v => _m.Capturar(v)));
            _proteger = UtiloPdfTooltips.Proteger(Linha("Proteger", () => Proteger?.Invoke(), "\uE72E")); _comprimir = UtiloPdfTooltips.Comprimir(Linha("Comprimir", MenuDeComprimir, "\uE73F")); _fundo = UtiloPdfTooltips.Fundo(Linha("Fundo / Marca d'água", () => Fundo?.Invoke(), "\uE7B8"));

            var nova = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Mais, "Nova assinatura", 12), null, () => NovaAssinatura?.Invoke());
            _data = Peca.Interruptor("Pôr a data junto", false, _ => { }, out var data); UtiloPdfTooltips.Data(data); data.Margin = new Thickness(4, 6, 4, 0);
            var aviso = Peca.Fraco("Assinatura visual — não substitui certificado digital gov.br / ICP-Brasil"); aviso.Margin = new Thickness(4, 8, 4, 0); aviso.FontSize = 11;
            _nada.Margin = new Thickness(4, 0, 4, 8);

            var ferramentas = new StackPanel { Children = { Grade(2, _proteger, _comprimir), _nivel, _fundo } }; _fundo.Margin = new Thickness(0, 6, 0, 0); _nivel.Margin = new Thickness(4, 6, 4, 0);
            var p = Peca.Pagina(
                Gaveta("Camadas", true, _camadas = new LayersPanel(m)),
                Gaveta("Contornos", true, Grade(3, F(Tipo.Lapis, "\uE76D"), F(Tipo.Retangulo, Caixa(0)), F(Tipo.Arredondado, Caixa(4.5)), F(Tipo.Circulo, Caixa(8)), F(Tipo.Linha, Risco()), F(Tipo.Tarja, Cheia()))),
                Gaveta("Texto", true, Grade(3, F(Tipo.Texto, "\uE8D2", "Adicionar texto"), F(Tipo.Anotacao, "\uE70B"), _captura)),
                Gaveta("Formulários", true, Grade(2, C(Tipo.CampoTexto, "\uE8AC"), C(Tipo.CampoLista, "\uE70D"), C(Tipo.CampoMarcar, "\uE73A"), C(Tipo.CampoOpcao, "\uECCB"), C(Tipo.CampoArea, "\uE8E4"), C(Tipo.CampoMultipla, "\uE8FD"), C(Tipo.CampoData, "\uE787"), C(Tipo.CampoBotao, "\uE815"))),
                Gaveta("Assinaturas", false, new StackPanel { Children = { _nada, _assinaturas, nova, data, aviso } }, Listar),
                Gaveta("Ferramentas", true, ferramentas));
            Child = Rolavel.De(p);
            _m.Escolheu += Situar; _m.Mudou += _ => Situar(); Situar();
        }

        /// <summary>O Esc no meio de um arrasto de camada.</summary>
        public bool Desistir() => _camadas.Desistir();

        // ---------------- gavetas ----------------

        /// <summary>O contorno com o mouse em cima; o mesmo da LinhaDeCamada.</summary>
        static readonly Color NoHover = Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF);

        static UIElement Gaveta(string nome, bool aberta, FrameworkElement dentro, Action abriu = null)
        {
            dentro.Margin = new Thickness(8, 0, 8, 8);
            var corpo = new Border { ClipToBounds = true, Child = new Grid { VerticalAlignment = VerticalAlignment.Top, Children = { dentro } }, Height = aberta ? double.NaN : 0 };
            var topo = Kit.Estilo(new ToggleButton { Content = nome, IsChecked = aberta }, "TopoDaGaveta");
            topo.Click += (_, __) =>
            {
                bool sim = topo.IsChecked == true; if (sim) abriu?.Invoke();
                dentro.Measure(new Size(Math.Max(0, corpo.ActualWidth), double.PositiveInfinity)); double de = corpo.ActualHeight, ate = sim ? dentro.DesiredSize.Height : 0;
                var a = new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(sim ? Tokens.TrocaDePagina : 160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                // aberta, a altura volta a ser a do conteúdo: ele pode crescer (uma assinatura nova)
                a.Completed += (_, __) => { if (topo.IsChecked != sim) return; corpo.BeginAnimation(HeightProperty, null); corpo.Height = sim ? double.NaN : 0; };
                corpo.BeginAnimation(HeightProperty, a);
            };
            // o contorno é uma peça à parte, por cima, e é só ele que clareia com o mouse no título
            var risco = new HoverBorder { AnimaBorda = true, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), IsHitTestVisible = false }; Cores.Pintar(risco, Border.BorderBrushProperty, Tokens.CartaoBorda);
            topo.MouseEnter += (_, __) => Cores.Pintar(risco, Border.BorderBrushProperty, NoHover); topo.MouseLeave += (_, __) => Cores.Pintar(risco, Border.BorderBrushProperty, Tokens.CartaoBorda);
            var c = new Border { CornerRadius = Tokens.Raio, Margin = new Thickness(0, 0, 0, Tokens.Respiro), Child = new Grid { Children = { new StackPanel { Children = { topo, corpo } }, risco } } };
            Cores.Pintar(c, Border.BackgroundProperty, Tokens.Cartao); return c;
        }

        static DuasColunas Grade(int n, params UIElement[] l) { var g = new DuasColunas { Colunas = n }; foreach (var x in l) g.Children.Add(x); return g; }

        ToggleButton Peca3(object icone, string nome, Action<bool> faz)
        {
            var i = icone as FrameworkElement ?? Kit.Glifo((string)icone, 16); i.HorizontalAlignment = HorizontalAlignment.Center; i.Height = 18;
            var t = new TextBlock { Text = nome, FontSize = 11, TextAlignment = TextAlignment.Center };
            // um nome comprido encolhe um pouco em vez de ser cortado
            var cabe = new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 5, 0, 0) };
            return Kit.Chave("Peca", new StackPanel { Children = { i, cabe } }, null, faz);
        }
        ToggleButton F(Tipo t, object icone, string nome = null) => _pecas[t] = UtiloPdfTooltips.Ferramenta(Peca3(icone, nome ?? OptionsPanel.Nome(t), v => _m.Pegar(v ? t : null)), t);
        ToggleButton C(Tipo t, string g)
        {
            var i = Kit.Glifo(g, 13); i.Width = 16; i.Margin = new Thickness(0, 0, 7, 0);
            return _pecas[t] = UtiloPdfTooltips.Ferramenta(Kit.Chave("PecaEmLinha", Kit.Fila(i, new TextBlock { Text = OptionsPanel.Nome(t), VerticalAlignment = VerticalAlignment.Center }), null, v => _m.Pegar(v ? t : null)), t);
        }
        /// <summary>Marcado quer dizer "em uso neste documento"; o clique abre a janela dele, não liga nem desliga.</summary>
        ToggleButton Linha(string nome, Action faz, string g)
        {
            var i = Kit.Glifo(g, 13); i.Width = 16; i.Margin = new Thickness(0, 0, 8, 0);
            return Kit.Chave("PecaEmLinha", Kit.Fila(i, Kit.Meio(nome)), null, _ => { Situar(); faz(); });
        }

        // ícones que a fonte do Windows não tem do jeito certo
        static System.Windows.Shapes.Shape Cor(System.Windows.Shapes.Shape s, bool cheia = false)
        {
            s.SetBinding(cheia ? System.Windows.Shapes.Shape.FillProperty : System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding { RelativeSource = System.Windows.Data.RelativeSource.Self, Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty) });
            s.StrokeThickness = 1.3; return s;
        }
        static FrameworkElement Caixa(double raio) => new Grid { Children = { Cor(new System.Windows.Shapes.Rectangle { Width = raio == 8 ? 16 : 18, Height = raio == 8 ? 16 : 14, RadiusX = raio, RadiusY = raio }) } };
        static FrameworkElement Cheia() => new Grid { Children = { Cor(new System.Windows.Shapes.Rectangle { Width = 20, Height = 9, RadiusX = 1.5, RadiusY = 1.5 }, true) } };
        static FrameworkElement Risco() => new Grid { Children = { Cor(new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,14 L15,1 M9,1 L15,1 L15,7"), Width = 16, Height = 15, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }) } };

        void Situar()
        {
            foreach (var (t, b) in _pecas) { b.IsChecked = _m.Ferramenta == t; b.IsEnabled = _m.Aberto; }
            _captura.IsChecked = _m.Capturando; _captura.IsEnabled = _proteger.IsEnabled = _comprimir.IsEnabled = _fundo.IsEnabled = _assinaturas.IsEnabled = _m.Aberto; _assinaturas.Opacity = _m.Aberto ? 1 : 0.5;
            _proteger.IsChecked = _m.Senha != null; _comprimir.IsChecked = _m.Nivel != Nivel.Nenhum; _fundo.IsChecked = _m.Folha?.Fundo != null;
            var l = new List<string>(); if (_m.Senha != null) l.Add("Senha e restrições no próximo salvamento"); if (_m.Nivel != Nivel.Nenhum) l.Add("Compressão " + NomeDe(_m.Nivel).ToLowerInvariant());
            _nivel.Text = string.Join("  ·  ", l); _nivel.Visibility = Peca.Se(l.Count > 0);
        }

        // ---------------- assinaturas ----------------

        public bool ComData => _data.IsChecked == true;

        public async void Listar()
        {
            try { await SignatureService.Carregar(); } catch (Exception ex) { Falha.Registrar(ex); }
            _assinaturas.Children.Clear(); foreach (var a in SignatureService.Todas) _assinaturas.Children.Add(Papel(a));
            _nada.Visibility = Peca.Se(_assinaturas.Children.Count == 0);
        }

        /// <summary>A assinatura sobre papel branco nos dois temas: a tinta é escura.</summary>
        Grid Papel(Assinatura a)
        {
            var img = new Image { Source = a.Tela, Stretch = Stretch.Uniform, MaxHeight = 42, Margin = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Center }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var papel = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Height = 56, Background = Brushes.White, Child = img, Cursor = Cursors.Hand, ToolTip = "Pôr nesta página" }; Cores.Pintar(papel, BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            papel.MouseEnter += (_, __) => Hover.Fundo(papel, SignPanel.PapelNoHover); papel.MouseLeave += (_, __) => Hover.Fundo(papel, Brushes.White); papel.MouseLeftButtonUp += (_, e) => { e.Handled = true; Assinar?.Invoke(a); };
            var g = new Grid { Margin = new Thickness(0, 0, 0, Tokens.Respiro) }; bool certeza = false; TextBlock diz = null; Button x = null;
            x = Kit.Botao("PilulaCurta", diz = new TextBlock { Text = Icone.Lixeira, FontFamily = Icone.Fonte, FontSize = 12 }, "Excluir assinatura", () =>
            {
                // uma guardada não volta: o segundo clique confirma
                if (a.Guardada && !certeza) { certeza = true; diz.Text = "Excluir do PC?"; diz.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); return; }
                SignatureService.Excluir(a); Listar();
            }); x.Height = 24; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top;
            var caixa = new Border { Child = x, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4), CornerRadius = new CornerRadius(4), Opacity = 0, IsHitTestVisible = false }; Cores.Pintar(caixa, BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C));
            g.Children.Add(papel); g.Children.Add(caixa); g.MouseEnter += (_, __) => DocumentPanel.Surgir(caixa, true); g.MouseLeave += (_, __) => { DocumentPanel.Surgir(caixa, false); if (certeza) { certeza = false; diz.Text = Icone.Lixeira; diz.FontFamily = Icone.Fonte; } };
            return g;
        }

        // ---------------- comprimir ----------------

        public static string NomeDe(Nivel n) => n switch { Nivel.Leve => "Leve", Nivel.Equilibrada => "Equilibrada", Nivel.Maxima => "Máxima", _ => "Sem compressão" };
        static string Sobre(Nivel n) => n switch { Nivel.Leve => "Imagens em alta, para imprimir", Nivel.Equilibrada => "Boa na tela e no papel comum", Nivel.Maxima => "O menor arquivo, para enviar", _ => "As imagens ficam como estão" };
        public static string Tamanho(long b) => b < 1 << 20 ? Math.Max(1, b / 1024.0).ToString("0", Medida.Portugues) + " KB" : (b / 1048576.0).ToString("0.0", Medida.Portugues) + " MB";

        /// <summary>Os tamanhos são de verdade: cada opção é montada em segundo plano enquanto a lista está aberta.</summary>
        void MenuDeComprimir()
        {
            var tamanhos = new Dictionary<Nivel, long>(); Nivel? medindo = null; var niveis = Enum.GetValues<Nivel>(); var estado = _m.Atual; var sessao = _m.Sessao;
            void Montar(Suspensa s)
            {
                s.Limpar();
                foreach (var n in niveis)
                {
                    var v = tamanhos.TryGetValue(n, out var b) ? b < 0 ? "não deu para medir" : (n != Nivel.Nenhum && tamanhos.TryGetValue(Nivel.Nenhum, out var todo) && todo > 0 ? $"{Tamanho(b)}  ({(b < todo ? "−" + Math.Round(100.0 * (todo - b) / todo) + "%" : "sem ganho")})" : Tamanho(b)) : medindo == n ? "medindo..." : "...";
                    s.Item(NomeDe(n), _m.Nivel == n, () => _m.Nivel = n, Sobre(n) + "\n" + v);
                }
            }
            var lista = Suspensa.Abrir(_comprimir, Math.Max(236, _comprimir.ActualWidth * 2 + 6), Montar, direita: true); if (lista == null) return;
            var c = _mede = new CancellationTokenSource(); lista.Fechou += c.Cancel; Medir();
            async void Medir()
            {
                try
                {
                    foreach (var n in niveis)
                    {
                        medindo = n; Montar(lista);
                        try { tamanhos[n] = await Task.Run(() => (long)new PdfExportService(sessao).Montar(estado, estado.Folhas, n, null, null, c.Token).Length, c.Token); }
                        catch (Exception ex) when (ex is not OperationCanceledException && !c.IsCancellationRequested) { Falha.Registrar(ex); tamanhos[n] = -1; }
                        c.Token.ThrowIfCancellationRequested();
                    }
                    medindo = null; Montar(lista);
                }
                catch (Exception ex) when (ex is OperationCanceledException || c.IsCancellationRequested) { }
                finally { lista.Fechou -= c.Cancel; if (_mede == c) _mede = null; c.Dispose(); }
            }
        }
    }
}
