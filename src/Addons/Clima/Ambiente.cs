using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Clima
{
    // =========================================================== Folhas (imagens)

    /// <summary>
    /// As folhas: cinco formas (lanceolada, oval, assimétrica, de bordo e de carvalho) em quatro cores por paleta,
    /// desenhadas uma vez em 64 px com degradê, nervura central e nervuras laterais. Ponta para cima, cabo embaixo.
    /// </summary>
    static class FolhasImg
    {
        public const int Formas = 5, Cores = 4, Res = 64;
        static readonly Dictionary<string, BitmapSource[]> _cache = new();

        static readonly Dictionary<string, string[]> Paletas = new()
        {
            ["outono"] = new[] { "#E8702A", "#C8381E", "#F2B33D", "#B35A26" },
            ["verde"] = new[] { "#6BA539", "#3F8F3A", "#9CC44A", "#2F7A43" },
            ["secas"] = new[] { "#A7804F", "#8B6A43", "#C49A6C", "#6E5236" },
        };

        /// <summary>As três cores de amostra da paleta (para o ícone da opção).</summary>
        public static Color[] Amostra(string paleta)
        {
            var p = Paletas.TryGetValue(paleta, out var v) ? v : Paletas["outono"];
            return new[] { Hex(p[0]), Hex(p[1]), Hex(p[2]) };
        }

        static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);
        static Color Mix(Color a, Color b, double t) => Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        /// <summary>[forma * Cores + cor].</summary>
        public static BitmapSource[] De(string paleta)
        {
            if (!Paletas.ContainsKey(paleta ?? "")) paleta = "outono";
            if (_cache.TryGetValue(paleta, out var s)) return s;
            var cores = Paletas[paleta];
            bool seca = paleta == "secas";
            s = new BitmapSource[Formas * Cores];
            for (int f = 0; f < Formas; f++)
            {
                var geo = Forma(f);
                for (int c = 0; c < Cores; c++)
                {
                    var baseC = Hex(cores[c]);
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        var g = new LinearGradientBrush { StartPoint = new Point(0.2, 0), EndPoint = new Point(0.8, 1) };
                        g.GradientStops.Add(new GradientStop(Mix(baseC, Colors.White, 0.22), 0));
                        g.GradientStops.Add(new GradientStop(baseC, 0.5));
                        g.GradientStops.Add(new GradientStop(Mix(baseC, Colors.Black, seca ? 0.32 : 0.22), 1));
                        g.Freeze();
                        var borda = new Pen(new SolidColorBrush(Mix(baseC, Colors.Black, seca ? 0.45 : 0.3)), seca ? 1.4 : 1); borda.Freeze();
                        dc.DrawGeometry(g, borda, geo);
                        // nervuras: a central do cabo até perto da ponta, e algumas laterais bem suaves
                        var nerv = new Pen(new SolidColorBrush(Color.FromArgb(150, Mix(baseC, Colors.Black, 0.4).R, Mix(baseC, Colors.Black, 0.4).G, Mix(baseC, Colors.Black, 0.4).B)), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; nerv.Freeze();
                        var fina = new Pen(new SolidColorBrush(Color.FromArgb(70, 40, 25, 10)), 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; fina.Freeze();
                        dc.PushClip(geo);
                        for (int k = 0; k < 4; k++)
                        {
                            double y = 44 - k * 9;
                            dc.DrawLine(fina, new Point(32, y), new Point(32 - 13 + k * 1.5, y - 9));
                            dc.DrawLine(fina, new Point(32, y), new Point(32 + 13 - k * 1.5, y - 9));
                        }
                        dc.Pop();
                        dc.DrawLine(nerv, new Point(32, 62), new Point(32, 12));
                    }
                    var rt = new RenderTargetBitmap(Res, Res, 96, 96, PixelFormats.Pbgra32);
                    rt.Render(dv);
                    rt.Freeze();
                    s[f * Cores + c] = rt;
                }
            }
            _cache[paleta] = s;
            return s;
        }

        /// <summary>Contornos (64 x 64, ponta em cima).</summary>
        static Geometry Forma(int f)
        {
            Geometry g;
            switch (f)
            {
                case 0: g = Geometry.Parse("M32,4 C45,16 47,38 32,56 C17,38 19,16 32,4 Z"); break;                 // lanceolada
                case 1: g = Geometry.Parse("M32,7 C52,15 54,40 32,55 C10,40 12,15 32,7 Z"); break;                 // oval
                case 2: g = Geometry.Parse("M30,5 C49,17 50,41 33,55 C16,45 10,23 30,5 Z"); break;                 // assimétrica
                case 3: g = Polar(r => 0.5 + 0.5 * Math.Pow(Math.Abs(Math.Cos(2.5 * r)), 0.7), 25, 0.06, 9); break; // bordo
                default: g = Polar(r => 0.78 + 0.16 * Math.Cos(7 * r), 23, 0, 0, 0.72); break;                   // carvalho
            }
            g.Freeze();
            return g;
        }

        /// <summary>Contorno em volta do centro (32, 31): raio(ângulo), com serrilhado opcional e achatamento.</summary>
        static Geometry Polar(Func<double, double> raio, double escala, double serra, int dentes, double oval = 1)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                const int n = 160;
                for (int i = 0; i <= n; i++)
                {
                    double th = i * Math.PI * 2 / n;              // 0 = ponta (para cima)
                    double r = escala * raio(th) * (1 + serra * Math.Cos(dentes * 5 * th));
                    // a base (perto do cabo) um pouco recolhida
                    r *= 1 - 0.25 * Math.Pow(Math.Max(0, -Math.Cos(th)), 6);
                    var p = new Point(32 + r * Math.Sin(th) * oval, 31 - r * Math.Cos(th));
                    if (i == 0) ctx.BeginFigure(p, true, true); else ctx.LineTo(p, true, true);
                }
            }
            return geo;
        }
    }

    // =========================================================== Folhas

    /// <summary>
    /// Folhas caindo: balanço de pêndulo (inclina para o lado em que está indo e cai mais rápido no meio do balanço),
    /// algumas rodopiando (giro e virada, como uma folha mostrando o verso), em três planos de profundidade. Ao tocar
    /// a beira da barra, algumas ficam deitadas numa camada baixa; cheia, ela escorrega para trás da barra.
    /// </summary>
    sealed class Folhas : IEfeito
    {
        struct Folha { public float X, Y, Vy, Fase, Amp, Freq, Giro, VGiro, Flip, VFlip, Tam, Alpha; public byte Img; public bool Gira, Vivo; }
        struct Deitada { public float X, Y, Ang, Sx, Tam; public byte Img; }

        Folha[] _f;
        Deitada[] _d;
        int _w, _h, _vivas, _nd, _proxima, _livre;
        double _s, _t, _spawnAcc, _queda, _vQueda;
        bool _caindo, _sujo;
        Random _rnd;
        BitmapSource[] _img;

        public WriteableBitmap Chao => null;
        public double Queda => _queda;
        public bool MonteSujo => _sujo;
        public void AtualizarChao() { }

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            _img = FolhasImg.De(Settings.Current.FolhasPaleta);
            _f = new Folha[Math.Clamp((int)(w / s * 0.3), 80, 700)];
            _d = new Deitada[Math.Max(20, (int)(w / s / 16))];
            // começa já com folhas espalhadas pela tela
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
                bool gira = _rnd.NextDouble() < 0.35;
                _f[i] = new Folha
                {
                    X = (float)(_rnd.NextDouble() * _w), Y = (float)y,
                    Vy = (float)((26 + _rnd.NextDouble() * 20) * (0.72 + p * 0.22) * _s),
                    Tam = (float)((p switch { 0 => 12.0, 1 => 16.0, _ => 21.0 } + _rnd.NextDouble() * 5) * _s),
                    Alpha = p switch { 0 => 0.6f, 1 => 0.85f, _ => 1f },
                    Fase = (float)(_rnd.NextDouble() * Math.PI * 2), Amp = (float)((18 + _rnd.NextDouble() * 26) * _s),
                    Freq = (float)(0.22 + _rnd.NextDouble() * 0.22),
                    Giro = (float)(_rnd.NextDouble() * 360), VGiro = (float)((_rnd.NextDouble() < 0.5 ? -1 : 1) * (90 + _rnd.NextDouble() * 160)),
                    Flip = (float)(_rnd.NextDouble() * Math.PI * 2), VFlip = (float)(1 + _rnd.NextDouble() * 2.2),
                    Img = (byte)_rnd.Next(_img.Length), Gira = gira, Vivo = true,
                };
                _vivas++;
                return;
            }
        }

        public void Passo(double dt)
        {
            var c = Settings.Current;
            double vel = c.FolhasVelocidade;
            _t += dt;
            _spawnAcc += dt * Taxa() * vel;
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Nova(-30 * _s); }

            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                double fase = _t * f.Freq * Math.PI * 2 * vel + f.Fase;
                double sn = Math.Sin(fase);
                // pêndulo: anda de lado (derivada do seno) e cai mais rápido no meio do balanço
                f.X += (float)((Math.Cos(fase) * f.Amp * f.Freq * Math.PI * 2 * 0.5 + 6 * _s) * vel * dt);
                f.Y += (float)(f.Vy * (0.55 + 0.75 * (1 - sn * sn)) * vel * dt);
                if (f.Gira) { f.Giro += (float)(f.VGiro * vel * dt); f.Flip += (float)(f.VFlip * vel * dt); }
                if (f.X < -f.Tam) f.X += _w + 2 * f.Tam; else if (f.X > _w + f.Tam) f.X -= _w + 2 * f.Tam;

                if (!_caindo && c.FolhasAcumular && f.Y >= _h - f.Tam * 0.3)
                {
                    f.Vivo = false; _vivas--;
                    Deitar(f);
                }
                else if (f.Y > _h + f.Tam) { f.Vivo = false; _vivas--; }
            }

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

        void Deitar(in Folha f)
        {
            // deitada: quase na horizontal, encurtada (vista de lado), numa camada baixa
            var d = new Deitada
            {
                X = Math.Clamp(f.X, 0, _w), Y = (float)(_h - f.Tam * (0.12 + _rnd.NextDouble() * 0.2) - _rnd.NextDouble() * 2 * _s),
                Ang = (float)((_rnd.NextDouble() < 0.5 ? 90 : -90) + (_rnd.NextDouble() - 0.5) * 50),
                Sx = (float)(0.55 + _rnd.NextDouble() * 0.35), Tam = f.Tam, Img = f.Img,
            };
            if (_nd < _d.Length) _d[_nd++] = d;
            else if (Settings.Current.FolhasEsvaziar) { Resetar(); return; }
            else { _d[_proxima] = d; _proxima = (_proxima + 1) % _d.Length; } // cheia: a mais antiga dá lugar
            _sujo = true;
        }

        public void Resetar()
        {
            if (_caindo) return;
            if (_nd == 0) return;
            _caindo = true; _queda = 0; _vQueda = 10 * _s;
        }

        public void DesenharMonte(DrawingContext dc)
        {
            _sujo = false;
            for (int i = 0; i < _nd; i++)
            {
                ref var d = ref _d[i];
                DesenharFolha(dc, _img[d.Img], d.X, d.Y, d.Tam, d.Ang, d.Sx, 1);
            }
        }

        public void Desenhar(DrawingContext dc)
        {
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                double sn = Math.Sin(_t * f.Freq * Math.PI * 2 * Settings.Current.FolhasVelocidade + f.Fase);
                double ang = f.Gira ? f.Giro : 32 * sn + f.Giro * 0.08;
                double sx = f.Gira ? Math.Cos(f.Flip) : 0.82 + 0.18 * Math.Cos(f.Flip + sn);
                DesenharFolha(dc, _img[f.Img], f.X, f.Y, f.Tam, ang, sx, f.Alpha);
            }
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
    /// Vaga-lumes: pontinhos de luz vagando em curvas suaves (soma de senos, sem trancos), piscando devagar: acendem,
    /// brilham e apagam quase de todo. Cada um vive alguns segundos e reaparece em outro lugar (entra e sai em fade).
    /// Ficam mais na metade de baixo da tela. O brilho é uma imagem pronta por cor.
    /// </summary>
    sealed class Vagalumes : IEfeito
    {
        struct Luz { public float X, Y, Fx1, Fx2, Fy1, Fy2, Px1, Px2, Py1, Py2, Ax, Ay, Pulso, VPulso, Tam, Vida, Dur; public bool Vivo; }

        Luz[] _l;
        int _w, _h, _vivos;
        double _s, _t;
        Random _rnd;
        BitmapSource _img;

        public WriteableBitmap Chao => null;
        public double Queda => 0;
        public bool MonteSujo => false;
        public void AtualizarChao() { }
        public void DesenharMonte(DrawingContext dc) { }

        public void Iniciar(int w, int h, double s, Random rnd)
        {
            _w = w; _h = h; _s = s; _rnd = rnd;
            _img = Brilho(Settings.Current.VagalumesCor);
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
                double dur = R(10, 26);
                _l[i] = new Luz
                {
                    X = (float)R(0, _w), Y = (float)(_h * (0.2 + 0.8 * Math.Sqrt(_rnd.NextDouble()))),
                    Fx1 = (float)R(0.15, 0.45), Fx2 = (float)R(0.5, 1.1), Fy1 = (float)R(0.12, 0.4), Fy2 = (float)R(0.45, 1.0),
                    Px1 = (float)R(0, 6.3), Px2 = (float)R(0, 6.3), Py1 = (float)R(0, 6.3), Py2 = (float)R(0, 6.3),
                    Ax = (float)(R(14, 26) * _s), Ay = (float)(R(8, 16) * _s),
                    Pulso = (float)R(0, 6.3), VPulso = (float)R(1.1, 2.4), Tam = (float)(R(16, 26) * _s),
                    Vida = meio ? (float)R(0, dur * 0.8) : 0, Dur = (float)dur, Vivo = true,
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
            for (int i = 0; i < _l.Length; i++)
            {
                ref var l = ref _l[i];
                if (!l.Vivo) continue;
                // quantidade diminuiu: os que sobram apagam devagar
                if (sobra > 0 && l.Dur - l.Vida > 1.5f) { l.Dur = l.Vida + 1.5f; sobra--; }
                l.Vida += (float)dt;
                if (l.Vida >= l.Dur) { l.Vivo = false; _vivos--; continue; }
                double vx = l.Ax * (Math.Sin(_t * l.Fx1 + l.Px1) + 0.5 * Math.Sin(_t * l.Fx2 + l.Px2));
                double vy = l.Ay * (Math.Sin(_t * l.Fy1 + l.Py1) + 0.5 * Math.Sin(_t * l.Fy2 + l.Py2)) - 2 * _s;
                l.X += (float)(vx * vel * dt); l.Y += (float)(vy * vel * dt);
                l.Pulso += (float)(l.VPulso * vel * dt);
                if (l.X < -l.Tam) l.X += _w + 2 * l.Tam; else if (l.X > _w + l.Tam) l.X -= _w + 2 * l.Tam;
                if (l.Y < _h * 0.1) l.Y += (float)(10 * _s * dt); else if (l.Y > _h - l.Tam * 0.3) l.Y = (float)(_h - l.Tam * 0.3);
            }
        }

        /// <summary>Brilho de 0 a 1: acende, segura um pouco e apaga quase de todo (nunca some de vez).</summary>
        internal static double Pisca(double fase)
        {
            double s = Math.Max(0, Math.Sin(fase));
            return 0.12 + 0.88 * s * s * s;
        }

        public void Desenhar(DrawingContext dc)
        {
            for (int i = 0; i < _l.Length; i++)
            {
                ref var l = ref _l[i];
                if (!l.Vivo) continue;
                double fade = Math.Min(1, Math.Min(l.Vida / 1.5, (l.Dur - l.Vida) / 1.5));
                double g = Pisca(l.Pulso);
                double a = Math.Clamp(g * fade, 0, 1);
                if (a < 0.02) continue;
                double t = l.Tam * (0.75 + 0.35 * g);
                dc.PushOpacity(a);
                dc.DrawImage(_img, new Rect(l.X - t * 0.5, l.Y - t * 0.5, t, t));
                dc.Pop();
            }
        }

        public void Resetar()
        {
            Array.Clear(_l); _vivos = 0;
            int n = Alvo();
            for (int i = 0; i < n; i++) Novo(true);
        }

        static readonly Dictionary<string, BitmapSource> _cache = new();

        /// <summary>A cor do vaga-lume: dourado, a cor de destaque do Windows (clareada um pouco) ou gelo.</summary>
        internal static Color CorDe(string cor) => cor switch
        {
            "windows" => Clarear(Destaque(), 0.3),
            "gelo" => Color.FromRgb(0xA8, 0xE4, 0xFF),
            _ => Color.FromRgb(0xFF, 0xD2, 0x4A),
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
            catch { }
            var g = SystemParameters.WindowGlassColor;
            return Color.FromRgb(g.R, g.G, g.B);
        }

        /// <summary>O brilho: núcleo quase branco, halo largo e suave na cor escolhida (64 px, pronto uma vez por cor).</summary>
        internal static BitmapSource Brilho(string cor)
        {
            cor ??= "dourado";
            if (cor != "windows" && _cache.TryGetValue(cor, out var b)) return b;
            var c = CorDe(cor);
            const int n = 64;
            var px = new uint[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double dx = (x + 0.5) / n * 2 - 1, dy = (y + 0.5) / n * 2 - 1, r2 = dx * dx + dy * dy;
                    double halo = Math.Exp(-r2 / 0.09) * 0.55, core = Math.Exp(-r2 / 0.006);
                    double a = Math.Clamp(halo + core, 0, 1);
                    if (a < 0.004) continue;
                    double wt = core / Math.Max(1e-6, halo + core) * 0.75;  // o centro puxa para o branco
                    px[y * n + x] = Efeitos.Cor(c.R + (255 - c.R) * wt, c.G + (255 - c.G) * wt, c.B + (255 - c.B) * wt, a);
                }
            var img = Efeitos.Imagem(n, n, px);
            if (cor != "windows") _cache[cor] = img; // a do Windows é lida de novo (o usuário pode trocar a cor)
            return img;
        }
    }
}
