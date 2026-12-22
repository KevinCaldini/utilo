using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Utilo.Addons.Animacoes.Native;

namespace Utilo.Addons.Animacoes
{
    /// <summary>O "Testar" de minimizar e restaurar.</summary>
    static class Previa
    {
        /// <summary>Uma janela de mentira no meio da tela faz o que está escolhido: minimiza, restaura ou os dois, na duração certa.</summary>
        public static void Tocar()
        {
            var cfg = Settings.Current;
            string preset = cfg.MinPreset;
            bool fecha = cfg.AnimaFechar, abre = cfg.AnimaAbrir;
            double abrir = cfg.MinAbrir, fechar = cfg.MinFechar;
            var mon = MonitorAt(Native.Cursor());
            Taskbar.Refresh();
            Stage.Play(mon, st =>
            {
                var work = st.Dip(mon.Work);
                double w = Math.Min(640, work.Width * 0.5), h = Math.Min(400, work.Height * 0.5);
                var r = new Rect(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2 - 20, w, h);
                var img = Falsa(w, h, st.Scale);
                var parada = new System.Windows.Controls.Image { Source = img, Width = w, Height = h, Opacity = 0 };
                System.Windows.Controls.Canvas.SetLeft(parada, r.X); System.Windows.Controls.Canvas.SetTop(parada, r.Y);
                st.Layer.Children.Add(parada);
                var quadro = Minimizar.Montar(st, img, r, st.Dip(Taskbar.Target(mon)), 24, preset);
                var malha = st.Layer.Children[st.Layer.Children.Count - 1];
                malha.Visibility = Visibility.Hidden;
                // parada na tela, minimiza, pausa, restaura, parada de novo (só as partes do modo escolhido)
                double t0 = fecha ? 0.45 : 0, t1 = t0 + (fecha ? fechar : 0), t2 = t1 + (fecha && abre ? 0.5 : 0), t3 = t2 + (abre ? abrir : 0), fim = t3 + (abre ? 0.5 : 0.05);
                st.Prazo(fim + 4);
                void Mostra(bool janela, bool anim)
                {
                    parada.Visibility = janela ? Visibility.Visible : Visibility.Hidden;
                    malha.Visibility = anim ? Visibility.Visible : Visibility.Hidden;
                }
                return t =>
                {
                    if (t < t0) { Mostra(true, false); parada.Opacity = Math.Min(1, t / 0.15); }
                    else if (t < t1) { Mostra(false, true); quadro((t - t0) / fechar); }
                    else if (t < t2) Mostra(false, false);
                    else if (t < t3) { Mostra(false, true); quadro(1 - (t - t2) / abrir); }
                    else if (abre) { Mostra(true, false); parada.Opacity = 1 - Math.Clamp((t - t3 - 0.35) / 0.15, 0, 1); }
                    else Mostra(false, false);
                    return t < fim;
                };
            });
        }

        /// <summary>Uma janela escura no estilo do Windows 11, desenhada na hora.</summary>
        static BitmapSource Falsa(double w, double h, double scale)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
                dc.DrawRoundedRectangle(bg, new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1), new Rect(0.5, 0.5, w - 1, h - 1), 8, 8);
                var ui = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var icons = new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6));
                double ppd = scale;
                dc.DrawText(new FormattedText("Prévia", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, ui, 12, fg, ppd), new Point(16, 10));
                double x = w - 46 * 3;
                foreach (var g in new[] { "\uE921", "\uE922", "\uE8BB" })
                {
                    dc.DrawText(new FormattedText(g, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, icons, 10, fg, ppd), new Point(x + 18, 11));
                    x += 46;
                }
                var card = new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
                var line = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
                var acc = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                dc.DrawRoundedRectangle(card, null, new Rect(16, 44, w * 0.28, h - 60), 6, 6);
                for (int i = 0; i < 5; i++) dc.DrawRoundedRectangle(i == 0 ? acc : line, null, new Rect(28, 60 + i * 26, w * 0.28 - 24 - (i % 2) * 20, 8), 4, 4);
                double cx = 16 + w * 0.28 + 12, cw = w - cx - 16;
                dc.DrawRoundedRectangle(card, null, new Rect(cx, 44, cw, (h - 60) * 0.45), 6, 6);
                dc.DrawRoundedRectangle(card, null, new Rect(cx, 44 + (h - 60) * 0.45 + 12, (cw - 12) / 2, (h - 60) * 0.55 - 12), 6, 6);
                dc.DrawRoundedRectangle(card, null, new Rect(cx + (cw - 12) / 2 + 12, 44 + (h - 60) * 0.45 + 12, (cw - 12) / 2, (h - 60) * 0.55 - 12), 6, 6);
                for (int i = 0; i < 3; i++) dc.DrawRoundedRectangle(line, null, new Rect(cx + 14, 62 + i * 22, cw * (0.7 - i * 0.15), 8), 4, 4);
            }
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }
    }
}
