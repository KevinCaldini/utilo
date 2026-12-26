using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>As peças da tela, já nas cores do tema da vez: tudo é refeito quando ele troca.</summary>
    static class Peca
    {
        public static readonly FontFamily Icones = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static TextBlock Glifo(string g, double tamanho, Brush cor = null) => new()
        {
            Text = g, FontFamily = Icones, FontSize = tamanho, Foreground = cor ?? Tema.Texto, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };

        public static TextBlock Texto(string t, double tamanho = 13, Brush cor = null) => new()
        {
            Text = t, FontSize = tamanho, Foreground = cor ?? Tema.Texto, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };

        public static TextBlock Nota(string t) => new() { Text = t, FontSize = 12, Foreground = Tema.Fraco, TextWrapping = TextWrapping.Wrap };

        /// <summary>A caixa de um controle dentro do cartão: a mesma altura para todos.</summary>
        public static Border Campo(UIElement dentro) => new()
        {
            Child = dentro, Height = 36, CornerRadius = Tokens.Raio, Background = Tema.B("#12FFFFFF"), Borda = Bordas.Cartao, BorderThickness = new Thickness(1), Padding = new Thickness(10, 0, 10, 0),
        };

        public static Grid Colunas(params string[] larguras)
        {
            var g = new Grid(); var c = new GridLengthConverter();
            foreach (var l in larguras) g.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)c.ConvertFromInvariantString(l) });
            return g;
        }

        public static T Na<T>(T e, int coluna) where T : UIElement { Grid.SetColumn(e, coluna); return e; }

        /// <summary>O ícone e o nome de uma linha de opção, com as medidas da <see cref="PecasDoPainel.Linha"/>.</summary>
        public static Grid Nome(string glifo, string texto)
        {
            var g = Colunas("28", "*");
            var ic = PecasDoPainel.Glifo(glifo, 15, Tema.Texto); ic.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(ic);
            var t = Texto(texto); t.Margin = new Thickness(0, 0, 0, 1); g.Children.Add(Na(t, 1));
            return g;
        }

        /// <summary>Um cartão só com um botão, à esquerda.</summary>
        public static Border Acao(string glifo, string texto, Action clique)
        {
            var b = PecasDoPainel.Botao(texto, glifo, clique); b.HorizontalAlignment = HorizontalAlignment.Left;
            return PecasDoPainel.Cartao(b);
        }
    }

    /// <summary>
    /// Um botão: o fundo clareia com o mouse e escurece apertado, em 150 ms (<see cref="HoverBorder"/>). O clique é todo dele: nunca chega ao cartão de trás.
    /// </summary>
    class Botao : HoverBorder
    {
        readonly Action _clique;
        bool _ativo, _alerta, _apertado;

        public Botao(UIElement dentro, Action clique)
        {
            _clique = clique; Child = dentro; Height = 34; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Cursor = Cursors.Hand; AnimaBorda = true;
            Pintar();
            IsEnabledChanged += (_, __) => { Opacity = IsEnabled ? 1 : .45; Pintar(); };
        }

        /// <summary>O escolhido, em azul.</summary>
        public bool Ativo { get => _ativo; set { if (_ativo == value) return; _ativo = value; Pintar(); } }

        /// <summary>Não deu: em vermelho, com o motivo escrito dentro.</summary>
        public bool Alerta { get => _alerta; set { if (_alerta == value) return; _alerta = value; Pintar(); } }

        void Pintar()
        {
            bool sobre = IsMouseOver && IsEnabled;
            if (_alerta) { Background = Tema.B("#24FF99A4", "#14C42B1C"); BorderBrush = Tema.B("#66FF99A4", "#66C42B1C"); return; }
            Background = _ativo ? Tema.B(_apertado ? "#264CC2FF" : sobre ? "#3D4CC2FF" : "#304CC2FF", _apertado ? "#1F005FB8" : sobre ? "#33005FB8" : "#26005FB8")
                                : Tema.B(_apertado ? "#0AFFFFFF" : sobre ? "#1FFFFFFF" : "#12FFFFFF");
            this.Borda = _ativo ? Bordas.Escolhida : Bordas.Cartao;
        }

        protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); Pintar(); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _apertado = false; Pintar(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; _apertado = true; Pintar(); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (!_apertado) return;
            _apertado = false; Pintar();
            _clique?.Invoke();
        }
    }

    /// <summary>A régua do Windows 11, de 0 a 100. O clique duplo volta ao padrão.</summary>
    sealed class Regua : FrameworkElement
    {
        const double Bola = 8, Trilho = 2;
        readonly Action<int> _mudou; readonly Func<int> _padrao;
        readonly SolidColorBrush _azul = Tema.Acento, _fundo = Tema.B("#8BFFFFFF", "#72000000"), _anel = Tema.B("#454545", "#FFFFFF");
        readonly Pen _risco = new(Tema.B("#30FFFFFF", "#22000000"), 1);
        int _v; bool _arrasta;

        public Regua(Action<int> mudou, Func<int> padrao)
        {
            _mudou = mudou; _padrao = padrao; _risco.Freeze();
            Height = 24; MinWidth = 40; Cursor = Cursors.Hand; VerticalAlignment = VerticalAlignment.Center;
            IsEnabledChanged += (_, __) => { Opacity = IsEnabled ? 1 : .4; InvalidateVisual(); };
            MouseEnter += (_, __) => InvalidateVisual(); MouseLeave += (_, __) => InvalidateVisual();
        }

        /// <summary>Com o botão do mouse apertado, quem manda é a mão.</summary>
        public int Valor { get => _v; set { if (_arrasta || _v == value) return; _v = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, m = ActualHeight / 2, x = Bola + (w - 2 * Bola) * _v / 100;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));   // a faixa toda recebe o mouse
            d.DrawRoundedRectangle(_fundo, null, new Rect(0, m - Trilho, w, 2 * Trilho), Trilho, Trilho);
            d.DrawRoundedRectangle(_azul, null, new Rect(0, m - Trilho, x, 2 * Trilho), Trilho, Trilho);
            d.DrawEllipse(_anel, _risco, new Point(x, m), Bola, Bola);
            d.DrawEllipse(_azul, null, new Point(x, m), _arrasta ? 4 : IsMouseOver ? 5.5 : 4.5, _arrasta ? 4 : IsMouseOver ? 5.5 : 4.5);
        }

        void Ir(double x)
        {
            int v = (int)Math.Round(Math.Clamp((x - Bola) / Math.Max(1, ActualWidth - 2 * Bola), 0, 1) * 100);
            if (v == _v) return;
            _v = v; InvalidateVisual(); _mudou(v);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2) { _arrasta = false; ReleaseMouseCapture(); int p = _padrao(); if (p != _v) { _v = p; InvalidateVisual(); _mudou(p); } return; }
            _arrasta = CaptureMouse(); Ir(e.GetPosition(this).X); InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (_arrasta) { e.Handled = true; Ir(e.GetPosition(this).X); } }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { e.Handled = true; if (_arrasta) ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { _arrasta = false; InvalidateVisual(); }
    }

    /// <summary>Uma régua com o ícone (ou o nome) antes e o número depois.</summary>
    sealed class LinhaDeRegua : Grid
    {
        public readonly Regua Regua;
        readonly TextBlock _numero = new() { FontSize = 12, Foreground = Tema.Texto, Width = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        public LinhaDeRegua(FrameworkElement antes, Action<int> mudou, Func<int> padrao, double larguraDoAntes = double.NaN)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            antes.Width = larguraDoAntes; antes.Margin = new Thickness(0, 0, 8, 0);
            Regua = new Regua(v => { _numero.Text = v + "%"; mudou(v); }, padrao);
            Children.Add(antes); Children.Add(Peca.Na(Regua, 1)); Children.Add(Peca.Na(_numero, 2));
        }

        public void Por(int? v) { Regua.IsEnabled = v != null; Regua.Valor = v ?? 0; _numero.Text = v == null ? "" : Regua.Valor + "%"; }
    }

    /// <summary>A lista curta que abre embaixo de um campo: transparente, sem sombra, 8 px. O escolhido leva a barra azul.</summary>
    sealed class ListaCurta
    {
        readonly Popup _p;
        DateTime _fechou;

        public ListaCurta(FrameworkElement dono, Func<IEnumerable<(string Nome, Color Cor, bool Escolhido, Action Clique)>> itens)
        {
            _p = SemSombra.Vestir(new Popup { PlacementTarget = dono, Placement = PlacementMode.Bottom, VerticalOffset = 4, AllowsTransparency = true, StaysOpen = false });
            _p.Closed += (_, __) => { _fechou = DateTime.Now; _p.Child = null; };
            _itens = itens; _dono = dono;
        }

        readonly Func<IEnumerable<(string Nome, Color Cor, bool Escolhido, Action Clique)>> _itens;
        readonly FrameworkElement _dono;

        public void Fechar() => _p.IsOpen = false;

        public void Abrir()
        {
            // o clique no campo com a lista aberta já a fechou: não abre de novo
            if ((DateTime.Now - _fechou).TotalMilliseconds < 200) return;
            var l = new StackPanel { Margin = new Thickness(4) };
            foreach (var i in _itens())
            {
                var linha = new Grid();
                if (i.Escolhido) linha.Children.Add(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = Tema.Acento, HorizontalAlignment = HorizontalAlignment.Left });
                linha.Children.Add(Amostra(i.Nome, i.Cor, new Thickness(12, 0, 12, 0)));
                Brush fundo = i.Escolhido ? Tema.B("#14FFFFFF") : Brushes.Transparent;
                var b = new Border { Child = linha, Height = 32, CornerRadius = Tokens.Raio, Background = fundo, Cursor = Cursors.Hand };
                b.MouseEnter += (_, __) => Hover.Fundo(b, Tema.B("#1FFFFFFF"));
                b.MouseLeave += (_, __) => Hover.Fundo(b, fundo);
                b.MouseLeftButtonUp += (_, e) => { e.Handled = true; _p.IsOpen = false; i.Clique(); };
                l.Children.Add(b);
            }
            var desce = new TranslateTransform();
            var caixa = new Border
            {
                Tag = "cor-fixa", Child = l, Width = Math.Max(150, _dono.ActualWidth), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), UseLayoutRounding = true, RenderTransform = desce,
                Background = Tema.B("#2C2C2C", "#F9F9F9"),
            };
            // o popup mora fora da janela: as bordas do tema daqui vêm junto
            caixa.Resources.MergedDictionaries.Add(Bordas.DoTema(Tema.Light)); caixa.Borda = Bordas.Janela;
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            _p.Child = caixa; _p.IsOpen = true;
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            caixa.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = suave });
            desce.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = suave });
        }

        /// <summary>A bolinha da cor e o nome.</summary>
        public static StackPanel Amostra(string nome, Color cor, Thickness margem)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = margem, VerticalAlignment = VerticalAlignment.Center };
            var b = new SolidColorBrush(cor); b.Freeze();
            s.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = b, Stroke = Tema.B("#40FFFFFF", "#33000000"), StrokeThickness = 1, VerticalAlignment = VerticalAlignment.Center });
            var t = Peca.Texto(nome, 12.5); t.Margin = new Thickness(10, 0, 0, 1); s.Children.Add(t);
            return s;
        }
    }
}
