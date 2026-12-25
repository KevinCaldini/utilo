using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Utilo.Addons.Prateleira
{
    /// <summary>Ícones, cores e pecinhas de desenho da prateleira.</summary>
    public static class Visuals
    {
        public const string ShelfGlyph = "M2.8,11.2 H6.9 L8.3,13.5 H11.7 L13.1,11.2 H17.2 V15.5 C17.2,16.4 16.5,17.1 15.6,17.1 H4.4 C3.5,17.1 2.8,16.4 2.8,15.5 Z M10,2.8 V9.2 M7.4,6.7 L10,9.3 L12.6,6.7";
        public const string LinkGlyph = "M8.5,11.5 A3.2,3.2 0 0 0 13.1,11.5 L15.7,8.9 A3.2,3.2 0 0 0 11.1,4.3 L10.2,5.2 M11.5,8.5 A3.2,3.2 0 0 0 6.9,8.5 L4.3,11.1 A3.2,3.2 0 0 0 8.9,15.7 L9.8,14.8";
        public const string TextGlyph = "M4,5 H16 M4,8.5 H16 M4,12 H12 M4,15.5 H9";
        public const string PinGlyph = "M12.5,2.5 L17.5,7.5 L14.9,8.4 L11.6,11.7 L12,15 L10.6,16.4 L3.6,9.4 L5,8 L8.3,8.4 L11.6,5.1 Z M7.3,12.7 L3.5,16.5";
        public const string MinGlyph = "M2.5,8 H13.5";
        public const string CloseGlyph = "M3,3 L13,13 M13,3 L3,13";
        public const string FolderGlyph = "M2.5,5.5 A1.5,1.5 0 0 1 4,4 H8 L9.6,5.8 H16 A1.5,1.5 0 0 1 17.5,7.3 V15 A1.5,1.5 0 0 1 16,16.5 H4 A1.5,1.5 0 0 1 2.5,15 Z";
        public const string OpenGlyph = "M11,3.5 H16.5 V9 M16.3,3.7 L9,11 M14,12 V15.5 A1,1 0 0 1 13,16.5 H4.5 A1,1 0 0 1 3.5,15.5 V7 A1,1 0 0 1 4.5,6 H8";
        public const string CopyGlyph = "M6.5,6.5 H16.5 V16.5 H6.5 Z M13.5,4.5 V2.5 H3.5 V12.5 H5.5";
        public const string TrashGlyph = "M4,5.5 H16 M8,5.5 V3 H12 V5.5 M5.5,5.5 L6.3,17 H13.7 L14.5,5.5";
        public const string GripGlyph = "M7,5 H7.01 M13,5 H13.01 M7,10 H7.01 M13,10 H13.01 M7,15 H7.01 M13,15 H13.01";

        public static readonly Color Teal = Color.FromRgb(0x5E, 0xEA, 0xD4);
        public static readonly Color Blue = Color.FromRgb(0x4C, 0xC2, 0xFF);
        public static readonly Color Green = Color.FromRgb(0x6C, 0xCB, 0x5F);
        public static readonly Color Purple = Color.FromRgb(0xC9, 0xA0, 0xFF);
        public static readonly Color Amber = Color.FromRgb(0xFF, 0xB0, 0x4C);
        public static readonly Color Yellow = Color.FromRgb(0xFC, 0xD3, 0x4D);

        public static SolidColorBrush Brush(Color c, byte a = 0xFF) { var b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b; }
        public static SolidColorBrush Gray(byte v, byte a = 0xFF) => Brush(Color.FromRgb(v, v, v), a);

        public static Path Glyph(string data, Brush stroke, double size, double thick = 1.4)
        {
            return new Path
            {
                Data = Geometry.Parse(data), Stroke = stroke, StrokeThickness = thick, Width = size, Height = size, Stretch = Stretch.Uniform,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, SnapsToDevicePixels = false
            };
        }

        /// <summary>Quadradinho colorido com um desenho no meio (links e textos).</summary>
        public static Border Tile(Color c, string glyph, double size = 30)
        {
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(6),
                Background = Brush(c, 0x1F), BorderBrush = Brush(c, 0x40), BorderThickness = new Thickness(1),
                Child = Glyph(glyph, Brush(c), size * 0.52)
            };
        }

        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic" };
        public static bool IsImage(string path) => Array.IndexOf(ImageExt, System.IO.Path.GetExtension(path ?? "").ToLowerInvariant()) >= 0;

        // ---------------- leitura do disco em segundo plano ----------------

        static WorkerThread _loader; // STA: os ícones do Windows passam por extensões do Explorador
        static readonly Dictionary<string, ImageSource> _images = new(StringComparer.OrdinalIgnoreCase); // só na linha da interface

        /// <summary>Lê fora da linha da interface (disco lento ou pasta de rede não travam os painéis) e entrega nela.</summary>
        public static void InBackground<T>(Func<T> read, Action<T> apply)
        {
            var ui = Dispatcher.CurrentDispatcher;
            _loader ??= new WorkerThread("Utilo.Prateleira.Disco");
            _loader.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var value = read();
                    ui.BeginInvoke(new Action(() => apply(value)));
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }));
        }

        // o que já foi lido aparece na hora (sem piscar a cada atualização) e é conferido de novo em seguida
        static void LoadImage(string key, Func<ImageSource> read, Action<ImageSource> apply)
        {
            if (_images.TryGetValue(key, out var known)) apply(known);
            InBackground(read, img =>
            {
                if (img == null) return;
                if (_images.Count > 100) _images.Clear();
                _images[key] = img;
                apply(img);
            });
        }

        public static void Shutdown()
        {
            _loader?.Dispose();
            _loader = null;
            _images.Clear();
        }

        /// <summary>Miniatura de uma imagem (sem travar o arquivo); se não der para abrir, o ícone do Windows.</summary>
        public static FrameworkElement Thumb(string path, double w = 34, double h = 28)
        {
            var box = new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(8), BorderBrush = Gray(0xFF, 0x40), BorderThickness = new Thickness(1),
                Background = Gray(0xFF, 0x0F)
            };
            var key = "t:" + path;
            if (_images.TryGetValue(key, out var known)) box.Background = new ImageBrush(known) { Stretch = Stretch.UniformToFill };
            InBackground(() => ReadThumb(path), img =>
            {
                if (img == null)
                {
                    box.BorderThickness = new Thickness(0);
                    box.Background = null;
                    box.Child = FileIcon(path, 28);
                    return;
                }
                if (_images.Count > 100) _images.Clear();
                _images[key] = img;
                box.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            });
            return box;
        }

        static ImageSource ReadThumb(string path)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.DecodePixelWidth = 96;
                bi.UriSource = new Uri(path);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return null; }
        }

        /// <summary>Ícone do Windows para o arquivo ou pasta.</summary>
        public static FrameworkElement FileIcon(string path, double size = 28)
        {
            var img = new Image { Width = size, Height = size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            LoadImage("i:" + path, () => ReadIcon(path), src => img.Source = src);
            return img;
        }

        static ImageSource ReadIcon(string path)
        {
            try
            {
                var info = new SHFILEINFO();
                uint flags = 0x100 /*ICON*/ | 0x0 /*LARGE*/;
                bool exists = File.Exists(path) || Directory.Exists(path);
                if (!exists) flags |= 0x10; /*USEFILEATTRIBUTES*/
                if (SHGetFileInfo(path, Directory.Exists(path) ? 0x10u : 0x80u, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags) != IntPtr.Zero && info.hIcon != IntPtr.Zero)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    DestroyIcon(info.hIcon);
                    return src;
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return null;
        }

        /// <summary>Pilha de até três ícones, um sobre o outro, levemente tortos.</summary>
        public static FrameworkElement Stack(System.Collections.Generic.IList<string> paths, double size = 30)
        {
            var g = new Grid { Width = size, Height = size };
            int n = Math.Min(3, paths.Count);
            double[] ang = { -10, 8, 0 };
            double[] dx = { -3, 4, 0 };
            for (int i = n - 1; i >= 0; i--)
            {
                var p = paths[i];
                var el = IsImage(p) ? Thumb(p, size * 0.8, size * 0.7) : FileIcon(p, size * 0.85);
                int k = n - 1 - i + (3 - n);
                el.RenderTransformOrigin = new Point(0.5, 0.5);
                el.RenderTransform = new TransformGroup { Children = { new RotateTransform(ang[k]), new TranslateTransform(dx[k], 0) } };
                el.HorizontalAlignment = HorizontalAlignment.Center; el.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(el);
            }
            return g;
        }

        public static FrameworkElement IconFor(ShelfItem it, double size = 30)
        {
            switch (it.Kind)
            {
                case ItemKind.Link: return Tile(Purple, LinkGlyph, size);
                case ItemKind.Text: return Tile(Amber, TextGlyph, size);
                case ItemKind.Image: return it.Paths.Count > 0 ? Thumb(it.Paths[0], size + 4, size - 4) : Tile(Green, ShelfGlyph, size);
                default:
                    if (it.Paths.Count > 1) return Stack(it.Paths, size);
                    if (it.Paths.Count == 1 && IsImage(it.Paths[0])) return Thumb(it.Paths[0], size + 4, size - 4);
                    return FileIcon(it.Paths.Count > 0 ? it.Paths[0] : "", size);
            }
        }

        /// <summary>Ícone da prateleira para a barra de tarefas: quadradinho verde-água com a bandeja.</summary>
        public static ImageSource AppIcon(int px = 64)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = new LinearGradientBrush(Color.FromRgb(0x14, 0x8F, 0x84), Color.FromRgb(0x0B, 0x5E, 0x58), 45);
                dc.DrawRoundedRectangle(bg, null, new Rect(2, 2, px - 4, px - 4), px * 0.22, px * 0.22);
                var geo = Geometry.Parse(ShelfGlyph).Clone();
                double s = (px * 0.62) / 20.0;
                geo.Transform = new TransformGroup { Children = { new ScaleTransform(s, s), new TranslateTransform(px * 0.19, px * 0.19) } };
                var pen = new Pen(Brushes.White, px / 20.0 * 1.25) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, geo);
            }
            var rt = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv);
            rt.Freeze();
            return rt;
        }

        /// <summary>Bolinha com o número de itens, para o canto do ícone na barra de tarefas.</summary>
        public static ImageSource Badge(int n)
        {
            if (n <= 0) return null;
            const int px = 32;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawEllipse(Brush(Blue), new Pen(Brush(Color.FromRgb(0x1C, 0x1E, 0x28)), 2), new Point(px / 2.0, px / 2.0), px / 2.0 - 1, px / 2.0 - 1);
                var ft = new FormattedText(n > 99 ? "99" : n.ToString(), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), n > 9 ? 15 : 19, Brushes.Black, 1.0);
                dc.DrawText(ft, new Point((px - ft.Width) / 2, (px - ft.Height) / 2));
            }
            var rt = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv);
            rt.Freeze();
            return rt;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO psfi, uint size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }
}
