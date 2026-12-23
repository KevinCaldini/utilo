using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>Ícones (Segoe Fluent Icons) usados no mixer.</summary>
    static class Icone
    {
        public const string Favoritos = "\uE80F", Microfone = "\uE720", Virtual = "\uE8D6", Saida = "\uE7F6", Som = "\uE767",
            Estrela = "\uE734", EstrelaCheia = "\uE735", Lixeira = "\uE74D", Redefinir = "\uE72C", Alfinete = "\uE718", AlfinetePreso = "\uE840",
            Soltar = "\uE8A7", Acoplar = "\uE73F", Minimizar = "\uE921", Fechar = "\uE711", Mais = "\uE710", Antes = "\uE76B", Depois = "\uE76C",
            Tocar = "\uE768", Pausar = "\uE769", Parar = "\uE71A", Gravar = "\uE7C8", Abrir = "\uE8E5", Repetir = "\uE8EE", Pasta = "\uE838",
            Tecla = "\uE765", Baixar = "\uE896", Programas = "\uE71D", Cabo = "\uE703", Nada = "\uE738", Baixo = "\uE70D";
        public static readonly FontFamily Fonte = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    }

    /// <summary>Peças pequenas repetidas nas telas do mixer. As cores vêm dos estilos (tema escuro; o Utilo converte o claro).</summary>
    static class Kit
    {
        const string Asm = "Utilo.Sound";

        /// <summary>Estilos para a janela (cores escuras; o Utilo converte sozinho).</summary>
        public static void Estilos(FrameworkElement raiz)
        {
            foreach (var n in new[] { "Theme.xaml", "SoundTheme.xaml" })
                raiz.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/{Asm};component/{n}") });
        }

        // listas suspensas ficam fora da árvore da janela, onde a conversão do Utilo não chega: já nascem no tema certo
        static readonly Dictionary<bool, ResourceDictionary[]> _doTema = new();
        public static void EstilosDeMenu(FrameworkElement raiz)
        {
            bool claro = ThemeKit.Light;
            if (!_doTema.TryGetValue(claro, out var d))
                _doTema[claro] = d = new[] { ThemeKit.Load(typeof(Kit).Assembly, "Theme.xaml.txt"), ThemeKit.Load(typeof(Kit).Assembly, "SoundTheme.xaml.txt") };
            foreach (var x in d) raiz.Resources.MergedDictionaries.Add(x);
        }

        public static TextBlock Glifo(string g, double tam = 14) => new()
        {
            Text = g, FontFamily = Icone.Fonte, FontSize = tam, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };

        public static T Estilo<T>(T el, string nome) where T : FrameworkElement { el.SetResourceReference(FrameworkElement.StyleProperty, nome); return el; }

        public static Button Botao(string estilo, object conteudo, string dica, Action clique)
        {
            var b = Estilo(new Button { Content = conteudo is string g ? Glifo(g) : conteudo, ToolTip = dica }, estilo);
            b.Click += (_, __) => clique();
            return b;
        }

        public static ToggleButton Chave(string estilo, object conteudo, string dica, Action<bool> mudou)
        {
            var b = Estilo(new ToggleButton { Content = conteudo, ToolTip = dica }, estilo);
            b.Click += (_, __) => mudou(b.IsChecked == true);
            return b;
        }

        public static TextBlock Texto(string t, string estilo = null)
        {
            var x = new TextBlock { Text = t };
            return estilo == null ? x : Estilo(x, estilo);
        }

        /// <summary>Texto de botão centralizado na altura (as pílulas esticadas deixam o texto em cima).</summary>
        public static TextBlock Meio(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center };

        public static T Em<T>(T el, int coluna, int linha = 0) where T : UIElement { Grid.SetColumn(el, coluna); Grid.SetRow(el, linha); return el; }

        public static Grid Colunas(params string[] larguras)
        {
            var g = new Grid();
            var c = new GridLengthConverter();
            foreach (var l in larguras) g.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)c.ConvertFromInvariantString(l) });
            return g;
        }

        public static StackPanel Fila(params UIElement[] itens)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var i in itens) s.Children.Add(i);
            return s;
        }

        /// <summary>De -60 a 0 dB para 0 a 1 (altura do líquido e das barras).</summary>
        public static double Altura(float linear) { double d = Db.De(linear); return d <= -60 ? 0 : Math.Min(1, (d + 60) / 60); }
    }

    /// <summary>Lista suspensa no padrão do Utilo: fecha ao escolher ou clicar fora, rola suave, nunca passa do monitor.</summary>
    sealed class Suspensa
    {
        static Suspensa _aberta;
        static UIElement _fechouDe;
        static DateTime _fechou;
        readonly Popup _p;
        readonly StackPanel _itens = new() { Margin = new Thickness(4, 4, 4, 0) };

        Suspensa(FrameworkElement alvo, double largura, bool direita)
        {
            var rolagem = Kit.Estilo(new ScrollViewer { Content = _itens, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, "OverlayScroll");
            var caixa = new Border
            {
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Width = largura, Child = rolagem,
                Background = Tokens.Pincel(ThemeKit.Map(Color.FromRgb(0x2C, 0x2C, 0x2C))),
                BorderBrush = Tokens.Pincel(ThemeKit.Map(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF))),
                UseLayoutRounding = true, SnapsToDevicePixels = true,
            };
            Kit.EstilosDeMenu(caixa);
            System.Windows.Documents.TextElement.SetForeground(caixa, Tokens.Pincel(ThemeKit.Map(Tokens.Texto)));
            System.Windows.Documents.TextElement.SetFontFamily(caixa, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            System.Windows.Documents.TextElement.SetFontSize(caixa, 12);
            SmoothWheel.Attach(caixa);
            _p = new Popup
            {
                PlacementTarget = alvo, Placement = PlacementMode.Bottom, VerticalOffset = 4, AllowsTransparency = true, StaysOpen = false,
                PopupAnimation = PopupAnimation.Fade, Child = caixa,
            };
            if (direita) _p.HorizontalOffset = alvo.ActualWidth - largura;
            _p.Closed += (_, __) => { _fechou = DateTime.Now; _fechouDe = alvo; if (_aberta == this) _aberta = null; Fechou?.Invoke(); };
        }

        public event Action Fechou;
        public bool Aberta => _p.IsOpen;

        /// <summary>Abre embaixo de "alvo"; nulo se o clique foi o que acabou de fechar esta mesma lista.</summary>
        public static Suspensa Abrir(FrameworkElement alvo, double largura, Action<Suspensa> montar, bool direita = false)
        {
            if (_fechouDe == alvo && (DateTime.Now - _fechou).TotalMilliseconds < 250) return null;
            Fechar();
            var s = new Suspensa(alvo, largura, direita);
            montar(s);
            _aberta = s;
            s._p.IsOpen = true;
            return s;
        }

        public static void Fechar() { if (_aberta != null) _aberta._p.IsOpen = false; }

        public void Limpar() => _itens.Children.Clear();

        public void Titulo(string t) => _itens.Children.Add(new TextBlock
        {
            Text = t, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, _itens.Children.Count == 0 ? 6 : 10, 10, 4),
            Foreground = Tokens.Pincel(ThemeKit.Map(Tokens.TextoFraco))
        });

        public void Nota(string t) => _itens.Children.Add(new TextBlock
        {
            Text = t, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4, 10, 8), Foreground = Tokens.Pincel(ThemeKit.Map(Tokens.TextoFraco))
        });

        public void Item(string texto, bool escolhido, Action acao, string sub = null, FrameworkElement icone = null)
        {
            var g = Kit.Colunas("Auto", "*");
            if (icone != null) { icone.Margin = new Thickness(0, 0, 10, 0); icone.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(icone); }
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = texto, TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub != null) t.Children.Add(new TextBlock { Text = sub, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0), Foreground = Tokens.Pincel(ThemeKit.Map(Tokens.TextoFraco)) });
            g.Children.Add(Kit.Em(t, 1));
            var b = Kit.Estilo(new Button { Content = g, Tag = escolhido ? "on" : null }, "LinhaMenu");
            b.Click += (_, __) => { _p.IsOpen = false; acao(); };
            _itens.Children.Add(b);
        }

        /// <summary>Linha de marcar vários: não fecha a lista.</summary>
        public void Marcar(string id, string nome, bool marcado, Action<bool> mudou)
        {
            var g = Kit.Colunas("Auto", "*");
            g.Children.Add(new TextBlock { Text = id, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 7, 0) });
            g.Children.Add(Kit.Em(new TextBlock { Text = nome, TextTrimming = TextTrimming.CharacterEllipsis }, 1));
            var c = Kit.Estilo(new CheckBox { Content = g, IsChecked = marcado, ToolTip = nome }, "LinhaMarcar");
            c.Click += (_, __) => mudou(c.IsChecked == true);
            _itens.Children.Add(c);
        }
    }

    /// <summary>
    /// Lugar onde uma página troca pela outra deslizando: avançar, a atual sai pela esquerda e a nova entra pela direita;
    /// voltar, o inverso.
    /// </summary>
    sealed class Palco : Grid
    {
        public Palco() { ClipToBounds = true; }
        public UIElement Atual { get; private set; }

        public void Trocar(UIElement nova, int dir)
        {
            if (nova == Atual) return;
            var velha = Atual;
            Atual = nova;
            // sobras de uma troca interrompida no meio
            foreach (UIElement x in Children.Cast<UIElement>().ToList()) if (x != velha && x != nova) Children.Remove(x);
            if (nova is FrameworkElement { Parent: Panel antigo } && antigo != this) antigo.Children.Remove(nova);
            if (!Children.Contains(nova)) Children.Add(nova);
            nova.IsHitTestVisible = true;
            double w = ActualWidth;
            if (velha == null || dir == 0 || w < 1 || !IsVisible)
            {
                if (velha != null) Children.Remove(velha);
                Mover(nova, 0, 0, null);
                return;
            }
            velha.IsHitTestVisible = false;
            Mover(velha, 0, -dir * w, () => { if (Atual != velha) Children.Remove(velha); });
            Mover(nova, dir * w, 0, null);
        }

        static void Mover(UIElement el, double de, double ate, Action fim)
        {
            var t = el.RenderTransform as TranslateTransform;
            if (t == null || t.IsFrozen) el.RenderTransform = t = new TranslateTransform();
            if (de == ate) { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = ate; return; }
            var a = new DoubleAnimation(de, ate, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (fim != null) a.Completed += (_, __) => fim();
            t.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }

    /// <summary>Cartões em duas colunas iguais, com o mesmo espaço (6) entre eles nos dois sentidos.</summary>
    sealed class DuasColunas : Panel
    {
        const double Vao = 6;
        public int Colunas { get; init; } = 2;

        protected override Size MeasureOverride(Size s)
        {
            double w = (s.Width - Vao * (Colunas - 1)) / Colunas, alto = 0, linha = 0;
            int i = 0;
            foreach (UIElement c in InternalChildren)
            {
                c.Measure(new Size(Math.Max(0, w), double.PositiveInfinity));
                linha = Math.Max(linha, c.DesiredSize.Height);
                if (++i % Colunas == 0) { alto += linha + Vao; linha = 0; }
            }
            if (i % Colunas != 0) alto += linha + Vao;
            return new Size(double.IsInfinity(s.Width) ? 0 : s.Width, Math.Max(0, alto - Vao));
        }

        protected override Size ArrangeOverride(Size s)
        {
            double w = (s.Width - Vao * (Colunas - 1)) / Colunas, y = 0;
            for (int i = 0; i < InternalChildren.Count; i += Colunas)
            {
                double alto = 0;
                for (int k = 0; k < Colunas && i + k < InternalChildren.Count; k++) alto = Math.Max(alto, InternalChildren[i + k].DesiredSize.Height);
                for (int k = 0; k < Colunas && i + k < InternalChildren.Count; k++) InternalChildren[i + k].Arrange(new Rect(k * (w + Vao), y, w, alto));
                y += alto + Vao;
            }
            return s;
        }
    }
}
