using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// A página pronta, com o que vai por cima: as caixas das palavras lidas, as células das tabelas e as assinaturas, que se arrastam e
    /// mudam de tamanho sempre por igual. O lugar é guardado em frações da página, então o arquivo sai como a tela mostra.
    /// </summary>
    sealed class ResultPane : DocumentPane
    {
        const double Quina = 5, Pega = 13, X = 10;
        enum Parte { Nada, Corpo, Canto, Fechar }

        Pagina _p;
        Selo _sel, _sobre;
        Parte _parte, _pega;
        int _canto;
        Vector _folga;
        (double Cx, double Cy, double L) _antes;
        readonly Dictionary<Selo, (int Largura, BitmapSource Imagem)> _imagens = new();
        bool _palavras, _tabelas;

        public ResultPane(ViewportState v) : base(v) { }

        public Pagina Pagina { get => _p; set { if (_p == value) return; Largar(); _p = value; _sel = _sobre = null; _imagens.Clear(); InvalidateVisual(); } }
        public bool MostrarPalavras { get => _palavras; set { _palavras = value; InvalidateVisual(); } }
        public bool MostrarTabelas { get => _tabelas; set { _tabelas = value; InvalidateVisual(); } }
        public Selo Escolhido { get => _sel; set { if (_sel == value) return; _sel = value; InvalidateVisual(); Escolheu?.Invoke(); } }

        /// <summary>Uma assinatura mudou, entrou ou saiu.</summary>
        public event Action Mudou;
        public event Action Escolheu;

        double Proporcao => Quadro == null ? 1 : 1 / Quadro.Aspecto;
        /// <summary>Altura dividida pela largura da página pronta.</summary>
        public double ProporcaoDaPagina => Proporcao;

        /// <summary>A imagem num tamanho perto do que vai para a tela, refeita só quando o zoom passa do dobro ou da metade.</summary>
        BitmapSource Imagem(Selo s, double largura)
        {
            int quer = (int)Math.Pow(2, Math.Ceiling(Math.Log2(Math.Clamp(largura * Densidade, 32, 2048))));
            if (_imagens.TryGetValue(s, out var b) && b.Largura == quer) return b.Imagem;
            return (_imagens[s] = (quer, SignatureService.Abrir(s.Png, quer))).Imagem;
        }
        /// <summary>O texto de uma data mudou: a imagem é outra.</summary>
        public void Trocou(Selo s) { _imagens.Remove(s); InvalidateVisual(); }

        // ---------------- desenhar ----------------

        protected override void Por(DrawingContext d, Rect r)
        {
            if (_p == null) return;
            if (_p.Leitura is { } l)
            {
                if (_tabelas)
                    foreach (var t in l.Tabelas)
                    {
                        for (int y = 0; y < t.Linhas; y++)
                            for (int x = 0; x < t.Colunas; x++)
                                if (t.Ocupa[y, x] > 0) d.DrawRectangle(Tinta(Color.FromArgb(y == 0 ? (byte)0x40 : (byte)0x24, 0x2F, 0x9B, 0xFF)), Pena(Color.FromArgb(0x90, 0x1E, 0x7F, 0xE0), 1), NaTela(t.Celula(y, x)));
                        d.DrawRectangle(null, Pena(Color.FromRgb(0x1E, 0x7F, 0xE0), 1.6), NaTela(t.Caixa));
                    }
                if (_palavras)
                    foreach (var i in l.Linhas)
                        foreach (var w in i.Palavras) { var c = NaTela(w.Caixa); c.Inflate(1, 1); d.DrawRoundedRectangle(Tinta(Color.FromArgb(0x1C, 0x2F, 0x9B, 0xFF)), Pena(Color.FromArgb(0xA0, 0x1E, 0x7F, 0xE0), 1), c, 2, 2); }
            }
            foreach (var s in _p.Selos)
            {
                var c = NaTela(s.Lugar(Proporcao));
                d.PushClip(new RectangleGeometry(r)); d.DrawImage(Imagem(s, c.Width), c); d.Pop();
                if (s != _sel && s != _sobre) continue;
                if (s == _sel) c = Moldura(c);
                d.DrawRectangle(Tinta(Color.FromArgb(0x10, Azul.R, Azul.G, Azul.B)), Pena(s == _sel ? Color.FromRgb(0x1E, 0x7F, 0xE0) : Color.FromArgb(0x90, 0x1E, 0x7F, 0xE0), 1.2), c);
                if (s != _sel) continue;
                foreach (var q in Quinas(c)) d.DrawEllipse(Tinta(Colors.White), Pena(Color.FromRgb(0x1E, 0x7F, 0xE0), 1.6), q, Quina, Quina);
                var f = BotaoX(c); bool vivo = _parte == Parte.Fechar;
                d.DrawEllipse(Tinta(vivo ? Color.FromRgb(0xE8, 0x48, 0x3F) : Color.FromRgb(0x2C, 0x2C, 0x2C)), Pena(Color.FromArgb(0x60, 255, 255, 255), 1), f, X, X);
                var b = Pena(Colors.White, 1.4); d.DrawLine(b, f + new Vector(-3.2, -3.2), f + new Vector(3.2, 3.2)); d.DrawLine(b, f + new Vector(3.2, -3.2), f + new Vector(-3.2, 3.2));
            }
        }

        /// <summary>A moldura de uma assinatura pequena é maior que ela: as quatro bolinhas não se amontoam em cima da tinta.</summary>
        static Rect Moldura(Rect c) { c.Inflate(Math.Max(0, (34 - c.Width) / 2), Math.Max(0, (26 - c.Height) / 2)); return c; }
        static Point[] Quinas(Rect c) => new[] { c.TopLeft, c.TopRight, c.BottomRight, c.BottomLeft };
        static Point BotaoX(Rect c) => new(c.Right + 6, c.Top - 14);

        // ---------------- mouse ----------------

        (Selo, Parte, int) Em(Point p)
        {
            if (_p == null || Quadro == null) return default;
            if (_sel != null && _p.Selos.Contains(_sel))
            {
                var c = Moldura(NaTela(_sel.Lugar(Proporcao)));
                if ((BotaoX(c) - p).Length <= X + 2) return (_sel, Parte.Fechar, 0);
                var q = Quinas(c); for (int i = 0; i < 4; i++) if ((q[i] - p).Length <= Pega) return (_sel, Parte.Canto, i);
            }
            for (int i = _p.Selos.Count - 1; i >= 0; i--) { var c = NaTela(_p.Selos[i].Lugar(Proporcao)); c.Inflate(3, 3); if (c.Contains(p)) return (_p.Selos[i], Parte.Corpo, 0); }
            return default;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.Handled || Espaco) return;
            var p = e.GetPosition(this);
            var (s, parte, i) = Em(p);
            Escolhido = s;
            if (s == null) return;
            e.Handled = true;
            if (parte == Parte.Fechar) { Remover(s); return; }
            _pega = parte; _canto = i; _antes = (s.Cx, s.Cy, s.L); Arraste.Ocupado = true;
            _folga = (parte == Parte.Canto ? Quinas(NaTela(s.Lugar(Proporcao)))[i] : NaTela(new Ponto(s.Cx, s.Cy))) - p;
            CaptureMouse(); InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Puxando) return;
            var p = e.GetPosition(this);
            if (_pega == Parte.Nada)
            {
                var (s, parte, i) = Espaco ? default : Em(p);
                if (s != _sobre || parte != _parte) { _sobre = s; _parte = parte; InvalidateVisual(); }
                Cursor = Espaco ? Cursors.SizeAll : parte switch { Parte.Canto => i % 2 == 0 ? Cursors.SizeNWSE : Cursors.SizeNESW, Parte.Corpo => Cursors.SizeAll, Parte.Fechar => Cursors.Hand, _ => null };
                return;
            }
            var r = Lugar; p += _folga;
            if (_pega == Parte.Corpo)
            {
                var c = NaPagina(p);
                // o meio dela nunca sai da página
                _sel.Cx = Math.Clamp(c.X, 0, 1); _sel.Cy = Math.Clamp(c.Y, 0, 1);
            }
            else
            {
                // a quina oposta fica parada; a proporção não muda
                double w0 = _antes.L * r.Width, h0 = w0 / _sel.Aspecto; int sx = _canto is 1 or 2 ? 1 : -1, sy = _canto >= 2 ? 1 : -1;
                var fixo = NaTela(new Ponto(_antes.Cx, _antes.Cy)) - new Vector(sx * w0 / 2, sy * h0 / 2);
                double w = Math.Clamp(Math.Max(sx * (p.X - fixo.X), sy * (p.Y - fixo.Y) * _sel.Aspecto), Math.Max(12, r.Width * 0.015), r.Width * 1.2), h = w / _sel.Aspecto;
                var c = NaPagina(new Point(fixo.X + sx * w / 2, fixo.Y + sy * h / 2));
                _sel.L = w / r.Width; _sel.Cx = c.X; _sel.Cy = c.Y;
            }
            InvalidateVisual();
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (_pega != Parte.Nada && e.ChangedButton == MouseButton.Left) { e.Handled = true; Largar(); return; }
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); if (_pega == Parte.Nada && _sobre != null) { _sobre = null; _parte = Parte.Nada; Cursor = null; InvalidateVisual(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); Largar(); }

        void Largar()
        {
            if (_pega == Parte.Nada) return;
            _pega = Parte.Nada; Arraste.Ocupado = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual(); Mudou?.Invoke();
        }

        public bool Desistir()
        {
            if (_pega == Parte.Nada) return false;
            (_sel.Cx, _sel.Cy, _sel.L) = _antes; Largar();
            return true;
        }

        // ---------------- pôr e tirar ----------------

        /// <summary>Põe uma assinatura ou data na página: no ponto pedido ou, sem ele, no meio do que está à vista, mais para baixo.</summary>
        public void Pousar(Selo s, Point? em = null)
        {
            if (_p == null || Quadro == null) return;
            var c = NaPagina(em ?? new Point(ActualWidth / 2, ActualHeight * 0.72));
            s.Cx = Math.Clamp(c.X, s.L / 2, 1 - s.L / 2); s.Cy = Math.Clamp(c.Y, 0.03, 0.97);
            // duas no mesmo lugar: a nova sai um pouco para o lado
            foreach (var o in _p.Selos) if (Math.Abs(o.Cx - s.Cx) < 0.01 && Math.Abs(o.Cy - s.Cy) < 0.01) { s.Cx = Math.Min(1, s.Cx + 0.03); s.Cy = Math.Min(1, s.Cy + 0.03); }
            _p.Selos.Add(s); Escolhido = s; Mudou?.Invoke();
        }

        public void Remover(Selo s)
        {
            if (_p == null || !_p.Selos.Remove(s)) return;
            _imagens.Remove(s); if (_sobre == s) _sobre = null; _parte = Parte.Nada; Cursor = null;
            if (_sel == s) Escolhido = null;
            InvalidateVisual(); Mudou?.Invoke();
        }
    }
}
