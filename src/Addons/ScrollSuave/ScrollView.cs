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
    /// Opções do Scroll Suave no Explorador, dentro da tela da extensão no Utilo (Meus Apps): a sensação (Sutil, Padrão
    /// Utilo, Muito suave), a distância, a inércia, a aceleração e onde vale. O liga/desliga é o "Ligada" do próprio Utilo,
    /// logo acima; a rolagem, o cabeçalho e o deslize vêm da tela do Utilo.
    /// </summary>
    sealed class ScrollView : UserControl
    {
        const string Asm = "Utilo.ScrollSuave";

        readonly StackPanel _page = new();

        public ScrollView()
        {
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/{Asm};component/Theme.xaml") });
            Resources["Slider"] = EstiloSlider();
            Content = _page;
            Fill();
            Unloaded += (_, __) => Settings.Flush();
        }

        /// <summary>Gravou e passou ao motor. refazer: a página muda (com o clique terminado, nunca no meio dele).</summary>
        void Mudou(bool refazer)
        {
            Settings.Touch();
            Entry.Aplicar();
            if (refazer) Dispatcher.BeginInvoke(new Action(Fill), System.Windows.Threading.DispatcherPriority.Background);
        }

        void Fill()
        {
            var c = Settings.Current;
            _page.Children.Clear();

            _page.Children.Add(Section("Sensação"));
            var sens = new StackPanel();
            sens.Children.Add(Segmentos(c.Sensacao, new[] { ("sutil", "Sutil"), ("padrao", "Padrão Utilo"), ("suave", "Muito suave") }, id =>
            {
                c.Sensacao = id;
                c.Inercia = Config.InerciaDe(id);
                Mudou(true);
            }));
            sens.Children.Add(SliderRow("Distância por rolagem", 0.5, 2.0, 0.1, c.Distancia, v => $"{v:0.0}×", v => { c.Distancia = v; Mudou(false); }));
            sens.Children.Add(SliderRow("Suavidade / inércia", 25, 160, 5, c.Inercia, v => $"{v:0} ms", v => { c.Inercia = v; Mudou(false); }));
            _page.Children.Add(Card(sens));

            _page.Children.Add(Section("Aceleração"));
            var acel = new StackPanel();
            acel.Children.Add(SwitchRow("Acelerar ao rolar rápido", c.Acelerar, on => { c.Acelerar = on; Mudou(true); }));
            var intens = SliderRow("Intensidade da aceleração", 0.5, 1.5, 0.1, c.Intensidade, v => $"até {Math.Clamp(1 + (BaseMax(c.Sensacao) - 1) * v, 1, 4):0.0}×",
                v => { c.Intensidade = v; Mudou(false); });
            intens.IsEnabled = c.Acelerar;
            intens.Opacity = c.Acelerar ? 1 : 0.45;
            acel.Children.Add(intens);
            _page.Children.Add(Card(acel));

            _page.Children.Add(Section("Onde vale"));
            var onde = new StackPanel();
            onde.Children.Add(SwitchRow("Lista de arquivos e pastas (todas as abas)", c.Lista, on => { c.Lista = on; Mudou(false); }));
            onde.Children.Add(SwitchRow("Painel lateral de navegação", c.Navegacao, on => { c.Navegacao = on; Mudou(true); }));
            var foto = SwitchRow("Deslize por foto no painel lateral (experimental)", c.FotoLateral, on => { c.FotoLateral = on; Mudou(false); });
            foto.Margin = new Thickness(24, 0, 0, 0);
            foto.IsEnabled = c.Navegacao;
            foto.Opacity = c.Navegacao ? 1 : 0.45;
            onde.Children.Add(foto);
            onde.Children.Add(SwitchRow("Painel de detalhes e visualização", c.Paineis, on => { c.Paineis = on; Mudou(false); }));
            _page.Children.Add(Card(onde));

            _page.Children.Add(Section("Como funciona"));
            var como = new StackPanel();
            foreach (var t in new[]
            {
                "Funciona por fora do Explorador: nada é instalado nele nem alterado no Windows.",
                "O painel lateral é uma árvore clássica do Windows, que só rola em linhas inteiras: o deslize por foto mostra uma imagem dela deslizando enquanto a árvore de verdade já pula para o lugar.",
                "Ctrl + roda continua mudando o tamanho dos ícones; Shift e Alt + roda ficam com o Windows.",
                "As partes novas do Explorador (Início e Galeria) já rolam suave sozinhas e continuam como estão.",
            })
                como.Children.Add(new TextBlock { Text = "•  " + t, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 12, 4), Foreground = Hex("#D0D0D0") });
            _page.Children.Add(Card(como));
        }

        static double BaseMax(string sensacao) => sensacao switch { "sutil" => 2.5, "suave" => 3.5, _ => 3.0 };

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
