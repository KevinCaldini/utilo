using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As páginas, em grade de duas colunas ou em lista. São dois jeitos de mudar a ordem, de propósito diferentes: as setas TROCAM a página
    /// com a vizinha e mais nenhuma se mexe; arrastar TIRA a página de um lugar e põe em outro, e as do caminho andam uma casa.
    /// Só as que estão à vista existem.
    /// </summary>
    sealed class PagesPanel : Border
    {
        const double Vao = Tokens.Respiro, AltoDaLinha = 58;

        readonly UtiloPdfViewModel _m; readonly PageImages _imagens;
        readonly Canvas _faixa = new() { VerticalAlignment = VerticalAlignment.Top };
        readonly ScrollViewer _rola;
        readonly TextBlock _conta;
        readonly Border _modo;
        readonly Dictionary<string, Celula> _vivas = new();
        List<string> _ordem = new();        // a ordem à mostra; durante um arrasto, já com a página no lugar novo
        Celula _arrasta; Point _pegou; bool _andou; int _de;
        readonly DispatcherTimer _beira = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };

        public event Action Mais;
        public event Action<string> Excluir;

        static bool Lista => UtiloPdfSettings.Valor.PaginasEmLista;

        public PagesPanel(UtiloPdfViewModel m, PageImages imagens)
        {
            _m = m; _imagens = imagens; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); ClipToBounds = true;
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _conta = Peca.Fraco(); _conta.VerticalAlignment = VerticalAlignment.Center; _conta.Margin = new Thickness(8, 1, 0, 0);
            var grade = Kit.Estilo(new RadioButton { Content = Kit.Glifo("\uE80A", 13), GroupName = "Utilo.Pdf.Paginas", ToolTip = "Grade", Tag = false }, "Parte"); var lista = Kit.Estilo(new RadioButton { Content = Kit.Glifo("\uE8FD", 13), GroupName = "Utilo.Pdf.Paginas", ToolTip = "Lista", Tag = true }, "Parte");
            foreach (var r in new[] { grade, lista }) r.Click += (_, __) => Modo((bool)r.Tag);
            _modo = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(0, 1, 0, 1), Child = Kit.Fila(grade, lista) }; Cores.Pintar(_modo, BorderBrushProperty, Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            var mais = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Mais, 13), "Juntar outro PDF", () => Mais?.Invoke()); mais.Width = mais.Height = 30; mais.Margin = new Thickness(4, 0, 0, 0);
            var topo = Kit.Colunas("Auto", "*", "Auto"); topo.Margin = new Thickness(14, 8, 8, 0);
            topo.Children.Add(new TextBlock { Text = "Páginas", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); topo.Children.Add(Kit.Em(_conta, 1)); topo.Children.Add(Kit.Em(Kit.Fila(_modo, mais), 2));
            _rola = Rolavel.De(_faixa); _rola.ScrollChanged += (_, __) => Realizar(false); _rola.SizeChanged += (_, __) => Realizar(false);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.Children.Add(topo); g.Children.Add(Kit.Em(_rola, 0, 1)); Child = g;
            SmoothWheel.SetNoCache(_rola, true);

            _m.Mudou += antes => { if (antes.Folhas != _m.Atual.Folhas || _ordem.Count != _m.Atual.Folhas.Length) Refazer(antes.Folhas.Length > 0); };
            _m.Escolheu += () => { foreach (var (id, c) in _vivas) c.Marcar(id == _m.Marcada, id == _m.FolhaId); if (_seguia != _m.FolhaId) { _seguia = _m.FolhaId; ParaVer(_ordem.IndexOf(_seguia ?? "")); } };
            _imagens.Chegou += k => { foreach (var c in _vivas.Values) if (c.Foto.Folha != null && PageImages.De(c.Foto.Folha).Contains(k)) c.Foto.InvalidateVisual(); };
            _beira.Tick += (_, __) => NaBeira();
            Marcar(); Refazer(false);
        }
        string _seguia;

        void Marcar() { foreach (RadioButton r in ((Panel)_modo.Child).Children) r.IsChecked = (bool)r.Tag == Lista; }
        public void Modo(bool lista)
        {
            if (lista == Lista) return;
            UtiloPdfSettings.Valor.PaginasEmLista = lista; UtiloPdfSettings.Touch(); ModoMudou();
        }
        /// <summary>A escolha também pode vir das Configurações.</summary>
        public void ModoMudou() { Marcar(); _faixa.Children.Clear(); _vivas.Clear(); Refazer(false); Dispatcher.BeginInvoke(() => ParaVer(_ordem.IndexOf(_m.FolhaId ?? "")), DispatcherPriority.Loaded); }

        // ---------------- lugares ----------------

        double Largo => Math.Max(60, _rola.ViewportWidth - 2 * Tokens.Respiro); double Casa => Lista ? Largo : (Largo - Vao) / 2; double Alto => Lista ? AltoDaLinha : Casa * 1.18 + 26;
        int Colunas => Lista ? 1 : 2;
        Point Lugar(int i) => new(i % Colunas * (Casa + Vao), i / Colunas * (Alto + Vao));

        void Refazer(bool desliza)
        {
            Largar(false);
            _ordem = _m.Atual.Folhas.Select(f => f.Id).ToList();
            _conta.Text = _ordem.Count == 0 ? "" : _ordem.Count.ToString(); Realizar(desliza);
        }

        void Realizar(bool desliza)
        {
            int n = _ordem.Count, linhas = (n + Colunas - 1) / Colunas; _faixa.Height = Math.Max(0, linhas * (Alto + Vao) - Vao);
            double topo = _rola.VerticalOffset - Alto, fim = _rola.VerticalOffset + _rola.ViewportHeight + Alto; var quer = new HashSet<string>();
            for (int i = 0; i < n; i++)
            {
                var p = Lugar(i); if (p.Y + Alto < topo || p.Y > fim) continue;
                var id = _ordem[i]; quer.Add(id); bool nova = !_vivas.TryGetValue(id, out var c);
                if (nova) { _vivas[id] = c = new Celula(this, id, Lista); _faixa.Children.Add(c); }
                int onde = _m.Atual.Onde(id); c.Width = Casa; c.Height = Alto; c.Marcar(id == _m.Marcada, id == _m.FolhaId); c.Situar(_m.Atual.Folhas[onde], _m.Atual.NomeDe(onde), i, n);
                foreach (var k in PageImages.De(c.Foto.Folha)) _imagens.PedirMini(k);
                if (c != _arrasta) Por(c, p, desliza && !nova);
            }
            foreach (var id in _vivas.Keys.Where(x => !quer.Contains(x) && _vivas[x] != _arrasta).ToList()) { _faixa.Children.Remove(_vivas[id]); _vivas.Remove(id); }
        }

        static void Por(Celula c, Point p, bool desliza)
        {
            foreach (var (prop, ate) in new[] { (Canvas.LeftProperty, p.X), (Canvas.TopProperty, p.Y) })
            {
                double de = (double)c.GetValue(prop);
                if (!desliza || double.IsNaN(de) || Math.Abs(de - ate) < 0.5) { if (double.IsNaN(de) || !c.HasAnimatedProperties || Math.Abs(c.Para(prop) - ate) > 0.5) { c.BeginAnimation(prop, null); c.SetValue(prop, ate); c.Anotar(prop, ate); } continue; }
                if (Math.Abs(c.Para(prop) - ate) < 0.5) continue;
                c.Anotar(prop, ate); c.BeginAnimation(prop, new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        void ParaVer(int i)
        {
            if (i < 0 || _rola.ViewportHeight < 1 || _arrasta != null) return;
            double y = Lugar(i).Y; double ate = y < _rola.VerticalOffset ? y : y + Alto + 2 * Tokens.Respiro > _rola.VerticalOffset + _rola.ViewportHeight ? y + Alto + 2 * Tokens.Respiro - _rola.ViewportHeight : -1;
            if (ate >= 0) BeginAnimation(OndeProperty, new DoubleAnimation(_rola.VerticalOffset, ate, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
        static readonly DependencyProperty OndeProperty = DependencyProperty.Register("Onde", typeof(double), typeof(PagesPanel), new PropertyMetadata(-1.0, (o, e) => { if ((double)e.NewValue >= 0) ((PagesPanel)o)._rola.ScrollToVerticalOffset((double)e.NewValue); }));

        // ---------------- arrastar ----------------

        void Pegar(Celula c, MouseButtonEventArgs e) { _arrasta = c; _andou = false; _pegou = e.GetPosition(c); _de = _ordem.IndexOf(c.Id); c.CaptureMouse(); }

        void Levar(MouseEventArgs e)
        {
            if (_arrasta is not { } c) return;
            var p = e.GetPosition(_faixa);
            if (!_andou)
            {
                var o = Lugar(_ordem.IndexOf(c.Id)); if ((p - new Point(o.X + _pegou.X, o.Y + _pegou.Y)).Length < 5) return;
                _andou = true; Panel.SetZIndex(c, 5); c.BeginAnimation(Canvas.LeftProperty, null); c.BeginAnimation(Canvas.TopProperty, null); c.BeginAnimation(OpacityProperty, new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(Tokens.Hover))); _beira.Start();
            }
            Mover(p);
        }
        void Mover(Point p)
        {
            var c = _arrasta; double x = Math.Clamp(p.X - _pegou.X, 0, Math.Max(0, Largo - Casa)), y = Math.Clamp(p.Y - _pegou.Y, 0, Math.Max(0, _faixa.Height - Alto)); Canvas.SetLeft(c, x); Canvas.SetTop(c, y);
            int col = Math.Clamp((int)((x + Casa / 2) / (Casa + Vao)), 0, Colunas - 1), lin = Math.Max(0, (int)((y + Alto / 2) / (Alto + Vao))), para = Math.Clamp(lin * Colunas + col, 0, _ordem.Count - 1), de = _ordem.IndexOf(c.Id);
            if (para == de) return;
            _ordem.RemoveAt(de); _ordem.Insert(para, c.Id); Realizar(true);      // as outras já abrem o espaço
        }
        /// <summary>Com a página perto da borda de cima ou de baixo, a lista rola sozinha.</summary>
        void NaBeira()
        {
            if (_arrasta == null || !_andou) { _beira.Stop(); return; }
            double y = Mouse.GetPosition(_rola).Y, k = y < 36 ? y - 36 : y > _rola.ViewportHeight - 36 ? y - _rola.ViewportHeight + 36 : 0; if (k == 0) return;
            _rola.ScrollToVerticalOffset(_rola.VerticalOffset + Math.Clamp(k, -60, 60) * 0.25); Mover(Mouse.GetPosition(_faixa));
        }

        void Soltar()
        {
            if (_arrasta is not { } c) return;
            bool andou = _andou; int de = _de, para = _ordem.IndexOf(c.Id); Largar(true);
            if (!andou) _m.Marcar(c.Id); else if (de != para) _m.Mover(de, para); else Realizar(true);
        }
        void Largar(bool desliza)
        {
            _beira.Stop(); if (_arrasta is not { } c) return;
            _arrasta = null; Panel.SetZIndex(c, 0); c.BeginAnimation(OpacityProperty, null); c.Anotar(Canvas.LeftProperty, double.NaN); c.Anotar(Canvas.TopProperty, double.NaN); if (c.IsMouseCaptured) c.ReleaseMouseCapture();
        }
        public bool Desistir() { if (_arrasta == null || !_andou) return false; _ordem = _m.Atual.Folhas.Select(f => f.Id).ToList(); Largar(true); Realizar(true); return true; }

        void Menu(Celula c)
        {
            _m.Ir(c.Id);
            MenuDeContexto.Abrir(c, new[] { new MenuDeContexto.Item(Icone.Lapis, "Renomear página", c.Nome.Editar), new MenuDeContexto.Item(Icone.Lixeira, "Excluir página", () => Excluir?.Invoke(c.Id), _ordem.Count > 1, Perigo: true) });
        }

        void Trocar(string id, int passo) { int i = _m.Atual.Onde(id), j = i + passo; if (j >= 0 && j < _m.Atual.Folhas.Length) { _m.TrocarLugar(i, j); _m.Ir(id); ParaVer(j); } }

        public void Parar() { Largar(false); _faixa.Children.Clear(); _vivas.Clear(); }
        public void Voltar() => Dispatcher.BeginInvoke(() => Realizar(false), DispatcherPriority.Loaded);

        // ---------------- uma página ----------------

        sealed class Celula : ContentControl
        {
            readonly PagesPanel _dono; readonly bool _lista;
            readonly Button _cima, _baixo, _esq, _dir; readonly TextBlock _numero; readonly Border _olho;
            readonly Dictionary<DependencyProperty, double> _para = new();
            public string Id { get; } public PageVisual Foto { get; } public InlineName Nome { get; } = new() { MinHeight = 20 };

            public double Para(DependencyProperty p) => _para.GetValueOrDefault(p, double.NaN); public void Anotar(DependencyProperty p, double v) => _para[p] = v;

            public Celula(PagesPanel dono, string id, bool lista)
            {
                _dono = dono; Id = id; _lista = lista; SetResourceReference(StyleProperty, "LinhaDePagina");
                Foto = new PageVisual(dono._imagens.Tela); Nome.Rotulo.FontSize = 12; Nome.Mudou += t => dono._m.Renomear(id, t);
                _numero = Kit.Fixos(Peca.Fraco()); _numero.FontSize = 11; _numero.VerticalAlignment = VerticalAlignment.Center;
                Button S(string g, string dica, int passo, HorizontalAlignment h, VerticalAlignment v)
                {
                    var b = Kit.Botao("SetaDaPagina", Kit.Glifo(g, 9), dica, () => dono.Trocar(id, passo)); b.HorizontalAlignment = h; b.VerticalAlignment = v; b.Margin = new Thickness(2); return b;
                }
                _olho = UtiloPdfTooltips.Olho(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Child = Kit.Glifo("\uE890", 13), Visibility = Visibility.Collapsed });
                int col = dono.Colunas;
                _cima = S(Icone.Cima, "Trocar com a de cima", -col, lista ? HorizontalAlignment.Right : HorizontalAlignment.Center, VerticalAlignment.Top); _baixo = S(Icone.Baixo, "Trocar com a de baixo", col, lista ? HorizontalAlignment.Right : HorizontalAlignment.Center, VerticalAlignment.Bottom);
                _esq = S(Icone.Antes, "Trocar com a da esquerda", -1, HorizontalAlignment.Left, VerticalAlignment.Center); _dir = S(Icone.Depois, "Trocar com a da direita", 1, HorizontalAlignment.Right, VerticalAlignment.Center);
                var setas = new Grid { Opacity = 0, IsHitTestVisible = false };
                if (lista)
                {
                    Padding = new Thickness(8, 6, 6, 6); Foto.Width = 34;
                    foreach (var b in new[] { _cima, _baixo }) b.Margin = new Thickness(0); setas.Children.Add(_cima); setas.Children.Add(_baixo); setas.Width = 24;
                    var g = Kit.Colunas("Auto", "*", "Auto", "Auto"); var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0), Children = { Nome, _numero } };
                    g.Children.Add(Foto); g.Children.Add(Kit.Em(t, 1)); g.Children.Add(Kit.Em(_olho, 2)); g.Children.Add(Kit.Em(setas, 3)); Content = g;
                }
                else
                {
                    Padding = new Thickness(8, 8, 8, 4); foreach (var b in new[] { _cima, _baixo, _esq, _dir }) setas.Children.Add(b);
                    Nome.Rotulo.TextAlignment = TextAlignment.Center; Nome.Rotulo.FontSize = 11.5;
                    var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                    g.Children.Add(Foto); g.Children.Add(setas); g.Children.Add(Kit.Em(Nome, 0, 1));
                    // no canto da miniatura, com fundo próprio: a página pode ser branca ou preta
                    _olho.HorizontalAlignment = HorizontalAlignment.Right; _olho.VerticalAlignment = VerticalAlignment.Top; _olho.Margin = new Thickness(2); _olho.BorderThickness = new Thickness(1); Cores.Pintar(_olho, BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(_olho, BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)); g.Children.Add(_olho); Content = g;
                }
                MouseEnter += (_, __) => DocumentPanel.Surgir(setas, dono._arrasta == null || !dono._andou); MouseLeave += (_, __) => DocumentPanel.Surgir(setas, false);
                MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && Nome.IsMouseOver) { Nome.Editar(); e.Handled = true; } else if (!Nome.Editando) { e.Handled = true; dono.Pegar(this, e); } };
                MouseMove += (_, e) => dono.Levar(e); MouseLeftButtonUp += (_, e) => { if (dono._arrasta == this) { e.Handled = true; dono.Soltar(); } };
                LostMouseCapture += (_, __) => { if (dono._arrasta == this) dono.Desistir(); };
                MouseRightButtonUp += (_, e) => { e.Handled = true; dono.Menu(this); };
            }

            /// <summary>A barra azul é a escolhida com um clique; o olho, a que está aberta no meio.</summary>
            public void Marcar(bool escolhida, bool vista) { Tag = escolhida ? "on" : null; _olho.Visibility = Peca.Se(vista); }

            public void Situar(Folha f, string nome, int i, int n)
            {
                Foto.Folha = f; if (!Nome.Editando) Nome.Rotulo.Text = nome; int col = _dono.Colunas;
                // as setas sem vizinho somem: nas bordas não há com quem trocar
                _cima.Visibility = Peca.Se(i - col >= 0); _baixo.Visibility = Peca.Se(i + col < n); _esq.Visibility = Peca.Se(col > 1 && i % col > 0); _dir.Visibility = Peca.Se(col > 1 && i % col < col - 1 && i + 1 < n);
                _numero.Text = nome == "Página " + (i + 1) ? $"{Medida.Numero(f.W * f.Regua)} × {Medida.Escrever(f.H * f.Regua)}" : "Página " + (i + 1);
            }
        }
    }
}
