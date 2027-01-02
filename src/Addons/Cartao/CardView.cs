using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;


namespace Utilo.Addons.Cartao
{
    /// <summary>Monta o conteúdo do cartão: cabeçalho, informações, nota com prazo, de onde veio e os botões.</summary>
    public static class CardView
    {
        static readonly Brush Text = B(0xF2F2F2), Value = B(0xEDEDED), Dim = B(0xA8A8A8), Label = B(0x9C9C9C), Missing = B(0x6F6F6F);
        static readonly Color Accent = C(0x4CC2FF), Amber = C(0xFFB04C), Red = C(0xFF7A7A), Green = C(0x6CCB5F);

        public static class G
        {
            public const string Globe = "M2.7,10 A7.3,7.3 0 1 1 17.3,10 A7.3,7.3 0 1 1 2.7,10 Z M10,2.7 C8,4.6 6.8,7.2 6.8,10 C6.8,12.8 8,15.4 10,17.3 C12,15.4 13.2,12.8 13.2,10 C13.2,7.2 12,4.6 10,2.7 Z M2.7,10 H17.3";
            public const string Mail = "M4.5,4.5 H15.5 A2,2 0 0 1 17.5,6.5 V13.5 A2,2 0 0 1 15.5,15.5 H4.5 A2,2 0 0 1 2.5,13.5 V6.5 A2,2 0 0 1 4.5,4.5 Z M3,5.5 L10,11 L17,5.5";
            public const string Chat = "M10,3 A7,7 0 0 0 3.9,13.4 L3,17 L6.7,16.1 A7,7 0 1 0 10,3 Z M7,8.5 H13 M7,11.5 H11";
            public const string Usb = "M7.6,7 H12.4 A1.6,1.6 0 0 1 14,8.6 V16.4 A1.6,1.6 0 0 1 12.4,18 H7.6 A1.6,1.6 0 0 1 6,16.4 V8.6 A1.6,1.6 0 0 1 7.6,7 Z M7.5,7 V2.5 H12.5 V7 M9,4.3 V5.2 M11,4.3 V5.2";
            public const string Pin = "M10,17 C10,17 4.5,12.4 4.5,8 A5.5,5.5 0 0 1 15.5,8 C15.5,12.4 10,17 10,17 Z M13,8 A3,3 0 1 1 7,8 A3,3 0 1 1 13,8 Z";
            public const string Note = "M4,3 H16 C16.6,3 17,3.4 17,4 V12.5 L12.5,17 H4 C3.4,17 3,16.6 3,16 V4 C3,3.4 3.4,3 4,3 Z M17,12.5 H13.5 C12.9,12.5 12.5,12.9 12.5,13.5 V17 M6.5,7 H13.5 M6.5,10 H11";
            public const string Calendar = "M5,4.5 H15 A2,2 0 0 1 17,6.5 V15 A2,2 0 0 1 15,17 H5 A2,2 0 0 1 3,15 V6.5 A2,2 0 0 1 5,4.5 Z M3,8.5 H17 M7,2.8 V6.2 M13,2.8 V6.2";
            public const string Clock = "M3,10 A7,7 0 1 1 17,10 A7,7 0 1 1 3,10 Z M10,6 V10.2 L12.6,11.8";
            public const string Open = "M11,3.5 H16.5 V9 M16.3,3.7 L9,11 M14,12 V15.5 A1,1 0 0 1 13,16.5 H4.5 A1,1 0 0 1 3.5,15.5 V7 A1,1 0 0 1 4.5,6 H8";
            public const string Copy = "M8.5,6.5 H14.5 A2,2 0 0 1 16.5,8.5 V14.5 A2,2 0 0 1 14.5,16.5 H8.5 A2,2 0 0 1 6.5,14.5 V8.5 A2,2 0 0 1 8.5,6.5 Z M13.5,4.5 V4 A1.5,1.5 0 0 0 12,2.5 H5 A1.5,1.5 0 0 0 3.5,4 V11 A1.5,1.5 0 0 0 5,12.5 H5.5";
            public const string Pen = "M13.5,3.5 L16.5,6.5 L7,16 H4 V13 Z";
            public const string Folder = "M2.5,5.5 A1.5,1.5 0 0 1 4,4 H8 L9.6,5.8 H16 A1.5,1.5 0 0 1 17.5,7.3 V15 A1.5,1.5 0 0 1 16,16.5 H4 A1.5,1.5 0 0 1 2.5,15 Z M9,12.5 L12,9.5 M9.6,9.5 H12 V11.9";
            public const string Check = "M4,10.5 L8,14.5 L16,5.5";
        }

