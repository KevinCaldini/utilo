using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Opções do Scroll Suave no Explorador: ligar, a sensação (Sutil, Padrão Utilo, Muito suave), a distância e a
    /// inércia, onde vale (lista de arquivos, painel de navegação, painéis de detalhes e visualização) e o Ctrl + roda.
    /// </summary>
    sealed class ScrollView : UserControl
    {
        static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        const string Asm = "Utilo.ScrollSuave";

        readonly PanelWindow _panel;
        readonly StackPanel _page = new() { Margin = new Thickness(12, 0, 12, 24) };
        readonly ScrollViewer _scroll;
        readonly Button _back;
        readonly FrameworkElement _headIcon;
        Action _backAct;

        public ScrollView(PanelWindow panel)
        {
            _panel = panel;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/{Asm};component/Theme.xaml") });
            Resources["Slider"] = EstiloSlider();
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(18, 14, 14, 10), MinHeight = 28 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            _headIcon = Glyph("\uE8CB", 17, "#4CC2FF");
            head.Children.Add(_headIcon);
            _back = new Button { Width = 28, Height = 28, Margin = new Thickness(-6, -4, -4, -4), ToolTip = "Voltar", Visibility = Visibility.Collapsed, Content = Glyph("\uE72B", 12, null) };
            _back.SetResourceReference(StyleProperty, "IconButton");
            _back.Click += (_, __) => GoBack();
            head.Children.Add(_back);
            var title = new TextBlock { Text = "Scroll Suave no Explorador", Margin = new Thickness(12, 0, 8, 1) };
            title.SetResourceReference(StyleProperty, "PageTitle");
            Grid.SetColumn(title, 1);
            head.Children.Add(title);
            root.Children.Add(head);

            _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _scroll.SetResourceReference(StyleProperty, "OverlayScroll");
            Grid.SetRow(_scroll, 1);
            root.Children.Add(_scroll);
            Content = root;
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; GoBack(); } };
        }

        public void Prepare(Action back)
        {
            _backAct = back;
            _back.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            _headIcon.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            Fill();
            _scroll.ScrollToTop();
        }

        void GoBack()
        {
            if (_backAct == null) { _panel.HidePanel(); return; }
            _backAct();
            _panel.HideNow();
        }

        /// <summary>Gravou e passou ao motor. refazer: a página muda (com o clique terminado, nunca no meio dele).</summary>
        void Mudou(bool refazer)
        {
            Settings.Touch();
            Entry.Aplicar();
            if (refazer) Dispatcher.BeginInvoke(new Action(() => { double y = _scroll.VerticalOffset; Fill(); _scroll.ScrollToVerticalOffset(y); }), System.Windows.Threading.DispatcherPriority.Background);
        }

        void Fill()
        {
            var c = Settings.Current;
            _page.Children.Clear();

            var top = new StackPanel();
            top.Children.Add(SwitchRow("Ativar scroll suave no Explorador", c.Ligado, on => { c.Ligado = on; Mudou(true); }));
            top.Children.Add(new TextBlock
            {
                Text = "Funciona por fora do Explorador: nenhum arquivo do Windows é alterado e nada é instalado nele.",
                FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 12, 2), Foreground = Hex("#A8A8A8"),
            });
            _page.Children.Add(Card(top));

            var resto = new StackPanel { IsEnabled = c.Ligado, Opacity = c.Ligado ? 1 : 0.45 };

            resto.Children.Add(Section("Sensação"));
            var sens = new StackPanel();
            sens.Children.Add(Segmentos(c.Sensacao, new[] { ("sutil", "Sutil"), ("padrao", "Padrão Utilo"), ("suave", "Muito suave") }, id =>
            {
                c.Sensacao = id;
                c.Inercia = Config.InerciaDe(id);
                Mudou(true);
            }));
            sens.Children.Add(SliderRow("Distância por rolagem", 0.5, 2.0, 0.1, c.Distancia, v => $"{v:0.0}×", v => { c.Distancia = v; Mudou(false); }));
            sens.Children.Add(SliderRow("Suavidade / inércia", 25, 160, 5, c.Inercia, v => $"{v:0} ms", v => { c.Inercia = v; Mudou(false); }));
            sens.Children.Add(new TextBlock
            {
                Text = "As mudanças valem na hora: role uma pasta do Explorador para sentir.",
                FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 12, 0), Foreground = Hex("#A8A8A8"),
            });
            resto.Children.Add(Card(sens));

            resto.Children.Add(Section("Onde vale"));
            var onde = new StackPanel();
            onde.Children.Add(SwitchRow("Lista de arquivos e pastas (todas as abas)", c.Lista, on => { c.Lista = on; Mudou(false); }));
            onde.Children.Add(SwitchRow("Painel lateral de navegação", c.Navegacao, on => { c.Navegacao = on; Mudou(false); }));
            onde.Children.Add(SwitchRow("Painel de detalhes e visualização", c.Paineis, on => { c.Paineis = on; Mudou(false); }));
            onde.Children.Add(Divider());
            onde.Children.Add(SwitchRow("Ignorar ao segurar Ctrl (zoom dos ícones)", c.IgnorarCtrl, on => { c.IgnorarCtrl = on; Mudou(false); }));
            resto.Children.Add(Card(onde));

            resto.Children.Add(Section("Como funciona"));
            var como = new StackPanel();
            foreach (var t in new[]
            {
                "Vale só nas janelas do Explorador de Arquivos: área de trabalho, barra de tarefas, Iniciar, menus e outros programas continuam com a rolagem do Windows.",
                "Ctrl + roda continua mudando o tamanho dos ícones; Shift e Alt + roda ficam com o Windows.",
                "As partes novas do Explorador (Início e Galeria) já rolam suave sozinhas e continuam como estão.",
            })
                como.Children.Add(new TextBlock { Text = "•  " + t, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 12, 4), Foreground = Hex("#D0D0D0") });
            resto.Children.Add(Card(como));

            _page.Children.Add(resto);
        }

        // ---------------- peças ----------------

        static FrameworkElement SwitchRow(string text, bool on, Action<bool> set)
        {
            var line = new Grid { MinHeight = 34 };
            line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 12, 6) });
            var sw = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            sw.SetResourceReference(StyleProperty, "Switch");
            sw.Checked += (_, __) => set(true);
            sw.Unchecked += (_, __) => set(false);
            Grid.SetColumn(sw, 1); line.Children.Add(sw);
            return line;
        }

        FrameworkElement SliderRow(string text, double min, double max, double passo, double valor, Func<double, string> fmt, Action<double> set)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var val = new TextBlock { Text = fmt(valor), FontSize = 12, Foreground = Hex("#A8A8A8"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(val, 1); g.Children.Add(val);
            sp.Children.Add(g);
            var s = new Slider { Minimum = min, Maximum = max, TickFrequency = passo, Value = valor, Margin = new Thickness(0, 6, 0, 0) };
            s.SetResourceReference(StyleProperty, "Slider");
            // a roda em cima do controle deslizante fica com a página (o valor só muda arrastando ou clicando)
            s.ValueChanged += (_, e) => { val.Text = fmt(e.NewValue); set(Math.Round(e.NewValue / passo) * passo); };
            sp.Children.Add(s);
            return sp;
        }

        FrameworkElement Segmentos(string atual, (string id, string text)[] itens, Action<string> pick)
        {
            var ug = new UniformGrid { Rows = 1, Columns = itens.Length };
            for (int i = 0; i < itens.Length; i++)
            {
                var (id, text) = itens[i];
                var b = new Button { Content = new TextBlock { Text = text, FontSize = 12 }, Cursor = Cursors.Hand, Margin = new Thickness(i == 0 ? 0 : 2, 0, i == itens.Length - 1 ? 0 : 2, 0), Padding = new Thickness(4, 3, 4, 4), MinHeight = 28, HorizontalContentAlignment = HorizontalAlignment.Center };
                b.SetResourceReference(StyleProperty, atual == id ? "AccentPill" : "Pill");
                b.Click += (_, __) => pick(id);
                ug.Children.Add(b);
            }
            return ug;
        }

        static Border Card(UIElement child)
        {
            var b = new Border { Child = child };
            b.SetResourceReference(StyleProperty, "Card");
            return b;
        }

        static TextBlock Section(string text)
        {
            var t = new TextBlock { Text = text, Margin = new Thickness(6, 8, 0, 6) };
            t.SetResourceReference(StyleProperty, "Section");
            return t;
        }

        static Border Divider() => new() { Height = 1, Background = Hex("#14FFFFFF"), Margin = new Thickness(0, 6, 0, 6) };

        static TextBlock Glyph(string g, double size, string color)
        {
            var t = new TextBlock { Text = g, FontFamily = IconFont, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            if (color != null) t.Foreground = Hex(color);
            return t;
        }

        static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }

        /// <summary>Controle deslizante no estilo do Windows 11 (o mesmo da Moldura).</summary>
        static Style EstiloSlider() => (Style)XamlReader.Parse(@"
<Style TargetType='Slider' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Setter Property='Focusable' Value='False'/>
  <Setter Property='IsMoveToPointEnabled' Value='True'/>
  <Setter Property='IsSnapToTickEnabled' Value='True'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Slider'>
        <Grid Height='24' Background='Transparent'>
          <Border Height='4' CornerRadius='2' Background='#9A9A9A' VerticalAlignment='Center' Margin='2,0'/>
          <Track x:Name='PART_Track' VerticalAlignment='Center'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Focusable='False' Command='Slider.DecreaseLarge'>
                <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='4' CornerRadius='2,0,0,2' Background='#4CC2FF' Margin='2,0,0,0'/></ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Focusable='False' Command='Slider.IncreaseLarge'>
                <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb Width='20' Height='20' Focusable='False'>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Grid>
                      <Ellipse Fill='#454545' Stroke='#505050' StrokeThickness='1'/>
                      <Ellipse x:Name='Dot' Width='10' Height='10' Fill='#4CC2FF'/>
                    </Grid>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Dot' Property='Width' Value='12'/><Setter TargetName='Dot' Property='Height' Value='12'/></Trigger>
                      <Trigger Property='IsDragging' Value='True'><Setter TargetName='Dot' Property='Width' Value='8'/><Setter TargetName='Dot' Property='Height' Value='8'/></Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>");
    }
}
