using System;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Dial pequeno (Noise Gate, Comp, Supressor, Graves, Médios, Agudos): um círculo fechado e cheio, com o nome e o valor dentro.
    /// Como no dial grande, o valor corre pela borda a partir do topo, para a direita ou, se for negativo, para a esquerda,
    /// e fecha a volta no máximo; em zero sobra só o círculo.
    /// </summary>
    public sealed class CirculoDial : DialBase
    {
        readonly DrawingVisual _fundo = new(), _age = new(), _frente = new();
        readonly VisualCollection _camadas;
        readonly string _nome;
        double _nivel, _alvo, _aceso = -1;
        double _y, _de;

        /// <param name="nome">Nulo: só o valor, no meio do círculo (o nome fica do lado de fora).</param>
        public CirculoDial(string nome, double minimo, double maximo) : base(minimo, maximo)
        {
            _nome = nome;
            _camadas = new VisualCollection(this) { _fundo, _age, _frente };
        }

        protected override int VisualChildrenCount => _camadas?.Count ?? 0;
        protected override Visual GetVisualChild(int i) => _camadas[i];

        double Raio => Tam / 2;
        /// <summary>Arrasta em volta do círculo, como no dial de ganho, e não para cima e para baixo.</summary>
        public bool EmVolta { get; init; }

        double Graus(double v) => v / (v < 0 ? -Minimo : Maximo) * 360;

        // arrastar para cima aumenta; o curso inteiro são ~150 px
        protected override void Pegar(Point p) { if (EmVolta) PegarEmVolta(p, Graus(Valor)); _y = p.Y; _de = Valor; }
        protected override double? Arrastar(Point p)
        {
            if (EmVolta) return GirarEmVolta(p, Minimo < 0 ? -360 : 0, 360) is double g ? Math.Round(g / 360 * (g < 0 ? -Minimo : Maximo) / Passo) * Passo : null;
            double v = _de + (_y - p.Y) / 150 * (Maximo - Minimo);
            return Math.Round(v / Passo) * Passo;
        }

        /// <summary>Quanto o efeito está agindo agora (0 a 1): o Noise Gate fechando, o Comp segurando, o Supressor tirando ruído.</summary>
        public void Alimentar(double nivel) => _alvo = double.IsFinite(nivel) ? Math.Clamp(nivel, 0, 1) : 0;

        public override void Quadro(double dt)
        {
            base.Quadro(dt);
            if (_alvo > _nivel) _nivel += (_alvo - _nivel) * (1 - Math.Exp(-dt / 0.03));
            else _nivel = Math.Max(_alvo, _nivel - dt * 2.5);
            // no escuro, o círculo inteiro acende de leve, por igual, enquanto o efeito age. No claro não: sobre o branco virava
            // um disco azul-claro, e o Noise Gate age sempre que ninguém fala
            double aceso = Cores.Claro ? 0 : Math.Round(_nivel * 24) / 24;
            if (aceso == _aceso) return;
            _aceso = aceso;
            using var dc = _age.RenderOpen();
            if (aceso > 0 && Raio > 4) dc.DrawEllipse(Pronto(Color.FromArgb((byte)(aceso * 0x50), 0x4C, 0xC2, 0xFF)), null, Centro, Raio, Raio);
        }

        protected override void Refazer() => _aceso = -1;

        protected override void Frente()
        {
            var c = Centro;
            using (var dc = _fundo.RenderOpen())
                dc.DrawEllipse(Misto(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), Sob), null, c, Raio, Raio);
            using (var dc = _frente.RenderOpen())
            {
                double a = Graus(Mostra), traco = Tam * 0.085;
                if (Math.Abs(a) >= 0.3) Volta(dc, Misto(Color.FromRgb(0xC4, 0xC4, 0xC4), Tokens.Acento, Sob), traco, Raio - traco / 2, a);
                if (_nome == null)
                {
                    double maior = Math.Clamp(Tam * 0.25, 12, 26), dentro = (Raio - traco) * 1.72; var so = Letra(Escrito, Fonte, maior, Tokens.Texto);
                    if (so.Width > dentro) so.SetFontSize(maior * dentro / so.Width);      // uma palavra no lugar do número
                    var meio = new Rect(c.X - so.Width / 2, c.Y - so.Height / 2, so.Width, so.Height);
                    Cursorzinho(dc, meio);
                    dc.DrawText(so, meio.TopLeft);
                    return;
                }
                double cabe = (Raio - traco) * 1.72, corpo = Math.Clamp(Tam * 0.135, 9.5, 14);
                var rot = Letra(_nome, FonteTexto, corpo, Color.FromRgb(0xD0, 0xD0, 0xD0));
                if (rot.Width > cabe) rot.SetFontSize(Math.Max(8.5, corpo * cabe / rot.Width));
                var val = Letra(Escrito, Fonte, Math.Clamp(Tam * 0.23, 14, 26), Tokens.Texto);
                double alto = rot.Height + val.Height - 1, y = c.Y - alto / 2 - Tam * 0.02;
                dc.DrawText(rot, new Point(c.X - rot.Width / 2, y));
                var onde = new Rect(c.X - val.Width / 2, y + rot.Height - 1, val.Width, val.Height);
                Cursorzinho(dc, onde);
                dc.DrawText(val, onde.TopLeft);
            }
        }
    }
}
