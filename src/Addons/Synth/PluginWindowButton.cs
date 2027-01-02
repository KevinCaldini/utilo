using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Abre e fecha a tela do plugin. O desenho de abrir vira um X enquanto ela está aberta, e volta sozinho quando ela é fechada pela barra de
    /// título: quem manda é sempre o que o programa do plugin conta, nunca o clique.
    /// </summary>
    sealed class PluginWindowButton : Button
    {
        /// <summary>A altura da lista ao lado.</summary>
        public const double Lado = 32;
        readonly TextBlock _abrir = Kit.Glifo(Icone.Soltar, 14), _fechar = Kit.Glifo(Icone.Fechar, 10);
        bool _aberta;

        public PluginWindowButton(Action clique)
        {
            Kit.Estilo(this, "BotaoIcone"); Width = Height = Lado;
            foreach (var t in new[] { _abrir, _fechar }) { t.RenderTransformOrigin = new Point(0.5, 0.5); t.RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new RotateTransform() } }; }
            Content = new Grid { Children = { _abrir, _fechar } };
            Click += (_, _) => clique();
            Virar(TimeSpan.Zero);
        }

        public bool Aberta { get => _aberta; set { if (_aberta == value) return; _aberta = value; Virar(Hover.Duracao.TimeSpan); } }

        void Virar(TimeSpan t)
        {
            ToolTip = _aberta ? "Fechar tela do plugin" : "Abrir tela do plugin";
            Mover(_abrir, !_aberta, 45, t); Mover(_fechar, _aberta, -45, t);
        }

        /// <summary>Quem sai gira, encolhe e some enquanto o outro chega.</summary>
        static void Mover(TextBlock el, bool aVista, double giro, TimeSpan t)
        {
            var g = (TransformGroup)el.RenderTransform;
            DoubleAnimation Ate(double v) => new(v, t) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            el.BeginAnimation(OpacityProperty, Ate(aVista ? 1 : 0));
            g.Children[0].BeginAnimation(ScaleTransform.ScaleXProperty, Ate(aVista ? 1 : 0.6)); g.Children[0].BeginAnimation(ScaleTransform.ScaleYProperty, Ate(aVista ? 1 : 0.6));
            g.Children[1].BeginAnimation(RotateTransform.AngleProperty, Ate(aVista ? 0 : giro));
        }
    }
}
