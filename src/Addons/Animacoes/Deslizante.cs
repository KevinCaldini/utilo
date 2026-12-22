using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Utilo.Addons.Animacoes
{
    /// <summary>O controle deslizante das durações, no mesmo estilo do Scroll Suave e da Moldura.</summary>
    static class Deslizante
    {
        static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>Uma linha com o nome, o valor em segundos à direita e o controle embaixo.</summary>
        public static FrameworkElement Linha(string texto, double min, double max, double passo, double valor, Action<double> set, double topo = 0)
        {
            double Passo(double v) => Math.Round(Math.Round(v / passo) * passo, 2);
            string Texto(double v) => Passo(v).ToString("0.0", PtBr) + " s";
            var sp = new StackPanel { Margin = new Thickness(0, topo, 0, 0) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = texto, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var val = new TextBlock { Text = Texto(valor), FontSize = 12, Foreground = Tokens.Pincel(Tokens.TextoFraco), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(val, 1); g.Children.Add(val);
            sp.Children.Add(g);
            var s = new Slider { Minimum = min, Maximum = max, TickFrequency = passo, Value = valor, Margin = new Thickness(0, 6, 0, 0) };
            s.SetResourceReference(FrameworkElement.StyleProperty, "Slider");
            // a roda em cima do controle fica com a página (o valor só muda arrastando ou clicando)
            s.ValueChanged += (_, e) => { val.Text = Texto(e.NewValue); set(Passo(e.NewValue)); };
            sp.Children.Add(s);
            return sp;
        }

        public static Style Estilo() => (Style)XamlReader.Parse(@"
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
