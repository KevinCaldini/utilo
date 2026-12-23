using System;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// O dial de ganho: um anel grosso e fechado que enche a partir do topo (0 dB). Para a direita, dá a volta inteira até o
    /// máximo; para a esquerda, a volta inteira até o mínimo. Dentro dele, o ganho, o nível medido do som e um líquido que
    /// sobe com esse nível.
    /// </summary>
    public sealed class RotaryDial : DialBase
    {
        const double Curso = 360;      // graus para cada lado do topo: a volta inteira

        readonly DrawingVisual _fundo = new(), _agua = new(), _frente = new(), _medida = new();
        readonly VisualCollection _camadas;
        double _nivel, _alvo, _fase, _nivelDesenhado = -1;
        double _angulo, _anguloMouse;
        // o número do nível troca 8 vezes por segundo, com o maior valor do período: mais que isso não dá para ler
        float _maior; double _desde; int? _db; double _alturaDaMedida;

        /// <summary>A unidade ao lado do valor.</summary>
        public string Unidade { get; init; } = "dB";

        public RotaryDial(double minimo, double maximo) : base(minimo, maximo) => _camadas = new VisualCollection(this) { _fundo, _agua, _frente, _medida };

        protected override int VisualChildrenCount => _camadas?.Count ?? 0;
        protected override Visual GetVisualChild(int i) => _camadas[i];

        double Traco => Tam * 0.104;
        double RaioAnel => Tam / 2 - Traco / 2;
        double RaioDentro => RaioAnel - Traco / 2 - Tam * 0.03;

        double Angulo(double v) => v >= 0 ? v / Maximo * Curso : -v / Minimo * Curso;
        double DoAngulo(double a) => a >= 0 ? a / Curso * Maximo : -a / Curso * Minimo;

        // ---------------- arrastar em volta ----------------

        protected override bool AbreDigitacao(Point p) => (p - Centro).Length < RaioDentro;
        protected override void Pegar(Point p) { _angulo = Angulo(Valor); _anguloMouse = Mouse(p); }

        protected override double? Arrastar(Point p)
        {
            // bem no meio o ângulo pula de lado: espera o mouse se afastar
            if ((p - Centro).Length < Tam * 0.08) return null;
            double a = Mouse(p), d = a - _anguloMouse;
            if (d > 180) d -= 360; else if (d < -180) d += 360;
            _anguloMouse = a;
            // no fim da volta o anel para, em vez de recomeçar do outro lado
            _angulo = Math.Clamp(_angulo + d, -Curso, Curso);
            // o zero segura um pouquinho, para dar para voltar nele sem mirar
            return Math.Abs(_angulo) < 5 ? 0 : Math.Round(DoAngulo(_angulo) * 2) / 2;
        }

        double Mouse(Point p) { var v = p - Centro; return Math.Atan2(v.X, -v.Y) * 180 / Math.PI; }

        // ---------------- nível ----------------

        /// <summary>O pico do som agora (1 = 0 dB), já com o ganho deste dial.</summary>
        public void Alimentar(float pico)
        {
            if (!float.IsFinite(pico)) pico = 0;
            _alvo = Kit.Altura(pico);
            _maior = Math.Max(_maior, pico);
        }

        public override void Quadro(double dt)
        {
            base.Quadro(dt);
            // sobe quase na hora, desce devagar, como um líquido
            double antes = _nivel;
            if (_alvo > _nivel) _nivel += (_alvo - _nivel) * (1 - Math.Exp(-dt / 0.03));
            else _nivel = Math.Max(_alvo, _nivel - dt * 0.75);
            if (_nivel < 0.004) _nivel = 0;
            _fase += dt * 5;
            if ((_desde += dt) >= 0.125)
            {
                int? db = _maior <= 0.001f ? null : (int)Math.Round(Db.De(_maior));
                _desde = 0; _maior = 0;
                if (db != _db) { _db = db; Medida(); }
            }
            if (_nivel == 0 && _nivelDesenhado == 0) return;
            Agua(Math.Min(1, Math.Abs(_nivel - antes) * 30 + _nivel * 0.4));
        }

        // ---------------- desenho ----------------

        protected override void Refazer()
        {
            _nivelDesenhado = -1; _alturaDaMedida = double.NaN;
            using var dc = _fundo.RenderOpen();
            if (Tam < 10) return;
            var trilho = new Pen(Branco(0x24), Traco); trilho.Freeze();
            dc.DrawEllipse(null, trilho, Centro, RaioAnel, RaioAnel);
            dc.DrawEllipse(Branco(0x0C), null, Centro, RaioDentro, RaioDentro);
        }

        protected override void Frente()
        {
            using var dc = _frente.RenderOpen();
            var c = Centro;
            double a = Angulo(Mostra);
            // o azul de acento só aparece com o mouse em cima; em repouso, cinza claro
            Volta(dc, Pronto(Mistura(Color.FromRgb(0xE2, 0xE2, 0xE2), Tokens.Acento, Sob)), Traco, RaioAnel, a);
            // o furinho mostra onde o valor está dentro do anel cheio
            double k = Traco * (0.21 + 0.04 * Sob);
            dc.DrawEllipse(Pronto(Color.FromRgb(0x1E, 0x1E, 0x1E)), null, Ponto(RaioAnel, a), k, k);

            // o ganho grande com a unidade ao lado, na mesma linha de base; embaixo fica o nível medido
            double corpo = Tam * 0.185, vao = Tam * 0.018, cabe = RaioDentro * 1.72;
            var ft = Letra(Escrito, Fonte, corpo, Tokens.Texto);
            var un = Letra(Unidade, FonteTexto, Tam * 0.088, Color.FromRgb(0xD0, 0xD0, 0xD0));
            double tudo = ft.Width + vao + un.Width;
            if (tudo > cabe) { ft.SetFontSize(corpo * cabe / tudo); un.SetFontSize(Tam * 0.088 * cabe / tudo); tudo = ft.Width + vao + un.Width; }
            var onde = new Rect(c.X - tudo / 2, c.Y - ft.Height * 0.68, ft.Width, ft.Height);
            Cursorzinho(dc, onde);
            dc.DrawText(ft, onde.TopLeft);
            dc.DrawText(un, new Point(onde.Right + vao, onde.Top + ft.Baseline - un.Baseline));
            double y = c.Y + Tam * 0.085;
            if (y != _alturaDaMedida) { _alturaDaMedida = y; Medida(); }
        }

        /// <summary>"(−18 dB)": o nível medido. Sem som, um traço.</summary>
        void Medida()
        {
            using var dc = _medida.RenderOpen();
            if (Tam < 10) return;
            var t = Letra("(" + (_db is int n ? (n < 0 ? "−" : n > 0 ? "+" : "") + Math.Abs(n) : "—") + " dB)", FonteTexto, Math.Max(10, Tam * 0.078), Tokens.TextoFraco);
            dc.DrawText(t, new Point(Centro.X - t.Width / 2, Centro.Y + Tam * 0.085));
        }

        void Agua(double mexe)
        {
            double r = RaioDentro;
            if (r < 4) return;
            _nivelDesenhado = _nivel;
            using var dc = _agua.RenderOpen();
            if (_nivel == 0) return;
            dc.PushClip(Bola(Centro, r));
            var cor = CorDoNivel(_nivel);
            var cheio = new LinearGradientBrush(Color.FromArgb(0x8C, cor.R, cor.G, cor.B), Color.FromArgb(0x5A, cor.R, cor.G, cor.B), 90);
            cheio.Freeze();
            dc.DrawGeometry(cheio, null, Superficie(r, _nivel, Math.Min(r * 0.05, 3.6) * mexe, _fase));
            dc.Pop();
        }

        /// <summary>Contorno do líquido até "nivel" (0 a 1) num círculo de raio r, com ondas de altura "onda".</summary>
        Geometry Superficie(double r, double nivel, double onda, double fase)
        {
            var c = Centro;
            double topo = c.Y + r - nivel * 2 * r;
            onda *= Math.Min(1, Math.Min(nivel, 1 - nivel) * 12);
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                const int n = 14;
                double Y(double u) => topo + Math.Sin(u * 7 + fase) * onda + Math.Sin(u * 11 - fase * 1.6) * onda * 0.45;
                x.BeginFigure(new Point(c.X - r, Y(0)), true, true);
                for (int i = 1; i <= n; i++) x.LineTo(new Point(c.X - r + 2 * r * i / n, Y((double)i / n)), true, true);
                x.LineTo(new Point(c.X + r, c.Y + r), false, false);
                x.LineTo(new Point(c.X - r, c.Y + r), false, false);
            }
            g.Freeze();
            return g;
        }

        /// <summary>Verde, amarelo, laranja e vermelho, passando de um ao outro aos poucos (0 a 1 = -60 a 0 dB).</summary>
        internal static Color CorDoNivel(double n)
        {
            var verde = Color.FromRgb(0x3C, 0xCB, 0x7F); var amarelo = Color.FromRgb(0xF2, 0xD0, 0x45);
            var laranja = Color.FromRgb(0xF5, 0x93, 0x3A); var vermelho = Color.FromRgb(0xE8, 0x48, 0x3F);
            return n < 0.62 ? verde : n < 0.78 ? Mistura(verde, amarelo, (n - 0.62) / 0.16)
                : n < 0.9 ? Mistura(amarelo, laranja, (n - 0.78) / 0.12) : Mistura(laranja, vermelho, Math.Min(1, (n - 0.9) / 0.08));
        }
    }
}
