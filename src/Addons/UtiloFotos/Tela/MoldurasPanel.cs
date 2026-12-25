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
using Utilo.Addons.Pdf;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// As molduras do projeto, a de cima primeiro, em grade de duas colunas ou em lista. Arrastar muda quem fica por cima. Embaixo, presos, os
    /// controles da escolhida: opacidade, mesclagem, cor, duplicar, excluir e, sempre por último, o cadeado.
    /// </summary>
    sealed class MoldurasPanel : Border
    {
        const double Vao = Tokens.Respiro, AltoDaLinha = 46;
        readonly UtiloFotosViewModel _m; readonly LayerThumbs _minis; readonly Canvas _faixa = new() { VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent }; readonly ScrollViewer _rola; readonly Border _modo, _pe; readonly TextBlock _conta = Peca.Fraco(), _nada; readonly Button _mais;
        readonly Dictionary<string, Celula> _vivas = new(); List<string> _ordem = new(); Celula _arrasta; Point _pegou; bool _andou; int _de; readonly DispatcherTimer _beira = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        readonly Regua _opacidade; readonly Button _mistura, _excluir, _duplicar; readonly TextBlock _nomeDaMistura = new() { TextTrimming = TextTrimming.CharacterEllipsis }; readonly BotaoDeCor _cor; readonly ToggleButton _trava;
        public event Action PedirFoto; public event Action<TipoDeCamada> Criar;
        static bool Lista => UtiloFotosSettings.Valor.MoldurasEmLista;

        public MoldurasPanel(UtiloFotosViewModel m, LayerThumbs minis)
        {
            _m = m; _minis = minis; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); ClipToBounds = true; Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            _conta.VerticalAlignment = VerticalAlignment.Center; _conta.Margin = new Thickness(8, 1, 0, 0); var grade = Kit.Estilo(new RadioButton { Content = Kit.Glifo("\uE80A", 13), GroupName = "Utilo.Fotos.Molduras", ToolTip = "Grade", Tag = false }, "Parte"); var lista = Kit.Estilo(new RadioButton { Content = Kit.Glifo("\uE8FD", 13), GroupName = "Utilo.Fotos.Molduras", ToolTip = "Lista", Tag = true }, "Parte");
            foreach (var r in new[] { grade, lista }) r.Click += (_, __) => { if ((bool)r.Tag == Lista) return; UtiloFotosSettings.Valor.MoldurasEmLista = (bool)r.Tag; UtiloFotosSettings.Touch(); ModoMudou(); };
            _modo = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(0, 1, 0, 1), Child = Kit.Fila(grade, lista) }; Cores.Pintar(_modo, BorderBrushProperty, Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            _mais = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Mais, 13), "Adicionar moldura", MenuDeMais); _mais.Width = _mais.Height = 30; _mais.Margin = new Thickness(4, 0, 0, 0);
            var topo = Kit.Colunas("Auto", "*", "Auto"); topo.Margin = new Thickness(14, 8, 8, 0); topo.Children.Add(Dicas.Molduras(new TextBlock { Text = "Molduras", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center })); topo.Children.Add(Kit.Em(_conta, 1)); topo.Children.Add(Kit.Em(Kit.Fila(_modo, _mais), 2));
            _nada = Peca.Fraco("Cada foto, cor, gradiente ou texto entra aqui como uma moldura."); _nada.TextAlignment = TextAlignment.Center; _nada.VerticalAlignment = VerticalAlignment.Center; _nada.Margin = new Thickness(24, 0, 24, 0); _nada.IsHitTestVisible = false;
            _rola = Rolavel.De(_faixa); _rola.SizeChanged += (_, __) => Arrumar(false); SmoothWheel.SetNoCache(_rola, true); _rola.MouseLeftButtonUp += (_, e) => { if (!e.Handled && _arrasta == null) _m.Escolher(null); };

            _opacidade = new Regua("Opacidade", 0, 100, 100, v => _m.Mudar("opacidade", c => c with { Opacidade = Math.Round(v) / 100 }), Regua.Porcento);
            _mistura = Kit.Botao("Caixa", _nomeDaMistura, "Como ela se mistura com as de baixo", () => Suspensa.Abrir(_mistura, _mistura.ActualWidth, s => { foreach (var x in Enum.GetValues<Mistura>()) s.Item(Montar.Nome(x), _m.Camada?.Mistura == x, () => _m.Mudar(null, c => c with { Mistura = x })); }));
            _cor = new BotaoDeCor("Cor", lado: 30) { Margin = new Thickness(8, 0, 0, 0) }; _cor.Mudou += t => _m.Mudar("cor", c => Pintada(c, t)); _cor.Fechou += _m.Historico.Fechar;
            _duplicar = Montar.Icone(Icone.Copiar, "Duplicar (Ctrl+D)", () => _m.Duplicar(_m.CamadaId)); _excluir = Montar.Icone(Icone.Lixeira, "Excluir (Delete)", () => _m.Excluir(_m.CamadaId)); _trava = Dicas.Cadeado(Kit.Chave("ChaveIcone", null, null, _ => _m.Travar(_m.CamadaId))); _trava.Width = _trava.Height = 30; _duplicar.Margin = new Thickness(6, 0, 2, 0);
            var linha = Kit.Colunas("*", "Auto", "Auto", "Auto", "Auto"); linha.Margin = new Thickness(0, 6, 0, 0); int n = 0; foreach (var x in new UIElement[] { _mistura, _cor, _duplicar, _excluir, _trava }) linha.Children.Add(Kit.Em(x, n++));
            _pe = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(12, 8, 8, 8), Child = new StackPanel { Children = { _opacidade, linha } } }; Cores.Pintar(_pe, BorderBrushProperty, Tokens.Divisor); _opacidade.Margin = new Thickness(0, 0, 4, 0); linha.Margin = new Thickness(-4, 6, 0, 0);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.Children.Add(topo); g.Children.Add(Kit.Em(new Grid { Children = { _nada, _rola } }, 0, 1)); g.Children.Add(Kit.Em(_pe, 0, 2)); Child = g;
            _m.Mudou += _ => { if (_arrasta != null && _andou) return; Refazer(true); }; _m.Escolheu += Situar; _minis.Chegou += id => { if (_vivas.TryGetValue(id, out var c) && _m.Atual.De(id) is { } k) c.Mini.Foto = _minis.De(k)?.Foto; }; _beira.Tick += (_, __) => NaBeira(); Marcar(); Refazer(false); Situar();
        }

        static Camada Pintada(Camada c, string cor) => c.Tipo switch { TipoDeCamada.Moldura => c with { Borda = cor }, TipoDeCamada.Texto => c with { Letra = c.Letra with { Cor = cor } }, TipoDeCamada.Gradiente => c with { Gradiente = c.Gradiente with { Paradas = c.Gradiente.Paradas.Em(c.Gradiente.Paradas.Count - 1, c.Gradiente.Paradas[^1] with { Cor = cor }) } }, _ => c with { Cor = cor } };
        static string CorDe(Camada c) => c.Tipo switch { TipoDeCamada.Moldura => c.Borda, TipoDeCamada.Texto => c.Letra.Cor, TipoDeCamada.Gradiente => c.Gradiente.Paradas[^1].Cor, _ => c.Cor };

        void MenuDeMais() => Suspensa.Abrir(_mais, 236, s =>
        {
            s.LetraNormal(); s.Item("Imagem ou foto", false, () => PedirFoto?.Invoke(), icone: Kit.Glifo("\uEB9F", 14)); s.Item("Cor sólida", false, () => Criar?.Invoke(TipoDeCamada.Cor), icone: Desenhos.Cor());
            s.Item("Gradiente ou sombra", false, () => Criar?.Invoke(TipoDeCamada.Gradiente), icone: Desenhos.Gradiente()); s.Item("Moldura ou camada vazia", false, () => Criar?.Invoke(TipoDeCamada.Moldura), icone: Desenhos.Moldura()); s.Item("Texto", false, () => Criar?.Invoke(TipoDeCamada.Texto), icone: Kit.Glifo("\uE8D2", 14));
        });

        void Marcar() { foreach (RadioButton r in ((Panel)_modo.Child).Children) r.IsChecked = (bool)r.Tag == Lista; }
        public void ModoMudou() { Marcar(); _faixa.Children.Clear(); _vivas.Clear(); Refazer(false); }

        // ------------------------------------------------ lugares ------------------------------------------------

        double Largo => Math.Max(60, _rola.ViewportWidth - 2 * Tokens.Respiro); double Casa => Lista ? Largo : (Largo - Vao) / 2; double Alto => Lista ? AltoDaLinha : Casa * 0.78 + 30; double Entre => Lista ? 4 : Vao; int Colunas => Lista ? 1 : 2;
        Point Lugar(int i) => new(i % Colunas * (Casa + Vao), i / Colunas * (Alto + Entre));

        void Refazer(bool desliza)
        {
            _ordem = _m.Atual.Camadas.Reverse().Select(c => c.Id).ToList(); _conta.Text = _ordem.Count == 0 ? "" : _ordem.Count.ToString(); _nada.Visibility = Peca.Se(_ordem.Count == 0);
            foreach (var id in _vivas.Keys.Where(k => !_ordem.Contains(k)).ToList()) { _faixa.Children.Remove(_vivas[id]); _vivas.Remove(id); }
            foreach (var id in _ordem) { if (!_vivas.TryGetValue(id, out var c)) { _vivas[id] = c = new Celula(this, id, Lista); _faixa.Children.Add(c); } c.Situar(_m.Atual.De(id)); }
            Arrumar(desliza); Situar();
        }
        void Arrumar(bool desliza)
        {
            if (_rola.ViewportWidth < 1) return; int linhas = (_ordem.Count + Colunas - 1) / Colunas; _faixa.Height = Math.Max(0, linhas * (Alto + Entre) - Entre);
            for (int i = 0; i < _ordem.Count; i++) if (_vivas.TryGetValue(_ordem[i], out var c)) { c.Width = Casa; c.Height = Alto; if (c != _arrasta || !_andou) Por(c, Lugar(i), desliza); }
        }
        static void Por(Celula c, Point p, bool desliza)
        {
            foreach (var (prop, ate) in new[] { (Canvas.LeftProperty, p.X), (Canvas.TopProperty, p.Y) })
            {
                double de = (double)c.GetValue(prop), para = c.Para(prop); if (Math.Abs(para - ate) < 0.5) continue; c.Anotar(prop, ate);
                if (!desliza || double.IsNaN(de)) { c.BeginAnimation(prop, null); c.SetValue(prop, ate); } else c.BeginAnimation(prop, new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        void Situar()
        {
            foreach (var (id, c) in _vivas) c.Tag = id == _m.CamadaId ? "on" : null; var a = _m.Camada; _pe.IsEnabled = a != null; _pe.Opacity = a == null ? 0.45 : 1; _opacidade.Por((a?.Opacidade ?? 1) * 100); _nomeDaMistura.Text = Montar.Nome(a?.Mistura ?? Mistura.Normal);
            bool tinta = a is { EhFoto: false }; _cor.Visibility = Peca.Se(tinta); if (tinta) _cor.Por(CorDe(a)); _excluir.IsEnabled = a is { Presa: false }; bool preso = a?.Presa == true; _trava.IsChecked = preso; _trava.Content = Kit.Glifo(preso ? "\uE72E" : "\uE785", 13);
        }

        // ------------------------------------------------ arrastar ------------------------------------------------

        void Pegar(Celula c, MouseButtonEventArgs e) { _arrasta = c; _andou = false; _pegou = e.GetPosition(c); _de = _ordem.IndexOf(c.Id); c.CaptureMouse(); }
        void Levar(MouseEventArgs e)
        {
            if (_arrasta is not { } c) return; var p = e.GetPosition(_faixa);
            if (!_andou) { var o = Lugar(_ordem.IndexOf(c.Id)); if ((p - new Point(o.X + _pegou.X, o.Y + _pegou.Y)).Length < 5) return; _andou = true; Panel.SetZIndex(c, 5); c.BeginAnimation(Canvas.LeftProperty, null); c.BeginAnimation(Canvas.TopProperty, null); c.BeginAnimation(OpacityProperty, new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(Tokens.Hover))); _beira.Start(); }
            Mover(p);
        }
        void Mover(Point p)
        {
            var c = _arrasta; double x = Math.Clamp(p.X - _pegou.X, 0, Math.Max(0, Largo - Casa)), y = Math.Clamp(p.Y - _pegou.Y, 0, Math.Max(0, _faixa.Height - Alto)); Canvas.SetLeft(c, x); Canvas.SetTop(c, y);
            int col = Math.Clamp((int)((x + Casa / 2) / (Casa + Vao)), 0, Colunas - 1), lin = Math.Max(0, (int)((y + Alto / 2) / (Alto + Entre))), para = Math.Clamp(lin * Colunas + col, 0, _ordem.Count - 1), de = _ordem.IndexOf(c.Id); if (para == de) return; _ordem.RemoveAt(de); _ordem.Insert(para, c.Id); Arrumar(true);
        }
        /// <summary>Perto da borda de cima ou de baixo, a lista rola sozinha.</summary>
        void NaBeira() { if (_arrasta == null || !_andou) { _beira.Stop(); return; } double y = Mouse.GetPosition(_rola).Y, k = y < 36 ? y - 36 : y > _rola.ViewportHeight - 36 ? y - _rola.ViewportHeight + 36 : 0; if (k == 0) return; _rola.ScrollToVerticalOffset(_rola.VerticalOffset + Math.Clamp(k, -60, 60) * 0.25); Mover(Mouse.GetPosition(_faixa)); }
        void Soltar()
        {
            if (_arrasta is not { } c) return; bool andou = _andou; int de = _de, para = _ordem.IndexOf(c.Id); Largar(); if (!andou) { _m.Escolher(c.Id); return; } if (de != para) _m.PorEm(c.Id, _ordem.Count - 1 - para); Arrumar(true);
        }
        void Largar() { _beira.Stop(); if (_arrasta is not { } c) return; _arrasta = null; bool andou = _andou; _andou = false; Panel.SetZIndex(c, 0); c.BeginAnimation(OpacityProperty, null); if (andou) { c.Anotar(Canvas.LeftProperty, double.NaN); c.Anotar(Canvas.TopProperty, double.NaN); } if (c.IsMouseCaptured) c.ReleaseMouseCapture(); }
        public bool Desistir() { if (_arrasta == null || !_andou) return false; Largar(); Refazer(true); return true; }

        void Menu(Celula c)
        {
            _m.Escolher(c.Id); if (_m.Camada is not { } k) return; int i = _m.Atual.Onde(c.Id), n = _m.Atual.Camadas.Count;
            MenuDeContexto.Abrir(c, new[] { new MenuDeContexto.Item(Icone.Lapis, "Renomear", c.Nome.Editar), new MenuDeContexto.Item(Icone.Copiar, "Duplicar", () => _m.Duplicar(c.Id)), new MenuDeContexto.Item("\uE74A", "Mover para cima", () => _m.Empilhar(c.Id, 1), i < n - 1), new MenuDeContexto.Item("\uE74B", "Mover para baixo", () => _m.Empilhar(c.Id, -1), i > 0), new MenuDeContexto.Item(k.Presa ? "\uE785" : "\uE72E", k.Presa ? "Destravar" : "Travar", () => _m.Travar(c.Id)), new MenuDeContexto.Item(Icone.Lixeira, "Excluir", () => _m.Excluir(c.Id), !k.Presa, Perigo: true) });
        }

        sealed class Celula : ContentControl
        {
            readonly Dictionary<DependencyProperty, double> _para = new(); readonly ToggleButton _olho; readonly FrameworkElement _trava; readonly TextBlock _tipo; bool _visivel = true;
            public string Id { get; } public Miniatura Mini { get; } = new(); public InlineName Nome { get; } = new() { MinHeight = 22 };
            readonly MoldurasPanel _dono;
            public double Para(DependencyProperty p) => _para.GetValueOrDefault(p, double.NaN); public void Anotar(DependencyProperty p, double v) => _para[p] = v;

            public Celula(MoldurasPanel dono, string id, bool lista)
            {
                _dono = dono; Id = id; SetResourceReference(StyleProperty, "LinhaDeMoldura"); Nome.Rotulo.FontSize = 12; Nome.Mudou += t => dono._m.Renomear(id, t); _olho = Kit.Chave("ChaveIcone", null, "Mostrar ou esconder", _ => dono._m.Mostrar(id, !_visivel)); _olho.Width = _olho.Height = 24; _trava = Kit.Glifo("\uE72E", 11); _trava.Opacity = 0.75; _tipo = Peca.Fraco(); _tipo.FontSize = 11;
                if (lista)
                {
                    Padding = new Thickness(8, 5, 6, 5); Mini.Width = 44; var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0), Children = { Nome, _tipo } }; Nome.MinHeight = 17; _trava.Margin = new Thickness(0, 0, 6, 0);
                    var g = Kit.Colunas("Auto", "*", "Auto", "Auto"); g.Children.Add(Mini); g.Children.Add(Kit.Em(t, 1)); g.Children.Add(Kit.Em(_trava, 2)); g.Children.Add(Kit.Em(_olho, 3)); Content = g;
                }
                else
                {
                    Padding = new Thickness(6, 6, 6, 2); Mini.BorderThickness = new Thickness(0); var g = new Grid(); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) }); g.Children.Add(Mini); var pe = Kit.Colunas("*", "Auto", "Auto"); pe.Margin = new Thickness(4, 0, -3, 0); pe.Children.Add(Nome); pe.Children.Add(Kit.Em(_trava, 1)); pe.Children.Add(Kit.Em(_olho, 2)); _trava.Margin = new Thickness(2, 0, 2, 0); g.Children.Add(Kit.Em(pe, 0, 1)); Content = g;
                }
                MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { e.Handled = true; dono._m.Escolher(id); if (Nome.IsMouseOver) Nome.Editar(); } else if (!Nome.Editando) { e.Handled = true; dono.Pegar(this, e); } }; MouseMove += (_, e) => { if (dono._arrasta == this) dono.Levar(e); }; MouseLeftButtonUp += (_, e) => { e.Handled = true; if (dono._arrasta == this) dono.Soltar(); };
                LostMouseCapture += (_, __) => { if (dono._arrasta == this) { bool andou = dono._andou; dono.Largar(); if (andou) dono.Refazer(true); } }; MouseRightButtonUp += (_, e) => { e.Handled = true; dono.Menu(this); };
            }
            public void Situar(Camada c)
            {
                if (!Nome.Editando) { Nome.Rotulo.Text = c.Nome; Nome.Rotulo.ToolTip = c.Nome.Length > 14 ? c.Nome : null; } _tipo.Text = Montar.Nome(c.Tipo) + (c.Opacidade < 1 ? "  ·  " + Math.Round(c.Opacidade * 100) + "%" : ""); _trava.Visibility = Peca.Se(c.Presa); _visivel = c.Visivel; _olho.IsChecked = false; _olho.Content = Kit.Glifo(c.Visivel ? "\uE7B3" : "\uED1A", 13); _olho.Opacity = c.Visivel ? 1 : 0.6; Mini.Opacity = c.Visivel ? 1 : 0.35; Mini.Foto = _dono._minis.De(c)?.Foto;
            }
        }
    }
}
