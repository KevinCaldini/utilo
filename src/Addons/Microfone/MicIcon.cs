using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Microfone
{
    /// <summary>Ícone do microfone preenchido com uma engrenagenzinha no canto de baixo à direita.</summary>
    static class MicIcon
    {
        const string GearData = "M16.20,7.74 L18.38,8.07 L18.38,11.93 L16.20,12.26 L15.98,12.79 L17.29,14.56 L14.56,17.29 L12.79,15.98 L12.26,16.20 L11.93,18.38 L8.07,18.38 L7.74,16.20 L7.21,15.98 L5.44,17.29 L2.71,14.56 L4.02,12.79 L3.80,12.26 L1.62,11.93 L1.62,8.07 L3.80,7.74 L4.02,7.21 L2.71,5.44 L5.44,2.71 L7.21,4.02 L7.74,3.80 L8.07,1.62 L11.93,1.62 L12.26,3.80 L12.79,4.02 L14.56,2.71 L17.29,5.44 L15.98,7.21 Z M12.6,10 A2.6,2.6 0 1 1 7.4,10 A2.6,2.6 0 1 1 12.6,10 Z";

        /// <summary>Desenho num quadrado de 16x16 (DIP).</summary>
        public static Drawing Build(Color color, bool muted)
        {
            var brush = new SolidColorBrush(color); brush.Freeze();
            var pen = new Pen(brush, 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; pen.Freeze();

            // microfone: cápsula cheia + suporte + haste
            var body = new RectangleGeometry(new Rect(4.6, 0.6, 5.8, 9.6), 2.9, 2.9);
            var stand = Geometry.Parse("M2.6,7.2 A5.4,5.4 0 0 0 13.4,7.2 M8,12.8 V15.2 M5.4,15.2 H10.6").GetWidenedPathGeometry(pen);
            Geometry mic = Geometry.Combine(body, stand, GeometryCombineMode.Union, null);
            if (muted)
            {
                var slashPen = new Pen(brush, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var slashCut = Geometry.Parse("M1.2,1.2 L14.8,14.8").GetWidenedPathGeometry(new Pen(Brushes.Black, 3.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
                mic = Geometry.Combine(mic, slashCut, GeometryCombineMode.Exclude, null);
                mic = Geometry.Combine(mic, Geometry.Parse("M1.8,1.8 L14.2,14.2").GetWidenedPathGeometry(slashPen), GeometryCombineMode.Union, null);
            }

            // engrenagem no canto, com um respiro em volta
            var gear = Geometry.Parse(GearData).Clone();
            gear.Transform = new MatrixTransform(0.4, 0, 0, 0.4, 12.3 - 4.0, 12.3 - 4.0);
            var hole = new EllipseGeometry(new Point(12.3, 12.3), 4.9, 4.9);
            mic = Geometry.Combine(mic, hole, GeometryCombineMode.Exclude, null);

            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(brush, null, mic));
            g.Children.Add(new GeometryDrawing(brush, null, gear));
            // garante o tamanho 16x16 mesmo sem nada nas bordas
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
            g.Freeze();
            return g;
        }

        /// <summary>Pixels BGRA pré-multiplicados do ícone centralizado numa área w x h (pixels físicos).</summary>
        public static byte[] Render(int w, int h, double scale, Color color, bool muted, bool hover)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double wd = w / scale, hd = h / scale;
                if (hover)
                {
                    var hb = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)); hb.Freeze();
                    dc.DrawRoundedRectangle(hb, null, new Rect(2, 4, wd - 4, hd - 8), 4, 4);
                }
                dc.PushTransform(new TranslateTransform(Math.Round((wd - 16) / 2), Math.Round((hd - 16) / 2)));
                dc.DrawDrawing(Build(color, muted));
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var px = new byte[w * h * 4];
            rtb.CopyPixels(px, w * 4, 0);
            return px;
        }

        /// <summary>Ícone para a bandeja (quando não dá para ficar dentro da barra de tarefas).</summary>
        public static System.Drawing.Icon TrayIcon(int size, Color color, bool muted)
        {
            var px = Render(size, size, size / 16.0, color, muted, false);
            using var bmp = new System.Drawing.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
            // FromHandle não vira dono do HICON: devolve uma cópia (dona do próprio) e destrói o original
            var h = bmp.GetHicon();
            try
            {
                using var emprestado = System.Drawing.Icon.FromHandle(h);
                return (System.Drawing.Icon)emprestado.Clone();
            }
            finally { DestroyIcon(h); }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }
}
