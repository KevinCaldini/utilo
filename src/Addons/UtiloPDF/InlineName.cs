using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>Um nome que vira caixa de texto no mesmo lugar. Enter ou clicar fora guarda; Esc desiste.</summary>
    sealed class InlineName : Grid
    {
        readonly TextBox _c;
        bool _editando;
        public TextBlock Rotulo { get; } = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        public event Action<string> Mudou;
        public bool Editando => _editando;

        public InlineName()
        {
            MinHeight = 26; Children.Add(Rotulo);
            _c = Kit.Estilo(new TextBox { MaxLength = 120, Visibility = Visibility.Collapsed, Margin = new Thickness(-6, 0, 0, 0) }, "NomeNoLugar");
            _c.LostKeyboardFocus += (_, __) => Fim(true);
            _c.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Fim(e.Key == Key.Enter); } };
            _c.MouseLeftButtonDown += (_, e) => e.Handled = true;
            Children.Add(_c);
        }

        public void Editar() { _editando = true; _c.Text = Rotulo.Text; _c.Visibility = Visibility.Visible; Rotulo.Visibility = Visibility.Hidden; Dispatcher.BeginInvoke(() => { _c.Focus(); _c.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input); }
        void Fim(bool vale)
        {
            if (!_editando) return;
            _editando = false; _c.Visibility = Visibility.Collapsed; Rotulo.Visibility = Visibility.Visible;
            if (vale && _c.Text.Trim() != Rotulo.Text) Mudou?.Invoke(_c.Text.Trim());
        }
    }
}
