using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Utilo.Addons.Moldura
{
    public partial class FrameView : UserControl
    {
        readonly PanelWindow _panel;
        Action _back;
        bool _loading;

        public FrameView(PanelWindow panel)
        {
            InitializeComponent();
            _panel = panel;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; GoBack(); } };
        }

        /// <summary>Mostra as opções atuais. Com "voltar", o painel foi aberto pelo card do Utilo.</summary>
        public void Prepare(Action back)
        {
            _back = back;
            BackButton.Visibility = back != null ? Visibility.Visible : Visibility.Collapsed;
            HeadIcon.Visibility = back != null ? Visibility.Collapsed : Visibility.Visible;
            Load();
            Scroll.ScrollToTop();
        }

        void Load()
        {
            var c = Settings.Current;
            _loading = true;
            ThickSlider.Value = c.Thickness;
            RadiusSlider.Value = c.RadiusTL;
            TLSlider.Value = c.RadiusTL; TRSlider.Value = c.RadiusTR; BLSlider.Value = c.RadiusBL; BRSlider.Value = c.RadiusBR;
            LinkSwitch.IsChecked = c.LinkCorners;
            EdgeTop.IsChecked = c.EdgeTop; EdgeBottom.IsChecked = c.EdgeBottom; EdgeLeft.IsChecked = c.EdgeLeft; EdgeRight.IsChecked = c.EdgeRight;
            (c.Style switch { "preto" => StyleBlack, "branco" => StyleWhite, _ => StyleMica }).IsChecked = true;
            (c.OverWindows ? ScopeWindows : ScopeDesktop).IsChecked = true;
            FitSwitch.IsChecked = c.FitMaximized;
            _loading = false;
            Refresh();
        }

        /// <summary>Textos dos valores e o que aparece conforme as escolhas.</summary>
        void Refresh()
        {
            var c = Settings.Current;
            ThickText.Text = c.Thickness == 0 ? "Só os cantos" : c.Thickness + " px";
            static string R(int v) => v == 0 ? "Reto" : v + " px";
            RadiusText.Text = c.RadiusTL == 0 ? "Retos" : c.RadiusTL + " px";
            TLText.Text = R(c.RadiusTL); TRText.Text = R(c.RadiusTR); BLText.Text = R(c.RadiusBL); BRText.Text = R(c.RadiusBR);
            EdgeBox.IsEnabled = c.Thickness > 0;
            bool linked = c.LinkCorners;
            RadiusSlider.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
            RadiusText.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
            CornerBox.Visibility = linked ? Visibility.Collapsed : Visibility.Visible;
            // encolher as maximizadas só faz sentido quando a moldura fica por cima delas
            FitCard.Visibility = c.OverWindows ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnThick(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || ThickText == null) return;
            Settings.Current.Thickness = (int)Math.Round(e.NewValue);
            Changed();
        }

        void OnEdge(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var c = Settings.Current;
            bool on = ((System.Windows.Controls.Primitives.ToggleButton)sender).IsChecked == true;
            if (sender == EdgeTop) c.EdgeTop = on;
            else if (sender == EdgeBottom) c.EdgeBottom = on;
            else if (sender == EdgeLeft) c.EdgeLeft = on;
            else c.EdgeRight = on;
            Changed();
        }

        void OnRadius(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || RadiusText == null) return;
            var c = Settings.Current;
            int v = (int)Math.Round(e.NewValue);
            c.RadiusTL = c.RadiusTR = c.RadiusBL = c.RadiusBR = v;
            _loading = true;
            TLSlider.Value = TRSlider.Value = BLSlider.Value = BRSlider.Value = v;
            _loading = false;
            Changed();
        }

        void OnCorner(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || BRText == null) return;
            var c = Settings.Current;
            int v = (int)Math.Round(e.NewValue);
            if (sender == TLSlider) c.RadiusTL = v;
            else if (sender == TRSlider) c.RadiusTR = v;
            else if (sender == BLSlider) c.RadiusBL = v;
            else c.RadiusBR = v;
            Changed();
        }

        void OnLink(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var c = Settings.Current;
            c.LinkCorners = LinkSwitch.IsChecked == true;
            if (c.LinkCorners)
            {
                // juntando de novo: os 4 ficam com o raio do primeiro
                int v = c.RadiusTL;
                c.RadiusTR = c.RadiusBL = c.RadiusBR = v;
                _loading = true;
                RadiusSlider.Value = TRSlider.Value = BLSlider.Value = BRSlider.Value = v;
                _loading = false;
            }
            Changed();
        }

        void OnStyle(object sender, RoutedEventArgs e)
        {
            if (_loading || sender is not RadioButton b) return;
            Settings.Current.Style = (string)b.Tag;
            Changed();
        }

        void OnScope(object sender, RoutedEventArgs e)
        {
            if (_loading || sender is not RadioButton b) return;
            Settings.Current.Scope = (string)b.Tag;
            Changed();
        }

        void OnFit(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            Settings.Current.FitMaximized = FitSwitch.IsChecked == true;
            Changed();
        }

        void OnReset(object sender, RoutedEventArgs e)
        {
            Settings.Reset();
            Load();
            Overlay.Apply();
        }

        void Changed()
        {
            Settings.Current.Clamp();
            Settings.SaveSoon();
            Refresh();
            Overlay.Apply();
        }

        void OnBack(object sender, RoutedEventArgs e) => GoBack();

        void GoBack()
        {
            if (_back == null) { _panel.HidePanel(); return; }
            _back();
            _panel.HideNow();
        }
    }
}
