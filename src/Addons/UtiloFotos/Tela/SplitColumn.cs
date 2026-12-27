using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Dois cartões, um em cima do outro, com a divisão no vão de 8 px: arrastar aumenta um e diminui o outro, nunca abaixo de 128 px. Dois cliques
    /// voltam às metades. A posição fica guardada como proporção, e vale em qualquer altura de janela.
    /// </summary>
    sealed class SplitColumn : Grid
    {
        public const double Minimo = 128;
        readonly Border _alca = new() { Width = 36, Height = 3, CornerRadius = new CornerRadius(1.5), Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Border _vao;
        double _pegou;

        public SplitColumn(UIElement cima, UIElement baixo)
        {
            RowDefinitions.Add(new RowDefinition { MinHeight = Minimo }); RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.Respiro) }); RowDefinitions.Add(new RowDefinition { MinHeight = Minimo });
            Cores.Pintar(_alca, Border.BackgroundProperty, Tokens.TextoFraco);
            _vao = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeNS, Child = _alca };
            Children.Add(cima); Children.Add(Kit.Em(_vao, 0, 1)); Children.Add(Kit.Em(baixo, 0, 2)); Por(UtiloFotosSettings.Valor.Divisao);

            _vao.MouseEnter += (_, __) => Mostrar(); _vao.MouseLeave += (_, __) => Mostrar();
            _vao.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (e.ClickCount == 2) { Por(0.5); Guardar(0.5); return; } _pegou = e.GetPosition(_vao).Y; _vao.CaptureMouse(); };
            _vao.MouseMove += (_, e) =>
            {
                if (!_vao.IsMouseCaptured) return;
                double todo = ActualHeight - Tokens.Respiro; if (todo < 2 * Minimo) return;
                Por(Math.Clamp(e.GetPosition(this).Y - _pegou, Minimo, todo - Minimo) / todo);
            };
            _vao.MouseLeftButtonUp += (_, e) => { if (!_vao.IsMouseCaptured) return; e.Handled = true; _vao.ReleaseMouseCapture(); };
            _vao.LostMouseCapture += (_, __) => { Guardar(RowDefinitions[0].Height.Value); Mostrar(); };
        }

        void Por(double parte) { RowDefinitions[0].Height = new GridLength(parte, GridUnitType.Star); RowDefinitions[2].Height = new GridLength(1 - parte, GridUnitType.Star); }
        static void Guardar(double parte) { if (UtiloFotosSettings.Valor.Divisao == parte) return; UtiloFotosSettings.Valor.Divisao = parte; UtiloFotosSettings.Touch(); }
        void Mostrar() => _alca.BeginAnimation(OpacityProperty, new DoubleAnimation(_vao.IsMouseOver || _vao.IsMouseCaptured ? 1 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
}
