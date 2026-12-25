using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As páginas empilhadas, com zoom e rolagem próprios (os dois precisam andar juntos no Ctrl+roda, o que um ScrollViewer não faz sem pular).
    /// Só as páginas à vista existem. 100% é o tamanho do papel numa tela de 96 pontos por polegada.
    /// </summary>
    sealed class PdfViewport : Border
    {
        public const double Cem = 96.0 / 72; const double Margem = 24, Vao = 16, Menor = 0.1 * Cem, Maior = 16 * Cem;

        readonly UtiloPdfViewModel _m;
        readonly PageImages _imagens;
        readonly Canvas _folhas = new() { ClipToBounds = true };
        readonly Dictionary<string, PageVisual> _vivas = new();
        readonly ScrollBar _barra, _deitada;
        readonly TextBlock _porcento;
        readonly Border _pilula;
        readonly Button _vazio; readonly StackPanel _sobras = new() { Width = 340, Margin = new Thickness(0, 26, 0, 0) };
        readonly DispatcherTimer _assenta = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(90) };
        readonly Stopwatch _relogio = new();
        double _s = Cem, _paraS = Cem, _x, _y, _paraX, _paraY, _antes;
        double[] _topos = { 0 }; double _maisLarga;
        (int I, double U, double V, Point P)? _ancora;
        bool _anda, _ajustado = true, _quieto;

        public PageEditor Editor { get; }
        public event Action PedirArquivo;
        public event Action<Rascunho> Recuperar;

        public PdfViewport(UtiloPdfViewModel m, PageImages imagens)
        {
            _m = m; _imagens = imagens;
            CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); ClipToBounds = true; Focusable = true; FocusVisualStyle = null;
            Cores.Pintar(this, BackgroundProperty, Color.FromArgb(0x40, 0, 0, 0)); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            Editor = new PageEditor(m, this);
            _barra = Kit.Estilo(new ScrollBar { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 4) }, "ThinScroll8");
            _barra.Scroll += (_, e) => { _ancora = null; _y = _paraY = e.NewValue; Situar(); };
            _deitada = Kit.Estilo(new ScrollBar { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed, Margin = new Thickness(4, 0, 12, 0) }, "ThinScrollH");
            _deitada.Scroll += (_, e) => { _ancora = null; _x = _paraX = e.NewValue; Situar(); };

            _porcento = Kit.Fixos(new TextBlock { FontSize = 12, Width = 46, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var cem = Kit.Botao("BotaoTexto", _porcento, "Tamanho do papel, 100% (Ctrl+1)", () => Zoom(Cem)); cem.Padding = new Thickness(0);
            var ajusta = Peca.Botao("PilulaCurta", "Ajustar", "Mostrar a página inteira (Ctrl+0)", () => Ajustar()); ajusta.Height = 26; ajusta.Margin = new Thickness(4, 0, 0, 0);
            Button B(string g, string dica, double k) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(g, 11), dica, () => Zoom(_paraS * k)); b.Width = b.Height = 28; return b; }
            _pilula = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(4, 3, 4, 3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 14), Child = Kit.Fila(B("\uE738", "Afastar (Ctrl+roda do mouse)", 1 / 1.25), cem, B(Icone.Mais, "Aproximar (Ctrl+roda do mouse)", 1.25), ajusta) };
            Cores.Pintar(_pilula, BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(_pilula, BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

            var icone = Cores.Pintar(Kit.Glifo("\uEA90", 44), TextBlock.ForegroundProperty, UtiloPdfView.Vermelho); icone.Margin = new Thickness(0, 0, 0, 16);
            var frase = new TextBlock { Text = "Arraste um ou mais PDFs aqui\nou clique para abrir", FontSize = 15, TextAlignment = TextAlignment.Center, LineHeight = 22 };
            var abre = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = new TextBlock { Text = "Abrir PDF", FontSize = 12.5, FontWeight = FontWeights.SemiBold } };
            Cores.Pintar(abre, BackgroundProperty, Tokens.Acento); Cores.Pintar((TextBlock)abre.Child, TextBlock.ForegroundProperty, Color.FromRgb(0, 0, 0));
            _vazio = Kit.Botao("ZonaDeSoltar", new StackPanel { Children = { icone, frase, abre, _sobras } }, null, () => PedirArquivo?.Invoke()); _vazio.Margin = new Thickness(Tokens.Respiro);

            Child = new Grid { Children = { _folhas, Editor, _barra, _deitada, _pilula, _vazio } };
            SmoothWheel.SetOwnWheel(this, true);
            _assenta.Tick += (_, __) => { _assenta.Stop(); Nitidez(); };
            SizeChanged += (_, __) => { if (_ajustado) Ajustar(false); else { Limitar(); _x = _paraX; _y = _paraY; Situar(); } };
            IsVisibleChanged += (_, __) => { if (!IsVisible) Parado(); };
            _imagens.Chegou += k => { foreach (var v in _vivas.Values) if (v.Folha != null && PageImages.De(v.Folha).Contains(k)) v.InvalidateVisual(); };
            _m.Mudou += antes => { if (antes.Folhas != _m.Atual.Folhas || _topos.Length != _m.Atual.Folhas.Length + 1) Refazer(antes.Folhas.Length == 0); };
            _m.Escolheu += () => { if (!_quieto && (_ultima != _m.FolhaId || _m.Marcada != null && _m.Marcada != _marca)) Mostrar(_m.FolhaId); _ultima = _m.FolhaId; _marca = _m.Marcada; ParaVer(); };
            Refazer(false);
        }
        string _ultima, _marca;
        string _pedida;         // a página que a pessoa pediu: continua a da vez até ela rolar ou mudar o zoom

        // ---------------- vazio ----------------

        public void Soltando(bool sim) { _vazio.Tag = sim ? "soltar" : null; }

        /// <summary>Rascunhos que sobraram no disco de um documento não concluído.</summary>
        public void Sobras(IReadOnlyList<Rascunho> l, Action<Rascunho> tirar)
        {
            _sobras.Children.Clear(); if (l.Count == 0) return;
            var t = Peca.Titulo("Rascunhos não concluídos"); t.TextAlignment = TextAlignment.Center; _sobras.Children.Add(t);
            foreach (var r in l.Take(4))
            {
                var linha = Kit.Estilo(new ContentControl { Height = 40, Padding = new Thickness(12, 0, 6, 0), Margin = new Thickness(0, 0, 0, 6) }, "LinhaDePagina");
                var g = Kit.Colunas("*", "Auto"); var nome = new TextBlock { Text = $"{r.Estado.Nome}  ·  {r.Nome}", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                nome.Inlines.Add(new System.Windows.Documents.Run("  " + r.Quando.ToString("dd/MM HH:mm")) { FontSize = 11 });
                g.Children.Add(nome); var x = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 12), "Excluir rascunho", () => tirar(r)); x.Width = x.Height = 28; g.Children.Add(Kit.Em(x, 1));
                linha.Content = g; linha.MouseLeftButtonUp += (_, e) => { e.Handled = true; Recuperar?.Invoke(r); };
                linha.PreviewMouseLeftButtonDown += (_, e) => { if (!x.IsMouseOver) e.Handled = true; };      // o botão grande de abrir fica embaixo
                _sobras.Children.Add(linha);
            }
        }

        // ---------------- medidas ----------------

        void Refazer(bool abriu)
        {
            var l = _m.Atual.Folhas; _topos = new double[l.Length + 1]; _maisLarga = 1;
            for (int i = 0; i < l.Length; i++) { _topos[i + 1] = _topos[i] + l[i].H; _maisLarga = Math.Max(_maisLarga, l[i].W); }
            _vazio.Visibility = Peca.Se(l.Length == 0); _pilula.Visibility = Peca.Se(l.Length > 0); if (l.Length == 0) _barra.Visibility = _deitada.Visibility = Visibility.Collapsed;
            foreach (var id in _vivas.Keys.Where(k => _m.Atual.Onde(k) < 0).ToList()) { _folhas.Children.Remove(_vivas[id]); _vivas.Remove(id); }
            if (abriu) { _ultima = _m.FolhaId; _ajustado = true; Ajustar(false); _y = _paraY = 0; }
            Limitar(); _y = _paraY = Math.Min(_y, MaxY); Situar();
        }

        double Vw => Math.Max(1, _folhas.ActualWidth); double Vh => Math.Max(1, _folhas.ActualHeight);
        double AlturaToda(double s) => 2 * Margem + _topos[^1] * s + Math.Max(0, _topos.Length - 2) * Vao + 30;     // e a pílula do zoom não cobre o fim da última página
        double MaxY => Math.Max(0, AlturaToda(_s) - Vh); double MaxX => Math.Max(0, _maisLarga * _s + 2 * Margem - Vw);

        /// <summary>A página i na tela.</summary>
        public Rect Onde(int i)
        {
            var f = _m.Atual.Folhas[i]; double meio = MaxX <= 0 ? Vw / 2 : _maisLarga * _s / 2 + Margem - _x;
            return new Rect(meio - f.W * _s / 2, Margem + _topos[i] * _s + i * Vao - _y, f.W * _s, f.H * _s);
        }
        /// <summary>Pontos do papel para a tela.</summary>
        public double Escala => _s;
        public Rect? Onde(string folha) { int i = _m.Atual.Onde(folha); return i < 0 ? null : Onde(i); }

        /// <summary>A página debaixo do ponto (ou a mais perto dele) e o ponto dentro dela, em frações.</summary>
        public (int I, double U, double V, bool Dentro) Em(Point p)
        {
            int n = _m.Atual.Folhas.Length; if (n == 0) return (-1, 0, 0, false);
            int de = 0, ate = n - 1; while (de < ate) { int m = (de + ate) / 2; if (Onde(m).Bottom + Vao / 2 < p.Y) de = m + 1; else ate = m; }
            var r = Onde(de); return (de, (p.X - r.X) / r.Width, (p.Y - r.Y) / r.Height, r.Contains(p));
        }

        void Limitar() { _paraX = Math.Clamp(_paraX, 0, MaxX); _paraY = Math.Clamp(_paraY, 0, MaxY); }

        // ---------------- andar ----------------

        public void Rolar(double dy, double dx = 0, bool suave = true)
        {
            if (_topos.Length < 2) return;
            _pedida = null; _ancora = null; _paraS = _s; _paraY += dy; _paraX += dx; Limitar();
            if (suave) Animar(); else { _x = _paraX; _y = _paraY; Situar(); }
        }

        public void Zoom(double s, Point? onde = null) => Zoom(s, onde, true);
        void Zoom(double s, Point? onde, bool suave)
        {
            if (_topos.Length < 2) return;
            _pedida = null; _ajustado = false; _paraS = Math.Clamp(s, Menor, Maior);
            var p = onde ?? new Point(Vw / 2, Vh / 2); var (i, u, v, _) = Em(p); _ancora = (i, u, v, p);
            if (suave) Animar(); else { _s = _paraS; Prender(); Situar(); }
        }
        public void Aproximar(double k) => Zoom(_paraS * k);

        public void Ajustar(bool suave = true)
        {
            if (_m.Folha is not { } f || Vw < 40) return;
            double s = Math.Clamp(Math.Min((Vw - 2 * Margem) / f.W, (Vh - 2 * Margem - 30) / f.H), Menor, Maior);
            _paraS = s; _ancora = (_m.Indice, 0.5, 0.5, new Point(Vw / 2, (Vh - 30) / 2));
            if (suave && IsVisible) Animar(); else { _s = s; Prender(); Situar(); }
            _ajustado = true;
        }

        /// <summary>Leva a página à vista. "Já vista por inteiro" não anda.</summary>
        public void Mostrar(string folha)
        {
            int i = _m.Atual.Onde(folha); if (i < 0 || _topos.Length < 2) return;
            _pedida = folha; _ancora = null; _paraS = _s; double alto = _m.Atual.Folhas[i].H * _s, topo = Margem + _topos[i] * _s + i * Vao;
            _paraY = alto + 2 * Margem < Vh ? topo - (Vh - alto) / 2 : topo - Margem; Limitar(); Animar();
        }

        /// <summary>O objeto escolhido na lista de camadas pode estar fora da vista: rola só o que falta.</summary>
        void ParaVer()
        {
            if (_m.Escolhido is not { } i || Editor.Mexendo != null || Onde(_m.FolhaId) is not { } r) return;
            var o = new Rect(r.X + i.X * r.Width, r.Y + i.Y * r.Height, i.W * r.Width, i.H * r.Height); if (_anda || o.IntersectsWith(new Rect(20, 20, Math.Max(1, Vw - 40), Math.Max(1, Vh - 40)))) return;
            Rolar(o.Y + o.Height / 2 - Vh / 2, o.X + o.Width / 2 - Vw / 2);
        }

        /// <summary>O ponto da âncora continua debaixo do mesmo lugar da tela enquanto o zoom muda.</summary>
        void Prender()
        {
            if (_ancora is not { } a || a.I < 0 || a.I >= _m.Atual.Folhas.Length) return;
            var f = _m.Atual.Folhas[a.I];
            _y = Margem + _topos[a.I] * _s + a.I * Vao + a.V * f.H * _s - a.P.Y;
            _x = _maisLarga * _s / 2 + Margem - f.W * _s / 2 + a.U * f.W * _s - a.P.X;
            _x = _paraX = Math.Clamp(_x, 0, MaxX); _y = _paraY = Math.Clamp(_y, 0, MaxY);
        }

        void Animar() { if (_anda) return; _anda = true; _relogio.Restart(); _antes = 0; CompositionTarget.Rendering += Quadro; }
        void Parado() { if (!_anda) return; _anda = false; CompositionTarget.Rendering -= Quadro; }

        void Quadro(object o, EventArgs e)
        {
            // uma exceção daqui pararia o desenho do Utilo inteiro
            try
            {
                double agora = _relogio.Elapsed.TotalMilliseconds, dt = Math.Clamp(agora - _antes, 1, 50); _antes = agora; double k = 1 - Math.Exp(-dt / 60);
                if (_ancora != null)
                {
                    _s *= Math.Pow(_paraS / _s, k); bool fim = Math.Abs(_s / _paraS - 1) < 0.001; if (fim) _s = _paraS;
                    Prender(); if (fim) { _ancora = null; Parado(); }
                }
                else
                {
                    _x += (_paraX - _x) * k; _y += (_paraY - _y) * k;
                    if (Math.Abs(_x - _paraX) < 0.3 && Math.Abs(_y - _paraY) < 0.3) { _x = _paraX; _y = _paraY; Parado(); }
                }
                Situar();
            }
            catch (Exception ex) { Falha.Registrar(ex); Parado(); }
        }

        // ---------------- desenhar ----------------

        IEnumerable<int> AVista()
        {
            int n = _m.Atual.Folhas.Length; if (n == 0) yield break;
            for (int i = Em(new Point(0, 0)).I; i < n && Onde(i).Top < Vh; i++) yield return i;
        }

        void Situar()
        {
            var vistas = AVista().ToList(); double px = Densidade();
            foreach (var i in vistas)
            {
                var f = _m.Atual.Folhas[i]; var r = Onde(i);
                if (!_vivas.TryGetValue(f.Id, out var v)) { _vivas[f.Id] = v = new PageVisual(_imagens.Tela); _folhas.Children.Add(v); }
                v.Folha = f; v.Menos = Editor.Mexendo is { } mexe && mexe.Folha == f.Id ? mexe.Item : null;
                // no pixel exato: a página não treme ao rolar devagar
                v.Width = r.Width; v.Height = r.Height; Canvas.SetLeft(v, Math.Round(r.X * px) / px); Canvas.SetTop(v, Math.Round(r.Y * px) / px);
                foreach (var k in PageImages.De(f)) _imagens.PedirMini(k);
            }
            var ids = vistas.Select(i => _m.Atual.Folhas[i].Id).ToHashSet();
            foreach (var id in _vivas.Keys.Where(x => !ids.Contains(x)).ToList()) { _folhas.Children.Remove(_vivas[id]); _vivas.Remove(id); }

            _porcento.Text = Math.Round(_s / Cem * 100) + "%";
            _barra.Visibility = Peca.Se(MaxY > 0.5); _barra.Maximum = MaxY; _barra.ViewportSize = Math.Max(Vh, MaxY * 0.05); _barra.Value = _y;
            _deitada.Visibility = Peca.Se(MaxX > 0.5); _deitada.Maximum = MaxX; _deitada.ViewportSize = Math.Max(Vw, MaxX * 0.05); _deitada.Value = _x;
            Editor.Seguir();
            if (!_assenta.IsEnabled || !_anda) { _assenta.Stop(); _assenta.Start(); }
        }

        double Densidade() => PresentationSource.FromVisual(this) == null ? 1 : Math.Max(0.5, (PointToScreen(new Point(1000, 0)) - PointToScreen(new Point(0, 0))).X / 1000);

        /// <summary>A vista parou: pede as imagens no tamanho exato, solta as que saíram e acerta a página da vez.</summary>
        void Nitidez()
        {
            if (!IsVisible || _topos.Length < 2) return;
            double d = Densidade(); var chaves = new HashSet<Chave>(); var tela = new Rect(0, 0, Vw, Vh); int melhor = -1; double maior = 0;
            foreach (var i in AVista())
            {
                var f = _m.Atual.Folhas[i]; var r = Onde(i); var ve = Rect.Intersect(tela, r); if (ve.IsEmpty) continue;
                double area = ve.Height * ve.Width; if (area > maior * 1.02) { maior = area; melhor = i; }
                var (k, x, y) = f.Lugar(); var pg = new Rect(r.X + x * _s, r.Y + y * _s, f.De * k * _s, f.DeAltura * k * _s); var v2 = Rect.Intersect(tela, pg);
                bool primeira = true;
                foreach (var c in PageImages.De(f))
                {
                    chaves.Add(c);
                    if (primeira) { if (!v2.IsEmpty) _imagens.PedirTela(c, pg.Width * d, new Rect((v2.X - pg.X) / pg.Width, (v2.Y - pg.Y) / pg.Height, v2.Width / pg.Width, v2.Height / pg.Height)); }
                    else _imagens.PedirTela(c, Math.Min(r.Width * d, 2400), new Rect(0, 0, 1, 1));
                    primeira = false;
                }
            }
            _imagens.SoEstas(chaves);
            // a página escolhida é a que mais aparece, a não ser que haja um objeto na mão
            if (_pedida != null && _pedida == _m.FolhaId) return;
            if (melhor >= 0 && !_anda && _m.ItemId == null && Editor.Mexendo == null && _m.Atual.Folhas[melhor].Id is { } id && id != _m.FolhaId && (Onde(_m.FolhaId) is not { } atual || Rect.Intersect(tela, atual) is var a && (a.IsEmpty || a.Width * a.Height < maior * 0.98)))
            { _quieto = true; try { _m.Ir(id); } finally { _quieto = false; } }
        }

        public void Repintar() { foreach (var v in _vivas.Values) v.InvalidateVisual(); Editor.InvalidateVisual(); }
        /// <summary>Alguém começou ou acabou de mexer num objeto.</summary>
        public void Atualizar() { if (_topos.Length > 1) Situar(); }

        /// <summary>Há o que ver: nenhum documento aberto, ou as páginas à vista já desenhadas, nem que seja em miniatura.</summary>
        public bool Pronto => _topos.Length < 2 || _vivas.Count > 0 && _vivas.Values.All(v => PageImages.De(v.Folha).Take(1).All(k => _imagens.Tela(k) is not (null, null)));

        public void Parar() { Parado(); _assenta.Stop(); Editor.Desistir(); _folhas.Children.Clear(); _vivas.Clear(); }
        public void Voltar() { if (_topos.Length > 1) { if (_ajustado) Ajustar(false); Situar(); } }

        // ---------------- mouse ----------------

        bool _espaco; Point? _arrasta;
        public bool Arrastando => _arrasta != null; public bool ComEspaco => _espaco;
        public void Espaco(bool sim) { if (_espaco == sim) return; _espaco = sim; if (!sim && _arrasta != null && Mouse.MiddleButton != MouseButtonState.Pressed) SoltarMao(); Editor.Ponteiro(); }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            if (_topos.Length < 2) return;
            e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) Zoom(_paraS * Math.Pow(1.2, e.Delta / 120.0), e.GetPosition(_folhas));
            else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Rolar(0, -e.Delta * 0.9); else Rolar(-e.Delta * 1.0);
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (_topos.Length < 2 || _barra.IsMouseOver || _deitada.IsMouseOver || _pilula.IsMouseOver) return;
            if (e.ChangedButton != MouseButton.Middle && !(e.ChangedButton == MouseButton.Left && _espaco)) return;
            e.Handled = true; Agarrar(e);
        }
        /// <summary>Daqui até soltar, o mouse arrasta a vista e não o que está nas páginas.</summary>
        public void Agarrar(MouseEventArgs e) { _arrasta = e.GetPosition(this); CaptureMouse(); Cursor = Cursors.ScrollAll; }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (_arrasta is not { } de) return;
            var p = e.GetPosition(this); _arrasta = p; e.Handled = true; Rolar(de.Y - p.Y, de.X - p.X, false);
        }
        protected override void OnPreviewMouseUp(MouseButtonEventArgs e) { base.OnPreviewMouseUp(e); if (_arrasta != null) { e.Handled = true; SoltarMao(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (_arrasta != null && Mouse.Captured != this) { _arrasta = null; Cursor = null; } }
        void SoltarMao() { _arrasta = null; Cursor = null; ReleaseMouseCapture(); }
    }
}
