using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Utilo.Addons.Docs;
using Utilo.Addons.Pdf;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>O que uma gaveta mostra. Situar põe nos controles o que vale agora.</summary>
    abstract class Dentro : StackPanel
    {
        protected readonly UtiloFotosViewModel M; bool _quieto; protected bool Quieto => _quieto;
        protected Dentro(UtiloFotosViewModel m) { M = m; }
        /// <summary>A foto que estes controles mudam, ou nula.</summary>
        protected Camada Foto => M.Camada is { EhFoto: true } c ? c : null;
        protected abstract void Mostrar();
        /// <summary>A gaveta foi aberta.</summary>
        public virtual void Abriu() => Situar();
        public void Situar() { _quieto = true; try { Mostrar(); } finally { _quieto = false; } }
        protected void Ligado(bool sim) { IsEnabled = sim; Opacity = sim ? 1 : 0.45; }
        protected T Mais<T>(T el, double cima = 0) where T : FrameworkElement { if (cima > 0) el.Margin = new Thickness(el.Margin.Left, cima, el.Margin.Right, el.Margin.Bottom); Children.Add(el); return el; }
        protected Regua Ajuste(string nome, string k, double de, Func<Ajustes, double> le, Func<Ajustes, double, Ajustes> poe, double cima = 4) { var r = new Regua(nome, de, 100, 0, v => M.Ajustar(k, a => poe(a, Math.Round(v)))); _todas.Add(() => r.Por(Foto == null ? 0 : le(Foto.Ajustes))); return Mais(r, cima); }
        readonly List<Action> _todas = new(); protected void Ajustes() { foreach (var a in _todas) a(); }
    }

    /// <summary>Embaixo, à direita: as gavetas. As três últimas só existem no Modo avançado.</summary>
    sealed class DrawersPanel : Border
    {
        readonly UtiloFotosViewModel _m; readonly (Sanfona S, Dentro D, bool Avancada)[] _todas; bool _parada;
        public CropDrawer Recorte { get; } public TextDrawer Texto { get; } public FilterDrawer Filtros_ { get; } public AiDrawer IA { get; } public MaskDrawer Mascaras { get; }

        public DrawersPanel(UtiloFotosViewModel m, LayerThumbs minis, CanvasEditor editor)
        {
            _m = m; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            Recorte = new(m); Texto = new(m, editor); Filtros_ = new(m, minis); IA = new(m, editor); Mascaras = new(m, editor); var cor = new ColorDrawer(m); var detalhe = new DetailDrawer(m);
            (Sanfona, Dentro, bool) G(string n, Dentro d, bool aberta = false, bool av = false) { Sanfona s = null; s = new Sanfona(n, aberta, d, d.Abriu, av); d.Tag = s; return (s, d, av); }
            _todas = new[] { G("Recorte e Proporção", Recorte, true), G("Texto e Censura", Texto), G("Filtros e LUTs", Filtros_), G("IA Local (Fundo e Apagador)", IA), G("Cor Avançada (HSL e Curvas)", cor, av: true), G("Detalhe e Óptica", detalhe, av: true), G("Máscaras e Pincel", Mascaras, av: true) };
            Child = Rolavel.De(Peca.Pagina(_todas.Select(x => (UIElement)x.S).ToArray())); _m.Mudou += _ => Situar(); _m.Escolheu += Situar; Avancado();
        }
        /// <summary>Só as abertas: as fechadas são postas em dia ao abrir.</summary>
        public void Situar() { if (_parada) return; foreach (var x in _todas) if (x.S.Aberta && x.S.Visibility == Visibility.Visible) x.D.Situar(); }
        public void Avancado() { foreach (var x in _todas) if (x.Avancada) x.S.Visibility = Peca.Se(UtiloFotosSettings.Valor.Avancado); if (!UtiloFotosSettings.Valor.Avancado && _m.MascaraId != null) _m.EscolherMascara(null); Situar(); }
        public static void Abrir(Dentro d) => ((Sanfona)d.Tag).Abrir();
        public void Parar(bool sim) { _parada = sim; if (!sim) Situar(); }
    }

    sealed class CropDrawer : Dentro
    {
        static readonly (string Nome, double? Valor)[] Proporcoes = { ("Livre", null), ("Original", 0), ("1:1", 1), ("4:5\nInstagram", 0.8), ("9:16\nStory", 9 / 16.0), ("16:9\nYouTube", 16 / 9.0), ("3×4\nDocumento", 0.75) };
        readonly Regua _angulo; readonly ToggleButton _recortar; readonly ToggleButton[] _props; readonly Grid _pe; int _qual = -1;
        public CropDrawer(UtiloFotosViewModel m) : base(m)
        {
            var i = Kit.Glifo("\uE7A8", 14); i.Margin = new Thickness(0, 0, 8, 0); _recortar = Mais(Kit.Chave("PecaEmLinha", Kit.Fila(i, Kit.Meio("Recortar")), null, v => { if (v) Comecar(0); else M.Pegar(Mao.Mover); }));
            _props = Proporcoes.Select((p, k) => { var t = new TextBlock { TextAlignment = TextAlignment.Center, FontSize = 11.5, LineHeight = 14 }; var l = p.Nome.Split('\n'); t.Inlines.Add(new System.Windows.Documents.Run(l[0]) { FontWeight = FontWeights.SemiBold }); if (l.Length > 1) { t.Inlines.Add(new System.Windows.Documents.LineBreak()); t.Inlines.Add(new System.Windows.Documents.Run(l[1]) { FontSize = 10.5 }); } var b = Kit.Chave("Peca", t, null, _ => Comecar(k)); b.Height = 44; return b; }).ToArray(); Mais(Montar.Grade(4, _props), 8);
            _angulo = Mais(new Regua("Endireitar", -45, 45, 0, v => Girar(Math.Round(v * 2) / 2), v => CaixaDeNumero.Escrever(Math.Round(v * 2) / 2) + "°"), 10);
            Button E(string texto, double giro, bool deitado) { var g = Kit.Glifo("\uE8AB", 13); g.Margin = new Thickness(0, 0, 8, 0); if (giro != 0) { g.RenderTransformOrigin = new Point(0.5, 0.5); g.RenderTransform = new RotateTransform(giro); } return Kit.Botao("BotaoLargo", Kit.Fila(g, Kit.Meio(texto)), deitado ? "Espelhar para os lados" : "Espelhar de cabeça para baixo", () => Espelhar(deitado)); }
            Mais(Montar.Grade(2, E("Horizontal", 0, true), E("Vertical", 90, false)), 8);
            _pe = Kit.Colunas("*", "8", "*"); _pe.Children.Add(Peca.Botao("BotaoLargo", "Cancelar", "Esc", () => M.Pegar(Mao.Mover))); var ok = Peca.Botao("BotaoPrincipal", "Aplicar", "Enter", M.AplicarRecorte); _pe.Children.Add(Kit.Em(ok, 2)); Mais(_pe, 10);
        }
        void Comecar(int k)
        {
            if (M.Mao != Mao.Recortar) M.Pegar(Mao.Recortar); if (M.Rascunho is not { } r || M.SemRecorte() is not { } s) { Situar(); return; } _qual = k; var v = Proporcoes[k].Valor; if (v == 0) { var f = M.Fotos.De(M.Camada.Imagem); var (w, h) = Geometria.Virada(r, f.W, f.H); v = w / h; } M.Proporcao = v;
            if (v is { } p) { double fw = p * s.H / s.W, w = Math.Min(1, fw), h = Math.Min(1, 1 / fw); r = r with { X = (1 - w) / 2, Y = (1 - h) / 2, W = w, H = h }; } M.Rascunhar(r);
        }
        void Girar(double a) { if (M.Rascunho is { } r) { M.Rascunhar(r with { Angulo = a }); return; } if (Foto is { } c && M.Fotos.De(c.Imagem) is { } f) M.Mudar("endireitar", x => Geometria.Recortar(x, x.Recorte with { Angulo = a }, f.W, f.H)); }
        void Espelhar(bool deitado) { if (M.Rascunho is { } r) M.Rascunhar(Geometria.Espelhar(r, deitado)); else M.Espelhar(deitado); }
        protected override void Mostrar()
        {
            bool ja = M.Mao == Mao.Recortar; if (!ja) _qual = -1; Ligado(Foto is { Presa: false } || M.Camada == null && M.FotoPrincipal is { Presa: false }); _recortar.IsChecked = ja; for (int i = 0; i < _props.Length; i++) _props[i].IsChecked = ja && _qual == i; _angulo.Por((M.Rascunho ?? Foto?.Recorte)?.Angulo ?? 0); _pe.Visibility = Peca.Se(ja);
        }
    }

    sealed class TextDrawer : Dentro
    {
        readonly CanvasEditor _editor; readonly StackPanel _letra = new(), _censura = new(), _lista = new(); readonly Button _fonte, _peso; readonly TextBlock _nomeDaFonte = new() { TextTrimming = TextTrimming.CharacterEllipsis }, _nomeDoPeso = new(); readonly Regua _corpo, _raio, _tamanho, _forca; readonly ToggleButton[] _alinhar, _tipos; readonly ToggleButton _italico; readonly BotaoDeCor _cor, _fundo, _tinta; readonly CheckBox _pilula; readonly Border _jeito; readonly FrameworkElement _linhaDoRaio, _linhaDaTinta, _linhaDoFundo;
        static readonly (int V, string N)[] Pesos = { (300, "Leve"), (400, "Normal"), (600, "Seminegrito"), (700, "Negrito"), (900, "Extra negrito") };
        static string[] _familias; public event Action NovoTexto;

        public TextDrawer(UtiloFotosViewModel m, CanvasEditor editor) : base(m)
        {
            _editor = editor; Mais(Kit.Botao("BotaoLargo", Peca.ComIcone("\uE8D2", "Adicionar texto", 13), null, () => NovoTexto?.Invoke()));
            _fonte = Kit.Botao("Caixa", _nomeDaFonte, null, () => Suspensa.Abrir(_fonte, _fonte.ActualWidth, s => { s.Comprida = true; _familias ??= System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Where(f => !f.StartsWith('.')).Distinct().OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToArray(); foreach (var f in _familias) s.Item(f, M.Camada?.Letra?.Fonte == f, () => M.Escrever(null, l => l with { Fonte = f })); })); _letra.Children.Add(Montar.Com(_fonte, 8));
            _peso = Kit.Botao("Caixa", _nomeDoPeso, null, () => Suspensa.Abrir(_peso, 170, s => { foreach (var (v, n) in Pesos) s.Item(n, M.Camada?.Letra?.Peso == v, () => M.Escrever(null, l => l with { Peso = v })); }));
            _italico = Kit.Chave("ChaveIcone", Kit.Glifo("\uE8DB", 13), "Itálico", v => M.Escrever(null, l => l with { Italico = v })); _italico.Width = _italico.Height = 28; _italico.Margin = new Thickness(6, 0, 2, 0);
            _alinhar = new[] { (Alinhar.Esquerda, "\uE8E4", "Alinhar à esquerda"), (Alinhar.Centro, "\uE8E3", "Centralizar"), (Alinhar.Direita, "\uE8E2", "Alinhar à direita") }.Select(x => { var b = Kit.Chave("ChaveIcone", Kit.Glifo(x.Item2, 13), x.Item3, _ => { M.Escrever(null, l => l with { Alinhar = x.Item1 }); Situar(); }); b.Width = b.Height = 28; b.Tag = x.Item1; return b; }).ToArray();
            var linha = Kit.Colunas("*", "Auto", "Auto", "Auto", "Auto"); linha.Children.Add(_peso); linha.Children.Add(Kit.Em(_italico, 1)); for (int i = 0; i < 3; i++) linha.Children.Add(Kit.Em(_alinhar[i], i + 2)); _letra.Children.Add(Montar.Com(linha, 8));
            _corpo = new Regua("Tamanho", 0, 100, 40, v => M.Escrever("corpo", l => l with { Corpo = Corpo(v) }), v => Math.Round(Corpo(v)) + " px"); _letra.Children.Add(Regua.Junto(_corpo, 8));
            _cor = new BotaoDeCor("Cor do texto"); _cor.Mudou += c => M.Escrever("corDaLetra", l => l with { Cor = c }); _cor.Fechou += M.Historico.Fechar; _letra.Children.Add(Montar.Linha("Cor", _cor, 6));
            _pilula = Peca.Interruptor("Fundo atrás do texto", false, v => M.Escrever(null, l => l with { Fundo = v ? "#000000" : null }), out var linhaDaPilula); _letra.Children.Add(Montar.Com(linhaDaPilula, 6)); _fundo = new BotaoDeCor("Cor do fundo"); _fundo.Mudou += c => M.Escrever("fundo", l => l with { Fundo = c }); _fundo.Fechou += M.Historico.Fechar; _letra.Children.Add(_linhaDoFundo = Montar.Linha("Cor do fundo", _fundo, 4));
            _raio = new Regua("Raio do fundo", 0, 100, 16, v => M.Escrever("raioDoFundo", l => l with { Raio = Math.Round(v) }), v => Math.Round(v) + " px"); _letra.Children.Add(_linhaDoRaio = Regua.Junto(_raio)); Mais(_letra);

            Mais(Kit.Divisor(), 12); _censura.Children.Add(Montar.Rotulo("Censura"));
            ToggleButton T(FrameworkElement i, string n, Mao mao) { var b = Montar.Ferramenta(i, n, v => M.Pegar(v ? mao : Mao.Mover)); b.Tag = mao; return b; } _tipos = new[] { Dicas.Tarja(T(Desenhos.Tarja(), "Tarja", Mao.Tarja)), Dicas.Desfoque(T(Desenhos.Gota(), "Desfoque", Mao.Desfocar)), Dicas.Pixelar(T(Desenhos.Pixels(), "Pixelar", Mao.Pixelar)) }; _censura.Children.Add(Montar.Grade(3, _tipos));
            _jeito = Peca.Partes<bool>("Fotos.Censura", 2, v => { _editor.CensuraComPincel = v; Situar(); _editor.InvalidateVisual(); }, (false, "Caixa", null), (true, "Pincel", null)); _censura.Children.Add(Montar.Com(_jeito, 8));
            _tamanho = new Regua("Tamanho do pincel", 1, 40, 6, v => _editor.Pincel = v / 100, Regua.Porcento); _censura.Children.Add(Regua.Junto(_tamanho, 8)); _forca = new Regua("Intensidade", 5, 100, 50, v => _editor.Forca = Math.Round(v), Regua.Porcento); _censura.Children.Add(Regua.Junto(_forca, 8));
            _tinta = new BotaoDeCor("Cor da tarja"); _tinta.Mudou += c => _editor.CorDaTarja = c; _censura.Children.Add(_linhaDaTinta = Montar.Linha("Cor da tarja", _tinta, 6)); _censura.Children.Add(_lista); Mais(_censura);
        }
        // de 8 a 25% do lado menor do projeto, com mais curso para as pequenas
        double Teto => Math.Max(80, Math.Min(M.Atual.Tela.W, M.Atual.Tela.H) * 0.5); double Corpo(double v) => Math.Round(8 * Math.Pow(Teto / 8, v / 100)); double Volta(double c) => 100 * Math.Log(Math.Max(8, c) / 8) / Math.Log(Teto / 8);
        protected override void Mostrar()
        {
            Ligado(M.Aberto); var l = M.Camada?.Letra; _letra.Visibility = Peca.Se(l != null);
            if (l != null) { _nomeDaFonte.Text = l.Fonte; _nomeDoPeso.Text = Pesos.MinBy(p => Math.Abs(p.V - l.Peso)).N; _italico.IsChecked = l.Italico; foreach (var b in _alinhar) b.IsChecked = (Alinhar)b.Tag == l.Alinhar; _corpo.Por(Volta(l.Corpo)); _cor.Por(l.Cor); _pilula.IsChecked = l.Fundo != null; _fundo.Por(l.Fundo); _raio.Por(l.Raio); _linhaDoRaio.Visibility = _linhaDoFundo.Visibility = Peca.Se(l.Fundo != null); }
            bool mao = M.Mao is Mao.Tarja or Mao.Desfocar or Mao.Pixelar; _censura.IsEnabled = M.FotoPrincipal != null; _censura.Opacity = _censura.IsEnabled ? 1 : 0.45; foreach (var b in _tipos) b.IsChecked = (Mao)b.Tag == M.Mao; Peca.Marcar(_jeito, _editor.CensuraComPincel); _jeito.Visibility = Peca.Se(mao); _tamanho.Por(_editor.Pincel * 100); _tamanho.Visibility = Peca.Se(mao && _editor.CensuraComPincel); _forca.Por(_editor.Forca); _forca.Visibility = Peca.Se(M.Mao is Mao.Desfocar or Mao.Pixelar); _tinta.Por(_editor.CorDaTarja); _linhaDaTinta.Visibility = Peca.Se(M.Mao == Mao.Tarja);
            _lista.Children.Clear(); if (Foto is not { } f) return; int n = 0;
            foreach (var c in f.Censuras) { n++; var nome = Kit.Meio($"{(c.Tipo == TipoDeCensura.Tarja ? "Tarja" : c.Tipo == TipoDeCensura.Desfoque ? "Desfoque" : "Pixelar")} {n}{(c.Traco != null ? "  ·  pincel" : "")}"); var g = Kit.Colunas("*", "Auto"); g.Children.Add(nome); g.Children.Add(Kit.Em(Montar.Icone(Icone.Lixeira, "Excluir", () => M.Mudar(null, x => x with { Censuras = Serie.De(x.Censuras.Where(y => y.Id != c.Id)) }), 24), 1)); _lista.Children.Add(Kit.Estilo(new ContentControl { Content = g, Height = 32, Padding = new Thickness(10, 0, 4, 0), Margin = new Thickness(0, n == 1 ? 8 : 4, 0, 0), Cursor = System.Windows.Input.Cursors.Arrow }, "LinhaDeCamada")); }
        }
    }

    sealed class FilterDrawer : Dentro
    {
        readonly LayerThumbs _minis; readonly DuasColunas _grade = new() { Colunas = 3 }; readonly Regua _forca; readonly Dictionary<string, (ToggleButton B, Miniatura Foto)> _todos = new(); int _vez; Camada _feitas; bool _falta;
        public event Action Importar;
        public FilterDrawer(UtiloFotosViewModel m, LayerThumbs minis) : base(m)
        {
            _minis = minis; Mais(_grade); _forca = Mais(new Regua("Intensidade", 0, 100, 100, v => M.Ajustar("intensidade", a => a with { Intensidade = Math.Round(v) }), Regua.Porcento), 10); Mais(Dicas.Importar(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Pasta, "Importar LUT (.cube)", 13), null, () => Importar?.Invoke())), 8); Listar();
        }
        public void Listar()
        {
            _grade.Children.Clear(); _todos.Clear(); _feitas = null; Um("", "Nenhum"); foreach (var (id, n) in Filtros.Todos) Um(id, n); foreach (var n in LutStore.Todas()) Um("lut:" + n, n); if (IsVisible) Situar();
        }
        void Um(string id, string nome)
        {
            var foto = new Miniatura { Height = 52, BorderThickness = new Thickness(0) }; var t = new TextBlock { Text = nome, FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 4, 2, 0) }; var b = Kit.Chave("Peca", new StackPanel { Width = 78, Children = { foto, t } }, nome.Length > 13 ? nome : null, _ => M.Ajustar(null, a => a with { Filtro = id == "" ? null : id })); b.Height = 80; _todos[id] = (b, foto);
            if (id.StartsWith("lut:")) b.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, new[] { new MenuDeContexto.Item(Icone.Lixeira, "Excluir", () => { LutStore.Apagar(id[4..]); Listar(); }, Perigo: true) }); }; _grade.Children.Add(b);
        }
        protected override void Mostrar()
        {
            Ligado(Foto != null); var a = Foto?.Ajustes; foreach (var (id, x) in _todos) x.B.IsChecked = Foto != null && (a.Filtro ?? "") == id; _forca.Por(a?.Intensidade ?? 100); _forca.IsEnabled = a?.Filtro != null; _forca.Opacity = _forca.IsEnabled ? 1 : 0.45; _falta = true;
        }
        /// <summary>As miniaturas dos filtros são refeitas quando a mão para, e só se a foto delas mudou.</summary>
        public async void Assentou()
        {
            if (!_falta || Foto is not { } f || !IsVisible) return; _falta = false; f = f with { Mascaras = Serie<Mascara>.Vazia, Ajustes = f.Ajustes with { Filtro = null, Intensidade = 100, Nitidez = 0, Clareza = 0, Textura = 0, RuidoLuz = 0, RuidoCor = 0 }, Raio = 0 }; if (_feitas != null && _feitas with { X = f.X, Y = f.Y, Opacidade = f.Opacidade, Giro = f.Giro } == f) return; _feitas = f; int vez = ++_vez;
            try { foreach (var (id, x) in _todos.ToList()) { var b = await _minis.Avulsa(f with { Ajustes = f.Ajustes with { Filtro = id == "" ? null : id } }, 96); if (vez != _vez || b == null) return; x.Foto.Foto = b; } } catch (Exception ex) { Falha.Registrar(ex); }
        }
        public override void Abriu() { base.Abriu(); Dispatcher.BeginInvoke(Assentou, System.Windows.Threading.DispatcherPriority.Background); }
        public void Soltar() { _vez++; _feitas = null; _falta = true; foreach (var x in _todos.Values) x.Foto.Foto = null; }
    }

    sealed class ColorDrawer : Dentro
    {
        static readonly (string Nome, Color Cor)[] Oito = { ("Vermelho", Color.FromRgb(0xE5, 0x48, 0x4D)), ("Laranja", Color.FromRgb(0xF0, 0x8A, 0x2C)), ("Amarelo", Color.FromRgb(0xE8, 0xC9, 0x2E)), ("Verde", Color.FromRgb(0x3F, 0xB3, 0x4F)), ("Ciano", Color.FromRgb(0x2B, 0xC0, 0xC0)), ("Azul", Color.FromRgb(0x3A, 0x7B, 0xF0)), ("Roxo", Color.FromRgb(0x8E, 0x55, 0xE8)), ("Magenta", Color.FromRgb(0xE0, 0x4B, 0xB4)) };
        int _i, _canal; readonly TextBlock _nome = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold }; readonly Border[] _aneis; readonly Regua _matiz, _sat, _luz; readonly CurveEditor _curva = new(); readonly Border _canais; readonly Button _voltar;
        public ColorDrawer(UtiloFotosViewModel m) : base(m)
        {
            _aneis = Oito.Select((c, i) => { var a = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2), Padding = new Thickness(2), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = c.Nome, Child = new Border { CornerRadius = new CornerRadius(9), Background = Tokens.Pincel(c.Cor) } }; a.MouseEnter += (_, __) => Hover.Fundo(a, Tokens.Pincel(Cores.Da(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)))); a.MouseLeave += (_, __) => Hover.Fundo(a, Brushes.Transparent); a.MouseLeftButtonUp += (_, e) => { e.Handled = true; _i = i; M.Historico.Fechar(); Situar(); }; return a; }).ToArray();
            var fila = new UniformGrid { Rows = 1 }; foreach (var a in _aneis) fila.Children.Add(a); Mais(fila); Mais(_nome, 8);
            Regua R(string n, string k, Func<Banda, double, Banda> poe) => Mais(new Regua(n, -100, 100, 0, v => { int i = _i; M.Ajustar(k + i, a => { var h = a.Hsl ?? new Serie<Banda>(new Banda[8]); h = h.Em(i, poe(h[i], Math.Round(v))); return a with { Hsl = h.All(b => b == default) ? null : h }; }); }), 4); _matiz = R("Matiz", "matiz", (b, v) => b with { Matiz = v }); _matiz.Margin = new Thickness(0, 8, 0, 0); _sat = R("Saturação", "sat", (b, v) => b with { Saturacao = v }); _luz = R("Luminância", "lum", (b, v) => b with { Luz = v });
            Mais(Kit.Divisor(), 12); _canais = Peca.Partes<int>("Fotos.Curvas", 4, v => { _canal = v; Situar(); }, (0, "Luz", null), (1, "R", null), (2, "G", null), (3, "B", null)); Mais(_canais, 12); Mais(_curva, 8); _curva.Mudou += p => { int c = _canal; M.Ajustar("curva" + c, a => { var x = a.Curvas ?? new Curvas(); x = c switch { 1 => x with { R = p }, 2 => x with { G = p }, 3 => x with { B = p }, _ => x with { Luz = p } }; return a with { Curvas = x.Nenhuma ? null : x }; }); }; _curva.Largou += M.Historico.Fechar;
            _voltar = Peca.Botao("BotaoLargo", "Voltar as curvas à reta", null, () => M.Ajustar(null, a => a with { Curvas = null })); Mais(_voltar, 8);
        }
        protected override void Mostrar()
        {
            Ligado(Foto != null); var a = Foto?.Ajustes; for (int i = 0; i < 8; i++) if (i == _i) Cores.Pintar(_aneis[i], Border.BorderBrushProperty, Tokens.Acento); else _aneis[i].BorderBrush = Brushes.Transparent; _nome.Text = Oito[_i].Nome; var b = a?.Hsl?[_i] ?? default; _matiz.Por(b.Matiz); _sat.Por(b.Saturacao); _luz.Por(b.Luz); Peca.Marcar(_canais, _canal); var c = a?.Curvas;
            _curva.Por(_canal switch { 1 => c?.R, 2 => c?.G, 3 => c?.B, _ => c?.Luz }, _canal switch { 1 => Oito[0].Cor, 2 => Oito[3].Cor, 3 => Oito[5].Cor, _ => Color.FromRgb(0x9A, 0x9A, 0x9A) }); _voltar.IsEnabled = c != null;
        }
    }

    sealed class DetailDrawer : Dentro
    {
        public DetailDrawer(UtiloFotosViewModel m) : base(m)
        {
            Ajuste("Nitidez", "nitidez", 0, a => a.Nitidez, (a, v) => a with { Nitidez = v }, 0); Ajuste("Clareza", "clareza", -100, a => a.Clareza, (a, v) => a with { Clareza = v }); Ajuste("Textura", "textura", -100, a => a.Textura, (a, v) => a with { Textura = v }); Ajuste("Desembaçar", "desembacar", -100, a => a.Desembacar, (a, v) => a with { Desembacar = v });
            Mais(Montar.Rotulo("Redução de ruído", 12)); Ajuste("Luminância", "ruidoLuz", 0, a => a.RuidoLuz, (a, v) => a with { RuidoLuz = v }, 0); Ajuste("Cor", "ruidoCor", 0, a => a.RuidoCor, (a, v) => a with { RuidoCor = v });
            Mais(Montar.Rotulo("Lente", 12)); Ajuste("Vinheta", "vinheta", -100, a => a.Vinheta, (a, v) => a with { Vinheta = v }, 0); Ajuste("Distorção", "distorcao", -100, a => a.Distorcao, (a, v) => a with { Distorcao = v }); Ajuste("Aberração cromática", "aberracao", -100, a => a.Aberracao, (a, v) => a with { Aberracao = v });
        }
        protected override void Mostrar() { Ligado(Foto != null); Ajustes(); }
    }

    sealed class MaskDrawer : Dentro
    {
        readonly CanvasEditor _editor; readonly StackPanel _lista = new(), _dela = new(), _pincel = new(); readonly Regua _exp, _con, _tem, _sat, _des, _pena, _tamanho; readonly CheckBox _inverte, _mostra; readonly Border _jeito;
        public MaskDrawer(UtiloFotosViewModel m, CanvasEditor editor) : base(m)
        {
            _editor = editor; Button N(object icone, string nome, TipoDeMascara t) { var i = icone as FrameworkElement ?? Kit.Glifo((string)icone, 14); i.Margin = new Thickness(0, 0, 0, 0); return Kit.Botao("BotaoLargo", Kit.Fila(i, new TextBlock { Text = nome, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }), nome == "Pincel" ? "Nova máscara pintada à mão" : "Nova máscara em gradiente " + nome.ToLowerInvariant(), () => Nova(t)); }
            Mais(Montar.Grade(3, N("\uE771", "Pincel", TipoDeMascara.Pincel), N(Desenhos.Linear(), "Linear", TipoDeMascara.Linear), N(Desenhos.Radial(), "Radial", TipoDeMascara.Radial))); Mais(_lista); Mais(_dela);
            _jeito = Peca.Partes<bool>("Fotos.Pincel", 2, v => { _editor.PincelApaga = v; _editor.InvalidateVisual(); }, (false, "Pintar", null), (true, "Apagar", null)); _pincel.Children.Add(Montar.Com(_jeito, 10)); _tamanho = new Regua("Tamanho do pincel", 1, 60, 6, v => _editor.Pincel = v / 100, Regua.Porcento); _pincel.Children.Add(Regua.Junto(_tamanho, 8)); _dela.Children.Add(_pincel);
            Regua R(string n, string k, double de, double padrao, Func<Mascara, double, Mascara> poe) { var r = Regua.Junto(new Regua(n, de, 100, padrao, v => M.MudarMascara(k, x => poe(x, Math.Round(v)))), 6); _dela.Children.Add(r); return r; }
            _pena = Dicas.Vazar(R("Pena", "pena", 0, 50, (x, v) => x with { Pena = v })); _exp = R("Exposição", "mExp", -100, 0, (x, v) => x with { Exposicao = v }); _con = R("Contraste", "mCon", -100, 0, (x, v) => x with { Contraste = v }); _tem = R("Temperatura", "mTem", -100, 0, (x, v) => x with { Temperatura = v }); _sat = R("Saturação", "mSat", -100, 0, (x, v) => x with { Saturacao = v }); _des = R("Desfoque", "mDes", 0, 0, (x, v) => x with { Desfoque = v });
            _inverte = Peca.Interruptor("Inverter", false, v => M.MudarMascara(null, x => x with { Inverter = v }), out var a); _dela.Children.Add(Montar.Com(a, 8)); _mostra = Peca.Interruptor("Mostrar a máscara", true, v => _editor.MostrarMascara = v, out var b); _dela.Children.Add(b);
        }
        void Nova(TipoDeMascara t)
        {
            if (Foto is not { } f) return; var nome = t switch { TipoDeMascara.Linear => "Linear", TipoDeMascara.Radial => "Radial", _ => "Pincel" }; int n = 1; while (f.Mascaras.Any(x => x.Nome == nome + " " + n)) n++; var k = new Mascara { Nome = nome + " " + n, Tipo = t, Exposicao = t == TipoDeMascara.Pincel ? 25 : 0, A = t == TipoDeMascara.Linear ? new(0.5, 0.2) : new(0.5, 0.5), B = t == TipoDeMascara.Linear ? new(0.5, 0.6) : new(0.25, 0.25) };
            if (t == TipoDeMascara.Radial && M.Fotos.De(f.Imagem) is { } i) { double l = Math.Min(i.W, i.H) * 0.3; k = k with { B = new(l / i.W, l / i.H) }; } _editor.PincelApaga = false; _editor.MostrarMascara = true; M.Mudar(null, x => x with { Mascaras = x.Mascaras.Mais(k) }); M.EscolherMascara(k.Id);
        }
        protected override void Mostrar()
        {
            Ligado(Foto != null); _lista.Children.Clear(); int n = 0;
            if (Foto is { } f) foreach (var k in f.Mascaras)
            {
                FrameworkElement i = k.Tipo == TipoDeMascara.Linear ? Desenhos.Linear() : k.Tipo == TipoDeMascara.Radial ? Desenhos.Radial() : Kit.Glifo("\uE771", 13); i.Margin = new Thickness(0, 0, 8, 0); var g = Kit.Colunas("Auto", "*", "Auto"); g.Children.Add(i); g.Children.Add(Kit.Em(Kit.Meio(k.Nome), 1)); g.Children.Add(Kit.Em(Montar.Icone(Icone.Lixeira, "Excluir", () => M.Mudar(null, x => x with { Mascaras = Serie.De(x.Mascaras.Where(y => y.Id != k.Id)) }), 24), 2));
                var l = Kit.Estilo(new ContentControl { Content = g, Height = 34, Padding = new Thickness(10, 0, 4, 0), Margin = new Thickness(0, n++ == 0 ? 8 : 4, 0, 0), Tag = k.Id == M.MascaraId ? "on" : null }, "LinhaDeCamada"); l.MouseLeftButtonUp += (_, e) => { if (e.Handled) return; e.Handled = true; M.EscolherMascara(M.MascaraId == k.Id ? null : k.Id); }; _lista.Children.Add(l);
            }
            var m = M.Mascara; _dela.Visibility = Peca.Se(m != null); if (m == null) return; _pincel.Visibility = Peca.Se(m.Tipo == TipoDeMascara.Pincel); Peca.Marcar(_jeito, _editor.PincelApaga); _tamanho.Por(_editor.Pincel * 100); _pena.Visibility = Peca.Se(m.Tipo != TipoDeMascara.Linear); _pena.Por(m.Pena); _exp.Por(m.Exposicao); _con.Por(m.Contraste); _tem.Por(m.Temperatura); _sat.Por(m.Saturacao); _des.Por(m.Desfoque); _inverte.IsChecked = m.Inverter; _mostra.IsChecked = _editor.MostrarMascara;
        }
    }
}
