using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// O que se faz com o mouse em cima do projeto: mover, esticar e girar a moldura escolhida, recortar, censurar, pintar e situar máscaras. Aqui
    /// só ficam os contornos e as alças; a imagem é da <see cref="PhotoCanvas"/>.
    /// </summary>
    sealed partial class CanvasEditor : FrameworkElement
    {
        const double Alca = 5, Perto = 9, LongeDoCanto = 20;
        readonly UtiloFotosViewModel _m; readonly PhotoCanvas _tela;
        enum Gesto { Nada, Mover, Esticar, Girar, Linha, Recorte, MoverRecorte, Caixa, Pincel, MascaraA, MascaraB, MascaraC }
        Gesto _g; Point _de; int _qual; Camada _antes; Recorte _antesR; Mascara _antesM; bool _andou; Point _mouse = new(-1, -1); List<Ponto> _traco; Rect? _caixa; Ponto _pontoAntes;
        double? _guiaX, _guiaY;

        /// <summary>O tamanho do pincel da vez, como fração do lado menor da foto.</summary>
        public double Pincel { get; set; } = 0.06;
        /// <summary>Censura com o pincel em vez de caixas.</summary>
        public bool CensuraComPincel { get; set; }
        public double Forca { get; set; } = 50; public string CorDaTarja { get; set; } = "#000000";
        public bool PincelApaga { get; set; }
        bool _censurada; /// <summary>Pinta de leve tudo o que está censurado na foto escolhida. Só na tela.</summary>
        public bool MostrarCensura { get => _censurada; set { _censurada = value; InvalidateVisual(); } }
        bool _mostra = true; public bool MostrarMascara { get => _mostra; set { _mostra = value; _tela.Atualizar(); } }
        public event Action<string> Diz; public event Action<string> EditarTexto;

        public CanvasEditor(UtiloFotosViewModel m, PhotoCanvas tela) { _m = m; _tela = tela; ClipToBounds = true; }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => _m.Aberto ? new PointHitTestResult(this, p.HitPoint) : null;

        // ------------------------------------------------ contas ------------------------------------------------

        (double W, double H) Foto(Camada c) => _m.Fotos.De(c.Imagem) is { } f ? (f.W, f.H) : (1, 1);
        /// <summary>De um ponto da tela para uma fração da foto, passando pelo lugar, pelo recorte e pela lente.</summary>
        Ponto NaFoto(Camada c, Point p) { var (w, h) = Foto(c); var m = _tela.NoProjeto(p); var q = Geometria.ParaFoto(c, w, h).De(m); q = Geometria.Lente(q.X, q.Y, w, h, c.Ajustes.Distorcao); return new(q.X / w, q.Y / h); }
        Point DaFoto(Camada c, double u, double v) { var (w, h) = Foto(c); var q = Geometria.LenteDeVolta(u * w, v * h, w, h, c.Ajustes.Distorcao); return _tela.NaTela(Geometria.ParaFoto(c, w, h).Volta().De(q)); }
        Point DaCamada(Camada c, double x, double y) => _tela.NaTela(Geometria.ParaCamada(c).Volta().De(x, y));
        Ponto NaCamada(Camada c, Point p) => Geometria.ParaCamada(c).De(_tela.NoProjeto(p));
        /// <summary>Pixels de tela por fração do lado menor da foto.</summary>
        double RaioNaTela(Camada c, double raio) { var (w, h) = Foto(c); return raio * Math.Min(w, h) / Geometria.ParaFoto(c, w, h).Tamanho * _tela.Escala; }

        // os oito pontos da moldura: cantos (0 a 3) e meios dos lados (4 a 7)
        static readonly (double X, double Y)[] Pontos = { (0, 0), (1, 0), (1, 1), (0, 1), (0.5, 0), (1, 0.5), (0.5, 1), (0, 0.5) };
        Point Alca_(Camada c, int i) => DaCamada(c, Pontos[i].X * c.W, Pontos[i].Y * c.H);
        Point Giro_(Camada c, int i) { double f = LongeDoCanto / _tela.Escala / Math.Sqrt(2); var (x, y) = Pontos[i]; return DaCamada(c, x * c.W + (x == 0 ? -f : f), y * c.H + (y == 0 ? -f : f)); }

        Camada Debaixo(Point p)
        {
            var w = _tela.NoProjeto(p);
            foreach (var c in _m.Atual.Camadas.Reverse())
            {
                if (!c.Visivel) continue; if (!Dentro(c, w, 0)) continue;
                // uma moldura vazia deixa clicar no que se vê através dela
                if (c.Tipo == TipoDeCamada.Moldura && c.Cor == null && c.Id != _m.CamadaId) { double g = Math.Max(c.Espessura, 8 / _tela.Escala); var q = Geometria.ParaCamada(c).De(w); if (q.X > g && q.Y > g && q.X < c.W - g && q.Y < c.H - g) continue; }
                return c;
            }
            return null;
        }
        static bool Dentro(Camada c, Ponto w, double folga) { var q = Geometria.ParaCamada(c).De(w); return q.X >= -folga && q.Y >= -folga && q.X <= c.W + folga && q.Y <= c.H + folga; }

        // ------------------------------------------------ mouse ------------------------------------------------

        (Gesto, int) Alvo(Point p)
        {
            if (_tela.Linha is { } x && Math.Abs(p.X - x) < 7) return (Gesto.Linha, 0);
            if (_m.Mao == Mao.Recortar) return AlvoDoRecorte(p);
            if (_m.Mao is Mao.Tarja or Mao.Desfocar or Mao.Pixelar) return (CensuraComPincel ? Gesto.Pincel : Gesto.Caixa, 0);
            if (_m.Mao is Mao.PincelDaMascara or Mao.Apagador) return (Gesto.Pincel, 0);
            if (_m.Mascara is { Tipo: not TipoDeMascara.Pincel } k && _m.Camada is { } cm) { var (a, b, c2) = AlcasDaMascara(cm, k); if ((p - b).Length < Perto + 2) return (Gesto.MascaraB, 0); if (c2 is { } z && (p - z).Length < Perto + 2) return (Gesto.MascaraC, 0); if ((p - a).Length < Perto + 2) return (Gesto.MascaraA, 0); }
            if (_m.Camada is not { Presa: false, Visivel: true } c) return (Gesto.Nada, 0);
            for (int i = 0; i < 8; i++) if ((p - Alca_(c, i)).Length < Perto && (i < 4 || Math.Min(c.W, c.H) * _tela.Escala > 46)) return (Gesto.Esticar, i);
            for (int i = 0; i < 4; i++) if ((p - Giro_(c, i)).Length < Perto + 2) return (Gesto.Girar, i);
            return Dentro(c, _tela.NoProjeto(p), 0) ? (Gesto.Mover, 0) : (Gesto.Nada, 0);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e); if (!_m.Aberto || _tela.ComEspaco) return; _tela.Focus(); e.Handled = true; var p = e.GetPosition(this); _de = p; _andou = false; _m.Historico.Fechar();
            if (e.ClickCount == 2 && _m.Mao == Mao.Mover && Debaixo(p) is { Tipo: TipoDeCamada.Texto } t) { _m.Escolher(t.Id); EditarTexto?.Invoke(t.Id); return; }
            if (e.ClickCount == 2 && _m.Mao == Mao.Recortar) { _m.AplicarRecorte(); return; }
            (_g, _qual) = Alvo(p); _antes = _m.Camada; _antesR = _m.Rascunho; _antesM = _m.Mascara;
            if (_g is Gesto.Pincel or Gesto.Caixa && _antes == null) { _g = Gesto.Nada; return; }
            if (_g == Gesto.Pincel) { _traco = new() { NaFoto(_antes, p) }; _pontoAntes = _traco[0]; Pintar(); } else if (_g == Gesto.Caixa) _caixa = new Rect(p, p);
            CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); var p = _mouse = e.GetPosition(this);
            if (!IsMouseCaptured) { Ponteiro(); if (_m.Mao is Mao.PincelDaMascara or Mao.Apagador || CensuraComPincel && _m.Mao is Mao.Tarja or Mao.Desfocar or Mao.Pixelar) InvalidateVisual(); return; }
            if (!_andou) { if ((p - _de).Length < (_g is Gesto.Mover or Gesto.Nada ? 4 : 1)) return; _andou = true; }
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            switch (_g)
            {
                // arrastar no vazio, ou no que não está escolhido, anda pela tela
                case Gesto.Nada: _g = Gesto.Nada; ReleaseMouseCapture(); _tela.Agarrar(e); break;
                case Gesto.Linha: _tela.MoverLinha(p.X); break;
                case Gesto.Mover: Mover(p, shift); break;
                case Gesto.Esticar: Esticar(p, shift); break;
                case Gesto.Girar: Girar(p, shift); break;
                case Gesto.Recorte: case Gesto.MoverRecorte: Recortar(p, shift); break;
                case Gesto.Caixa: _caixa = new Rect(_de, p); InvalidateVisual(); break;
                case Gesto.Pincel: Passar(p); break;
                case Gesto.MascaraA: case Gesto.MascaraB: case Gesto.MascaraC: MoverMascara(p, shift); break;
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e); if (!IsMouseCaptured) return; e.Handled = true; var g = _g; bool andou = _andou; var p = e.GetPosition(this); var caixa = _caixa; _g = Gesto.Nada; _caixa = null; _guiaX = _guiaY = null; ReleaseMouseCapture(); _m.Historico.Fechar();
            if (g == Gesto.Caixa) { if (caixa is { Width: > 4, Height: > 4 } r) Censurar(r); } else if (g == Gesto.Pincel) _traco = null;
            else if (!andou && g is Gesto.Nada or Gesto.Mover && _m.Mao == Mao.Mover) { var c = Debaixo(p); if (c?.Id != _m.CamadaId) _m.Escolher(c?.Id); }
            InvalidateVisual(); Ponteiro();
        }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (_g != Gesto.Nada && _g != Gesto.Pincel) _g = Gesto.Nada; _caixa = null; _guiaX = _guiaY = null; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _mouse = new(-1, -1); InvalidateVisual(); }

        /// <summary>O Esc no meio de um gesto: volta ao que era. Verdadeiro: havia um.</summary>
        public bool Desistir()
        {
            if (_g is Gesto.Nada) return false; var g = _g; _g = Gesto.Nada; _caixa = null; _traco = null; if (IsMouseCaptured) ReleaseMouseCapture();
            if (g is Gesto.Recorte or Gesto.MoverRecorte) _m.Rascunhar(_antesR); else if (_andou && _antes != null && g is Gesto.Mover or Gesto.Esticar or Gesto.Girar or Gesto.MascaraA or Gesto.MascaraB or Gesto.MascaraC) _m.Mudar(_antes, "gesto", _ => _antes);
            _m.Historico.Fechar(); InvalidateVisual(); return true;
        }

        public void Ponteiro()
        {
            if (_tela.ComEspaco) { Cursor = Cursors.SizeAll; return; } if (_mouse.X < 0) return; var (g, i) = Alvo(_mouse);
            Cursor = g switch
            {
                Gesto.Linha => Cursors.SizeWE, Gesto.Girar => Cursors.Hand, Gesto.Mover or Gesto.MoverRecorte => Cursors.SizeAll, Gesto.Caixa => Cursors.Cross, Gesto.Pincel => Cursors.None, Gesto.MascaraA => Cursors.SizeAll, Gesto.MascaraB or Gesto.MascaraC => Cursors.Hand,
                Gesto.Esticar => Seta(i, _m.Camada?.Giro ?? 0), Gesto.Recorte => Seta(i, _m.Camada?.Giro ?? 0), _ => Cursors.Arrow,
            };
        }
        static Cursor Seta(int i, double giro)
        {
            double a = i switch { 0 or 2 => 45, 1 or 3 => 135, 4 or 6 => 90, _ => 0 } + giro; a = (a % 180 + 180) % 180;
            return a < 22.5 || a >= 157.5 ? Cursors.SizeWE : a < 67.5 ? Cursors.SizeNWSE : a < 112.5 ? Cursors.SizeNS : Cursors.SizeNESW;
        }

        // ------------------------------------------------ mover, esticar e girar ------------------------------------------------

        void Mover(Point p, bool shift)
        {
            double dx = (p.X - _de.X) / _tela.Escala, dy = (p.Y - _de.Y) / _tela.Escala; if (shift) { if (Math.Abs(dx) > Math.Abs(dy)) dy = 0; else dx = 0; }
            var t = _m.Atual.Tela; var b = _antes.Contorno(); double x = b.X + dx, y = b.Y + dy, ima = 6 / _tela.Escala; _guiaX = _guiaY = null;
            // encosta nas beiradas e no meio do projeto
            (double De, double Para)[] xs = { (x, t.X), (x + b.W / 2, t.X + t.W / 2), (x + b.W, t.Direita) }, ys = { (y, t.Y), (y + b.H / 2, t.Y + t.H / 2), (y + b.H, t.Embaixo) };
            var mx = xs.MinBy(q => Math.Abs(q.De - q.Para)); if (Math.Abs(mx.De - mx.Para) < ima) { dx += mx.Para - mx.De; _guiaX = mx.Para; } else dx = Math.Round(_antes.X + dx) - _antes.X;
            var my = ys.MinBy(q => Math.Abs(q.De - q.Para)); if (Math.Abs(my.De - my.Para) < ima) { dy += my.Para - my.De; _guiaY = my.Para; } else dy = Math.Round(_antes.Y + dy) - _antes.Y;
            _m.Mudar(_antes, "gesto", c => c with { X = _antes.X + dx, Y = _antes.Y + dy });
        }

        /// <summary>O canto (ou o lado) oposto fica parado, também com a moldura girada. Sem Shift, livre; com Shift, na mesma proporção.</summary>
        void Esticar(Point p, bool shift)
        {
            var a = _antes; var (px, py) = Pontos[_qual]; var q = NaCamadaDe(a, p); double sx = px == 0 ? -1 : px == 1 ? 1 : 0, sy = py == 0 ? -1 : py == 1 ? 1 : 0;
            double w = sx == 0 ? a.W : sx > 0 ? q.X : a.W - q.X, h = sy == 0 ? a.H : sy > 0 ? q.Y : a.H - q.Y; bool texto = a.Tipo == TipoDeCamada.Texto;
            if (shift) { double k = sx == 0 ? h / a.H : sy == 0 ? w / a.W : Math.Max(w / a.W, h / a.H); w = a.W * k; h = a.H * k; }
            w = Math.Max(4, w); h = Math.Max(4, h); if (a.Giro == 0) { w = Math.Max(1, Math.Round(w)); h = Math.Max(1, Math.Round(h)); }
            var letra = a.Letra; if (texto) { if (shift) { letra = letra with { Corpo = Math.Max(4, letra.Corpo * w / a.W) }; h = TextLayout.Altura(letra, w); } else { w = Math.Max(letra.Corpo, w); h = TextLayout.Altura(letra, w); } }
            // o ponto parado, dentro da caixa de antes e da nova
            double fx = sx > 0 ? 0 : sx < 0 ? 1 : 0.5, fy = sy > 0 ? 0 : sy < 0 ? 1 : 0.5; var fixo = Geometria.ParaCamada(a).Volta().De(fx * a.W, fy * a.H); var n = a with { W = w, H = h, Letra = letra }; var agora = Geometria.ParaCamada(n).Volta().De(fx * w, fy * h);
            _m.Mudar(a, "gesto", c => n with { X = n.X + fixo.X - agora.X, Y = n.Y + fixo.Y - agora.Y });
        }
        Ponto NaCamadaDe(Camada a, Point p) => Geometria.ParaCamada(a).De(_tela.NoProjeto(p));

        void Girar(Point p, bool shift)
        {
            var c = _tela.NaTela(_antes.Centro); double g = _antes.Giro + (Math.Atan2(p.Y - c.Y, p.X - c.X) - Math.Atan2(_de.Y - c.Y, _de.X - c.X)) * 180 / Math.PI; g = (g % 360 + 540) % 360 - 180;
            double perto = Math.Round(g / 90) * 90; if (shift) g = Math.Round(g / 15) * 15; else if (Math.Abs(g - perto) < 2) g = perto; g = Math.Round(g, 1); if (g == -180) g = 180; _m.Mudar(_antes, "gesto", x => x with { Giro = g });
        }

        // ------------------------------------------------ recorte ------------------------------------------------

        Point DoRecorte(Camada s, double x, double y) => DaCamada(s, x * s.W, y * s.H);
        (Gesto, int) AlvoDoRecorte(Point p)
        {
            if (_m.SemRecorte() is not { } s || _m.Rascunho is not { } r) return (Gesto.Nada, 0);
            for (int i = 0; i < 8; i++) if ((p - DoRecorte(s, r.X + Pontos[i].X * r.W, r.Y + Pontos[i].Y * r.H)).Length < Perto + 3) return (Gesto.Recorte, i);
            var q = NaCamada(s, p); double u = q.X / s.W, v = q.Y / s.H; return u > r.X && v > r.Y && u < r.X + r.W && v < r.Y + r.H ? (Gesto.MoverRecorte, 0) : (Gesto.Nada, 0);
        }
        void Recortar(Point p, bool shift)
        {
            if (_m.SemRecorte() is not { } s) return; var r = _antesR; var q = NaCamada(s, p); var d = NaCamada(s, _de); double dx = (q.X - d.X) / s.W, dy = (q.Y - d.Y) / s.H;
            if (_g == Gesto.MoverRecorte) { _m.Rascunhar(r with { X = Math.Clamp(r.X + dx, 0, 1 - r.W), Y = Math.Clamp(r.Y + dy, 0, 1 - r.H) }); return; }
            var (px, py) = Pontos[_qual]; double x0 = r.X, y0 = r.Y, x1 = r.X + r.W, y1 = r.Y + r.H, mw = 8 / s.W, mh = 8 / s.H;
            if (px == 0) x0 = Math.Clamp(x0 + dx, 0, x1 - mw); else if (px == 1) x1 = Math.Clamp(x1 + dx, x0 + mw, 1); if (py == 0) y0 = Math.Clamp(y0 + dy, 0, y1 - mh); else if (py == 1) y1 = Math.Clamp(y1 + dy, y0 + mh, 1);
            double? prop = _m.Proporcao is var (pa, pb) ? (double)pa / pb : (shift ? r.W * s.W / (r.H * s.H) : null);
            if (prop is { } k)
            {
                // em frações: a largura que corresponde a esta altura
                double f = k * s.H / s.W, w = x1 - x0, h = y1 - y0; if (px == 0.5) w = h * f; else if (py == 0.5) h = w / f; else if (w / h > f) w = h * f; else h = w / f;
                double ax = px == 0 ? x1 : px == 1 ? x0 : (r.X + r.W / 2), ay = py == 0 ? y1 : py == 1 ? y0 : (r.Y + r.H / 2), cabeW = px == 0 ? ax : px == 1 ? 1 - ax : 2 * Math.Min(ax, 1 - ax), cabeH = py == 0 ? ay : py == 1 ? 1 - ay : 2 * Math.Min(ay, 1 - ay), e = Math.Min(1, Math.Min(cabeW / w, cabeH / h)); w *= e; h *= e;
                x0 = px == 0 ? ax - w : px == 1 ? ax : ax - w / 2; y0 = py == 0 ? ay - h : py == 1 ? ay : ay - h / 2; x1 = x0 + w; y1 = y0 + h;
            }
            _m.Rascunhar(r with { X = x0, Y = y0, W = x1 - x0, H = y1 - y0 });
        }

        // ------------------------------------------------ censura e pincéis ------------------------------------------------

        void Censurar(Rect r)
        {
            // os quatro cantos na foto: com ela girada ou torta, a caixa guardada cobre todos
            var c = _m.Camada; var q = new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft, new(r.X + r.Width / 2, r.Y), new Point(r.Right, r.Y + r.Height / 2), new(r.X + r.Width / 2, r.Bottom), new(r.X, r.Y + r.Height / 2) }.Select(p => NaFoto(c, p)).ToArray();
            double x0 = Math.Clamp(q.Min(p => p.X), 0, 1), y0 = Math.Clamp(q.Min(p => p.Y), 0, 1), x1 = Math.Clamp(q.Max(p => p.X), 0, 1), y1 = Math.Clamp(q.Max(p => p.Y), 0, 1); if (x1 - x0 <= 0 || y1 - y0 <= 0) { Diz?.Invoke("Desenhe a caixa em cima da foto escolhida."); return; }
            _m.Mudar(c, null, x => x with { Censuras = x.Censuras.Mais(new Censura { Tipo = TipoDaMao, Forca = Forca, Cor = CorDaTarja, X = x0, Y = y0, W = x1 - x0, H = y1 - y0 }) });
        }
        TipoDeCensura TipoDaMao => _m.Mao switch { Mao.Desfocar => TipoDeCensura.Desfoque, Mao.Pixelar => TipoDeCensura.Pixelar, _ => TipoDeCensura.Tarja };

        void Passar(Point p)
        {
            var q = NaFoto(_antes, p); var (w, h) = Foto(_antes); double dx = (q.X - _pontoAntes.X) * w, dy = (q.Y - _pontoAntes.Y) * h; if (Math.Sqrt(dx * dx + dy * dy) < Pincel * Math.Min(w, h) * 0.12) { InvalidateVisual(); return; }
            _pontoAntes = q; _traco.Add(q); Pintar(); InvalidateVisual();
        }
        /// <summary>O traço em andamento entra já no projeto: o efeito aparece enquanto se pinta.</summary>
        void Pintar()
        {
            var t = new Traco { Pontos = new(_traco.ToArray()), Raio = Pincel / 2, Apaga = PincelApaga }; var a = _antes;
            if (_m.Mao == Mao.Apagador) { _m.MarcarApagar(_traco.Count == 1 ? _m.Apagar.Mais(t with { Apaga = false }) : _m.Apagar.Em(_m.Apagar.Count - 1, t with { Apaga = false })); return; }
            if (_m.Mao == Mao.PincelDaMascara) { var id = _antesM?.Id; var antes = _antesM; if (id != null) _m.MudarMascara("pincel" + a.Id, m => m with { Tracos = antes.Tracos.Mais(t) }); return; }
            var nova = _traco.Count == 1 ? new Censura { Tipo = TipoDaMao, Forca = Forca, Cor = CorDaTarja } : _m.Camada.Censuras[^1]; _m.Mudar(a, "pincel", c => c with { Censuras = a.Censuras.Mais(nova with { Traco = t with { Apaga = false } }) });
        }

        // ------------------------------------------------ máscaras ------------------------------------------------

        (Point A, Point B, Point? C) AlcasDaMascara(Camada c, Mascara k) => k.Tipo == TipoDeMascara.Linear ? (DaFoto(c, k.A.X, k.A.Y), DaFoto(c, k.B.X, k.B.Y), null) : (DaFoto(c, k.A.X, k.A.Y), DaFoto(c, k.A.X + k.B.X, k.A.Y), DaFoto(c, k.A.X, k.A.Y + k.B.Y));
        void MoverMascara(Point p, bool shift)
        {
            var q = NaFoto(_antes, p); var k = _antesM; var (w, h) = Foto(_antes); double r = 0.01;
            _m.MudarMascara("gesto", m => _g switch
            {
                Gesto.MascaraA => k.Tipo == TipoDeMascara.Linear ? m with { A = q, B = new(k.B.X + q.X - k.A.X, k.B.Y + q.Y - k.A.Y) } : m with { A = q },
                Gesto.MascaraB => k.Tipo == TipoDeMascara.Linear ? m with { B = q } : m with { B = new(Math.Max(r, Math.Abs(q.X - k.A.X)), shift ? Math.Max(r, Math.Abs(q.X - k.A.X) * w / h) : k.B.Y) },
                _ => m with { B = new(shift ? Math.Max(r, Math.Abs(q.Y - k.A.Y) * h / w) : k.B.X, Math.Max(r, Math.Abs(q.Y - k.A.Y))) },
            });
        }
    }
}
