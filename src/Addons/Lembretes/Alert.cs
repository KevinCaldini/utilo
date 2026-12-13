using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Utilo.Addons.Lembretes
{
    /// <summary>
    /// Como o lembrete chega: notificação do Windows (pelo ícone do Utilo) ou, com o "Não incomodar" ligado (ou tela
    /// cheia/apresentação), o aviso próprio do app no canto da tela. Se pedido, lê o lembrete em voz alta.
    /// </summary>
    public static class Alert
    {
        public static void Fire(Reminder r, Action open)
        {
            bool quiet = Quiet();
            var notify = AppDomain.CurrentDomain.GetData("Utilo.Notificar") as Action<string, string, Action>;
            Shell.Log($"tocou \"{r.Title}\" ({(quiet ? "não incomodar: aviso próprio" : notify != null ? "notificação do Windows" : "sem hub: aviso próprio")})");
            if (quiet || notify == null) AlertWindow.Show(r, open);
            else notify(Title(r), Body(r), open);
            if (r.Voice) Voice.Speak(Speech(r), r.Device, r.VoiceName);
        }

        public static string Title(Reminder r) => string.IsNullOrWhiteSpace(r.Title) ? "Lembrete" : r.Title.Trim();
        public static string Body(Reminder r) => string.IsNullOrWhiteSpace(r.Message) ? "Lembrete das " + r.Start : r.Message.Trim();
        static string Speech(Reminder r) => string.IsNullOrWhiteSpace(r.Message) ? "Lembrete: " + Title(r) : Title(r) + ". " + r.Message.Trim();

        // ---------------- "Não incomodar" ----------------

        /// <summary>O Windows está segurando as notificações? (Não incomodar, foco, tela cheia, apresentação.)</summary>
        public static bool Quiet()
        {
            try
            {
                ulong state = WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED;
                var buf = new byte[4];
                uint size = 4;
                if (NtQueryWnfStateData(ref state, IntPtr.Zero, IntPtr.Zero, out _, buf, ref size) == 0 && size >= 4 && BitConverter.ToInt32(buf, 0) != 0)
                    return true;
            }
            catch { }
            try
            {
                if (SHQueryUserNotificationState(out int q) == 0 && (q == 2 || q == 3 || q == 4 || q == 6)) return true;
            }
            catch { }
            return false;
        }

        const ulong WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED = 0x0D83063EA3BF1C75;
        [DllImport("ntdll.dll")]
        static extern int NtQueryWnfStateData(ref ulong stateName, IntPtr typeId, IntPtr explicitScope, out uint changeStamp, byte[] buffer, ref uint bufferSize);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    }

    /// <summary>Voz do Windows (SAPI), na saída de som escolhida.</summary>
    public static class Voice
    {
        /// <summary>Saídas de som que a voz pode usar (nome como aparece no Windows).</summary>
        public static List<string> Outputs()
        {
            var list = new List<string>();
            Sta(() =>
            {
                dynamic v = New();
                if (v == null) return;
                dynamic outs = v.GetAudioOutputs();
                for (int i = 0; i < outs.Count; i++)
                {
                    string d = outs.Item(i).GetDescription();
                    if (!string.IsNullOrWhiteSpace(d) && !list.Contains(d)) list.Add(d);
                }
            }, true);
            return list;
        }

        /// <summary>Fala com a voz natural (Piper) na saída escolhida; sem ela, cai na voz do Windows.</summary>
        public static void Speak(string text, string device, string voice = "faber")
        {
            Task.Run(async () =>
            {
                string wav = null;
                try { wav = await Piper.SynthAsync(text, voice); }
                catch (Exception ex) { Shell.Log("voz natural: " + ex.Message); }
                Sta(() =>
                {
                    dynamic v = New();
                    if (v == null) return;
                    if (!string.IsNullOrEmpty(device))
                    {
                        try
                        {
                            dynamic outs = v.GetAudioOutputs();
                            for (int i = 0; i < outs.Count; i++)
                                if (outs.Item(i).GetDescription() == device) { v.AudioOutput = outs.Item(i); break; }
                        }
                        catch (Exception ex) { Shell.Log("saída de som \"" + device + "\": " + ex.Message); }
                    }
                    v.Volume = 100;
                    if (wav != null)
                    {
                        try
                        {
                            dynamic fs = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpFileStream"));
                            fs.Open(wav, 0, false);
                            try { v.SpeakStream(fs, 0); } finally { fs.Close(); }
                            return;
                        }
                        catch (Exception ex) { Shell.Log("tocar voz natural: " + ex.Message); }
                        finally { try { File.Delete(wav); } catch { } }
                    }
                    try
                    {
                        dynamic pt = v.GetVoices("Language=416");
                        if (pt.Count > 0) v.Voice = pt.Item(0);
                    }
                    catch { }
                    v.Speak(text, 0);
                }, false);
            });
        }

        static object New()
        {
            var t = Type.GetTypeFromProgID("SAPI.SpVoice");
            return t == null ? null : Activator.CreateInstance(t);
        }

        static void Sta(Action a, bool wait)
        {
            var th = new Thread(() =>
            {
                try { a(); } catch (Exception ex) { Shell.Log("voz: " + ex.Message); }
            }) { IsBackground = true, Name = "Lembretes voz" };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
            if (wait) th.Join(4000);
        }
    }

    /// <summary>Aviso próprio no canto da tela, para quando o Windows está em "Não incomodar".</summary>
    public sealed class AlertWindow : Window
    {
        static readonly List<AlertWindow> Open = new();
        readonly TranslateTransform _shift = new(0, 40);
        readonly Reminder _r;
        readonly Action _open;
        SoundPlayer _sound;

        public static void Show(Reminder r, Action open)
        {
            var w = new AlertWindow(r, open);
            Open.Add(w);
            w.Show();
        }

        AlertWindow(Reminder r, Action open)
        {
            _r = r; _open = open;
            bool light = ThemeKit.Light;
            var fg = new SolidColorBrush(light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Color.FromRgb(0xF2, 0xF2, 0xF2));
            var sub = new SolidColorBrush(light ? Color.FromRgb(0x5C, 0x5C, 0x5C) : Color.FromRgb(0xC8, 0xC8, 0xC8));
            var dim = new SolidColorBrush(light ? Color.FromRgb(0x70, 0x70, 0x70) : Color.FromRgb(0x9A, 0x9A, 0x9A));

            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; Width = 392; SizeToContent = SizeToContent.Height; UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; Foreground = fg;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000; Opacity = 0;

            // cabeçalho: sino + "Lembrete · 14:30" + fechar
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(new TextBlock
            {
                Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14,
                Foreground = new SolidColorBrush(light ? Color.FromRgb(0x9D, 0x5D, 0x00) : Color.FromRgb(0xFF, 0xC8, 0x3D)),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 9, 0)
            });
            var cap = new TextBlock { Text = "Lembrete  ·  " + DateTime.Now.ToString("HH:mm"), FontSize = 12, Foreground = dim, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(cap, 1); head.Children.Add(cap);
            var close = IconButton("", light);
            close.Click += (_, __) => Dismiss();
            Grid.SetColumn(close, 2); head.Children.Add(close);

            var body = new StackPanel();
            body.Children.Add(head);
            body.Children.Add(new TextBlock { Text = Alert.Title(r), FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            if (!string.IsNullOrWhiteSpace(r.Message))
                body.Children.Add(new TextBlock { Text = r.Message.Trim(), Foreground = sub, TextWrapping = TextWrapping.Wrap, MaxHeight = 120, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0), LineHeight = 18 });

            var buttons = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            var snooze = Pill("Adiar 10 min", false, light);
            snooze.Click += (_, __) => { Entry.Snooze(_r.Id, 10); Dismiss(); };
            var ok = Pill("OK", true, light);
            ok.Click += (_, __) => Dismiss();
            buttons.Children.Add(snooze);
            Grid.SetColumn(ok, 2); buttons.Children.Add(ok);
            body.Children.Add(buttons);

            var card = new Border
            {
                Margin = new Thickness(16),
                Background = new SolidColorBrush(light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x2B, 0x2B, 0x2B)),
                BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x1A, 0, 0, 0) : Color.FromArgb(0x1F, 255, 255, 255)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 12, 12, 14),
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = light ? 0.16 : 0.4 },
                RenderTransform = _shift, Cursor = Cursors.Hand,
                Child = body
            };
            // clicar no aviso (fora dos botões) abre a lista de lembretes
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (PanelWindow.FindParent<Button>(e.OriginalSource as DependencyObject) != null) return;
                Dismiss();
                _open?.Invoke();
            };
            Content = card;
            ContentRendered += (_, __) => Place();
            Closed += (_, __) => { Open.Remove(this); try { _sound?.Stop(); } catch { } Restack(); };
        }

        static Button IconButton(string glyph, bool light)
        {
            var normal = new SolidColorBrush(light ? Color.FromRgb(0x5C, 0x5C, 0x5C) : Color.FromRgb(0xC8, 0xC8, 0xC8));
            var b = new Button { Width = 28, Height = 28, Margin = new Thickness(0, -4, -2, -4), Focusable = false, Cursor = Cursors.Hand, Foreground = normal };
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var tb = new FrameworkElementFactory(typeof(TextBlock));
            tb.SetValue(TextBlock.TextProperty, glyph);
            tb.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"));
            tb.SetValue(TextBlock.FontSizeProperty, 10.0);
            tb.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tb.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            tb.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.AppendChild(tb);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x14, 255, 255, 255)), "Bd"));
            t.Triggers.Add(hover);
            b.Template = t;
            return b;
        }

        static Button Pill(string text, bool accent, bool light)
        {
            var accentBg = light ? Color.FromRgb(0x00, 0x5F, 0xB8) : Color.FromRgb(0x4C, 0xC2, 0xFF);
            var bg = accent ? new SolidColorBrush(accentBg) : new SolidColorBrush(light ? Color.FromArgb(0xB3, 255, 255, 255) : Color.FromArgb(0x0F, 255, 255, 255));
            var hoverBg = accent ? new SolidColorBrush(light ? Color.FromRgb(0x19, 0x6E, 0xBF) : Color.FromRgb(0x47, 0xB1, 0xE8))
                                 : new SolidColorBrush(light ? Color.FromArgb(0xFF, 0xF6, 0xF6, 0xF6) : Color.FromArgb(0x1A, 255, 255, 255));
            var fg = accent ? (light ? Brushes.White : Brushes.Black) : new SolidColorBrush(light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Color.FromRgb(0xF2, 0xF2, 0xF2));
            var b = new Button { Height = 32, Focusable = false, Cursor = Cursors.Hand, Foreground = fg };
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.BackgroundProperty, bg);
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.BorderBrushProperty, accent ? new SolidColorBrush(accentBg) : new SolidColorBrush(light ? Color.FromArgb(0x1A, 0, 0, 0) : Color.FromArgb(0x17, 255, 255, 255)));
            var tb = new FrameworkElementFactory(typeof(TextBlock));
            tb.SetValue(TextBlock.TextProperty, text);
            tb.SetValue(TextBlock.FontSizeProperty, 13.0);
            tb.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tb.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            tb.SetValue(MarginProperty, new Thickness(0, 0, 0, 1));
            bd.AppendChild(tb);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "Bd"));
            t.Triggers.Add(hover);
            b.Template = t;
            return b;
        }

        Point Corner()
        {
            var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            var m = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            return m.Transform(new Point(wa.Right, wa.Bottom));
        }

        void Place()
        {
            Restack();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            _shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            PlaySound();
        }

        // vários avisos ao mesmo tempo ficam empilhados, o mais novo embaixo
        static void Restack()
        {
            double bottom = double.NaN;
            for (int i = Open.Count - 1; i >= 0; i--)
            {
                var w = Open[i];
                if (!w.IsLoaded || w.ActualHeight == 0) continue;
                var c = w.Corner();
                if (double.IsNaN(bottom)) bottom = c.Y;
                w.Left = Math.Round(c.X - w.ActualWidth + 4);
                w.Top = Math.Round(bottom - w.ActualHeight + 4);
                bottom = w.Top + 20;
            }
        }

        void PlaySound()
        {
            try
            {
                var wav = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");
                if (File.Exists(wav)) { _sound = new SoundPlayer(wav); _sound.Play(); }
                else SystemSounds.Exclamation.Play();
            }
            catch { }
        }

        void Dismiss()
        {
            try { _sound?.Stop(); } catch { }
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150));
            a.Completed += (_, __) => Close();
            BeginAnimation(OpacityProperty, a);
            _shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(20, TimeSpan.FromMilliseconds(150)));
        }
    }
}
