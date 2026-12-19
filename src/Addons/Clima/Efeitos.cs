using System;
using System.Collections.Generic;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// Um efeito de clima. Trabalha numa grade de "pixels grandes" (cada um vale 2 a 4 pixels da tela, conforme a
    /// escala), do topo do monitor até a beira de cima da barra de tarefas: nada é desenhado abaixo dessa linha.
    /// </summary>
    interface IEfeito
    {
        /// <summary>w x h: tamanho da grade; px: quantos pixels da grade há em um pixel lógico (para as alturas em px).</summary>
        void Iniciar(int w, int h, double px, Random rnd);
        /// <summary>Avança a simulação (dt já limitado).</summary>
        void Passo(double dt);
        /// <summary>Desenha na grade (BGRA pré-multiplicado, já limpa).</summary>
        void Desenhar(uint[] buf);
        /// <summary>Esvazia o acúmulo com a queda para trás da barra.</summary>
        void Resetar();
    }

    static class Efeitos
    {
        /// <summary>Os efeitos disponíveis (mais efeitos entram aqui depois).</summary>
        public static readonly Dictionary<string, (string Nome, Func<IEfeito> Criar)> Registro = new()
        {
            ["neve"] = ("Neve", () => new Neve()),
            ["chuva"] = ("Chuva", () => new Chuva()),
        };

        /// <summary>Cor pré-multiplicada (BGRA) a partir de RGB e opacidade.</summary>
        public static uint Cor(byte r, byte g, byte b, double a)
        {
            a = Math.Clamp(a, 0, 1);
            uint A = (uint)(a * 255 + 0.5);
            return (A << 24) | ((uint)(r * a + 0.5) << 16) | ((uint)(g * a + 0.5) << 8) | (uint)(b * a + 0.5);
        }

        /// <summary>Pinta por cima (fonte sobre destino, pré-multiplicado).</summary>
        public static void Over(uint[] buf, int i, uint src)
        {
            uint sa = src >> 24;
            if (sa == 255) { buf[i] = src; return; }
            if (sa == 0) return;
            uint d = buf[i];
            if (d == 0) { buf[i] = src; return; }
            uint inv = 255 - sa;
            uint a = sa + (((d >> 24) * inv + 127) / 255);
            uint r = ((src >> 16) & 255) + ((((d >> 16) & 255) * inv + 127) / 255);
            uint g = ((src >> 8) & 255) + ((((d >> 8) & 255) * inv + 127) / 255);
            uint b = (src & 255) + (((d & 255) * inv + 127) / 255);
            buf[i] = (Math.Min(a, 255) << 24) | (Math.Min(r, 255) << 16) | (Math.Min(g, 255) << 8) | Math.Min(b, 255);
        }
    }

    // =========================================================== Neve

    /// <summary>
    /// Neve em pixels: quadradinhos nítidos (1 ou 2 pixels da grade) caindo devagar e balançando de leve. Ao chegar
    /// no monte, a neve vira altura num mapa por coluna e escorre para os vizinhos (ângulo de repouso), formando
    /// montinhos suaves. Quando o monte passa da altura escolhida, ele inteiro escorrega para baixo, atrás da barra,
    /// e o acúmulo recomeça do zero.
    /// </summary>
    sealed class Neve : IEfeito
    {
        struct Floco { public float X, Y, Vy, Fase, Amp, Freq; public byte Tam; public float A; public bool Vivo; }

        Floco[] _f;
        float[] _alt;
        int _w, _h;
        double _px, _spawnAcc, _t, _relaxAcc;
        Random _rnd;
        // queda do monte
        bool _caindo;
        double _queda, _vQueda;

        public void Iniciar(int w, int h, double px, Random rnd)
        {
            _w = w; _h = h; _px = px; _rnd = rnd;
            _f = new Floco[Math.Clamp(w * 2, 400, 4000)];
            _alt = new float[w];
            // começa com a tela já nevando (sem esperar a primeira leva descer)
            for (int i = 0; i < _f.Length / 3; i++) Novo(rnd.NextDouble() * h * 0.9);
        }

        void Novo(double y)
        {
            for (int i = 0; i < _f.Length; i++)
            {
                if (_f[i].Vivo) continue;
                var c = Settings.Current;
                bool big = _rnd.NextDouble() < 0.28;
                _f[i] = new Floco
                {
                    X = (float)(_rnd.NextDouble() * _w), Y = (float)y,
                    // devagar: 12 a 24 pixels lógicos por segundo, os maiores um pouco mais rápidos (parecem mais perto)
                    Vy = (float)((12 + _rnd.NextDouble() * 12) * (big ? 1.35 : 1) * _px * c.NeveVelocidade),
                    Fase = (float)(_rnd.NextDouble() * Math.PI * 2), Amp = (float)((0.6 + _rnd.NextDouble() * 1.6) * _px * 6),
                    Freq = (float)(0.25 + _rnd.NextDouble() * 0.45),
                    Tam = (byte)(big ? 2 : 1), A = (float)(big ? 0.85 + _rnd.NextDouble() * 0.15 : 0.55 + _rnd.NextDouble() * 0.35),
                    Vivo = true,
                };
                return;
            }
        }

        public void Passo(double dt)
        {
            var c = Settings.Current;
            _t += dt;
            // novos flocos no alto: ~3,5 por segundo a cada 100 colunas da grade (mais ou menos pela densidade)
            _spawnAcc += dt * _w / 100.0 * 3.5 * c.NeveDensidade;
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Novo(-2); }

            double limite = c.NeveAltura * _px;
            for (int i = 0; i < _f.Length; i++)
            {
                ref var f = ref _f[i];
                if (!f.Vivo) continue;
                f.Y += f.Vy * (float)dt;
                f.X += (float)(Math.Sin(_t * f.Freq * Math.PI * 2 + f.Fase) * f.Amp * dt);
                if (f.X < 0) f.X += _w; else if (f.X >= _w) f.X -= _w;
                int col = Math.Clamp((int)f.X, 0, _w - 1);
                double chao = _caindo ? _h + 4 : _h - _alt[col];
                if (f.Y + f.Tam >= chao)
                {
                    f.Vivo = false;
                    if (!_caindo) Depositar(col, f.Tam);
                }
            }

            _relaxAcc += dt;
            if (_relaxAcc > 0.4) { _relaxAcc = 0; Relaxar(0, _w - 1, 2); }

            if (!_caindo)
            {
                // o pico (suavizado em 9 colunas) chegou na altura: o monte escorrega para trás da barra
                double pico = 0;
                for (int x = 4; x < _w - 4; x += 3)
                {
                    double s = 0;
                    for (int k = -4; k <= 4; k++) s += _alt[x + k];
                    pico = Math.Max(pico, s / 9);
                }
                if (pico >= limite) Resetar();
            }
            else
            {
                _vQueda += 34 * _px * dt;           // aceleração suave
                _queda += _vQueda * dt;
                float maior = 0;
                foreach (var a in _alt) if (a > maior) maior = a;
                if (_queda > maior + 2)
                {
                    Array.Clear(_alt);
                    _caindo = false; _queda = 0; _vQueda = 0;
                }
            }
        }

        /// <summary>Um floco vira um pouco de altura, espalhado e escorrendo para os lados se ficar íngreme.</summary>
        void Depositar(int col, int tam)
        {
            // devagar: cada floco soma pouco (o monte de 50 px leva vários minutos)
            float v = (float)(0.55 * tam * tam * _px);
            _alt[col] += v * 0.5f;
            if (col > 0) _alt[col - 1] += v * 0.25f;
            if (col < _w - 1) _alt[col + 1] += v * 0.25f;
            Relaxar(col - 8, col + 8, 3);
        }

        /// <summary>Ângulo de repouso: a diferença entre colunas vizinhas não passa de ~0,8 pixel.</summary>
        void Relaxar(int a, int b, int passes)
        {
            a = Math.Max(0, a); b = Math.Min(_w - 1, b);
            const float slope = 0.8f;
            for (int p = 0; p < passes; p++)
                for (int x = a; x < b; x++)
                {
                    float d = _alt[x] - _alt[x + 1];
                    if (d > slope) { float m = (d - slope) * 0.5f; _alt[x] -= m; _alt[x + 1] += m; }
                    else if (d < -slope) { float m = (-d - slope) * 0.5f; _alt[x] += m; _alt[x + 1] -= m; }
                }
        }

        public void Resetar()
        {
            if (_caindo) return;
            _caindo = true; _queda = 0; _vQueda = 6 * _px;
        }

        static readonly uint[] Tons =
        {
            Efeitos.Cor(255, 255, 255, 1), Efeitos.Cor(240, 247, 255, 1), Efeitos.Cor(226, 238, 252, 1), Efeitos.Cor(210, 226, 245, 1),
        };

        public void Desenhar(uint[] buf)
        {
            // o monte: cada coluna da beira até a altura dela (deslocado para baixo durante a queda)
            int off = (int)_queda;
            for (int x = 0; x < _w; x++)
            {
                int h = (int)(_alt[x] + 0.5f);
                if (h <= 0) continue;
                int top = _h - h + off;
                for (int y = Math.Max(0, top); y < _h; y++)
                {
                    int depth = y - top;
                    // topo mais claro, um leve sombreado gelado logo abaixo; xadrez sutil dá textura de pixel
                    uint c = depth == 0 ? Tons[0] : depth < 3 ? Tons[1] : ((x + y) & 3) == 0 ? Tons[3] : Tons[2];
                    buf[y * _w + x] = c;
                }
            }
            // os flocos
            foreach (var f in _f)
            {
                if (!f.Vivo) continue;
                int x0 = (int)f.X, y0 = (int)f.Y;
                uint c = Efeitos.Cor(255, 255, 255, f.A);
                for (int dy = 0; dy < f.Tam; dy++)
                    for (int dx = 0; dx < f.Tam; dx++)
                    {
                        int x = x0 + dx, y = y0 + dy;
                        if (x < 0 || x >= _w || y < 0 || y >= _h) continue;
                        Efeitos.Over(buf, y * _w + x, c);
                    }
            }
        }
    }

    // =========================================================== Chuva

    /// <summary>
    /// Chuva: riscos finos e inclinados pelo vento. Na beira da barra, cada gota espirra de leve. Com a poça ligada,
    /// a água sobe aos poucos e a superfície é uma fileira de colunas presas por molas (equação de onda 1D):
    /// cada gota empurra a coluna dela para baixo, a onda corre para a esquerda e para a direita, bate nas bordas
    /// da tela e se acalma com o amortecimento. Passo fixo e valores limitados: nada explode depois de um travamento.
    /// </summary>
    sealed class Chuva : IEfeito
    {
        struct Gota { public float X, Y, Vx, Vy, Len, A; public bool Vivo; }
        struct Pingo { public float X, Y, Vx, Vy, Vida; public bool Vivo; }

        Gota[] _g;
        Pingo[] _p;
        float[] _hgt, _vel, _tmp;
        int _w, _h;
        double _px, _spawnAcc, _nivel, _acc, _queda, _vQueda;
        bool _caindo;
        Random _rnd;

        public void Iniciar(int w, int h, double px, Random rnd)
        {
            _w = w; _h = h; _px = px; _rnd = rnd;
            _g = new Gota[Math.Clamp(w, 300, 2500)];
            _p = new Pingo[600];
            _hgt = new float[w]; _vel = new float[w]; _tmp = new float[w];
            for (int i = 0; i < _g.Length / 2; i++) Nova(rnd.NextDouble() * h);
        }

        void Nova(double y)
        {
            var c = Settings.Current;
            double ang = c.ChuvaVento * Math.PI / 180;
            for (int i = 0; i < _g.Length; i++)
            {
                if (_g[i].Vivo) continue;
                double v = (520 + _rnd.NextDouble() * 260) * _px; // rápida, mas não violenta
                _g[i] = new Gota
                {
                    X = (float)(_rnd.NextDouble() * (_w + _h * Math.Abs(Math.Tan(ang))) - (ang > 0 ? _h * Math.Tan(ang) : 0)),
                    Y = (float)y, Vx = (float)(v * Math.Sin(ang)), Vy = (float)(v * Math.Cos(ang)),
                    Len = (float)((7 + _rnd.NextDouble() * 7) * _px), A = (float)(0.22 + _rnd.NextDouble() * 0.28), Vivo = true,
                };
                return;
            }
        }

        void Espirrar(float x, float y, int n)
        {
            for (int k = 0; k < n; k++)
                for (int i = 0; i < _p.Length; i++)
                {
                    if (_p[i].Vivo) continue;
                    _p[i] = new Pingo
                    {
                        X = x, Y = y - 1, Vx = (float)((_rnd.NextDouble() - 0.5) * 70 * _px), Vy = (float)(-(30 + _rnd.NextDouble() * 50) * _px),
                        Vida = (float)(0.25 + _rnd.NextDouble() * 0.25), Vivo = true,
                    };
                    break;
                }
        }

        double Superficie(int col) => _h - (Settings.Current.ChuvaPoca ? _nivel + _hgt[col] : 0) + (_caindo ? _queda : 0);

        public void Passo(double dt)
        {
            var c = Settings.Current;
            _spawnAcc += dt * _w / 100.0 * 22 * c.ChuvaIntensidade;
            while (_spawnAcc >= 1) { _spawnAcc -= 1; Nova(-_rnd.NextDouble() * 20); }

            double max = c.ChuvaAltura * _px;
            for (int i = 0; i < _g.Length; i++)
            {
                ref var g = ref _g[i];
                if (!g.Vivo) continue;
                g.X += g.Vx * (float)dt; g.Y += g.Vy * (float)dt;
                if (g.X < -40 || g.X > _w + 40) { g.Vivo = false; continue; }
                int col = Math.Clamp((int)g.X, 0, _w - 1);
                double s = c.ChuvaPoca && !_caindo ? Superficie(col) : _h;
                if (g.Y >= s)
                {
                    g.Vivo = false;
                    if (g.X < 0 || g.X >= _w) continue;
                    Espirrar(g.X, (float)s, 2 + _rnd.Next(3));
                    if (c.ChuvaPoca && !_caindo)
                    {
                        // a gota afunda a coluna (impulso) e a água sobe um pouquinho
                        _vel[col] = Math.Clamp(_vel[col] - (float)(55 * _px), -400f, 400f);
                        if (_nivel < max) _nivel += 0.0015 * _px;
                    }
                }
            }

            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.Vivo) continue;
                p.Vida -= (float)dt;
                p.Vy += (float)(260 * _px * dt);
                p.X += p.Vx * (float)dt; p.Y += p.Vy * (float)dt;
                if (p.Vida <= 0 || p.Y > _h) p.Vivo = false;
            }

            // ondas: passo fixo de 1/120 s
            if (c.ChuvaPoca)
            {
                _acc += dt;
                while (_acc >= 1 / 120.0) { _acc -= 1 / 120.0; Onda(1 / 120.0); }
                if (_nivel >= max) _nivel = Math.Max(0, max - 0.2 * _px * dt); // cheia: escoa devagar atrás da barra
            }
            else if (_nivel > 0 || _caindo) { _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel); _caindo = false; }

            if (_caindo)
            {
                _vQueda += 60 * _px * dt;
                _queda += _vQueda * dt;
                if (_queda > _nivel + 16 * _px)
                {
                    _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel);
                    _caindo = false; _queda = 0; _vQueda = 0;
                }
            }
        }

        void Onda(double dt)
        {
            const float k = 42f;      // mola que puxa cada coluna de volta ao nível
            const float spread = 900f; // quanto uma coluna puxa as vizinhas (velocidade da onda)
            const float damp = 2.4f;  // amortecimento
            float fdt = (float)dt;
            for (int i = 0; i < _w; i++)
            {
                float l = _hgt[i > 0 ? i - 1 : i], r = _hgt[i < _w - 1 ? i + 1 : i]; // bordas refletem
                float a = -k * _hgt[i] + spread * (l + r - 2 * _hgt[i]) - damp * _vel[i];
                _tmp[i] = Math.Clamp(_vel[i] + a * fdt, -400f, 400f);
            }
            float lim = (float)(14 * _px);
            for (int i = 0; i < _w; i++)
            {
                _vel[i] = _tmp[i];
                float h = _hgt[i] + _vel[i] * fdt;
                if (float.IsNaN(h) || float.IsInfinity(h)) { h = 0; _vel[i] = 0; }
                _hgt[i] = Math.Clamp(h, -lim, lim);
            }
        }

        public void Resetar()
        {
            if (_caindo || _nivel <= 0.5) { _nivel = 0; Array.Clear(_hgt); Array.Clear(_vel); return; }
            _caindo = true; _queda = 0; _vQueda = 10 * _px;
        }

        public void Desenhar(uint[] buf)
        {
            var c = Settings.Current;
            // a poça: azul vidro translúcido, mais denso no fundo, e um brilho na crista da onda
            if (c.ChuvaPoca && _nivel > 0.3)
            {
                double deep = Math.Max(1, _nivel + 6 * _px);
                for (int x = 0; x < _w; x++)
                {
                    int top = (int)Math.Round(Superficie(x));
                    for (int y = Math.Max(0, top); y < _h; y++)
                    {
                        int d = y - top;
                        uint col = d == 0 ? Efeitos.Cor(235, 248, 255, 0.85) : d == 1 ? Efeitos.Cor(180, 225, 255, 0.55)
                            : Efeitos.Cor(80, 160, 230, 0.26 + 0.24 * Math.Min(1, d / deep));
                        buf[y * _w + x] = col;
                    }
                }
            }
            // gotas: risco do ponto até trás, sumindo na cauda
            foreach (var g in _g)
            {
                if (!g.Vivo) continue;
                double len = Math.Sqrt(g.Vx * g.Vx + g.Vy * g.Vy);
                double ux = g.Vx / len, uy = g.Vy / len;
                int n = Math.Max(2, (int)g.Len);
                for (int k = 0; k < n; k++)
                {
                    int x = (int)(g.X - ux * k), y = (int)(g.Y - uy * k);
                    if (x < 0 || x >= _w || y < 0 || y >= _h) continue;
                    if (c.ChuvaPoca && y >= Superficie(x)) continue;
                    Efeitos.Over(buf, y * _w + x, Efeitos.Cor(205, 228, 255, g.A * (1 - k / (double)n)));
                }
            }
            foreach (var p in _p)
            {
                if (!p.Vivo) continue;
                int x = (int)p.X, y = (int)p.Y;
                if (x < 0 || x >= _w || y < 0 || y >= _h) continue;
                Efeitos.Over(buf, y * _w + x, Efeitos.Cor(225, 240, 255, Math.Min(1, p.Vida * 2.5) * 0.8));
            }
        }
    }
}
