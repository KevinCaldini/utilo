using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons
{
    /// <summary>
    /// O menu do botão direito dentro das telas do Utilo: abre no ponteiro, ícone ao lado do texto, borda de 1 px e sombra nenhuma. É uma
    /// janelinha com transparência, que não ganha sombra do Windows em situação nenhuma; por ser pequeno e não rolar, a transparência
    /// não pesa. Fecha com um clique fora, Esc, a roda do mouse, a rolagem da página ou quando a janela perde o foco. Segue o tema.
    /// </summary>
    public sealed class MenuDeContexto
    {
        /// <summary>Uma linha. Sem "Pode", fica apagada e não responde. "Perigo": o ícone é vermelho (excluir).</summary>
        public sealed record Item(string Glifo, string Texto, Action Acao, bool Pode = true, bool Perigo = false);

        static readonly FontFamily Icones = new("Segoe Fluent Icons, Segoe MDL2 Assets"), Letra = new("Segoe UI Variable Text, Segoe UI");
        static MenuDeContexto _aberto;
        /// <summary>O tema (claro ou não) da janela clicada. Só o Utilo põe: o menu das caixas de texto é dele e abre nas janelas de todas as extensões.</summary>
        internal static Func<Window, bool> Tema { get; set; }
        readonly Popup _p;
        readonly Window _janela;

        public static bool Aberto => _aberto != null;
        public static void Fechar() { if (_aberto != null) _aberto._p.IsOpen = false; }

        /// <param name="dono">O elemento clicado: a janela dele é quem diz quando fechar.</param>
        /// <param name="noPonteiro">Falso: embaixo do elemento (aberto pelo teclado).</param>
        public static void Abrir(UIElement dono, IEnumerable<Item> itens, bool noPonteiro = true)
        {
            Fechar();
            _aberto = new MenuDeContexto(dono, itens, noPonteiro);
            _aberto._p.IsOpen = true;
        }

        MenuDeContexto(UIElement dono, IEnumerable<Item> itens, bool noPonteiro)
        {
            bool claro = Tema?.Invoke(Window.GetWindow(dono)) ?? ThemeKit.Light;
            var texto = Tokens.Pincel(claro ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Tokens.Texto);
            var sobre = Tokens.Pincel(claro ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            var lista = new StackPanel { Margin = new Thickness(4) };
            foreach (var i in itens)
            {
                var linha = new StackPanel { Orientation = Orientation.Horizontal, Opacity = i.Pode ? 1 : 0.4 };
                var icone = new TextBlock { Text = i.Glifo, FontFamily = Icones, FontSize = 14, Width = 16, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (i.Perigo) icone.Foreground = Tokens.Pincel(claro ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xFF, 0x6B, 0x62));
                linha.Children.Add(icone);
                linha.Children.Add(new TextBlock { Text = i.Texto, FontSize = 13, Margin = new Thickness(12, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
                var b = new Border { Child = linha, MinHeight = 32, Padding = new Thickness(10, 0, 24, 0), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, IsEnabled = i.Pode };
                b.MouseEnter += (_, __) => Hover.Fundo(b, sobre);
                b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.Transparent);
                b.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    _p.IsOpen = false;
                    i.Acao();
                };
                lista.Children.Add(b);
            }
            var entra = new TranslateTransform();
            var caixa = new Border
            {
                Tag = "cor-fixa",       // já nasce nas cores do tema: o Utilo não converte
                Child = lista, MinWidth = 148, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), UseLayoutRounding = true, SnapsToDevicePixels = true, RenderTransform = entra, Opacity = 0,
                Background = Tokens.Pincel(claro ? Color.FromRgb(0xF9, 0xF9, 0xF9) : Color.FromRgb(0x2C, 0x2C, 0x2C)),
                Borda = Bordas.Janela,
            };
            caixa.Resources.MergedDictionaries.Add(Bordas.DoTema(claro));
            TextElement.SetForeground(caixa, texto); TextElement.SetFontFamily(caixa, Letra);
            _p = SemSombra.Vestir(new Popup
            {
                PlacementTarget = dono, Placement = noPonteiro ? PlacementMode.MousePoint : PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false, Child = caixa,
            });
            _janela = Window.GetWindow(dono);
            _p.Opened += (_, __) =>
            {
                var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
                caixa.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = suave });
                entra.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = suave });
            };
            // aberto, o mouse é do menu: a roda chega nele, não na página
            caixa.PreviewMouseWheel += Roda;
            Mouse.AddPreviewMouseDownOutsideCapturedElementHandler(caixa, (_, __) => _p.IsOpen = false);
            Ouvir(true);
            _p.Closed += (_, __) => { Ouvir(false); if (_aberto == this) _aberto = null; };
        }

        void Ouvir(bool sim)
        {
            if (_janela == null) return;
            if (sim)
            {
                _janela.Deactivated += Saiu; _janela.LocationChanged += Saiu; _janela.PreviewKeyDown += Tecla; _janela.PreviewMouseWheel += Roda;
                _janela.AddHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)Rolou);
                return;
            }
            _janela.Deactivated -= Saiu; _janela.LocationChanged -= Saiu; _janela.PreviewKeyDown -= Tecla; _janela.PreviewMouseWheel -= Roda;
            _janela.RemoveHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)Rolou);
        }

        void Saiu(object s, EventArgs e) => _p.IsOpen = false;
        void Roda(object s, MouseWheelEventArgs e) => _p.IsOpen = false;
        void Rolou(object s, ScrollChangedEventArgs e) { if (e.VerticalChange != 0 || e.HorizontalChange != 0) _p.IsOpen = false; }
        void Tecla(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; _p.IsOpen = false; } }

        // ---------------- caixas de texto ----------------

        /// <summary>
        /// O menu de Recortar, Copiar e Colar de todas as caixas de texto do processo passa a ser este. O que o WPF traz é branco nos dois
        /// temas e tem uma sombra própria (SystemDropShadowChrome). Uma vez só, quando o Utilo abre.
        /// </summary>
        public static void VestirCaixasDeTexto() => EventManager.RegisterClassHandler(typeof(TextBoxBase), FrameworkElement.ContextMenuOpeningEvent, new ContextMenuEventHandler((s, e) =>
        {
            var t = (TextBoxBase)s;
            if (t.ContextMenu != null) return;      // tem um menu próprio
            e.Handled = true;
            Item De(string glifo, string nome, RoutedUICommand c) => new(glifo, nome, () => { t.Focus(); c.Execute(null, t); }, c.CanExecute(null, t));
            var itens = new List<Item>();
            if (!t.IsReadOnly) itens.Add(De("\uE8C6", "Recortar", ApplicationCommands.Cut));
            itens.Add(De(Simbolo.Copiar, "Copiar", ApplicationCommands.Copy));
            if (!t.IsReadOnly) itens.Add(De("\uE77F", "Colar", ApplicationCommands.Paste));
            itens.Add(De("\uE8B3", "Selecionar tudo", ApplicationCommands.SelectAll));
            Abrir(t, itens, e.CursorLeft >= 0);
        }));
    }
}
