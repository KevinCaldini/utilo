using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.Notas
{
    /// <summary>Escrever a nota e escolher a cor. Usado na janelinha do botão direito e dentro da tela das notas.</summary>
    public partial class NoteEditor : UserControl
    {
        string _path;
        string _color = "amarelo";
        bool _existing;
        bool _confirmDelete;

        /// <summary>Salvou ou apagou (true) ou desistiu (false).</summary>
        public event Action<bool> Done;

        public NoteEditor()
        {
            InitializeComponent();
            foreach (var (id, rgb, name) in NoteStream.Colors)
            {
                var r = new RadioButton
                {
                    Style = (Style)FindResource("ColorDot"), GroupName = "cor", Tag = id, ToolTip = name,
                    Background = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb))
                };
                r.Checked += (s, e) => _color = id;
                Colors.Children.Add(r);
            }
        }

        public string Path => _path;
        public bool Existing => _existing;

        public void Load(string path)
        {
            _path = path;
            var note = NoteStream.Read(path);
            _existing = note != null;
            bool dir = Directory.Exists(path);
            FileIcon.Source = HistoricoPC.FileIcons.For(path, dir);
            FileName.Text = System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;
            FilePlace.Text = Places.Short(System.IO.Path.GetDirectoryName(path.TrimEnd('\\')));
            Box.Text = note?.Text ?? "";
            Box.CaretIndex = Box.Text.Length;
            Box.ScrollToEnd();
            _color = note?.Color ?? "amarelo";
            foreach (RadioButton r in Colors.Children) r.IsChecked = (string)r.Tag == _color;
            DeleteButton.Visibility = _existing ? Visibility.Visible : Visibility.Collapsed;
            ResetDelete();
            ShowError(null);
        }

        public void FocusBox()
        {
            Dispatcher.BeginInvoke(new Action(() => { Box.Focus(); Keyboard.Focus(Box); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        // Enter salva; Shift+Enter pula linha; Esc desiste
        void OnBoxKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                Save();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Done?.Invoke(false);
            }
        }

        void OnSave(object sender, RoutedEventArgs e) => Save();
        void OnCancel(object sender, RoutedEventArgs e) => Done?.Invoke(false);

        void Save()
        {
            var err = NoteIndex.Set(_path, Box.Text, _color);
            if (err != null) { ShowError(err); return; }
            Done?.Invoke(true);
        }

        void OnDelete(object sender, RoutedEventArgs e)
        {
            if (!_confirmDelete)
            {
                _confirmDelete = true;
                DeleteButton.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4));
                DeleteButton.ToolTip = "Clique de novo para apagar";
                return;
            }
            var err = NoteIndex.Remove(_path);
            if (err != null) { ShowError(err); return; }
            Done?.Invoke(true);
        }

        void ResetDelete()
        {
            _confirmDelete = false;
            DeleteButton.ClearValue(ForegroundProperty);
            DeleteButton.ToolTip = "Apagar a nota";
        }

        void ShowError(string text)
        {
            ErrorText.Text = text ?? "";
            ErrorText.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
