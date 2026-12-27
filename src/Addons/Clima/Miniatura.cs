using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Clima
{
    /// <summary>
    /// A miniatura animada de cada efeito na lista (44 x 44, cantos arredondados): poucas partículas com as mesmas
    /// imagens do efeito de verdade. Só anda enquanto está visível e com a lista na frente (Ativa); fora disso não
    /// fica preso ao quadro da tela e não gasta nada.
    /// </summary>
    sealed class Miniatura : FrameworkElement
    {
        const double L = 44;
        static readonly Brush Fundo, Monte, Agua;
        static readonly Pen Contorno;
        static readonly RotateTransform Inclina = new(-8, L / 2, L / 2);

        struct P { public double X, Y, V, F, A, T, G, Ang; public int I; }

        readonly string _tipo;
        readonly DrawingVisual _dv = new();
        readonly Random _rnd;
        readonly P[] _p;
        double _t, _acc;
        TimeSpan _last;
        bool _rodando, _ativa = true;
        string _variante;
        BitmapSource[] _imgs;
        BitmapSource _img;
        BitmapSource[] _corpo;

        static Miniatura()
        {
            var g = new LinearGradientBrush(Color.FromRgb(0x24, 0x31, 0x45), Color.FromRgb(0x12, 0x17, 0x20), 90); g.Freeze();
            Fundo = g;
            var m = new LinearGradientBrush(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xD8, 0xE4, 0xF0), 90); m.Freeze();
            Monte = m;
            var a = new SolidColorBrush(Color.FromArgb(150, 80, 165, 235)); a.Freeze();
            Agua = a;
            Contorno = new Pen(new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)), 1); Contorno.Freeze();
            Inclina.Freeze();
        }

        public Miniatura(string tipo)
        {
            _tipo = tipo;
            _rnd = new Random(tipo.GetHashCode());
            Width = Height = L;
            IsHitTestVisible = false;
            Clip = new RectangleGeometry(new Rect(0, 0, L, L), 9, 9);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
            AddVisualChild(_dv);
            _p = new P[tipo switch { "neve" => 16, "chuva" => 18, "folhas" => 5, _ => 7 }];
            for (int i = 0; i < _p.Length; i++) Novo(ref _p[i], true);
            // começa a andar assim que aparece (o painel abrindo): Loaded e IsVisibleChanged, o que vier por último
            IsVisibleChanged += (_, __) => Atualizar();
            Loaded += (_, __) => Atualizar();
            Unloaded += (_, __) => Atualizar();
            Desenhar();
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int i) => _dv;

        /// <summary>A lista está na frente? (na página de ajustes, as miniaturas param).</summary>
        public bool Ativa
        {
            get => _ativa;
            set { _ativa = value; Atualizar(); }
        }

        void Atualizar()
        {
            bool on = _ativa && IsVisible;
            if (on == _rodando) return;
            _rodando = on;
            if (on) { _last = default; _acc = 0; CompositionTarget.Rendering += Tick; }
            else CompositionTarget.Rendering -= Tick;
        }

        void Tick(object s, EventArgs e)
        {
            var rt = ((RenderingEventArgs)e).RenderingTime;
            if (rt == _last) return;
            double dt = _last == default ? 0 : Math.Min(0.1, (rt - _last).TotalSeconds);
            _last = rt;
            _acc += dt;
            if (_acc < 1 / 30.0) return; // ~30 quadros por segundo bastam no tamanho de um ícone
            Passo(_acc);
            _acc = 0;
            Desenhar();
        }

        double R(double a, double b) => a + _rnd.NextDouble() * (b - a);

        void Novo(ref P p, bool meio)
        {
            switch (_tipo)
            {
                case "neve":
                    p = new P { X = R(0, L), Y = meio ? R(-4, L - 6) : -4, V = R(5, 11), F = R(0, 6.3), A = R(1.5, 3.5), T = R(2.2, 4.6), I = _rnd.Next(Flocos.Variantes) * Flocos.Tons + _rnd.Next(Flocos.Tons) };
                    break;
                case "chuva":
                    p = new P { X = R(-4, L + 8), Y = meio ? R(-10, L) : R(-14, -4), V = R(62, 86), T = R(6, 9), I = _rnd.Next(3) };
                    break;
                case "folhas":
                    p = new P { X = R(4, L - 4), Y = meio ? R(-6, L - 8) : -8, V = R(6, 10), F = R(0, 6.3), A = R(5, 9), T = R(10, 13), G = R(0, 360), I = _rnd.Next(FolhasImg.Formas * FolhasImg.Cores) };
                    break;
                default:
                    p = new P { X = R(6, L - 6), Y = R(10, L - 8), F = R(0, 6.3), A = R(0, 6.3), V = R(0.9, 1.6), T = R(5.5, 8), G = R(0, 6.3) };
                    break;
            }
        }

        void Passo(double dt)
        {
            _t += dt;
            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                switch (_tipo)
                {
                    case "neve":
                        p.Y += p.V * dt;
                        p.X += Math.Cos(_t * 1.3 + p.F) * p.A * dt;
                        if (p.Y > L - 4) Novo(ref p, false);
                        break;
                    case "chuva":
                        p.Y += p.V * dt;
                        if (p.Y > L - 3) Novo(ref p, false);
                        break;
                    case "folhas":
                        double fase = _t * 1.6 + p.F;
                        p.X += Math.Cos(fase) * p.A * 1.6 * 0.5 * dt;
                        p.Y += p.V * (0.6 + 0.7 * (1 - Math.Sin(fase) * Math.Sin(fase))) * dt;
                        if (p.Y > L + 8) Novo(ref p, false);
                        break;
                    default:
                        double vx = (Math.Sin(_t * 0.7 + p.F) + 0.5 * Math.Sin(_t * 1.3 + p.A)) * 5;
                        double vy = (Math.Sin(_t * 0.6 + p.A) + 0.5 * Math.Sin(_t * 1.1 + p.F)) * 3.5;
                        p.X += vx * dt; p.Y += vy * dt;
                        double d = Math.Atan2(vy, vx) * 180 / Math.PI - p.Ang;
                        while (d > 180) d -= 360;
                        while (d < -180) d += 360;
                        p.Ang += d * Math.Min(1, dt * 4);
                        p.G += p.V * dt;
                        p.X = Math.Clamp(p.X, 4, L - 4); p.Y = Math.Clamp(p.Y, 6, L - 5);
                        break;
                }
            }
        }

        /// <summary>As imagens da paleta/cor escolhida (troca na hora se a opção mudar).</summary>
        void Imagens()
        {
            var c = Settings.Current;
            string v = _tipo switch { "folhas" => c.FolhasPaleta, "vagalumes" => c.VagalumesCor, _ => "" };
            if (v == _variante && (_imgs != null || _img != null)) return;
            _variante = v;
            switch (_tipo)
            {
                case "neve": _imgs = Flocos.De(32); break;
                case "chuva": _imgs = Chuva.Riscos(); break;
                case "folhas": _imgs = FolhasImg.De(v, 32); break;
                default: _img = Vagalumes.Brilho(v, 32); _corpo = Vagalumes.Corpo(v); break;
            }
        }

        void Desenhar()
        {
            Imagens();
            using var dc = _dv.RenderOpen();
            dc.DrawRectangle(Fundo, null, new Rect(0, 0, L, L));
            switch (_tipo)
            {
                case "neve":
                    foreach (var p in _p) dc.DrawImage(_imgs[p.I], new Rect(p.X - p.T / 2, p.Y - p.T / 2, p.T, p.T));
                    dc.DrawGeometry(Monte, null, Onda(L - 5, 1.2, 0.35, 0));
                    break;
                case "chuva":
                    dc.PushTransform(Inclina);
                    foreach (var p in _p) dc.DrawImage(_imgs[p.I], new Rect(p.X - 0.6, p.Y - p.T, 1.2, p.T));
                    dc.Pop();
                    dc.DrawGeometry(Agua, null, Onda(L - 4.5, 0.8, 0.5, _t * 4));
                    break;
                case "folhas":
                    foreach (var p in _p)
                    {
                        double sn = Math.Sin(_t * 1.6 + p.F);
                        Folhas.DesenharFolha(dc, _imgs[p.I], p.X, p.Y, p.T, 30 * sn + p.G * 0.1, 0.85 + 0.15 * Math.Cos(p.F + sn), 1);
                    }
                    break;
                default:
                    foreach (var p in _p)
                        Vagalumes.Inseto(dc, _corpo, _img, p.X, p.Y, p.T, p.Ang, Vagalumes.Pisca(p.G), Math.Sin(_t * 38 + p.F) > 0 ? 0 : 1, 1);
                    break;
            }
            dc.DrawRoundedRectangle(null, Contorno, new Rect(0.5, 0.5, L - 1, L - 1), 8.5, 8.5);
        }

        /// <summary>A faixa de baixo (monte ou poça) com a beira levemente ondulada.</summary>
        static Geometry Onda(double y, double amp, double freq, double fase)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(0, L), true, true);
                for (double x = 0; x <= L; x += 2)
                    ctx.LineTo(new Point(x, y + amp * Math.Sin(x * freq + fase)), true, true);
                ctx.LineTo(new Point(L, L), true, true);
            }
            g.Freeze();
            return g;
        }
    }
}
