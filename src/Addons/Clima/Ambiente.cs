using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Clima
{
    // =========================================================== Folhas (imagens)

    /// <summary>
    /// As folhas: seis contornos botânicos lisos (amêndoa, lanceolada, oval larga, gota, curvada e arredondada),
    /// cada um feito de duas curvas de Bézier cúbicas, com ponta afinada, cabinho fino, nervura central e três pares
    /// de nervuras laterais bem suaves. Desenhadas em 96 px com suavização (sem serrilhado) e reduzidas na hora de
    /// desenhar. Quatro cores por paleta. Ponta para cima, cabo embaixo.
    /// </summary>
    static class FolhasImg
    {
        public const int Formas = 6, Cores = 4, Res = 96;
        static readonly Dictionary<string, BitmapSource[]> _cache = new();

        static readonly Dictionary<string, string[]> Paletas = new()
        {
            // dourado, laranja suave, carmim e um verde apagado
            ["outono"] = new[] { "#E3AE36", "#E07B34", "#A9302A", "#7F8C43" },
            ["verde"] = new[] { "#62A84A", "#3E8E41", "#8DC351", "#2E7A4B" },
            // marrom, ocre, castanho claro e um marrom escuro
            ["secas"] = new[] { "#8E6B44", "#C08F3E", "#B39A74", "#6B4F34" },
        };

        /// <summary>As três primeiras cores da paleta (para o ícone da opção).</summary>
        public static Color[] Amostra(string paleta)
        {
            var p = Paletas.TryGetValue(paleta ?? "", out var v) ? v : Paletas["outono"];
            return new[] { Hex(p[0]), Hex(p[1]), Hex(p[2]) };
        }

        static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);
        static Color Mix(Color a, Color b, double t) => Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        static Brush Solid(Color c, byte a = 255) { var b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b; }

        // largura, curvatura (desvio da nervura), altura dos dois controles (forma da barriga)
        static readonly (double w, double bend, double y1, double y2)[] Contornos =
        {
            (0.60, 0, 26, 66),    // amêndoa
            (0.40, 3, 24, 64),    // lanceolada (fina)
            (0.86, 0, 20, 70),    // oval larga
            (0.70, 0, 38, 82),    // gota (mais cheia perto do cabo)
            (0.58, -7, 26, 66),   // curvada
            (0.78, 2, 16, 62),    // arredondada, ponta curta
        };

        static Geometry Nervura(double bend)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open()) { ctx.BeginFigure(new Point(48, 80), false, false); ctx.QuadraticBezierTo(new Point(48 + bend * 0.9, 44), new Point(48 + bend * 0.2, 14), true, true); }
            g.Freeze();
            return g;
        }

        /// <summary>[forma * Cores + cor].</summary>
        /// <summary>[forma * Cores + cor], em "res" px (32 para folhas pequenas, 64 para as grandes).</summary>
        public static BitmapSource[] De(string paleta, int res = 64)
        {
            if (!Paletas.ContainsKey(paleta ?? "")) paleta = "outono";
            string chave = paleta + "/" + res;
            if (_cache.TryGetValue(chave, out var s)) return s;
            var cores = Paletas[paleta];
            bool seca = paleta == "secas";
            s = new BitmapSource[Formas * Cores];
            for (int f = 0; f < Formas; f++)
            {
                var (wf, bend, y1, y2) = Contornos[f];
                var geo = Geometry.Parse(FormattableString.Invariant(
                    $"M48,7 C{48 - 40 * wf + bend},{y1} {48 - 38 * wf + bend},{y2} 48,80 C{48 + 38 * wf + bend},{y2} {48 + 40 * wf + bend},{y1} 48,7 Z"));
                geo.Freeze();
                var central = Nervura(bend);
                var laterais = new StreamGeometry();
                using (var ctx = laterais.Open())
                    for (int k = 0; k < 3; k++)
                    {
                        double y = 64 - k * 14, x = 48 + bend * 0.6 * (1 - Math.Abs(y - 44) / 40), span = 40 * wf * (0.78 - k * 0.12);
                        ctx.BeginFigure(new Point(x, y), false, false);
                        ctx.QuadraticBezierTo(new Point(x - span * 0.45, y - 5), new Point(x - span, y - 14), true, true);
                        ctx.BeginFigure(new Point(x, y), false, false);
                        ctx.QuadraticBezierTo(new Point(x + span * 0.45, y - 5), new Point(x + span, y - 14), true, true);
                    }
                laterais.Freeze();
                var caboG = new StreamGeometry();
                using (var ctx = caboG.Open()) { ctx.BeginFigure(new Point(48, 78), false, false); ctx.QuadraticBezierTo(new Point(48.5, 86), new Point(51, 92), true, true); }
                caboG.Freeze();
                for (int c = 0; c < Cores; c++)
                {
                    var cor = Hex(cores[c]);
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        var esc = new ScaleTransform(res / (double)Res, res / (double)Res); esc.Freeze();
                        dc.PushTransform(esc);
                        var cabo = new Pen(Solid(Mix(cor, Colors.Black, 0.45)), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; cabo.Freeze();
                        dc.DrawGeometry(null, cabo, caboG);
                        var g = new LinearGradientBrush { StartPoint = new Point(0.25, 0), EndPoint = new Point(0.75, 1) };
                        g.GradientStops.Add(new GradientStop(Mix(cor, Colors.White, 0.18), 0));
                        g.GradientStops.Add(new GradientStop(cor, 0.55));
                        g.GradientStops.Add(new GradientStop(Mix(cor, Colors.Black, seca ? 0.26 : 0.18), 1));
                        g.Freeze();
                        var borda = new Pen(Solid(Mix(cor, Colors.Black, 0.32), 200), 1.1); borda.Freeze();
                        dc.DrawGeometry(g, borda, geo);
                        var nerv = new Pen(Solid(Mix(cor, Colors.Black, 0.35), 140), 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; nerv.Freeze();
                        var fina = new Pen(Solid(Mix(cor, Colors.Black, 0.3), 70), 1.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; fina.Freeze();
                        dc.PushClip(geo);
                        dc.DrawGeometry(null, fina, laterais);
                        dc.Pop();
                        dc.DrawGeometry(null, nerv, central);
                        dc.Pop();
                    }
                    var rt = new RenderTargetBitmap(res, res, 96, 96, PixelFormats.Pbgra32);
                    rt.Render(dv);
                    rt.Freeze();
                    s[f * Cores + c] = rt;
                }
            }
            _cache[chave] = s;
            return s;
        }
    }

    // =========================================================== Folhas

    /// <summary>
    /// Folhas caindo: balanço de pêndulo (inclina para o lado em que está indo e cai mais rápido no meio do balanço),
    /// algumas rodopiando (giro e virada, mostrando o verso), em três planos de profundidade. Ao tocar a beira da
    /// barra, algumas ficam deitadas numa camada baixa; cheia, ela escorrega para trás da barra.
    /// </summary>
    sealed class Folhas : IEfeito
    {
        struct Folha { public float X, Y, Vy, Fase, Amp, Freq, Giro, VGiro, Flip, VFlip, Tam, Alpha; public byte Img, Cam; public bool Gira, Vivo, Dentro; }
        struct Deitada { public float X, Y, Ang, Sx, Tam; public byte Img; }

        Folha[] _f;
        Deitada[] _d;
        int _w, _h, _vivas, _nd, _proxima, _livre, _n0, _n1;
        double _s, _t, _spawnAcc, _queda, _vQueda;
        bool _caindo, _sujo;
        Random _rnd;
        BitmapSource[] _img, _img32, _imagens;
        string _chave;
        static readonly Dictionary<string, BitmapSource[]> _juntas = new();

        public Recorte Foco { get; set; } = new();
        public double Queda => _queda;
        public bool MonteSujo => _sujo;
        public int Quantos(int camada) => camada == 0 ? _n0 : _n1;

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            _img = FolhasImg.De(Settings.Current.FolhasPaleta, 64);
            _img32 = FolhasImg.De(Settings.Current.FolhasPaleta, 32);
            // as duas resoluções juntas (as grandes primeiro): um atlas só para todas as telas
            _chave = "folhas/" + Settings.Current.FolhasPaleta;
            if (!_juntas.TryGetValue(_chave, out _imagens))
            {
                _imagens = new BitmapSource[_img.Length + _img32.Length];
                _img.CopyTo(_imagens, 0); _img32.CopyTo(_imagens, _img.Length);
                _juntas[_chave] = _imagens;
            }
            _f = new Folha[Math.Clamp((int)(w / s * 0.3), 80, 700)];
            _d = new Deitada[Math.Max(20, (int)(w / s / 16 * 4))]; // cabe a altura máxima (80 px)
            int n = (int)(Taxa() * (h / s) / 40.0);
            for (int i = 0; i < n; i++) Nova(rnd.NextDouble() * h * 0.9);
        }

        double Taxa() => _w / _s / 200.0 * 0.3 * Config.Fator(Settings.Current.FolhasQtd, 1);

        void Nova(double y)
        {
            if (_vivas >= _f.Length) return;
            for (int n = 0; n < _f.Length; n++)
            {
                int i = _livre; if (++_livre >= _f.Length) _livre = 0;
                if (_f[i].Vivo) continue;
                double plano = _rnd.NextDouble();
                int p = plano < 0.4 ? 0 : plano < 0.78 ? 1 : 2;
                _f[i] = new Folha
                {
                    X = (float)(_rnd.NextDouble() * _w), Y = (float)y,
                    Vy = (float)((26 + _rnd.NextDouble() * 20) * (0.72 + p * 0.22) * _s),
                    Tam = (float)((p switch { 0 => 13.0, 1 => 17.0, _ => 22.0 } + _rnd.NextDouble() * 5) * _s),
                    Alpha = p switch { 0 => 0.62f, 1 => 0.86f, _ => 1f },
                    Fase = (float)(_rnd.NextDouble() * Math.PI * 2), Amp = (float)((18 + _rnd.NextDouble() * 26) * _s),
                    Freq = (float)(0.22 + _rnd.NextDouble() * 0.22),
                    Giro = (float)(_rnd.NextDouble() * 360), VGiro = (float)((_rnd.NextDouble() < 0.5 ? -1 : 1) * (90 + _rnd.NextDouble() * 160)),
                    Flip = (float)(_rnd.NextDouble() * Math.PI * 2), VFlip = (float)(1 + _rnd.NextDouble() * 2.2),
                    Img = (byte)_rnd.Next(_img.Length), Gira = _rnd.NextDouble() < 0.35, Vivo = true, Cam = Foco.Nova,
                };
                _vivas++;
                return;
            }
        }

        public void Passo(double dt)
        {
            var c = Settings.Current;
            double vel = c.FolhasVelocidade;
            _t += dt * vel;
            _spawnAcc += dt * Taxa() * vel;
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Nova(-30 * _s); }

            var foco = Foco;
            int n0 = 0, n1 = 0;
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                double fase = _t * f.Freq * Math.PI * 2 + f.Fase;
                double sn = Math.Sin(fase);
                // pêndulo: anda de lado (derivada do seno) e cai mais rápido no meio do balanço
                f.X += (float)((Math.Cos(fase) * f.Amp * f.Freq * Math.PI * 2 * 0.5 + 6 * _s) * vel * dt);
                f.Y += (float)(f.Vy * (0.55 + 0.75 * (1 - sn * sn)) * vel * dt);
                if (f.Gira) { f.Giro += (float)(f.VGiro * vel * dt); f.Flip += (float)(f.VFlip * vel * dt); }
                if (f.X < -f.Tam) f.X += _w + 2 * f.Tam; else if (f.X > _w + f.Tam) f.X -= _w + 2 * f.Tam;

                if (!_caindo && c.FolhasAcumular && f.Y >= _h - f.Tam * 0.3) { f.Vivo = false; _vivas--; Deitar(f); continue; }
                if (f.Y > _h + f.Tam) { f.Vivo = false; _vivas--; continue; }
                f.Cam = foco.Atravessa(f.X, f.Y, ref f.Dentro, f.Cam);
                if (f.Cam == 0) n0++; else n1++;
            }
            _n0 = n0; _n1 = n1;

            if (!c.FolhasAcumular && _nd > 0 && !_caindo) Resetar();

            if (_caindo)
            {
                _vQueda += 50 * _s * dt;
                _queda += _vQueda * dt;
                if (_queda > 40 * _s)
                {
                    _nd = 0; _proxima = 0;
                    _caindo = false; _queda = 0; _vQueda = 0; _sujo = true;
                }
            }
        }

        /// <summary>Quantas folhas cabem deitadas com a altura escolhida (20 px = uma camada baixa).</summary>
        int Capacidade() => Math.Clamp((int)(_w / _s / 16 * (Settings.Current.FolhasAltura / 20.0)), 10, _d.Length);

        void Deitar(in Folha f)
        {
            int cap = Capacidade();
            // deitada: quase na horizontal, encurtada (vista de lado); quanto mais cheio, mais alto o monte pode ir
            double alto = Settings.Current.FolhasAltura * _s * Math.Min(1, (_nd + 1) / (double)cap);
            var d = new Deitada
            {
                X = Math.Clamp(f.X, 0, _w), Y = (float)(_h - f.Tam * (0.12 + _rnd.NextDouble() * 0.2) - _rnd.NextDouble() * Math.Max(2 * _s, alto - f.Tam * 0.3)),
                Ang = (float)((_rnd.NextDouble() < 0.5 ? 90 : -90) + (_rnd.NextDouble() - 0.5) * 50),
                Sx = (float)(0.55 + _rnd.NextDouble() * 0.35), Tam = f.Tam, Img = f.Img,
            };
            if (_nd < cap) _d[_nd++] = d;
            else if (Settings.Current.FolhasEsvaziar) { Resetar(); return; }
            else { _nd = Math.Min(_nd, cap); _d[_proxima % _nd] = d; _proxima = (_proxima + 1) % _nd; } // cheia: a mais antiga dá lugar
            _sujo = true;
        }

        public void Resetar()
        {
            if (_caindo || _nd == 0) return;
            _caindo = true; _queda = 0; _vQueda = 10 * _s;
        }

        public bool TemMonte => _nd > 0;

        public void DesenharMonte(Pintor p, bool refazer)
        {
            _sujo = false;
            float k = Config.Escala(Settings.Current.FolhasTamanho);
            var l = p.Monte;
            l.Limpar();
            for (int i = 0; i < _nd; i++)
            {
                ref var d = ref _d[i];
                PorFolha(l, d.Img, d.X, d.Y, d.Tam * k, d.Ang, d.Sx, 1);
            }
            p.Sprites(l, true);
        }

        public void SoltarGpu() { }

        public BitmapSource[] Imagens(out string chave) { chave = _chave; return _imagens; }

        public void Desenhar(Lote lote, int camada)
        {
            float k = Config.Escala(Settings.Current.FolhasTamanho);
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo || f.Cam != camada) continue;
                double sn = Math.Sin(_t * f.Freq * Math.PI * 2 + f.Fase);
                double ang = f.Gira ? f.Giro : 32 * sn + f.Giro * 0.08;
                double sx = f.Gira ? Math.Cos(f.Flip) : 0.82 + 0.18 * Math.Cos(f.Flip + sn);
                PorFolha(lote, f.Img, f.X, f.Y, f.Tam * k, (float)ang, (float)sx, f.Alpha);
            }
        }

        /// <summary>Uma folha girada e "virada" (escala no eixo X), centrada em (x, y): tudo na matriz do sprite.</summary>
        void PorFolha(Lote l, int img, float x, float y, float tam, float ang, float sx, float alpha)
        {
            tam = Math.Max(tam, (float)_s);
            if (Math.Abs(sx) < 0.12f) sx = sx < 0 ? -0.12f : 0.12f;
            float m = tam * 0.5f;
            // folha grande: a imagem de 64 px; pequena: a de 32 (as duas no mesmo atlas)
            l.Tr((tam > 30 ? 0 : _img.Length) + img, -m, -m, m, m, Lote.Matriz(sx, ang, x, y), alpha);
        }

        /// <summary>Uma folha girada e "virada" (escala no eixo X), centrada em (x, y).</summary>
        internal static void DesenharFolha(DrawingContext dc, ImageSource img, double x, double y, double tam, double ang, double sx, double alpha)
        {
            if (Math.Abs(sx) < 0.12) sx = sx < 0 ? -0.12 : 0.12;
            var m = Matrix.Identity;
            m.Scale(sx, 1);
            m.Rotate(ang);
            m.Translate(x, y);
            var t = new MatrixTransform(m); t.Freeze();
            dc.PushTransform(t);
            if (alpha < 1) dc.PushOpacity(alpha);
            dc.DrawImage(img, new Rect(-tam * 0.5, -tam * 0.5, tam, tam));
            if (alpha < 1) dc.Pop();
            dc.Pop();
        }
    }

    // =========================================================== Vaga-lumes

    /// <summary>
    /// Vaga-lumes: insetinhos de verdade, pequenos (corpo escuro alongado, cabeça, antenas, asinhas translúcidas
    /// batendo de leve), virados para onde estão voando, com a luz no fim do abdômen ("bundinha"), que gira junto
    /// com o corpo. Voo em curvas suaves (soma de senos). A luz respira devagar entre ~28% e 100% e nunca apaga.
    /// Maiores parecem mais perto, menores mais longe.
    /// </summary>
    sealed class Vagalumes : IEfeito
    {
        struct Luz { public float X, Y, Fx1, Fx2, Fy1, Fy2, Px1, Px2, Py1, Py2, Ax, Ay, Pulso, VPulso, Tam, Vida, Dur, Ang, Asa; public byte Cam; public bool Vivo, Dentro; }

        Luz[] _l;
        int _w, _h, _vivos, _n0, _n1;
        double _s, _t;
        Random _rnd;
        BitmapSource _glow, _glow32;
        BitmapSource[] _corpo, _imagens;
        string _chave;

        public Recorte Foco { get; set; } = new();
        public double Queda => 0;
        public bool MonteSujo => false;
        public bool TemMonte => false;
        public void DesenharMonte(Pintor p, bool refazer) { }
        public void SoltarGpu() { }
        public BitmapSource[] Imagens(out string chave) { chave = _chave; return _imagens; }
        public int Quantos(int camada) => camada == 0 ? _n0 : _n1;

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            var cor = Settings.Current.VagalumesCor;
            _glow = Brilho(cor, 64);
            _glow32 = Brilho(cor, 32);
            _corpo = Corpo(cor);
            _imagens = new[] { _glow, _glow32, _corpo[0], _corpo[1] };
            // a cor do Windows pode mudar entre uma montagem e outra: a chave leva a cor de verdade
            _chave = "vagalumes/" + CorDe(cor).ToString();
            _l = new Luz[Math.Clamp((int)(w / s / 200.0 * 3 * 2) + 4, 8, 300)];
            int n = Alvo();
            for (int i = 0; i < n; i++) Novo(true);
        }

        int Alvo() => Math.Min(_l.Length, Math.Max(1, (int)Math.Round(_w / _s / 200.0 * 3 * Config.Fator(Settings.Current.VagalumesQtd, 1))));

        void Novo(bool meio)
        {
            for (int i = 0; i < _l.Length; i++)
            {
                if (_l[i].Vivo) continue;
                double R(double a, double b) => a + _rnd.NextDouble() * (b - a);
                double dur = R(30, 70);
                _l[i] = new Luz
                {
                    X = (float)R(0, _w), Y = (float)(_h * (0.2 + 0.8 * Math.Sqrt(_rnd.NextDouble()))),
                    Fx1 = (float)R(0.15, 0.45), Fx2 = (float)R(0.5, 1.1), Fy1 = (float)R(0.12, 0.4), Fy2 = (float)R(0.45, 1.0),
                    Px1 = (float)R(0, 6.3), Px2 = (float)R(0, 6.3), Py1 = (float)R(0, 6.3), Py2 = (float)R(0, 6.3),
                    Ax = (float)(R(14, 26) * _s), Ay = (float)(R(8, 16) * _s),
                    Pulso = (float)R(0, 6.3), VPulso = (float)R(0.8, 1.5), Tam = (float)(R(6.5, 11) * _s), Asa = (float)R(0, 6.3),
                    Vida = meio ? (float)R(2, dur * 0.8) : 0, Dur = (float)dur, Vivo = true, Cam = Foco.Nova,
                };
                _vivos++;
                return;
            }
        }

        public void Passo(double dt)
        {
            var c = Settings.Current;
            double vel = c.VagalumesVelocidade;
            _t += dt * vel;
            int alvo = Alvo();
            if (_vivos < alvo) Novo(false);
            int sobra = _vivos - alvo;
            var foco = Foco;
            int n0 = 0, n1 = 0;
            for (int i = 0; i < _l.Length; i++)
            {
                ref var l = ref _l[i];
                if (!l.Vivo) continue;
                // quantidade diminuiu: os que sobram vão embora devagar
                if (sobra > 0 && l.Dur - l.Vida > 2f) { l.Dur = l.Vida + 2f; sobra--; }
                l.Vida += (float)dt;
                if (l.Vida >= l.Dur) { l.Vivo = false; _vivos--; continue; }
                double vx = l.Ax * (Math.Sin(_t * l.Fx1 + l.Px1) + 0.5 * Math.Sin(_t * l.Fx2 + l.Px2));
                double vy = l.Ay * (Math.Sin(_t * l.Fy1 + l.Py1) + 0.5 * Math.Sin(_t * l.Fy2 + l.Py2)) - 2 * _s;
                l.X += (float)(vx * vel * dt); l.Y += (float)(vy * vel * dt);
                // o corpo vira para a direção do voo, suave
                double alvoAng = Math.Atan2(vy, vx) * 180 / Math.PI, d = alvoAng - l.Ang;
                while (d > 180) d -= 360;
                while (d < -180) d += 360;
                l.Ang += (float)(d * Math.Min(1, dt * 4));
                l.Pulso += (float)(l.VPulso * vel * dt);
                l.Asa += (float)(38 * dt);
                if (l.X < -l.Tam * 3) l.X += _w + 6 * l.Tam; else if (l.X > _w + l.Tam * 3) l.X -= _w + 6 * l.Tam;
                if (l.Y < _h * 0.1) l.Y += (float)(10 * _s * dt); else if (l.Y > _h - l.Tam) l.Y = (float)(_h - l.Tam);
                l.Cam = foco.Atravessa(l.X, l.Y, ref l.Dentro, l.Cam);
                if (l.Cam == 0) n0++; else n1++;
            }
            _n0 = n0; _n1 = n1;
        }

        /// <summary>Intensidade da luz: respira devagar entre ~28% e 100%, sem nunca apagar.</summary>
        internal static double Pisca(double fase)
        {
            double s = 0.5 - 0.5 * Math.Cos(fase);
            return 0.28 + 0.72 * Math.Pow(s, 2.2);
        }

        public void Desenhar(Lote lote, int camada)
        {
            float k = Config.Escala(Settings.Current.VagalumesTamanho), min = (float)_s;
            for (int i = 0; i < _l.Length; i++)
            {
                ref var l = ref _l[i];
                if (!l.Vivo || l.Cam != camada) continue;
                float fade = Math.Min(1, Math.Min(l.Vida / 2f, (l.Dur - l.Vida) / 2f));
                if (fade <= 0.01f) continue;
                float tam = Math.Max(l.Tam * k, min), luz = (float)Pisca(l.Pulso);
                float rad = l.Ang * (MathF.PI / 180f);
                // a luz: redonda, centrada no fim do abdômen ("bundinha"), girando junto com o corpo
                float tx = l.X - MathF.Cos(rad) * tam * 0.25f, ty = l.Y - MathF.Sin(rad) * tam * 0.25f;
                float g = tam * (2.6f + 0.9f * luz);
                lote.Ret(g > 40 ? 0 : 1, tx - g / 2, ty - g / 2, g, g, Math.Clamp(luz * fade, 0, 1));
                // o corpo, virado para a direção do voo (asas em dois quadros)
                float b = tam * 1.25f * 0.5f;
                lote.Tr(Math.Sin(l.Asa) > 0 ? 2 : 3, -b, -b, b, b, Lote.Matriz(1, l.Ang, l.X, l.Y), fade);
            }
        }

        /// <summary>
        /// Um vaga-lume em (x, y): primeiro a luz (redonda, centrada no fim do abdômen), depois o corpo girado para a
        /// direção do voo. tam: comprimento do corpo.
        /// </summary>
        internal static void Inseto(DrawingContext dc, BitmapSource[] corpo, BitmapSource glow, double x, double y, double tam, double ang, double luz, int asa, double fade)
        {
            double rad = ang * Math.PI / 180;
            double tx = x - Math.Cos(rad) * tam * 0.25, ty = y - Math.Sin(rad) * tam * 0.25; // a "bundinha"
            double g = tam * (2.6 + 0.9 * luz);
            dc.PushOpacity(Math.Clamp(luz * fade, 0, 1));
            dc.DrawImage(glow, new Rect(tx - g / 2, ty - g / 2, g, g));
            dc.Pop();
            var m = Matrix.Identity;
            m.Rotate(ang);
            m.Translate(x, y);
            var t = new MatrixTransform(m); t.Freeze();
            dc.PushTransform(t);
            if (fade < 1) dc.PushOpacity(fade);
            double b = tam * 1.25;
            dc.DrawImage(corpo[asa], new Rect(-b / 2, -b / 2, b, b));
            if (fade < 1) dc.Pop();
            dc.Pop();
        }

        public void Resetar()
        {
            Array.Clear(_l); _vivos = 0;
            int n = Alvo();
            for (int i = 0; i < n; i++) Novo(true);
        }

        static readonly Dictionary<string, BitmapSource> _cache = new();
        static readonly Dictionary<string, BitmapSource[]> _corpos = new();

        /// <summary>A cor da luz: verde (padrão), dourado, a cor de destaque do Windows (clareada) ou azul gelo.</summary>
        internal static Color CorDe(string cor) => cor switch
        {
            "windows" => Clarear(Destaque(), 0.3),
            "gelo" => Color.FromRgb(0xA8, 0xE4, 0xFF),
            "dourado" => Color.FromRgb(0xFF, 0xD2, 0x4A),
            _ => Color.FromRgb(0xB4, 0xF2, 0x5A),
        };

        static Color Clarear(Color c, double t) => Color.FromRgb((byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));

        static Color Destaque()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
                if (k?.GetValue("AccentColor") is int v)
                {
                    uint u = unchecked((uint)v); // 0xAABBGGRR
                    return Color.FromRgb((byte)(u & 0xFF), (byte)((u >> 8) & 0xFF), (byte)((u >> 16) & 0xFF));
                }
            }
            catch (Exception ex) { Shell.Log("cor de destaque: " + ex.Message); }
            var g = SystemParameters.WindowGlassColor;
            return Color.FromRgb(g.R, g.G, g.B);
        }

        /// <summary>A luz: núcleo quase branco, halo largo e suave na cor escolhida (64 px, uma vez por cor).</summary>
        internal static BitmapSource Brilho(string cor, int n = 64)
        {
            cor ??= "verde";
            string chave = cor + "/" + n;
            if (cor != "windows" && _cache.TryGetValue(chave, out var b)) return b;
            var c = CorDe(cor);
            var px = new uint[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double dx = (x + 0.5) / n * 2 - 1, dy = (y + 0.5) / n * 2 - 1, r2 = dx * dx + dy * dy;
                    double halo = Math.Exp(-r2 / 0.1) * 0.5, core = Math.Exp(-r2 / 0.008) * 0.9;
                    double a = Math.Clamp(halo + core, 0, 1);
                    if (a < 0.004) continue;
                    double wt = core / Math.Max(1e-6, halo + core) * 0.6;  // o centro puxa para o branco
                    px[y * n + x] = Efeitos.Cor(c.R + (255 - c.R) * wt, c.G + (255 - c.G) * wt, c.B + (255 - c.B) * wt, a);
                }
            var img = Efeitos.Imagem(n, n, px);
            if (cor != "windows") _cache[chave] = img; // a do Windows é lida de novo (o usuário pode trocar a cor)
            return img;
        }

        /// <summary>
        /// O corpo (virado para a direita, 64 px): abdômen claro tingido da cor da luz, tórax e cabeça escuros, duas
        /// antenas finas e as asinhas translúcidas em dois quadros (abertas / juntas) para o bater de asas.
        /// </summary>
        internal static BitmapSource[] Corpo(string cor)
        {
            cor ??= "verde";
            if (cor != "windows" && _corpos.TryGetValue(cor, out var s)) return s;
            var c = CorDe(cor);
            s = new BitmapSource[2];
            var escuro = new SolidColorBrush(Color.FromRgb(0x24, 0x20, 0x1A)); escuro.Freeze();
            var asaB = new SolidColorBrush(Color.FromArgb(70, 220, 230, 240)); asaB.Freeze();
            var asaP = new Pen(new SolidColorBrush(Color.FromArgb(90, 235, 240, 250)), 0.8); asaP.Freeze();
            var barriga = new LinearGradientBrush(Color.FromRgb((byte)(c.R * 0.6 + 100), (byte)(c.G * 0.6 + 100), (byte)(c.B * 0.6 + 100)), Color.FromRgb(c.R, c.G, c.B), 0); barriga.Freeze();
            var antena = new Pen(escuro, 0.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; antena.Freeze();
            for (int f = 0; f < 2; f++)
            {
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    var esc = new ScaleTransform(0.5, 0.5); esc.Freeze();
                    dc.PushTransform(esc); // desenhado em 64, guardado em 32 (o corpo aparece com 8 a 14 px)
                    // asas (atrás do corpo), presas no tórax e abertas para trás: mais abertas no quadro 0
                    double abre = f == 0 ? 28 : 12;
                    foreach (int lado in new[] { -1, 1 })
                    {
                        var m = new RotateTransform(lado * abre, 32, 32); m.Freeze();
                        dc.PushTransform(m);
                        dc.DrawEllipse(asaB, asaP, new Point(22, 32), 11, 4);
                        dc.Pop();
                    }
                    dc.DrawEllipse(barriga, null, new Point(19, 32), 9, 4.6);       // abdômen (a luz)
                    dc.DrawEllipse(escuro, null, new Point(31, 32), 5.5, 4.2);      // tórax
                    dc.DrawEllipse(escuro, null, new Point(38.5, 32), 3.3, 3.0);    // cabeça
                    dc.DrawLine(antena, new Point(41, 30.6), new Point(47, 26.5));
                    dc.DrawLine(antena, new Point(41, 33.4), new Point(47, 37.5));
                    dc.Pop();
                }
                var rt = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
                rt.Render(dv);
                rt.Freeze();
                s[f] = rt;
            }
            if (cor != "windows") _corpos[cor] = s;
            return s;
        }
    }
}
