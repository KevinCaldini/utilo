using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Uma bolinha e uma frase: o que este PC tem para a IA. Na gaveta da IA e em Configurações.</summary>
    sealed class AvisoDoAparelho : Grid
    {
        readonly Border _bola = new() { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top }; readonly TextBlock _texto = Peca.Fraco();
        public AvisoDoAparelho()
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ColumnDefinitions.Add(new ColumnDefinition()); Background = Brushes.Transparent; Children.Add(_bola); Children.Add(Kit.Em(_texto, 1)); void Soube() => Dispatcher.BeginInvoke(Atualizar);
            Loaded += (_, __) => { Aparelho.Soube -= Soube; Aparelho.Soube += Soube; Aparelho.Procurar(); Atualizar(); }; Unloaded += (_, __) => Aparelho.Soube -= Soube;
        }
        public void Atualizar() { _texto.Text = Aparelho.Aviso; ToolTip = Aparelho.Nome; Cores.Pintar(_bola, Border.BackgroundProperty, Aparelho.Bom ? Color.FromRgb(0x4C, 0xB8, 0x6A) : Aparelho.Pronto ? Color.FromRgb(0xE8, 0xA3, 0x3A) : Tokens.TextoFraco); }
    }

    /// <summary>
    /// As ferramentas de IA, um cartão para cada: o fundo (desfocar, remover ou trocar, com um recorte só), o apagador e a nitidez. Sem o módulo, o
    /// cartão baixa ali mesmo, com o tamanho exato à vista.
    /// </summary>
    sealed class AiDrawer : Dentro
    {
        static readonly (Modulo Qual, string Nome, string Sobre)[] Cartoes =
        {
            (Modulo.Fundo, "Fundo", "Desfoca, remove ou troca o que está atrás da pessoa ou do objeto."),
            (Modulo.Apagador, "Apagador mágico", "Pinte por cima do que quer tirar, e a foto é completada ali."),
            (Modulo.Nitidez, "Aumentar nitidez", "Amplia a foto 2 ou 4 vezes, refazendo os detalhes."),
        };
        readonly CanvasEditor _editor; readonly Dictionary<Modulo, ContentControl> _lugares = new(); readonly Dictionary<Modulo, (CancellationTokenSource C, double P)> _baixando = new(); readonly HashSet<Modulo> _prontos = new(); readonly AvisoDoAparelho _aviso = new(); bool _montou;
        ToggleButton _pincel; Regua _tamanho; Button _apaga, _limpa; ToggleButton[] _usos; Regua _forca, _borda; FrameworkElement _troca; BotaoDeCor _cor; Button _devolve; Border _modo;
        public event Action<Modulo, int> Rodar; public event Action<UsoDoFundo> Fundo; public event Action FotoDeFundo; public event Action<string> Problema;
        public bool Ocupada { get; set; }

        public AiDrawer(UtiloFotosViewModel m, CanvasEditor editor) : base(m)
        {
            _editor = editor; Children.Add(Montar.Com(_aviso, 0, 10)); foreach (var x in Cartoes) { var c = _lugares[x.Qual] = new ContentControl { Focusable = false }; Children.Add(c); }
            ModelDownloadService.Mudou += Chegou; Aparelho.Soube += Chegou;
        }
        void Chegou() => Dispatcher.BeginInvoke(() => { _montou = false; if (IsVisible) Situar(); });
        /// <summary>Outro lugar da tela mudou onde a IA roda.</summary>
        public void Trocou() { _aviso.Atualizar(); _montou = false; if (IsVisible) Situar(); }

        /// <summary>O modelo que um cartão usa: no do fundo, o do modo escolhido.</summary>
        static Modulo Dele(Modulo cartao) => cartao == Modulo.Fundo && Aparelho.Leve ? Modulo.FundoLeve : cartao;
        static Modulo Cartao(Modulo modelo) => modelo == Modulo.FundoLeve ? Modulo.Fundo : modelo;

        void Por(Modulo q, params UIElement[] mais)
        {
            var (_, nome, sobre) = Cartoes.First(x => x.Qual == q); var b = Peca.Cartao(new TextBlock { Text = nome, FontSize = 12.5, FontWeight = FontWeights.SemiBold }, Montar.Com(Peca.Fraco(sobre), 3)); foreach (var x in mais) ((Panel)b.Child).Children.Add(x); if (q == Cartoes[^1].Qual) b.Margin = new Thickness(0); _lugares[q].Content = b;
        }

        /// <summary>Preciso ou leve, com o que cada um pede.</summary>
        Border Modo()
        {
            _modo = Peca.Partes<bool>("Fotos.Fundo", 2, v => { UtiloFotosSettings.Valor.FundoLeve = v; UtiloFotosSettings.Touch(); Refazer(Modulo.Fundo); Situar(); }, (false, "Preciso", b => Dicas.Preciso(b)), (true, "Leve", b => Dicas.Leve(b))); Peca.Marcar(_modo, Aparelho.Leve); return Montar.Com(_modo, 10);
        }

        void Refazer(Modulo q)
        {
            var m = Modelo.De(Dele(q)); var usa = Modelo.EmUso(m.Qual); _prontos.Remove(q); var cima = q == Modulo.Fundo ? new UIElement[] { Modo() } : Array.Empty<UIElement>();
            if (_baixando.TryGetValue(m.Qual, out var d)) { var (linha, andar) = Baixada(m, d.C); Por(q, cima.Append(linha).ToArray()); _lugares[q].Tag = andar; return; }
            _lugares[q].Tag = null; if (usa == null) { Por(q, cima.Append(Montar.Com(Kit.Botao("BotaoPrincipal", Peca.ComIcone("\uE896", "Baixar módulo (" + m.Peso + ")", 13), null, () => Baixar(m)), 10)).ToArray()); return; }
            _prontos.Add(q); switch (q)
            {
                case Modulo.Fundo:
                    ToggleButton U(FrameworkElement i, string n, UsoDoFundo u) { var b = Montar.Ferramenta(i, n, _ => Fundo?.Invoke(M.Uso(M.FotoPrincipal) == u ? UsoDoFundo.Nenhum : u)); b.Tag = u; return b; }
                    _usos = new[] { U(Desenhos.FundoDesfocado(), "Desfocar fundo", UsoDoFundo.Desfocar), U(Desenhos.FundoRemovido(), "Remover fundo", UsoDoFundo.Remover), U(Desenhos.FundoTrocado(), "Trocar fundo", UsoDoFundo.Trocar) };
                    _forca = Regua.Junto(new Regua("Intensidade", 0, 100, 50, v => Mudar("fundoForca", c => c with { FundoForca = Math.Round(v) }), Regua.Porcento), 10); _borda = Dicas.Borda(Regua.Junto(new Regua("Suavizar borda", 0, 100, 0, v => Mudar("fundoBorda", c => c with { FundoBorda = Math.Round(v) }), Regua.Porcento), 8));
                    _cor = new BotaoDeCor("Cor do fundo"); _cor.Mudou += c => M.CorNoFundo(c); _cor.Fechou += M.Historico.Fechar; var foto = Peca.Botao("BotaoLargo", "Escolher foto...", null, () => FotoDeFundo?.Invoke()); foto.Margin = new Thickness(0, 0, 8, 0); _troca = Montar.Linha("Cor ou foto", Kit.Fila(foto, _cor), 8);
                    _devolve = Peca.Botao("BotaoLargo", "Trazer o fundo de volta", null, () => Fundo?.Invoke(UsoDoFundo.Nenhum)); Por(q, cima.Append(Montar.Com(Montar.Grade(3, _usos), 8)).Append(_forca).Append(_troca).Append(_borda).Append(Montar.Com(_devolve, 10)).ToArray()); break;
                case Modulo.Apagador:
                    var g = Kit.Glifo("\uE771", 13); g.Margin = new Thickness(0, 0, 8, 0); _pincel = Kit.Chave("PecaEmLinha", Kit.Fila(g, Kit.Meio("Pintar o que sai")), null, v => { M.Pegar(v ? Mao.Apagador : Mao.Mover); }); _tamanho = new Regua("Tamanho do pincel", 1, 40, 6, v => _editor.Pincel = v / 100, Regua.Porcento); _limpa = Peca.Botao("BotaoLargo", "Limpar", null, () => M.MarcarApagar(Serie<Traco>.Vazia)); _apaga = Peca.Botao("BotaoPrincipal", "Apagar", "Enter", () => Rodar?.Invoke(Modulo.Apagador, 1));
                    var pe = Kit.Colunas("*", "8", "*"); pe.Children.Add(_limpa); pe.Children.Add(Kit.Em(_apaga, 2)); var tudo = new List<UIElement> { Montar.Com(_pincel, 10), Montar.Com(_tamanho, 8), Montar.Com(pe, 8) };
                    if (usa != m) tudo.Add(Montar.Com(Kit.Botao("BotaoLargo", Peca.ComIcone("\uE896", "Baixar versão melhor (" + m.Peso + ")", 13), null, () => Baixar(m)), 10)); Por(q, tudo.ToArray()); break;
                default: Button F(int n) => Peca.Botao("BotaoLargo", $"Ampliar {n}x", null, () => Rodar?.Invoke(Modulo.Nitidez, n)); Por(q, Montar.Com(Montar.Grade(2, F(2), F(4)), 10)); break;
            }
        }
        void Mudar(string chave, Func<Camada, Camada> f) { if (M.FotoPrincipal is { } c) { M.Escolher(c.Id); M.Mudar(chave, f); } }

        // ------------------------------------------------ baixar ------------------------------------------------

        (FrameworkElement, Action) Baixada(Modelo m, CancellationTokenSource c)
        {
            var trilho = new Border { Height = 4, CornerRadius = new CornerRadius(2) }; Cores.Pintar(trilho, Border.BackgroundProperty, Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)); var cheio = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left }; Cores.Pintar(cheio, Border.BackgroundProperty, Tokens.Acento);
            var g = Kit.Colunas("*", "Auto", "Auto"); g.Margin = new Thickness(0, 10, 0, 0); var barra = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { trilho, cheio } }; var parte = Kit.Fixos(Peca.Fraco()); parte.Width = 40; parte.TextAlignment = TextAlignment.Right; parte.VerticalAlignment = VerticalAlignment.Center; parte.Margin = new Thickness(0, 0, 8, 0); var x = Peca.Botao("PilulaCurta", "Cancelar", null, () => c.Cancel()); x.Height = 26;
            void Andar() { if (_baixando.TryGetValue(m.Qual, out var e)) { cheio.Width = barra.ActualWidth * e.P; parte.Text = Regua.Porcento(e.P * 100); } } g.Children.Add(barra); g.Children.Add(Kit.Em(parte, 1)); g.Children.Add(Kit.Em(x, 2)); barra.SizeChanged += (_, __) => Andar(); Andar(); return (g, Andar);
        }

        async void Baixar(Modelo m)
        {
            if (_baixando.ContainsKey(m.Qual)) return; var q = Cartao(m.Qual); var c = new CancellationTokenSource(); _baixando[m.Qual] = (c, 0); Refazer(q);
            try { await ModelDownloadService.Baixar(m, new Progress<double>(p => { if (!_baixando.ContainsKey(m.Qual)) return; _baixando[m.Qual] = (c, p); if (Dele(q) == m.Qual) (_lugares[q].Tag as Action)?.Invoke(); }), c.Token); }
            catch (OperationCanceledException) { } catch (ErroDeFoto ex) { if (ex.InnerException != null) Falha.Registrar(ex.InnerException); Problema?.Invoke(ex.Message); } catch (Exception ex) { Falha.Registrar(ex); Problema?.Invoke("Não deu para baixar o módulo. O motivo ficou no registro do Utilo."); }
            finally { _baixando.Remove(m.Qual); c.Dispose(); Refazer(q); if (IsVisible) Situar(); }
        }
        /// <summary>A extensão vai parar: nenhum download continua.</summary>
        public void Soltar() { ModelDownloadService.Mudou -= Chegou; Aparelho.Soube -= Chegou; foreach (var x in _baixando.Values.ToList()) x.C.Cancel(); }

        protected override void Mostrar()
        {
            if (!_montou) { _montou = true; foreach (var x in Cartoes) if (!_baixando.ContainsKey(Dele(x.Qual))) Refazer(x.Qual); }
            var f = M.FotoPrincipal; bool ha = f != null && !Ocupada; foreach (var (q, c) in _lugares) { c.IsEnabled = ha || !_prontos.Contains(q); c.Opacity = c.IsEnabled ? 1 : 0.45; }
            if (_prontos.Contains(Modulo.Fundo))
            {
                var uso = M.Uso(f); foreach (var b in _usos) b.IsChecked = (UsoDoFundo)b.Tag == uso; _forca.Visibility = Peca.Se(uso == UsoDoFundo.Desfocar); _troca.Visibility = Peca.Se(uso == UsoDoFundo.Trocar); _borda.Visibility = _devolve.Visibility = Peca.Se(uso != UsoDoFundo.Nenhum);
                _forca.Por(f?.FundoForca ?? 50); _borda.Por(f?.FundoBorda ?? 0); if (uso == UsoDoFundo.Trocar) _cor.Por(M.NovoFundo(f) is { Tipo: TipoDeCamada.Cor } n ? n.Cor : null);
            }
            if (_prontos.Contains(Modulo.Apagador)) { bool mao = M.Mao == Mao.Apagador; _pincel.IsChecked = mao; _tamanho.Visibility = Peca.Se(mao); ((UIElement)_apaga.Parent).Visibility = Peca.Se(mao); _tamanho.Por(_editor.Pincel * 100); _apaga.IsEnabled = _limpa.IsEnabled = M.Apagar.Count > 0; }
        }
    }
}
