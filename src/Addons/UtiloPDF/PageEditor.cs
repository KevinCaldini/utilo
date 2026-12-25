using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// A camada de cima das páginas: desenhar com a ferramenta na mão, escolher, mover, esticar e escrever. Enquanto o mouse está apertado o
    /// documento não muda: a cópia sendo mexida é desenhada aqui e só entra no histórico quando a pessoa solta.
    /// </summary>
    sealed class PageEditor : Canvas
    {
        const double Alca = 5, Folga = 6;

        readonly UtiloPdfViewModel _m; readonly PdfViewport _v;
        readonly TextBox _caixa;
        Item _temp, _velho;                 // a cópia na mão e a original dela (nula: é um objeto novo)
        string _folha; Point _de; (int X, int Y) _alca; bool _mexeu, _movendo;
        List<double> _risco;                // o caminho do lápis, em frações da página
        bool _escrevendo, _quieto;
        string _sobre;

        /// <summary>O clique com "Capturar fonte" ligado: página de origem e o ponto dela.</summary>
        public event Action<Folha, double, double> Capturou;

        public PageEditor(UtiloPdfViewModel m, PdfViewport v)
        {
            _m = m; _v = v; Background = Brushes.Transparent; ClipToBounds = true;
            _caixa = Kit.Estilo(new TextBox { Visibility = Visibility.Collapsed, MaxLength = 20000 }, "EditorNaPagina");
            _caixa.TextChanged += (_, __) => { if (_escrevendo && !_quieto) { _temp = Forma.Medir(_temp with { Texto = _caixa.Text }, _m.Atual.De(_folha)); Seguir(); } };
            _caixa.LostKeyboardFocus += (_, e) => { if (_escrevendo && IsVisible && e.NewFocus != null) Concluir(); };
            Children.Add(_caixa);
            _m.Escolheu += () => { if (_escrevendo && (_velho != null ? _m.ItemId != _velho.Id : _m.Ferramenta != _temp.Tipo)) Concluir(); Ponteiro(); InvalidateVisual(); };
            _m.EstiloMudou += () => { if (_escrevendo && _velho == null) { _temp = _temp with { E = _m.EstiloDe(_temp.Tipo) }; Vestir(); } };
            _m.Mudou += _ =>
            {
                // a cor trocada no painel no meio da escrita: vale para o que está sendo escrito
                if (_escrevendo && _velho != null) { if (_m.Escolhido is { } i && i.Id == _velho.Id) { _velho = i; _temp = _temp with { E = i.E }; Vestir(); } else Largar(); }
                InvalidateVisual();
            };
            MouseLeave += (_, __) => { if (_sobre != null) { _sobre = null; InvalidateVisual(); } };
        }

        /// <summary>O objeto que a página não deve desenhar, porque está na mão.</summary>
        public (string Folha, string Item)? Mexendo => _temp != null && _velho != null ? (_folha, _velho.Id) : null;
        public bool Escrevendo => _escrevendo;
        /// <summary>A caixa em que se escreve na página: trocar a cor no painel não a fecha.</summary>
        public bool EhCaixa(object el) => el == _caixa;

        // ---------------- contas ----------------

        Rect Tela(Item i, Folha f, Rect p) => new(p.X + i.X * p.Width, p.Y + i.Y * p.Height, i.W * p.Width, i.H * p.Height);
        static Item Caixa(Item i, Rect r, Folha f) => i with { X = r.X / f.W, Y = r.Y / f.H, W = r.Width / f.W, H = r.Height / f.H };

        IEnumerable<(int X, int Y)> Alcas(Item i)
        {
            if (i.Tipo == Tipo.Linha) { yield return (-1, -1); yield return (1, 1); yield break; }
            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) if ((x != 0 || y != 0) && !(i.Tipo == Tipo.Texto && x == 0)) yield return (x, y);
        }
        static Point Lugar(Item i, Rect r, (int X, int Y) a)
        {
            if (i.Tipo == Tipo.Linha) { int n = a.X < 0 ? 0 : 1; return new(r.X + i.Pontos[2 * n] * r.Width, r.Y + i.Pontos[2 * n + 1] * r.Height); }
            return new(r.X + (a.X + 1) / 2.0 * r.Width, r.Y + (a.Y + 1) / 2.0 * r.Height);
        }

        (int X, int Y)? AlcaEm(Point p)
        {
            if (_m.Escolhido is not { Preso: false } i || _v.Onde(_m.FolhaId) is not { } pg) return null;
            var r = Tela(i, _m.Folha, pg);
            foreach (var a in Alcas(i)) if ((Lugar(i, r, a) - p).Length <= Alca + 4) return a;
            return null;
        }

        /// <summary>O objeto de cima debaixo do ponto. Um desenho sem preenchimento só responde no traço.</summary>
        Item ItemEm(Point p, out Folha folha)
        {
            var (n, u, v, dentro) = _v.Em(p); folha = n < 0 ? null : _m.Atual.Folhas[n]; if (folha == null || !dentro) return null;
            var q = new Point(u * folha.W, v * folha.H); double perto = Folga / _v.Escala;
            foreach (var i in folha.Itens.Reverse())
            {
                var r = Forma.Caixa(i, folha); var com = Rect.Inflate(r, perto + i.E.Espessura / 2, perto + i.E.Espessura / 2); if (!com.Contains(q)) continue;
                if (i.Id == _m.ItemId) return i;
                if (i.Tipo is Tipo.Lapis or Tipo.Linha) { var c = Forma.Pontos(i, r); if (Toca(c, q, Math.Max(perto, i.E.Espessura / 2 + 2 / _v.Escala))) return i; continue; }
                if (i.Tipo is Tipo.Retangulo or Tipo.Arredondado or Tipo.Circulo && i.E.Fundo == null)
                {
                    var g = i.Tipo == Tipo.Circulo ? Forma.Oval(r) : i.Tipo == Tipo.Arredondado ? Forma.Arredondado(r, i.E.Raio) : Forma.Reta(r);
                    if (g.StrokeContains(new Pen(Brushes.Black, i.E.Espessura + 2 * perto), q)) return i; continue;
                }
                return i;
            }
            return null;
        }
        static bool Toca(Point[] c, Point q, double perto)
        {
            for (int n = 1; n < c.Length; n++)
            {
                var v = c[n] - c[n - 1]; double t = v.LengthSquared < 1e-9 ? 0 : Math.Clamp(Vector.Multiply(q - c[n - 1], v) / v.LengthSquared, 0, 1);
                if ((q - (c[n - 1] + v * t)).Length <= perto) return true;
            }
            return false;
        }

        // ---------------- mouse ----------------

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!_m.Aberto || _v.ComEspaco) return;
            e.Handled = true; bool escrevia = _escrevendo; Concluir(); _v.Focus();
            var p = e.GetPosition(this); var (n, u, v, dentro) = _v.Em(p); if (n < 0) return;
            var f = _m.Atual.Folhas[n];
            if (_m.Capturando) { if (dentro) { var (k, x, y) = f.Lugar(); Capturou?.Invoke(f, (u * f.W - x) / (f.De * k), (v * f.H - y) / (f.DeAltura * k)); } return; }

            _de = p; _mexeu = false; _movendo = false;
            if (_m.Ferramenta is { } t)
            {
                // o clique fora de um texto recém-escrito só o conclui
                if (!dentro || escrevia) { if (escrevia) _m.Pegar(null); return; }
                _folha = f.Id; _velho = null;
                _temp = new Item { Tipo = t, X = u, Y = v, E = _m.EstiloDe(t), Texto = t == Tipo.CampoBotao ? "Botão" : "", C = t >= Tipo.CampoTexto ? _m.CampoDe(t) : null, Livre = t == Tipo.Texto };
                if (t == Tipo.Lapis) { _risco = new() { u, v }; _temp = DoRisco(_temp); }
                if (t == Tipo.Linha) _temp = _temp with { Pontos = ImmutableArray.Create(0.0, 0, 1, 1) };
                CaptureMouse(); InvalidateVisual(); return;
            }
            if (AlcaEm(p) is { } a) { _alca = a; _folha = _m.FolhaId; _velho = _temp = _m.Escolhido; CaptureMouse(); return; }
            var i = ItemEm(p, out _);
            _m.Escolher(f.Id, i?.Id);
            if (i == null) { _v.Agarrar(e); return; }       // no vazio, arrastar anda pela página
            if (e.ClickCount == 2 && i.Tipo is Tipo.Texto or Tipo.Anotacao or Tipo.CampoBotao) { if (i.Tipo != Tipo.CampoBotao) Escrever(i, f.Id, false); return; }
            if (i.Preso) { _v.Agarrar(e); return; }
            _folha = f.Id; _velho = _temp = i; _movendo = true; CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            if (!IsMouseCaptured || _temp == null || _escrevendo) { Sobre(p); return; }
            if (!_mexeu && (p - _de).Length < 3) return;
            bool primeiro = !_mexeu; _mexeu = true;
            if (_v.Onde(_folha) is not { } pg || _m.Atual.De(_folha) is not { } f) return;
            double u = Math.Clamp((p.X - pg.X) / pg.Width, 0, 1), v = Math.Clamp((p.Y - pg.Y) / pg.Height, 0, 1), u0 = Math.Clamp((_de.X - pg.X) / pg.Width, 0, 1), v0 = Math.Clamp((_de.Y - pg.Y) / pg.Height, 0, 1);
            bool reto = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (_risco != null) { _risco.Add(u); _risco.Add(v); _temp = DoRisco(_temp); }
            else if (_movendo) _temp = _velho with { X = Math.Clamp(_velho.X + u - u0, Math.Min(0, 1 - _velho.W), Math.Max(0, 1 - _velho.W)), Y = Math.Clamp(_velho.Y + v - v0, Math.Min(0, 1 - _velho.H), Math.Max(0, 1 - _velho.H)) };
            else if (_velho == null) _temp = _temp.Tipo == Tipo.Linha ? Linha(_temp, new Point(u0 * f.W, v0 * f.H), new Point(u * f.W, v * f.H), f, reto) : _temp.Tipo == Tipo.Texto ? _temp with { X = Math.Min(u, u0), Y = Math.Min(v, v0), W = Math.Abs(u - u0), H = Math.Abs(v - v0), Livre = false } : Caixa(_temp, Novo(new Point(u0 * f.W, v0 * f.H), new Point(u * f.W, v * f.H), reto), f);
            else _temp = Esticar(_velho, f, new Point(u * f.W, v * f.H), reto);
            if (primeiro) _v.Atualizar();       // a página para de desenhar o original
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!IsMouseCaptured) return;
            e.Handled = true; var temp = _temp; var velho = _velho; bool mexeu = _mexeu; var risco = _risco;
            _temp = _velho = null; _risco = null; ReleaseMouseCapture();
            if (temp == null || _m.Atual.De(_folha) is not { } f) return;
            if (velho != null) { if (mexeu && temp != velho) _m.MudarItem(velho, temp); _v.Atualizar(); InvalidateVisual(); return; }
            var t = temp.Tipo;
            if (t == Tipo.Texto || t == Tipo.Anotacao)
            {
                if (!mexeu || temp.W * f.W < 20) temp = t == Tipo.Texto ? NoClique(temp, f) : Padrao(temp, f);
                Escrever(temp, f.Id, true); return;
            }
            // um clique sem arrastar põe o objeto no tamanho padrão dele; um desenho de menos de 3 pontos foi sem querer
            bool pequeno = t is not (Tipo.Lapis or Tipo.Linha) && (temp.W * f.W < 4 || temp.H * f.H < 4);
            if (temp.EhCampo && (!mexeu || pequeno)) temp = Padrao(temp, f);
            else if (!mexeu && t != Tipo.Lapis || t == Tipo.Linha && Math.Max(temp.W * f.W, temp.H * f.H) < 3 || pequeno) { InvalidateVisual(); return; }
            // lápis e tarja continuam na mão: quase sempre vem mais de um
            bool segue = t is Tipo.Lapis or Tipo.Tarja; _m.Por(f.Id, temp, !segue); InvalidateVisual();
        }
        /// <summary>O clique marca a linha das letras, não o topo da caixa.</summary>
        Item NoClique(Item i, Folha f)
        {
            var pg = _v.Onde(f.Id).Value;
            return i with { Livre = true, W = 0, H = 0, X = Math.Clamp((_de.X - pg.X) / pg.Width, 0, 1), Y = Math.Clamp((_de.Y - pg.Y) / pg.Height - i.E.Corpo * 0.6 / f.H, 0, 1) };
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (_temp != null && !_escrevendo) Desistir(); }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (!_m.Aberto) return;
            e.Handled = true; Concluir();
            var i = ItemEm(e.GetPosition(this), out var f); if (i == null) { _m.Pegar(null); return; }
            _m.Escolher(f.Id, i.Id);
            var l = new List<MenuDeContexto.Item>();
            if (i.Tipo is Tipo.Texto or Tipo.Anotacao) l.Add(new(Icone.Lapis, "Editar texto", () => Escrever(i, f.Id, false)));
            l.Add(new(Icone.Copiar, "Duplicar", () => _m.Duplicar(_m.Escolhido))); l.Add(new("\uE746", "Trazer para a frente", () => _m.Ordem(true), f.Itens.Length > 1)); l.Add(new("\uE747", "Enviar para trás", () => _m.Ordem(false), f.Itens.Length > 1)); l.Add(new(i.Preso ? "\uE785" : "\uE72E", i.Preso ? "Destravar" : "Travar", _m.Travar)); l.Add(new(Icone.Lixeira, "Excluir", _m.Tirar, !i.Preso));
            MenuDeContexto.Abrir(this, l);
        }

        void Sobre(Point p)
        {
            Ponteiro(p);
            var novo = _m.Aberto && _m.Ferramenta == null && !_m.Capturando ? ItemEm(p, out _)?.Id : null;
            if (novo != _sobre) { _sobre = novo; InvalidateVisual(); }
        }

        public void Ponteiro() => Ponteiro(Mouse.GetPosition(this));
        void Ponteiro(Point p)
        {
            Cursor = !_m.Aberto ? null : _v.ComEspaco ? Cursors.ScrollAll : _m.Capturando ? Cursors.Cross : _m.Ferramenta is { } t ? t == Tipo.Texto ? Cursors.IBeam : t == Tipo.Lapis ? Cursors.Pen : Cursors.Cross
                : AlcaEm(p) is { } a ? _m.Escolhido.Tipo == Tipo.Linha ? Cursors.SizeAll : (a.X, a.Y) switch { (0, _) => Cursors.SizeNS, (_, 0) => Cursors.SizeWE, var (x, y) when x == y => Cursors.SizeNWSE, _ => Cursors.SizeNESW }
                : ItemEm(p, out _) is { Preso: false } ? Cursors.SizeAll : null;
        }

        // ---------------- contas de desenhar e esticar ----------------

        Item DoRisco(Item i)
        {
            double x0 = 1, y0 = 1, x1 = 0, y1 = 0;
            for (int n = 0; n < _risco.Count; n += 2) { x0 = Math.Min(x0, _risco[n]); x1 = Math.Max(x1, _risco[n]); y0 = Math.Min(y0, _risco[n + 1]); y1 = Math.Max(y1, _risco[n + 1]); }
            double w = Math.Max(x1 - x0, 1e-6), h = Math.Max(y1 - y0, 1e-6);
            return i with { X = x0, Y = y0, W = w, H = h, Pontos = _risco.Select((v, n) => n % 2 == 0 ? (v - x0) / w : (v - y0) / h).ToImmutableArray() };
        }

        static Rect Novo(Point a, Point b, bool quadrado)
        {
            if (quadrado) { double l = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)); b = new(a.X + (b.X < a.X ? -l : l), a.Y + (b.Y < a.Y ? -l : l)); }
            return new Rect(a, b);
        }

        static Item Linha(Item i, Point a, Point b, Folha f, bool reta)
        {
            if (reta) { var v = b - a; double g = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * Math.PI / 4; b = a + new Vector(Math.Cos(g), Math.Sin(g)) * v.Length; }
            var r = new Rect(a, b); double w = Math.Max(r.Width, 0.01), h = Math.Max(r.Height, 0.01);
            return Caixa(i, new Rect(r.X, r.Y, w, h), f) with { Pontos = ImmutableArray.Create((a.X - r.X) / w, (a.Y - r.Y) / h, (b.X - r.X) / w, (b.Y - r.Y) / h) };
        }

        /// <summary>A mesma linha com as pontas trocadas (a seta fica na segunda).</summary>
        static Item Vira(Item i) => i with { Pontos = ImmutableArray.Create(i.Pontos[2], i.Pontos[3], i.Pontos[0], i.Pontos[1]) };

        static Item Padrao(Item i, Folha f)
        {
            var (w, h) = i.Tipo switch { Tipo.CampoMarcar or Tipo.CampoOpcao => (16.0, 16.0), Tipo.CampoArea => (240, 80), Tipo.CampoMultipla => (180, 64), Tipo.CampoData => (110, 24), Tipo.CampoBotao => (120, 28), Tipo.Anotacao => (180, 60), _ => (180, 24) };
            w = Math.Min(w, f.W * 0.9); h = Math.Min(h, f.H * 0.9);
            return i with { W = w / f.W, H = h / f.H, X = Math.Clamp(i.X, 0, 1 - w / f.W), Y = Math.Clamp(i.Y, 0, 1 - h / f.H) };
        }

        Item Esticar(Item i, Folha f, Point q, bool preso)
        {
            var r = Forma.Caixa(i, f);
            if (i.Tipo == Tipo.Linha) { var p = Forma.Pontos(i, r); return _alca.X < 0 ? Vira(Linha(i, p[1], q, f, preso)) : Linha(i, p[0], q, f, preso); }
            // o lado ou canto oposto fica parado
            var fixo = new Point(_alca.X < 0 ? r.Right : r.X, _alca.Y < 0 ? r.Bottom : r.Y); double w = _alca.X == 0 ? r.Width : Math.Max(4, _alca.X < 0 ? fixo.X - q.X : q.X - fixo.X), h = _alca.Y == 0 ? r.Height : Math.Max(4, _alca.Y < 0 ? fixo.Y - q.Y : q.Y - fixo.Y);
            bool canto = _alca.X != 0 && _alca.Y != 0;
            // livre; o Shift prende: quadrado no que é redondo ou de marcar, a proporção que tinha nos outros
            if (preso && i.Tipo != Tipo.Texto)
            {
                double prop = i.Tipo is Tipo.CampoMarcar or Tipo.CampoOpcao or Tipo.Circulo ? 1 : r.Width / Math.Max(0.01, r.Height);
                if (canto) h = Math.Max(h, w / prop); else if (_alca.Y == 0) h = w / prop;
                w = h * prop;
            }
            // pelo lado, a outra medida cresce para os dois lados por igual
            var novo = new Rect(_alca.X < 0 ? fixo.X - w : _alca.X == 0 ? r.X + (r.Width - w) / 2 : fixo.X, _alca.Y < 0 ? fixo.Y - h : _alca.Y == 0 ? r.Y + (r.Height - h) / 2 : fixo.Y, w, h);
            if (i.Tipo == Tipo.Texto)
            {
                // a altura de um texto é a das linhas dele: livre, muda a largura; com Shift, a letra inteira
                double k = Math.Max(w / r.Width, canto ? h / r.Height : 0), corpo = Math.Clamp(Math.Round(i.E.Corpo * k * 2) / 2, 4, 200);
                var t = preso ? Forma.Medir(i with { W = i.W * corpo / i.E.Corpo, E = i.E with { Corpo = corpo } }, f) : Forma.Medir(i with { W = w / f.W, Livre = false }, f);
                return t with { X = _alca.X < 0 ? i.X + i.W - t.W : i.X, Y = preso && _alca.Y < 0 ? i.Y + i.H - t.H : i.Y };
            }
            var e = i.E; if (!e.RaioFixo && i.Tipo is Tipo.Arredondado or Tipo.Anotacao) e = e with { Raio = Math.Clamp(e.Raio * Math.Min(w, h) / Math.Max(1, Math.Min(r.Width, r.Height)), 0, 400) };
            return Forma.Medir(Caixa(i, novo, f) with { E = e }, f);
        }

        // ---------------- escrever ----------------

        public void Escrever(Item i, string folha, bool novo)
        {
            Concluir(); _folha = folha; _velho = novo ? null : i; _temp = i; _escrevendo = true; _quieto = true; _caixa.Text = i.Texto; _quieto = false;
            Vestir(); _caixa.Visibility = Visibility.Visible; _v.Atualizar(); _caixa.CaretIndex = _caixa.Text.Length;
            Dispatcher.BeginInvoke(() => { if (_escrevendo) { _caixa.Focus(); if (!novo) _caixa.SelectAll(); } }, System.Windows.Threading.DispatcherPriority.Input);
        }

        void Vestir()
        {
            var e = _temp.E; var cor = Tokens.Pincel(Forma.Cor(e.Letra) ?? Colors.Black);
            _caixa.FontFamily = Base14.NaTela(e.Fonte); _caixa.FontWeight = e.Negrito ? FontWeights.Bold : FontWeights.Normal; _caixa.FontStyle = e.Italico ? FontStyles.Italic : FontStyles.Normal;
            _caixa.TextAlignment = e.Alinhar switch { Alinhar.Centro => TextAlignment.Center, Alinhar.Direita => TextAlignment.Right, _ => TextAlignment.Left }; _caixa.Foreground = _caixa.CaretBrush = cor;
            if (_m.Atual.De(_folha) is { } f) _temp = Forma.Medir(_temp, f);
            Seguir();
        }

        /// <summary>O zoom ou a rolagem mudou: a caixa de escrever e as alças vão junto.</summary>
        public void Seguir()
        {
            if (_escrevendo && _v.Onde(_folha) is { } pg && _m.Atual.De(_folha) is { } f)
            {
                double s = _v.Escala; var r = Forma.Caixa(_temp, f); if (_temp.Tipo == Tipo.Anotacao) r = Forma.Dentro(r, _temp.E);
                bool solto = _temp.Livre && _temp.Tipo == Tipo.Texto && r.Right < f.W - 6;
                _caixa.FontSize = Math.Max(1, _temp.E.Corpo * s); TextBlock.SetLineHeight(_caixa, _temp.E.Corpo * s * Linhas.Entrelinha); TextBlock.SetLineStackingStrategy(_caixa, LineStackingStrategy.BlockLineHeight);
                _caixa.TextWrapping = solto ? TextWrapping.NoWrap : TextWrapping.Wrap;
                _caixa.Width = Math.Max(r.Width * s, 4) + (solto ? _temp.E.Corpo * s : 1); _caixa.Height = Math.Max(r.Height, _temp.E.Corpo * Linhas.Entrelinha) * s + 4;
                SetLeft(_caixa, pg.X + r.X * s); SetTop(_caixa, pg.Y + r.Y * s);
            }
            InvalidateVisual();
        }

        /// <summary>Fecha a escrita e guarda o que foi escrito. Um texto que ficou vazio não existe.</summary>
        public void Concluir()
        {
            if (!_escrevendo) return;
            var temp = _temp; var velho = _velho; var folha = _folha; Largar();
            bool vazio = string.IsNullOrWhiteSpace(temp.Texto) && temp.Tipo == Tipo.Texto;
            if (velho == null) { if (!vazio && !(temp.Tipo == Tipo.Anotacao && temp.Texto == "")) _m.Por(folha, temp); }
            else if (_m.Atual.De(folha)?.Itens.FirstOrDefault(i => i.Id == velho.Id) is { } agora && _m.FolhaId == folha) { if (vazio) _m.MudarItem(agora, null); else if (agora.Texto != temp.Texto) _m.MudarItem(agora, agora with { Texto = temp.Texto }); }
        }

        void Largar() { _escrevendo = false; _temp = _velho = null; _caixa.Visibility = Visibility.Collapsed; _v.Atualizar(); InvalidateVisual(); }

        /// <summary>Solta o que está na mão sem mudar nada. Verdadeiro: havia algo.</summary>
        public bool Desistir()
        {
            if (_escrevendo) { Concluir(); return true; }
            if (_temp == null) return false;
            _temp = _velho = null; _risco = null; if (IsMouseCaptured) ReleaseMouseCapture(); _v.Atualizar(); InvalidateVisual(); return true;
        }

        // ---------------- desenhar ----------------

        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);
            if (!_m.Aberto) return;
            var azul = Color.FromRgb(0x00, 0x78, 0xD4);      // sempre por cima do papel branco: o mesmo azul nos dois temas
            Pen Risco(byte a, double e) { var p = new Pen(Tokens.Pincel(Color.FromArgb(a, azul.R, azul.G, azul.B)), e); p.Freeze(); return p; }
            if (_temp != null && _v.Onde(_folha) is { } pg && _m.Atual.De(_folha) is { } f)
            {
                double s = _v.Escala; d.PushClip(new RectangleGeometry(pg)); d.PushTransform(new MatrixTransform(s, 0, 0, s, pg.X, pg.Y));
                var i = _escrevendo ? _temp with { Texto = "" } : _temp; if (_mexeu || _velho != null || _risco != null || _escrevendo) PagePainter.Item(d, i, f);
                d.Pop(); d.Pop();
                if (_escrevendo || _temp.Tipo == Tipo.Texto || _temp.EhCampo && _velho == null) { var t = Tela(_temp, f, pg); if (t.Width > 1) d.DrawRectangle(null, Risco(0x90, 1), Rect.Inflate(t, 3, 2)); }
            }
            if (_sobre != null && _sobre != _m.ItemId && _temp == null)
                foreach (var g in _m.Atual.Folhas)
                    if (g.Itens.FirstOrDefault(x => x.Id == _sobre) is { } alvo && _v.Onde(g.Id) is { } onde) { d.DrawRectangle(null, Risco(0x70, 1), Rect.Inflate(Tela(alvo, g, onde), 3, 3)); break; }

            if (_escrevendo || _m.Escolhido is not { } e || _v.Onde(_m.FolhaId) is not { } p2) return;
            if (_temp != null && _velho != null) e = _temp;
            var r = Tela(e, _m.Folha, p2);
            if (e.Tipo != Tipo.Linha) d.DrawRectangle(null, Risco(0xFF, 1), Rect.Inflate(r, 0.5, 0.5));
            if (!e.Preso) foreach (var a in Alcas(e))
            {
                if (a.X == 0 && r.Width < 30 || a.Y == 0 && r.Height < 30 && e.Tipo != Tipo.Texto) continue;
                d.DrawEllipse(Brushes.White, Risco(0xFF, 1.4), Lugar(e, r, a), Alca - 0.6, Alca - 0.6);
            }
            if (e.C is { } c && _velho == null)
            {
                // o nome do campo, que só existe aqui: no PDF ele não é desenhado
                var t = new FormattedText(e.Tipo == Tipo.CampoOpcao ? c.Grupo + " · " + c.Nome : c.Nome, Medida.Portugues, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = 260, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                var fundo = new Rect(r.X, r.Y - 24, t.Width + 12, 18); d.DrawRoundedRectangle(Tokens.Pincel(azul), null, fundo, 3, 3); d.DrawText(t, new Point(fundo.X + 6, fundo.Y + 1.5));
            }
        }
    }
}
