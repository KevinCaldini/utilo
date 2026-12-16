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
            var c = Settings.Current;
            _loading = true;
            ThickSlider.Value = c.Thickness;
            RadiusSlider.Value = c.Radius;
            (c.Style switch { "preto" => StyleBlack, "branco" => StyleWhite, _ => StyleMica }).IsChecked = true;
            (c.OverWindows ? ScopeWindows : ScopeDesktop).IsChecked = true;
            _loading = false;
            Labels();
            Scroll.ScrollToTop();
        }

        void Labels()
        {
            int t = (int)ThickSlider.Value, r = (int)RadiusSlider.Value;
            ThickText.Text = t == 0 ? "Só os cantos" : t + " px";
            RadiusText.Text = r == 0 ? "Retos" : r + " px";
        }

        void OnThick(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (ThickText == null) return;
            Labels();
            if (_loading) return;
            Settings.Current.Thickness = (int)Math.Round(e.NewValue);
            Changed();
        }

        void OnRadius(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (RadiusText == null) return;
            Labels();
            if (_loading) return;
            Settings.Current.Radius = (int)Math.Round(e.NewValue);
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

        static void Changed()
        {
            Settings.Current.Clamp();
            Settings.SaveSoon();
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