        public sealed class Built
        {
            public FrameworkElement Root;
            public TextBlock SizeText;
        }

        /// <summary>Monta o cartão. <paramref name="close"/> esconde o cartão; <paramref name="refresh"/> monta de novo (depois de "Marcar como feito").</summary>
        public static Built Build(FileFacts f, Action close, Action refresh)
        {
            var b = new Built();
            var root = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };

            // ---- cabeçalho: ícone, nome e onde está ----
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = new Image { Source = Utilo.Addons.HistoricoPC.FileIcons.For(f.Path, f.IsDir), Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var names = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(new TextBlock { Text = f.Name, Margin = new Thickness(0, 0, Aparencia.Tem ? 28 : 0, 0), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Text, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Name });
            // embaixo do nome: a pasta à esquerda e a data de criação à direita
            var sub = new DockPanel { Margin = new Thickness(0, 1, 0, 0), LastChildFill = true };
            // a data vem primeiro (encaixada à direita, sempre inteira); a pasta ocupa o resto e ganha "…" se faltar espaço
            if (!string.IsNullOrEmpty(f.Created))
            {
                var cr = new TextBlock { Text = f.Created, ToolTip = "Criado em " + f.Created, FontSize = 11.5, Foreground = Dim, Margin = new Thickness(16, 0, 0, 0), TextWrapping = TextWrapping.NoWrap };
                DockPanel.SetDock(cr, Dock.Right);
                sub.Children.Add(cr);
            }
            sub.Children.Add(new TextBlock { Text = f.Where ?? "", FontSize = 11.5, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub.Children.Count > 0) names.Children.Add(sub);
            Grid.SetColumn(names, 1);
            // na linha do nome: a data, embaixo, continua indo até a borda
            var engrenagem = Aparencia.Icone(28);
            engrenagem.Margin = new Thickness(0, -5, -6, 0);
            engrenagem.HorizontalAlignment = HorizontalAlignment.Right;
            engrenagem.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(engrenagem, 1);
            head.Children.Add(icon); head.Children.Add(names); head.Children.Add(engrenagem);
            root.Children.Add(head);

            // ---- tipo, tamanho, autor, modificado: numa linha só ----
            var line = new Border { Height = 1, Risco = Bordas.Divisor, Margin = new Thickness(0, 10, 0, 0) };
            root.Children.Add(line);
            var grid = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            // sem autor: o campo some e os outros ocupam o espaço.
            // Colunas no tamanho do texto, com um respiro fixo entre elas; se não couber na largura máxima, dividem o espaço.
            bool author = !string.IsNullOrWhiteSpace(f.Author);
            var cols = author ? new[] { 1.25, 0.8, 1.0, 1.25 } : new[] { 1.4, 0.9, 1.3 };
            var data = new System.Collections.Generic.List<ColumnDefinition>();
            foreach (var wgt in cols)
            {
                if (grid.ColumnDefinitions.Count > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                var cd = new ColumnDefinition { Width = GridLength.Auto };
                grid.ColumnDefinitions.Add(cd); data.Add(cd);
            }
            root.Tag = new Action<double>(width =>
            {
                double inner = width - root.Margin.Left - root.Margin.Right;
                bool fits = grid.DesiredSize.Width <= inner + 0.5;
                for (int i = 0; i < data.Count; i++) data[i].Width = fits ? GridLength.Auto : new GridLength(cols[i], GridUnitType.Star);
                // as colunas auto encostam à esquerda; a última vai até a borda
                if (fits && data.Count > 0) data[^1].Width = new GridLength(1, GridUnitType.Star);
            });
            int ci = 0;
            Info(grid, 0, ci, "Tipo", f.TypeName); ci += 2;
            b.SizeText = Info(grid, 0, ci, "Tamanho", f.IsDir ? "Calculando…" : f.Size); ci += 2;
            if (f.IsDir) b.SizeText.MinWidth = 118; // espaço para "152 itens · 127 MB" quando chegar
            if (author) { Info(grid, 0, ci, "Autor", f.Author); ci += 2; }
            Info(grid, 0, ci, "Modificado", f.Modified);
            root.Children.Add(grid);

            var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, -6) };
            bool notesOn = NoteStream.Enabled;

            // ---- nota e prazo ----
            if (f.Note != null)
            {
                var col = C(NoteStream.ColorRgb(f.Note.Color));
                var box = new Border
                {
                    Margin = new Thickness(0, 10, 0, 0),
                    CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0x14, col.R, col.G, col.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, col.R, col.G, col.B)), BorderThickness = new Thickness(1)
                };
                var inner = new Grid();
                inner.Children.Add(new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-1, 7, 0, 7) });
                var content = new StackPanel { Margin = new Thickness(13, 7, 11, 8) };
                content.Children.Add(new TextBlock { Text = f.Note.Text, FontSize = 12.5, Foreground = Text, TextWrapping = TextWrapping.Wrap, LineHeight = 18, MaxHeight = 18 * 6, TextTrimming = TextTrimming.WordEllipsis });
                if (f.Note.Due is DateTime due)
                {
                    var (badge, bc, late) = DueBadge(due);
                    var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    left.Children.Add(new IconeDeAcao(Simbolo.Calendario) { FontSize = 12 });
                    left.Children.Add(new TextBlock { Text = DueDay(due), Margin = new Thickness(7, 0, 0, 1), FontSize = 12, Foreground = B(0xDADADA), VerticalAlignment = VerticalAlignment.Center });
                    left.Children.Add(new System.Windows.Shapes.Ellipse { Width = 3, Height = 3, Fill = B(0x7A7A7A), Margin = new Thickness(8, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                    left.Children.Add(new IconeDeAcao(Simbolo.Relogio) { FontSize = 12 });
                    left.Children.Add(new TextBlock { Text = due.ToString("HH:mm"), Margin = new Thickness(7, 0, 0, 1), FontSize = 12, Foreground = B(0xDADADA), VerticalAlignment = VerticalAlignment.Center });
                    var tag = new Border
                    {
                        CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush(Color.FromArgb(0x26, bc.R, bc.G, bc.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, bc.R, bc.G, bc.B)), BorderThickness = new Thickness(1),
                        Child = new TextBlock { Text = badge, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(bc) }
                    };
                    Grid.SetColumn(tag, 1);
                    row.Children.Add(left); row.Children.Add(tag);
                    content.Children.Add(row);
                    if (late || due.Date == DateTime.Today)
                        buttons.Children.Add(Pill(Simbolo.Feito, Green, "Marcar como feito", () =>
                        {
                            var n = NoteStream.Read(f.Path);
                            if (n != null) { n.Due = null; NoteStream.Write(f.Path, n); }
                            refresh();
                        }));
                }
                inner.Children.Add(content);
                box.Child = inner;
                root.Children.Add(box);
            }

            // ---- de onde veio ----
            var o = f.Origin;
            if (o != null)
            {
                var (glyph, oc) = KindLook(o.Kind);
                var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var bubble = new Border
                {
                    Width = 30, Height = 30, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromArgb(0x22, oc.R, oc.G, oc.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, oc.R, oc.G, oc.B)), BorderThickness = new Thickness(1),
                    Child = Glyph(glyph, oc, 16)
                };
                var txt = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(new TextBlock { Text = o.Title, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(oc) });
                txt.Children.Add(new TextBlock { Text = o.Host, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(txt, 1);
                row.Children.Add(bubble); row.Children.Add(txt);
                root.Children.Add(row);
                // endereços não aparecem (ficam nos botões); só o pendrive mostra a pasta de origem
                if (!string.IsNullOrEmpty(o.Detail) && o.Detail != o.Host && o.Kind == OriginKind.Usb)
                    root.Children.Add(new TextBlock { Text = o.Detail, FontSize = 11.5, Foreground = Dim, Margin = new Thickness(40, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = o.Detail });

                if (o.Kind == OriginKind.Usb)
                {
                    if (!string.IsNullOrEmpty(o.SourcePath) && (File.Exists(o.SourcePath) || Directory.Exists(o.SourcePath)))
                        buttons.Children.Insert(0, Pill(Simbolo.PastaAberta, C(0xD0D0D0), "Abrir a pasta original", () => { close(); Select(o.SourcePath); }));
                }
                else if (!string.IsNullOrEmpty(o.OpenUrl))
                {
                    var label = o.Kind == OriginKind.Mail ? "Abrir o e-mail" : o.Kind == OriginKind.WhatsApp ? "Abrir o WhatsApp" : "Abrir o site";
                    buttons.Children.Insert(0, Pill(Simbolo.Abrir, C(0xD0D0D0), label, () => { close(); OpenUrl(o.OpenUrl); }));
                }
            }

            // ---- botões ----
            if (notesOn)
                buttons.Children.Add(Pill(f.Note != null ? Simbolo.Lapis : Simbolo.Nota, C(0xD0D0D0), f.Note != null ? "Editar nota" : "Adicionar nota", () => { close(); EditNote(f.Path); }));
            if (o != null && !string.IsNullOrEmpty(o.CopyUrl))
            {
                Button copy = null;
                copy = Pill(Simbolo.Copiar, C(0xD0D0D0), "Copiar link", () =>
                {
                    try { Clipboard.SetText(o.CopyUrl); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (((StackPanel)copy.Content).Children[1] is TextBlock t) t.Text = "Copiado";
                });
                buttons.Children.Add(copy);
            }
            if (buttons.Children.Count > 0) root.Children.Add(buttons);

            b.Root = root;
            return b;
        }

        // ---------------- partes ----------------

        static TextBlock Info(Grid g, int row, int col, string label, string value)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Label });
            var v = new TextBlock
            {
                Text = string.IsNullOrEmpty(value) ? "—" : value, FontSize = 12.5, Margin = new Thickness(0, 1, 0, 0),
                Foreground = string.IsNullOrEmpty(value) ? Missing : Value, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value
            };
            sp.Children.Add(v);
            Grid.SetRow(sp, row); Grid.SetColumn(sp, col);
            g.Children.Add(sp);
            return v;
        }

        public static void SetSize(TextBlock t, string value)
        {
            t.Text = string.IsNullOrEmpty(value) ? "—" : value;
            t.Foreground = string.IsNullOrEmpty(value) ? Missing : Value;
            t.ToolTip = value;
        }

        static FrameworkElement Section(string glyph, Color c, string title)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 8) };
            sp.Children.Add(Glyph(glyph, c, 14));
            sp.Children.Add(new TextBlock { Text = title, FontSize = 11.5, Foreground = Dim, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }

        static Button Pill(string glyph, Color c, string text, Action click)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new IconeDeAcao(glyph) { FontSize = 12, Foreground = new SolidColorBrush(c) });
            sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Margin = new Thickness(0, 0, 6, 6), Height = 28 };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Pill");
            b.Click += (s, e) => { try { click(); } catch (Exception ex) { Shell.Log("botão: " + ex.Message); } };
            return b;
        }

        public static FrameworkElement Glyph(string data, Color c, double size)
        {
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data), Stroke = new SolidColorBrush(c), StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            });
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        static (string, Color) KindLook(OriginKind k) => k switch
        {
            OriginKind.Mail => (G.Mail, C(0xFF8C6B)),
            OriginKind.WhatsApp => (G.Chat, C(0x5DD47A)),
            OriginKind.Usb => (G.Usb, C(0xFFB04C)),
            _ => (G.Globe, C(0x4CC2FF)),
        };

        static string DueDay(DateTime d)
        {
            var today = DateTime.Today;
            if (d.Date == today) return "Hoje";
            if (d.Date == today.AddDays(1)) return "Amanhã";
            if (d.Date == today.AddDays(-1)) return "Ontem";
            var fmt = d.Year == today.Year ? "dddd, d 'de' MMMM" : "d 'de' MMMM 'de' yyyy";
            return FileFacts.Cap(d.ToString(fmt, FileFacts.PtBr).Replace("-feira", ""));
        }

        static (string Text, Color Color, bool Late) DueBadge(DateTime due)
        {
            var now = DateTime.Now; var today = DateTime.Today;
            if (due <= now)
            {
                int days = (today - due.Date).Days;
                return (days == 0 ? "venceu hoje" : days == 1 ? "venceu ontem" : $"venceu há {days} dias", Red, true);
            }
            int left = (due.Date - today).Days;
            if (left == 0) return ("hoje", Amber, false);
            if (left == 1) return ("amanhã", Amber, false);
            return ($"em {left} dias", left <= 3 ? Amber : Accent, false);
        }

        // ---------------- ações ----------------

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Shell.Log("abrir link: " + ex.Message); }
        }

        static void Select(string path)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Abre a janelinha de nota do complemento Notas (mesmo pipe do botão direito).</summary>
        static void EditNote(string path)
        {
            Task.Run(() =>
            {
                try
                {
                    using var c = new NamedPipeClientStream(".", "Utilo.Notas.5C1E", PipeDirection.Out);
                    c.Connect(800);
                    var bytes = Encoding.UTF8.GetBytes(path);
                    c.Write(bytes, 0, bytes.Length);
                }
                catch (Exception ex) { Shell.Log("abrir nota: " + ex.Message); }
            });
        }

        static Color C(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        static SolidColorBrush B(uint c) { var b = new SolidColorBrush(C(c)); b.Freeze(); return b; }
    }
}
