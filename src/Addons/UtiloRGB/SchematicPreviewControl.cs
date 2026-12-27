using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// O desenho da peça escolhida, com as luzes que o OpenRGB informou acesas no efeito que está sendo montado. A animação sai da mesma conta e do
    /// mesmo relógio do motor: o que aparece aqui é o que vai para a peça.
    /// </summary>
    sealed class SchematicPreviewControl : Grid
    {
        readonly SchematicDrawing _d = new();
        readonly Canvas _caixas = new() { Width = SchematicDrawing.Largo, Height = SchematicDrawing.Alto };
        readonly TextBlock _vazio;

        /// <summary>Clicaram numa zona: a chave dela.</summary>
        public event Action<string> Escolheu;
        /// <summary>Quantos LEDs a fita de uma saída tem.</summary>
        public event Action<Pedaco, int> MudouFita;
        /// <summary>Pediram o exemplo animado do número de LEDs.</summary>
        public event Action VerExemplo;

        public SchematicPreviewControl()
        {
            var dentro = new Grid { Width = SchematicDrawing.Largo, Height = SchematicDrawing.Alto, Children = { _d, _caixas } };
            RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Children.Add(new Viewbox { Stretch = Stretch.Uniform, MaxWidth = SchematicDrawing.Largo * 1.5, Child = dentro });
            _vazio = Peca.Fraco(); _vazio.HorizontalAlignment = HorizontalAlignment.Center; _vazio.Margin = new Thickness(0, 10, 0, 0); SetRow(_vazio, 1); _vazio.TextAlignment = TextAlignment.Center; _vazio.FontSize = 12;
            Children.Add(_vazio);
            _d.Escolheu += c => Escolheu?.Invoke(c);
            IsVisibleChanged += (_, __) => { if (IsVisible) Compasso.Entrar(_d.Quadro); else Compasso.Sair(_d.Quadro); };
        }

        /// <param name="sub">A zona escolhida, com o contorno azul. Nulo: a parte toda.</param>
        public void Mostrar(PcMap pc, Cena cena, string parte, string sub, string recado)
        {
            _d.Mostrar(pc, cena, parte, sub);
            _vazio.Text = recado; _vazio.Visibility = Peca.Se(recado != null);
            Caixas();
        }

        /// <summary>Mudou só a luz: o desenho fica, a conta é refeita.</summary>
        public void Luz(PcMap pc, Cena cena) => _d.Luz(pc, cena);
        public void Repintar() => _d.InvalidateVisual();

        /// <summary>A caixa com o número de LEDs, na ponta de cada saída de 5 V.</summary>
        void Caixas()
        {
            _caixas.Children.Clear();
            foreach (var (p, r) in _d.Saidas)
            {
                if (!p.Zona.Ajustavel) continue;
                var t = Kit.Estilo(new TextBox { Text = p.Zona.Leds.ToString(), Width = 52, Height = 26, MaxLength = 4, FontSize = 12, TextAlignment = TextAlignment.Center, Padding = new Thickness(4, 2, 4, 3) }, "FieldBox");
                t.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
                void Valer(bool confirmou = false)
                {
                    int n = Math.Clamp(int.TryParse(t.Text, out int v) ? v : p.Zona.Leds, p.Zona.Min, Math.Min(p.Zona.Max, 1024)); t.Text = n.ToString();
                    // o Enter vale também para o número que já estava lá: a pessoa conferiu
                    if (confirmou || n != p.Zona.Leds) MudouFita?.Invoke(p, n);
                }
                t.LostKeyboardFocus += (_, __) => Valer();
                t.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Valer(true); t.SelectAll(); } else if (e.Key == Key.Escape) { e.Handled = true; t.Text = p.Zona.Leds.ToString(); Keyboard.ClearFocus(); } };
                t.GotKeyboardFocus += (_, __) => t.Dispatcher.BeginInvoke(t.SelectAll);
                LedCountHelp.Ligar(t, () => VerExemplo?.Invoke());
                Canvas.SetLeft(t, r.Right - 62); Canvas.SetTop(t, r.Top + (r.Height - 26) / 2);
                _caixas.Children.Add(t);
            }
        }
    }

    /// <summary>Os desenhos em si: traços simples, sem foto de produto. Cada luz é um pincel que muda de cor sem redesenhar nada.</summary>
    sealed class SchematicDrawing : FrameworkElement
    {
        public const double Largo = 520, Alto = 280;
        const int Mostra = 36;      // LEDs desenhados por fita: uma de 300 não cabe um a um

        sealed class Aceso { public SolidColorBrush Miolo; public GradientStop Halo; public int Led; }
        sealed class Grupo { public Pedaco Pedaco; public readonly List<Aceso> Luzes = []; public uint[] Cores = [], Rascunho = []; public Ponto[] Onde; public Tocador T; }

        readonly List<Grupo> _grupos = [];
        readonly List<(Rect Onde, string Chave)> _alvos = [];
        PcMap _pc = PcMap.Vazio; Cena _cena = new(); string _parte, _sub, _sob;

        public List<(Pedaco Pedaco, Rect Onde)> Saidas { get; } = [];
        public event Action<string> Escolheu;

        public SchematicDrawing()
        {
            Width = Largo; Height = Alto; SnapsToDevicePixels = true;
            MouseMove += (_, e) => Sob(Alvo(e.GetPosition(this)));
            MouseLeave += (_, __) => Sob(null);
            MouseLeftButtonUp += (_, e) => { if (Alvo(e.GetPosition(this)) is { } c) { e.Handled = true; Escolheu?.Invoke(c); } };
        }

        string Alvo(Point p) => _cena.Sincronizar ? null : _alvos.FirstOrDefault(a => a.Onde.Contains(p)).Chave;
        void Sob(string c) { if (_sob == c) return; _sob = c; Cursor = c == null ? null : Cursors.Hand; InvalidateVisual(); }

        public void Mostrar(PcMap pc, Cena cena, string parte, string sub)
        {
            _pc = pc; _cena = cena; _parte = parte; _sub = sub; _sob = null; Saidas.Clear();
            var linhas = parte is Parte.Saidas or Parte.Outros ? pc.De(parte).ToList() : [];
            if (linhas.Count > 0)
            {
                double h = Math.Min(48, (Alto - (linhas.Count - 1) * 8) / linhas.Count), y = (Alto - linhas.Count * h - (linhas.Count - 1) * 8) / 2;
                foreach (var p in linhas) { Saidas.Add((p, new Rect(0, y, Largo, h))); y += h + 8; }
            }
            InvalidateVisual();
        }

        public void Luz(PcMap pc, Cena cena)
        {
            _pc = pc; _cena = cena;
            var onde = RgbEffectEngine.Lugares(pc, cena); var tocadores = new Dictionary<Luz, Tocador>(ReferenceEqualityComparer.Instance);
            foreach (var g in _grupos)
            {
                var l = pc.Luz(cena, g.Pedaco);
                if (!tocadores.TryGetValue(l, out var t)) tocadores[l] = t = Tocador.De(l);
                g.T = t; g.Onde = onde.TryGetValue(g.Pedaco, out var o) ? o : g.Pedaco.Leds;
                if (g.Cores.Length != g.Onde.Length) { g.Cores = new uint[g.Onde.Length]; g.Rascunho = new uint[g.Onde.Length]; }
            }
            Quadro();
        }

        public void Quadro()
        {
            double ms = RgbEffectEngine.Agora;
            foreach (var g in _grupos)
            {
                if (g.T == null || g.Onde.Length == 0) continue;
                g.T.Pintar(g.Onde, g.Cores, g.Rascunho, ms);
                foreach (var a in g.Luzes)
                {
                    var (cor, forca) = NaTela(g.Cores[a.Led], g.T.Brilho);
                    if (a.Miolo.Color != cor) a.Miolo.Color = cor;
                    if (a.Halo != null) a.Halo.Color = Color.FromArgb((byte)(0xB0 * forca), cor.R, cor.G, cor.B);
                }
            }
        }

        // apagada, a luz continua visível no desenho como um ponto cinza
        static (Color, double) NaTela(uint c, double brilho)
        {
            double r = (c & 0xFF) * brilho, g = (c >> 8 & 0xFF) * brilho, b = (c >> 16 & 0xFF) * brilho, forca = Math.Max(r, Math.Max(g, b)) / 255;
            var nada = Cores.Claro ? Color.FromRgb(0xC4, 0xC4, 0xC4) : Color.FromRgb(0x46, 0x46, 0x46);
            // a tela mostra a cor cheia, e a força dela na mistura com o apagado
            double k = Math.Min(1, forca * 1.35), m = forca > 0 ? 1 / forca : 0;
            byte M(double v, byte n) => (byte)Math.Clamp(n + (Math.Min(255, v * m) - n) * k, 0, 255);
            return (Color.FromRgb(M(r, nada.R), M(g, nada.G), M(b, nada.B)), k);
        }

        // ---------------- desenho ----------------

        DrawingContext _d;
        Pen _traco, _fino, _azul, _tracejado, _destaque; Brush _peca, _chapa, _fundo, _texto, _fraco;

        void Tintas()
        {
            Pen Risco(Color c, double e) { var p = new Pen(Tokens.Pincel(c), e); p.Freeze(); return p; }
            Brush P(byte a) => Tokens.Pincel(Cores.Claro ? Color.FromArgb((byte)(a * 0.8), 0, 0, 0) : Color.FromArgb(a, 255, 255, 255));
            _traco = new Pen(P(0x38), 1.2); _fino = new Pen(P(0x20), 1); _destaque = new Pen(P(0x60), 1.2); _tracejado = new Pen(P(0x50), 1.2) { DashStyle = new DashStyle([4, 3], 0) };
            _azul = Risco(Bordas.Cor(Bordas.Escolhida), 1.5);
            _fundo = P(0x08); _chapa = P(0x10); _peca = P(0x18);
            _texto = Tokens.Pincel(Cores.Da(Tokens.Texto)); _fraco = Tokens.Pincel(Cores.Da(Tokens.TextoFraco));
        }

        protected override void OnRender(DrawingContext d)
        {
            _d = d; _grupos.Clear(); _alvos.Clear(); Tintas();
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Largo, Alto));
            switch (_parte)
            {
                case Parte.Ram: Memorias(); break;
                case Parte.Saidas or Parte.Outros: Fitas(); break;
                case Parte.Video: Video(); break;
                default: Placa(); break;
            }
            _d = null;
            Luz(_pc, _cena);
        }

        void Caixa(double x, double y, double w, double h, Brush f, Pen p, double raio = 5) => _d.DrawRoundedRectangle(f, p, new Rect(x, y, w, h), raio, raio);

        void Escrever(string t, double x, double y, double tam = 11, bool forte = false, bool centro = false, double max = 400, bool fim = false)
        {
            var f = new FormattedText(t, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, forte ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), tam, forte ? _texto : _fraco, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = max, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            _d.DrawText(f, new Point(centro ? x - f.Width / 2 : fim ? x - f.Width : x, y - f.Height / 2));
        }

        Pen Contorno(string chave) => _cena.Sincronizar ? _traco : _sub == chave ? _azul : _sob == chave ? _destaque : _traco;
        void Alvo(Rect r, string chave) => _alvos.Add((r, chave));

        Grupo Do(Pedaco p) { var g = _grupos.FirstOrDefault(x => x.Pedaco == p); if (g == null) _grupos.Add(g = new Grupo { Pedaco = p }); return g; }

        /// <summary>Uma luz: o halo por baixo e o miolo por cima.</summary>
        void Acender(Pedaco p, int led, Rect r, double halo, double raio = 2)
        {
            if (led >= p.Leds.Length) return;
            var a = new Aceso { Led = led, Miolo = new SolidColorBrush(Colors.Gray) };
            if (halo > 0)
            {
                a.Halo = new GradientStop(Colors.Transparent, 0);
                var h = new RadialGradientBrush(new GradientStopCollection { a.Halo, new GradientStop(Colors.Transparent, 1) });
                _d.DrawEllipse(h, null, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2 + halo, r.Height / 2 + halo);
            }
            _d.DrawRoundedRectangle(a.Miolo, null, r, raio, raio);
            Do(p).Luzes.Add(a);
        }

        /// <summary>Os LEDs de uma zona num traço, do começo ao fim; em fitas compridas, uma amostra deles.</summary>
        void Fileira(Pedaco p, Rect r, double halo, double raio = 2, bool empe = false)
        {
            int n = Math.Min(Mostra, p.Leds.Length); if (n == 0) return;
            double tam = (empe ? r.Height : r.Width) / n, vao = n > 1 ? Math.Min(2, tam * 0.2) : 0;
            for (int i = 0; i < n; i++)
            {
                int led = n == 1 ? 0 : (int)Math.Round(i * (p.Leds.Length - 1.0) / (n - 1));
                Acender(p, led, empe ? new Rect(r.X, r.Bottom - (i + 1) * tam + vao / 2, r.Width, tam - vao) : new Rect(r.X + i * tam + vao / 2, r.Y, tam - vao, r.Height), halo, raio);
            }
        }

        // ---- placa-mãe ----

        void Placa()
        {
            const double x = 118, y = 4, w = 284, h = 272;
            Caixa(x, y, w, h, _fundo, _traco, 8);
            // saídas de trás e dissipadores em volta do processador
            Caixa(x + 8, y + 20, 26, 92, _chapa, _fino); for (int i = 0; i < 4; i++) Caixa(x + 12, y + 26 + i * 21, 18, 14, _peca, null, 2);
            Caixa(x + 42, y + 18, 18, 86, _peca, _fino); Caixa(x + 66, y + 10, 84, 14, _peca, _fino); for (int i = 0; i < 6; i++) _d.DrawLine(_fino, new Point(x + 45, y + 27 + i * 13), new Point(x + 57, y + 27 + i * 13));
            Caixa(x + 74, y + 34, 66, 66, _chapa, _traco); Caixa(x + 86, y + 46, 42, 42, _peca, _fino, 3); Escrever("CPU", x + 107, y + 67, 10, centro: true);
            // memórias
            var ram = _pc.De(Parte.Ram).ToList();
            for (int i = 0; i < 4; i++)
            {
                double mx = x + 168 + i * 17;
                // com duas, elas ficam no 2º e no 4º encaixe
                int qual = ram.Count <= 2 ? i == 1 ? 0 : i == 3 ? 1 : -1 : i;
                bool tem = qual >= 0 && qual < ram.Count;
                Caixa(mx, y + 16, 9, 96, tem ? _peca : null, _fino, 2);
                if (tem) Fileira(ram[qual], new Rect(mx + 2, y + 19, 5, 90), 7, 1.5, empe: true);
            }
            // encaixes de baixo, chipset e SSD
            Caixa(x + 38, y + 136, 170, 10, _peca, _fino, 3); Caixa(x + 38, y + 200, 170, 10, _chapa, _fino, 3); Caixa(x + 38, y + 226, 60, 8, _chapa, _fino, 3);
            Caixa(x + 60, y + 162, 104, 20, _chapa, _fino); Escrever("M.2", x + 112, y + 172, 9, centro: true);
            Caixa(x + 214, y + 168, 52, 52, _peca, _traco, 6); Escrever("Chipset", x + 240, y + 194, 9, centro: true);

            // as luzes soldadas na placa, no lugar que o nome delas diz
            int resto = 0;
            foreach (var p in _pc.Pedacos.Where(p => p.Grupo == Parte.Placa))
            {
                string n = p.Nome.ToUpperInvariant();
                var r = n.Contains("CHIP") || n.Contains("PCH") || n.Contains("SOUTH") ? new Rect(x + 218, y + 212, 44, 4)
                    : n.Contains("LOGO") ? new Rect(x + 226, y + 178, 28, 5)
                    : n.Contains("VRM") || n.Contains("CPU") || n.Contains("HEAT") ? new Rect(x + 69, y + 15, 78, 4)
                    : n.Contains("IO") || n.Contains("COVER") || n.Contains("SHROUD") || n.Contains("BACK") ? new Rect(x + 34, y + 22, 4, 88)
                    : n.Contains("PCI") ? new Rect(x + 40, y + 139, 166, 4)
                    : new Rect(x + 40 + resto % 2 * 110, y + 250 - resto++ / 2 * 10, 100, 4);
                Fileira(p, r, 10, 2, empe: r.Height > r.Width); Alvo(Rect.Inflate(r, 8, 8), p.Chave);
            }

            // as saídas, com o nome para fora da placa e um fio até o conector
            var saidas = _pc.De(Parte.Saidas).ToList();
            if (_pc.PlacaMae == null) return;
            for (int i = 0; i < saidas.Count; i++)
            {
                var p = saidas[i]; bool esq = i % 2 == 0; int k = i / 2;
                double cy = p.Zona.Nome.Contains("CPU", StringComparison.OrdinalIgnoreCase) ? y + 8 : esq ? y + 158 + k * 34 : y + 126 + k * 62;
                double cx = esq ? x + 10 : x + w - 24;
                if (p.Zona.Nome.Contains("CPU", StringComparison.OrdinalIgnoreCase)) { cx = x + w - 24; esq = false; }
                var r = new Rect(cx, cy, 14, 14);
                Caixa(r.X, r.Y, r.Width, r.Height, _peca, Contorno(p.Chave), 3);
                if (p.Leds.Length > 0) Acender(p, 0, new Rect(r.X + 4, r.Y + 4, 6, 6), 10, 3); else _d.DrawEllipse(null, _tracejado, new Point(r.X + 7, r.Y + 7), 2.5, 2.5);
                double tx = esq ? x - 10 : x + w + 10;
                _d.DrawLine(_fino, new Point(esq ? r.X : r.Right, r.Y + 7), new Point(tx, r.Y + 7));
                Escrever(p.Nome, esq ? tx - 6 : tx + 6, r.Y + 7, 11, forte: true, max: 96, fim: esq);
                Alvo(new Rect(esq ? 0 : r.X, r.Y - 4, esq ? r.Right : Largo - r.X, 22), p.Chave);
            }
        }

        // ---- memória: cada módulo de lado, com a barra de luz em cima ----

        void Memorias()
        {
            var la = _pc.De(Parte.Ram).ToList(); int n = Math.Max(la.Count, 1), colunas = n > 4 ? 2 : 1, linhas = (n + colunas - 1) / colunas;
            double h = Math.Min(104, (Alto - (linhas - 1) * 14) / linhas), w = colunas == 1 ? Math.Min(420, h * 4.6) : 250, vao = 14, alto = linhas * h + (linhas - 1) * vao;
            for (int i = 0; i < n; i++)
            {
                double x = (Largo - colunas * w - (colunas - 1) * 20) / 2 + i % colunas * (w + 20), y = (Alto - alto) / 2 + i / colunas * (h + vao);
                var p = i < la.Count ? la[i] : null; double luz = Math.Max(8, h * 0.17);
                Caixa(x, y + luz / 2, w, h - luz / 2 - 9, _fundo, p == null ? _tracejado : Contorno(p.Chave), 6);
                // dissipador, contatos e a barra de luz
                Caixa(x + 12, y + luz + 10, w - 24, h - luz - 32, _chapa, _fino, 4);
                for (int k = 0; k < 4; k++) { double fx = x + w * (0.18 + k * 0.2); _d.DrawLine(_fino, new Point(fx, y + h - 28), new Point(fx + h * 0.4, y + luz + 16)); }
                for (double k = x + 14; k < x + w - 16; k += 7) if (Math.Abs(k - x - w * 0.55) > 8) _d.DrawRectangle(_peca, null, new Rect(k, y + h - 9, 4, 7));
                if (p == null) continue;
                Fileira(p, new Rect(x + 6, y, w - 12, luz), 16, 3);
                Escrever(p.Nome, x + 24, y + luz + 10 + (h - luz - 32) / 2, 12, forte: true); Escrever(p.Leds.Length + " LEDs", x + w - 74, y + luz + 10 + (h - luz - 32) / 2, 11);
                Alvo(new Rect(x, y, w, h), p.Chave);
            }
        }

        // ---- saídas: o conector, o nome e a fita ligada nele ----

        void Fitas()
        {
            if (Saidas.Count == 0) { Caixa(60, Alto / 2 - 24, 400, 48, null, _tracejado, 8); return; }
            foreach (var (p, r) in Saidas)
            {
                bool saida = p.Grupo == Parte.Saidas;
                _d.DrawRoundedRectangle(_fundo, Contorno(p.Chave), new Rect(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 8, 8);
                double cy = r.Y + r.Height / 2;
                if (saida)
                {
                    // 12 V tem quatro pinos em linha; 5 V tem um pino a menos no meio
                    Caixa(12, cy - 6, 40, 12, _peca, _fino, 3);
                    for (int i = 0; i < 4; i++) if (!p.Argb || i != 2) _d.DrawEllipse(_fraco, null, new Point(18 + i * 9.3, cy), 1.8, 1.8);
                }
                Escrever(p.Nome, saida ? 62 : 14, cy - 7, 11.5, forte: true, max: saida ? 74 : 120); Escrever(saida ? p.Argb ? "5 V ARGB" : "12 V RGB" : p.Leds.Length + " LEDs", saida ? 62 : 14, cy + 8, 10);
                double x0 = 142, x1 = r.Right - (p.Zona.Ajustavel ? 72 : 14);
                if (p.Leds.Length == 0) { Caixa(x0, cy - 10, x1 - x0, 20, null, _tracejado, 6); if (p.Zona.Ajustavel) Escrever("Escreva quantos LEDs a fita tem", (x0 + x1) / 2, cy, 10.5, centro: true); }
                else if (p.Leds.Length == 1)
                {
                    // a fita de 12 V acende inteira numa cor só
                    for (int i = 0; i < 12; i++) { double l = (x1 - x0) / 12; Acender(p, 0, new Rect(x0 + i * l + 2, cy - 5, l - 4, 10), 7, 3); }
                }
                else Fileira(p, new Rect(x0, cy - 5, x1 - x0, 10), 9, 3);
                Alvo(r, p.Chave);
            }
        }

        // ---- placa de vídeo ----

        void Video()
        {
            const double x = 50, y = 62, w = 420, h = 150;
            var la = _pc.De(Parte.Video).ToList();
            Caixa(x - 12, y - 8, 8, h + 34, _peca, _fino, 2);
            Caixa(x, y, w, h, _fundo, la.Count == 0 ? _tracejado : _traco, 10); Caixa(x + 60, y + h, 150, 9, _peca, _fino, 2);
            for (int i = 0; i < 3; i++)
            {
                var c = new Point(x + 76 + i * 134, y + h / 2 + 6);
                _d.DrawEllipse(_chapa, _traco, c, 54, 54); _d.DrawEllipse(_peca, _fino, c, 15, 15);
                for (int k = 0; k < 9; k++) { double a = k * Math.PI * 2 / 9; _d.DrawLine(_fino, new Point(c.X + 16 * Math.Cos(a), c.Y + 16 * Math.Sin(a)), new Point(c.X + 50 * Math.Cos(a + 0.5), c.Y + 50 * Math.Sin(a + 0.5))); }
            }
            for (int i = 0; i < la.Count; i++)
            {
                var r = new Rect(x + 16, y + 6 - i * 16 + (la.Count - 1) * 4, w - 32, 7);
                Fileira(la[i], r, 14, 3); Alvo(Rect.Inflate(r, 6, 5), la[i].Chave);
            }
        }
    }
}
