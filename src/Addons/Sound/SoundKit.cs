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
        public const string Favoritos = "\uE734", Microfone = "\uE720", Virtual = "\uE8D6", Saida = "\uE7F6", Som = "\uE767",
            Estrela = "\uE734", EstrelaCheia = "\uE735", Lixeira = Simbolo.Lixeira, Redefinir = Simbolo.Recarregar, Alfinete = Simbolo.Fixar, AlfinetePreso = Simbolo.Fixado,
            Soltar = Simbolo.Soltar, Minimizar = Simbolo.Minimizar, Fechar = Simbolo.FecharJanela, Mais = Simbolo.Mais, Antes = Simbolo.Antes, Depois = Simbolo.Depois,
            Tocar = "\uE768", Pausar = "\uE769", Anterior = "\uE892", Proxima = "\uE893", Parar = "\uE71A", Gravar = "\uE7C8", Abrir = "\uE8E5", Repetir = "\uE8EE", Pasta = "\uE838",
            Computador = "\uE977", Avancado = "\uF0E2", Solo = "\uE7F6", Mudo = "\uE74F", Eq = "\uE9E9", Copiar = Simbolo.Copiar, Ajustes = Simbolo.Engrenagem, Info = "\uE946", Programas = "\uE71D", Cabo = "\uE703", Nada = Simbolo.Menos, Baixo = Simbolo.Baixo, Recarregar = Simbolo.Recarregar, Voltar = Simbolo.Voltar, Deck = "\uE75F", Lapis = Simbolo.Lapis, Salvar = "\uE74E", Tirar = Simbolo.Tirar, Cima = Simbolo.Cima, Recuar = "\uEB9E", Avancar = "\uEB9D";
        /// <summary>Dois lados que viram um (Mono): o Windows não tem este desenho na fonte.</summary>
        public static System.Windows.Shapes.Path Mono()
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0.8,2 C5,2 4.2,6 8,6 M0.8,10 C5,10 4.2,6 8,6 M8,6 L13.2,6"), StrokeThickness = 1.4, Width = 14, Height = 12,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center,
            };
            CorDoTexto(p, System.Windows.Shapes.Shape.StrokeProperty);
            return p;
        }

        /// <summary>Tocar dentro de um círculo, no traço dos ícones do Windows (botão Tutorial).</summary>
        public static FrameworkElement TocarNoCirculo()
        {
            var aro = new System.Windows.Shapes.Ellipse { Width = 15, Height = 15, StrokeThickness = 1.2 };
            var seta = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M6,4.7 L10.6,7.5 L6,10.3 Z"), StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round, Width = 15, Height = 15,
            };
            CorDoTexto(aro, System.Windows.Shapes.Shape.StrokeProperty);
            CorDoTexto(seta, System.Windows.Shapes.Shape.StrokeProperty); CorDoTexto(seta, System.Windows.Shapes.Shape.FillProperty);
            return new Grid { Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center, Children = { aro, seta } };
        }

        static readonly Geometry _tocar = Geometry.Parse("M4,2 L12,7 L4,12 Z"), _pausar = Geometry.Parse("M3,2 H6 V12 H3 Z M8,2 H11 V12 H8 Z");
        /// <summary>Tocar e pausar desenhados em pontos inteiros de uma caixa de 14: nítidos e no centro em qualquer escala do Windows.</summary>
        public static System.Windows.Shapes.Path TocarOuPausar()
        {
            var p = new System.Windows.Shapes.Path { Data = _tocar, Width = 14, Height = 14, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            CorDoTexto(p, System.Windows.Shapes.Shape.FillProperty); CorDoTexto(p, System.Windows.Shapes.Shape.StrokeProperty);
            return p;
        }
        public static void Tocando(System.Windows.Shapes.Path p, bool sim) { p.Data = sim ? _pausar : _tocar; p.StrokeThickness = sim ? 0 : 1; }

        /// <summary>A cor do texto do botão em que o desenho está, também quando ele está ligado ou o tema troca.</summary>
        static void CorDoTexto(System.Windows.Shapes.Shape s, DependencyProperty p) =>
            s.SetBinding(p, new System.Windows.Data.Binding { RelativeSource = System.Windows.Data.RelativeSource.Self, Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty) });
        public static readonly FontFamily Fonte = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    }

    /// <summary>
    /// Peças pequenas repetidas nas telas do mixer. As cores vêm dos estilos e de <see cref="Cores"/>. Este arquivo também é linkado no
    /// Utilo Faixas: o que depende do som ou dos dials fica em DialGroup.cs.
    /// </summary>
    static partial class Kit
    {
        /// <summary>
        /// A dica completa de um controle: o nome, o que ele faz e, em passos, como usar. Fica na tela enquanto o mouse estiver em cima.
        /// </summary>
        public static T Dica<T>(T el, string titulo, string texto, params string[] passos) where T : FrameworkElement
        {
            el.ToolTip = Dica(titulo, texto, passos);
            ToolTipService.SetShowDuration(el, 120000);
            return el;
        }
        public static ToolTip Dica(string titulo, string texto, params string[] passos) => new() { Content = Explicar(titulo, texto, passos) };

        // O WPF deixa a dica aberta enquanto o mouse estiver entre o controle e ela (para dar para passar o mouse na dica). As
        // daqui são grandes e cobrem os controles vizinhos: ficavam presas na tela até um clique fora.
        static ToolTip _dica;

        // herdada por tudo o que está dentro: o evento da dica não sobe pela árvore, então quem escuta é a classe inteira e só
        // responde pelos controles marcados
        static readonly DependencyProperty DicaSoltaProperty = DependencyProperty.RegisterAttached("DicaSolta", typeof(bool), typeof(Kit),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

        static Kit() => EventManager.RegisterClassHandler(typeof(FrameworkElement), ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler((s, _) =>
        {
            if (s is not FrameworkElement { ToolTip: { } dica } el || !(bool)el.GetValue(DicaSoltaProperty)) return;
            // texto simples também vira um ToolTip nosso: o que o WPF cria sozinho não dá para fechar
            if (dica is not ToolTip t) el.ToolTip = t = new ToolTip { Content = dica };
            _dica = t;
            el.MouseLeave -= SemDica; el.MouseLeave += SemDica;
        }));

        /// <summary>As dicas de tudo o que está dentro de "raiz" somem assim que o mouse sai do controle.</summary>
        public static void FecharDicas(UIElement raiz) => raiz.SetValue(DicaSoltaProperty, true);

        static void SemDica(object s, MouseEventArgs e)
        {
            ((UIElement)s).MouseLeave -= SemDica;
            if (_dica is { IsOpen: true } t) t.IsOpen = false;
            _dica = null;
        }

        static StackPanel Explicar(string titulo, string texto, string[] passos)
        {
            var p = new StackPanel { MaxWidth = 292, Margin = new Thickness(4, 2, 4, 3) };
            // a dica herda a letra e a cor do controle dela, não do modelo: num ícone ou num botão ligado sairia maior, apagada ou
            // preta. Aqui elas são sempre as mesmas
            Cores.Pintar(p, System.Windows.Documents.TextElement.ForegroundProperty, Tokens.Texto);
            System.Windows.Documents.TextElement.SetFontFamily(p, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            System.Windows.Documents.TextElement.SetFontSize(p, 12);
            p.Children.Add(new TextBlock { Text = titulo, FontSize = 13, FontWeight = FontWeights.SemiBold });
            p.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, LineHeight = 17, Opacity = 0.86, Margin = new Thickness(0, 4, 0, 0) });
            for (int i = 0; i < passos.Length; i++)
            {
                var g = Colunas("18", "*"); g.Margin = new Thickness(0, i == 0 ? 8 : 4, 0, 0);
                g.Children.Add(new TextBlock { Text = i + 1 + ".", FontWeight = FontWeights.SemiBold, LineHeight = 17 });
                g.Children.Add(Em(new TextBlock { Text = passos[i], TextWrapping = TextWrapping.Wrap, LineHeight = 17, Opacity = 0.86 }, 1));
                p.Children.Add(g);
            }
            return p;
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

        /// <summary>Algarismos todos da mesma largura, para um número que muda não empurrar nada.</summary>
        public static TextBlock Fixos(TextBlock t) { System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); return t; }

        /// <summary>Segundos como 1:05 ou 1:02:03.</summary>
        public static string Relogio(double s)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, s));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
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

        /// <summary>A linha fina de separação, de ponta a ponta.</summary>
        public static Border Divisor() => Cores.Pintar(new Border { Height = 1, SnapsToDevicePixels = true }, Border.BackgroundProperty, Bordas.Divisor);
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
