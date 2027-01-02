using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// Um efeito pronto do Início: a cena de ponta a ponta, o nome embaixo sobre um escurecido suave e, no canto de cima, "Editar módulo". Clicar no
    /// cartão aplica; o botão é irmão da área clicável, e não filho, então um clique nunca vale pelos dois. A cena é escura nos dois temas, e o que
    /// fica por cima dela também.
    /// </summary>
    sealed class PresetCard : Grid
    {
        static readonly Brush Escurecido = SceneKit.Degrade(false, (Color.FromArgb(0, 4, 6, 12), 0), (Color.FromArgb(0x70, 4, 6, 12), 0.45), (Color.FromArgb(0xD8, 4, 6, 12), 1)),
            Fundo = Tokens.Pincel(Color.FromArgb(0x80, 0x10, 0x12, 0x1A)), FundoAceso = Tokens.Pincel(Color.FromArgb(0xE0, 0x38, 0x3E, 0x4E)), Contorno = Tokens.Pincel(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            Claro = Tokens.Pincel(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)), Nada = Tokens.Pincel(Color.FromArgb(0, 0xFF, 0xFF, 0xFF));

        readonly LivePreview _cena;
        readonly HoverBorder _borda = new() { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), AnimaBorda = true, IsHitTestVisible = false };
        readonly Border _uso;
        bool _escolhido, _dentro;

        public Efeito Efeito { get; }

        public PresetCard(Efeito e, Action aplicar, Action editar)
        {
            Efeito = e;
            _cena = new LivePreview(e, Tokens.Raio) { Anda = true };
            var brilho = new Border { CornerRadius = Tokens.Raio, Background = Nada };
            var pe = new Border { CornerRadius = new CornerRadius(0, 0, 8, 8), Background = Escurecido, VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(12, 26, 12, 10) };
            pe.Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = e.Nome, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = e.Descricao, FontSize = 11.5, Foreground = Tokens.Pincel(Color.FromRgb(0xD2, 0xD6, 0xDF)), Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis },
                },
            };
            var escuro = Tokens.Pincel(Color.FromRgb(0x06, 0x1B, 0x28));
            _uso = new Border
            {
                Height = 22, CornerRadius = new CornerRadius(6), Background = Tokens.Pincel(Color.FromRgb(0x4C, 0xC2, 0xFF)), Padding = new Thickness(7, 0, 8, 1), Margin = new Thickness(Tokens.Respiro), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
                Child = Kit.Fila(new TextBlock { Text = "\uE73E", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Foreground = escuro, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 5, 0) },
                    new TextBlock { Text = "Em uso", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = escuro, VerticalAlignment = VerticalAlignment.Center }),
            };
            var corpo = Kit.Estilo(new Button { Content = new Grid { Children = { _cena, brilho, pe, _uso } } }, "SobreACena");
            corpo.HorizontalContentAlignment = HorizontalAlignment.Stretch; corpo.VerticalContentAlignment = VerticalAlignment.Stretch;
            corpo.Click += (_, __) => aplicar();

            var fundo = new Border { CornerRadius = Tokens.Raio, Background = Fundo, BorderBrush = Contorno, BorderThickness = new Thickness(1), Child = new TextBlock { Text = Simbolo.Lapis, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var lapis = Kit.Estilo(new Button { Content = fundo, Width = 30, Height = 30, Margin = new Thickness(Tokens.Respiro), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Editar módulo", Opacity = 0.72 }, "SobreACena");
            lapis.Click += (_, ev) => { ev.Handled = true; editar(); };
            lapis.MouseEnter += (_, __) => Hover.Fundo(fundo, FundoAceso); lapis.MouseLeave += (_, __) => Hover.Fundo(fundo, Fundo);

            Children.Add(corpo); Children.Add(_borda); Children.Add(lapis);
            MouseEnter += (_, __) => { _dentro = _cena.Destaque = true; Hover.Fundo(brilho, Claro); Aparecer(lapis, 1); Contornar(); };
            MouseLeave += (_, __) => { _dentro = false; _cena.Destaque = _escolhido; Hover.Fundo(brilho, Nada); Aparecer(lapis, 0.72); Contornar(); };
            Contornar();
        }

        static void Aparecer(UIElement x, double quanto) => x.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(quanto, Hover.Duracao) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });

        void Contornar()
        {
            _borda.BorderThickness = new Thickness(_escolhido ? 2 : 1);
            Cores.Pintar(_borda, Border.BorderBrushProperty, _escolhido ? Bordas.Escolhida : _dentro ? Bordas.Destaque : Bordas.Cartao);
        }

        /// <summary>É o efeito que está nas luzes: contorno azul e a etiqueta "Em uso".</summary>
        public bool Escolhido
        {
            get => _escolhido;
            set { if (_escolhido == value) return; _escolhido = value; _uso.Visibility = value ? Visibility.Visible : Visibility.Collapsed; _cena.Destaque = value || _dentro; Contornar(); }
        }
    }
}
