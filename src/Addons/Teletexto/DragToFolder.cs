using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// Levar um roteiro para dentro ou para fora de uma pasta com o mouse. Junto do ponteiro vai o nome dele e o que acontece se soltar ali; a pasta embaixo dele acende em azul
    /// e, para quem está numa pasta, uma faixa no pé da lista serve para tirá-lo dela. O Esc desiste.
    /// </summary>
    sealed class Arraste
    {
        const double Folga = 6, Beirada = 36;       // o quanto o mouse anda até virar arraste; a faixa de cima e de baixo que rola a lista

        /// <summary>O que vale como destino, a pasta (nula: nenhuma) e o cartão que acende.</summary>
        public readonly List<(FrameworkElement Onde, Pasta Pasta, Border Acende)> Alvos = new();

        readonly Grid _pagina; readonly ScrollViewer _rola;
        readonly DispatcherTimer _anda = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        Point? _apertou; Roteiro _r; Border _origem, _aceso, _faixa; Rectangle _risco; Canvas _camada; Border _etiqueta; TextBlock _diz;
        (bool Vale, Pasta Pasta) _destino;

        public Arraste(Grid pagina, ScrollViewer rola)
        {
            _pagina = pagina; _rola = rola;
            pagina.MouseMove += (_, e) => { if (_r == null) return; if (e.LeftButton == MouseButtonState.Pressed) Andar(); else Parar(); };
            pagina.MouseLeftButtonUp += (_, e) => { if (_r == null) return; e.Handled = true; Soltar(); };
            pagina.LostMouseCapture += (_, __) => Parar();
            _anda.Tick += (_, __) =>
            {
                double y = Mouse.GetPosition(_rola).Y, d = y < Beirada ? y - Beirada : y > _rola.ActualHeight - Beirada ? y - _rola.ActualHeight + Beirada : 0;
                if (d == 0) return;
                _rola.ScrollToVerticalOffset(_rola.VerticalOffset + Math.Clamp(d / 3, -12, 12)); Andar();
            };
        }

        public void Ligar(Border cartao, Roteiro r)
        {
            cartao.PreviewMouseLeftButtonDown += (_, e) => _apertou = TeletextoView.Dentro<ButtonBase>(e.OriginalSource as DependencyObject) ? null : e.GetPosition(_pagina);
            cartao.PreviewMouseMove += (_, e) =>
            {
                if (_r != null || _apertou is not { } p || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(_pagina) - p).Length < Folga) return;
                _apertou = null;
                // sem pasta à vista e sem pasta para deixar, não há para onde levar
                if (r.Pasta == null && !Alvos.Exists(a => a.Pasta != null)) return;
                Comecar(cartao, r);
            };
        }

        void Comecar(Border cartao, Roteiro r)
        {
            // prender o mouse já manda um aviso de movimento: antes de tudo isto existir, ele não conta
            if (!_pagina.CaptureMouse()) return;
            _origem = cartao;
            _pagina.Cursor = Cursors.Hand;
            cartao.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.4, Hover.Duracao));

            _camada = new Canvas { IsHitTestVisible = false }; Grid.SetRowSpan(_camada, 3);
            var nome = Peca.Texto(r.Nome); nome.FontWeight = FontWeights.SemiBold;
            _diz = Peca.Texto("", 12, "#A8A8A8"); _diz.Margin = new Thickness(0, 2, 0, 0);
            _etiqueta = new Border { Child = new StackPanel { Children = { nome, _diz } }, MaxWidth = 260, Padding = new Thickness(12, 8, 12, 9), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#2C2C2C") };

            if (TeletextoStore.Pasta(r.Pasta) is { } dele)
            {
                // tracejada: o lugar de soltar (CLAUDE.md, "Bordas finas")
                _risco = new Rectangle { RadiusX = 8, RadiusY = 8, StrokeThickness = 1, StrokeDashArray = new() { 4, 3 }, Contorno = Bordas.Tracejada };
                var t = Peca.Texto($"Tirar da pasta “{dele.Nome}”"); t.Margin = new Thickness(8, 0, 0, 1);
                var dentro = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 0, 12, 0), Children = { PecasDoPainel.Glifo("\uE8DE", 14, Peca.Cor("#C8C8C8")), t } };
                _faixa = new Border { Child = new Grid { Children = { _risco, dentro } }, Height = 52, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Tokens.Respiro), CornerRadius = Tokens.Raio, Background = Peca.Cor("#2C2C2C"), IsHitTestVisible = false };
                Grid.SetRowSpan(_faixa, 3); _pagina.Children.Add(_faixa);
                _faixa.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Hover.Duracao));
            }
            _camada.Children.Add(_etiqueta); _pagina.Children.Add(_camada);
            _r = r; _anda.Start(); Andar();
        }

        void Andar()
        {
            var m = Mouse.GetPosition(_pagina);
            bool Em(FrameworkElement e) => e.IsVisible && new Rect(e.TranslatePoint(default, _pagina), e.RenderSize).Contains(m);
            (bool, Pasta) novo = default; Border acende = null;
            if (_faixa != null && Em(_faixa)) novo = (true, null);
            else if (Em(_rola) && Alvos.Find(a => a.Pasta != null && Em(a.Onde)) is { Onde: not null } a) { novo = (true, a.Pasta); acende = a.Acende; }
            bool mesma = novo is (true, { } p) && p.Id == _r.Pasta;
            if (mesma) acende = null;
            _destino = mesma ? default : novo;
            _diz.Text = mesma ? $"Já está em “{novo.Item2.Nome}”" : !_destino.Vale ? "Solte em cima de uma pasta" : _destino.Pasta != null ? $"Mover para “{_destino.Pasta.Nome}”" : "Deixar sem pasta";
            Hover.Texto(_diz, Peca.Cor(_destino.Vale ? "#4CC2FF" : "#A8A8A8"));
            Acender(acende);
            if (_faixa != null) { bool sim = _destino is (true, null); _risco.Contorno = sim ? Bordas.Escolhida : Bordas.Tracejada; Hover.Fundo(_faixa, Peca.Cor(sim ? "#25465A" : "#2C2C2C")); }
            _etiqueta.Measure(new Size(260, 200)); var t = _etiqueta.DesiredSize;
            Canvas.SetLeft(_etiqueta, Math.Clamp(m.X + 14, Tokens.Respiro, Math.Max(Tokens.Respiro, _pagina.ActualWidth - t.Width - Tokens.Respiro)));
            Canvas.SetTop(_etiqueta, m.Y + 18 + t.Height > _pagina.ActualHeight - Tokens.Respiro ? m.Y - t.Height - 10 : m.Y + 18);
        }

        void Acender(Border c)
        {
            if (c == _aceso) return;
            if (_aceso != null) { _aceso.Borda = Bordas.Cartao; Hover.Fundo(_aceso, Peca.Cor(Pecas.Parado)); }
            _aceso = c;
            if (c != null) { c.Borda = Bordas.Escolhida; Hover.Fundo(c, Peca.Cor("#334CC2FF")); }
        }

        void Soltar()
        {
            var (r, destino) = (_r, _destino);
            Parar();
            if (destino.Vale) TeletextoStore.Mover(r, destino.Pasta?.Id);
        }

        /// <summary>Falso: nada estava sendo levado.</summary>
        public bool Parar()
        {
            _apertou = null;
            if (_r == null) return false;
            _r = null; _anda.Stop(); Acender(null); _pagina.ClearValue(FrameworkElement.CursorProperty);
            _origem.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, Hover.Duracao));
            _pagina.Children.Remove(_camada); if (_faixa != null) _pagina.Children.Remove(_faixa);
            _camada = null; _etiqueta = _faixa = _origem = null; _risco = null; _destino = default;
            _pagina.ReleaseMouseCapture();
            return true;
        }
    }
}
