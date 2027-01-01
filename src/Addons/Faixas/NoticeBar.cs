using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>A linha de recado embaixo das faixas: o andamento de uma exportação, onde o arquivo ficou ou o que deu errado.</summary>
    sealed class NoticeBar : Border
    {
        readonly TextBlock _texto, _parte;
        readonly Grid _trilho = new() { Width = 150, Height = 3, Margin = new Thickness(14, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly Border _cheio;
        readonly Button _acao, _fechar;
        readonly DispatcherTimer _some = new(DispatcherPriority.Background);
        Action _faz;

        /// <summary>Recado comprido aparece inteiro, em mais de uma linha, em vez de cortado com reticências.</summary>
        public bool Inteiro { set => _texto.TextWrapping = value ? TextWrapping.Wrap : TextWrapping.NoWrap; }
        bool _andando;

        public NoticeBar()
        {
            VerticalAlignment = VerticalAlignment.Bottom; HorizontalAlignment = HorizontalAlignment.Center; Margin = new Thickness(16, 0, 16, 26);
            CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Padding = new Thickness(14, 5, 6, 5); MinHeight = 38; Visibility = Visibility.Collapsed;
            Cores.Pintar(this, BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C)); Cores.Pintar(this, BorderBrushProperty, Bordas.Janela);
            _texto = Kit.Estilo(new TextBlock { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 560 }, "ValorDoLimitador");
            _texto.TextTrimming = TextTrimming.CharacterEllipsis;
            _parte = Kit.Fixos(new TextBlock { FontSize = 12, Width = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
            _cheio = Cores.Pintar(new Border { CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }, BackgroundProperty, Tokens.Acento);
            _trilho.Children.Add(Cores.Pintar(new Border { CornerRadius = new CornerRadius(1.5) }, BackgroundProperty, Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF))); _trilho.Children.Add(_cheio);
            _acao = Kit.Botao("PilulaCurta", null, null, () => _faz?.Invoke()); _acao.Height = 26; _acao.Margin = new Thickness(14, 0, 0, 0);
            _fechar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 9), null, Fechar); _fechar.Width = _fechar.Height = 26; _fechar.Margin = new Thickness(4, 0, 0, 0);
            Child = Kit.Fila(_texto, _trilho, _parte, _acao, _fechar);
            _some.Tick += (_, __) => Fechar();
        }

        void Aparecer()
        {
            _some.Stop();
            if (Visibility == Visibility.Visible && Opacity == 1) return;
            Visibility = Visibility.Visible;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        static Visibility Se(bool sim) => sim ? Visibility.Visible : Visibility.Collapsed;

        public void Andamento(string texto, Action cancelar)
        {
            _andando = true; _texto.Text = texto; _texto.Tag = null; Andar(0);
            _trilho.Visibility = _parte.Visibility = _acao.Visibility = Visibility.Visible; _fechar.Visibility = Visibility.Collapsed;
            _acao.Content = "Cancelar"; _faz = cancelar;
            Aparecer();
        }

        public void Andar(double p) { _cheio.Width = _trilho.Width * Math.Clamp(p, 0, 1); _parte.Text = Math.Floor(p * 100) + "%"; }

        /// <summary>Um recado que some sozinho: mais tempo quando é um problema, e nunca quando o problema tem um botão.</summary>
        public void Dizer(string texto, bool problema, string acao = null, Action faz = null)
        {
            // um aviso não apaga o andamento de uma exportação: ele volta quando ela terminar
            _andando = false;
            _texto.Text = texto; _texto.ToolTip = texto; _texto.Tag = problema ? "atencao" : null;
            _trilho.Visibility = _parte.Visibility = Visibility.Collapsed; _fechar.Visibility = Visibility.Visible;
            _acao.Visibility = Se(acao != null); _acao.Content = acao; _faz = () => { faz?.Invoke(); Fechar(); };
            Aparecer();
            // com um botão de tentar de novo ele espera: a pessoa pode ter saído enquanto a música era separada
            if (problema && acao != null) return;
            _some.Interval = TimeSpan.FromSeconds(Math.Max(problema ? 12 : 8, texto.Length / 15.0 + 2.4)); _some.Start();
        }

        /// <summary>Já há uma exportação andando: pisca a linha dela.</summary>
        public void Lembrar() { if (_andando) BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(300))); }

        public void Fechar() { _some.Stop(); _andando = false; Visibility = Visibility.Collapsed; }
    }
}
