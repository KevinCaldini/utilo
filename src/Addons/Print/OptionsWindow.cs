using System.Windows;
using System.Windows.Controls;

namespace Utilo.Addons.Print
{
    /// <summary>Opções do print efêmero: quando o arquivo temporário some.</summary>
    public sealed class OptionsWindow : MicaWindow
    {
        public OptionsWindow() : base("Print efêmero", false)
        {
            Width = 420; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var sp = new StackPanel { Margin = new Thickness(16, 4, 16, 16) };

            var after = U.Switch();
            after.IsChecked = Config.D.DeleteAfterPaste;
            after.Checked += (_, __) => { Config.D.DeleteAfterPaste = true; Config.Save(); };
            after.Unchecked += (_, __) => { Config.D.DeleteAfterPaste = false; Config.Save(); };
            sp.Children.Add(U.Card(Row("Apagar depois de colar", "O arquivo some alguns segundos depois do Ctrl+V.", after)));

            var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var m in new[] { 1, 5, 10, 30, 60 })
            {
                var c = U.Chip(m == 60 ? "1 hora" : m + " min", "tempo");
                c.IsChecked = Config.D.Minutes == m;
                int mm = m;
                c.Checked += (_, __) => { Config.D.Minutes = mm; Config.Save(); };
                chips.Children.Add(c);
            }
            var limit = new StackPanel();
            limit.Children.Add(new TextBlock { Text = "Tempo limite", FontSize = 14 });
            limit.Children.Add(new TextBlock { Text = "Mesmo sem colar, o print é apagado depois disso.", FontSize = 12, Foreground = U.B("#A8A8A8"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            limit.Children.Add(chips);
            sp.Children.Add(U.Card(limit));
            Body.Children.Add(sp);
        }

        static UIElement Row(string title, string sub, UIElement right)
        {
            var d = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            d.Children.Add(right);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            t.Children.Add(new TextBlock { Text = title, FontSize = 14 });
            t.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = U.B("#A8A8A8"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            d.Children.Add(t);
            return d;
        }
    }
}
