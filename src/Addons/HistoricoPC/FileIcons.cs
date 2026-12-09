using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.HistoricoPC
{
    /// <summary>Ícones coloridos por tipo de arquivo (desenhados, ficam nítidos em qualquer escala).</summary>
    public static class FileIcons
    {
        static readonly Dictionary<string, ImageSource> _cache = new();

        static readonly Dictionary<string, (uint Color, string Label)> Docs = new(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = (0xDC2626, "PDF"),
            [".doc"] = (0x2563EB, "DOC"), [".docx"] = (0x2563EB, "DOC"), [".odt"] = (0x2563EB, "DOC"), [".rtf"] = (0x2563EB, "DOC"),
            [".xls"] = (0x15803D, "XLS"), [".xlsx"] = (0x15803D, "XLS"), [".xlsm"] = (0x15803D, "XLS"), [".csv"] = (0x15803D, "CSV"), [".ods"] = (0x15803D, "XLS"),
            [".ppt"] = (0xEA580C, "PPT"), [".pptx"] = (0xEA580C, "PPT"), [".odp"] = (0xEA580C, "PPT"),
            [".txt"] = (0x64748B, "TXT"), [".md"] = (0x64748B, "MD"), [".log"] = (0x64748B, "LOG"),
        };
        static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".heic", ".svg", ".tif", ".tiff", ".ico", ".avif" };
        static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v", ".flv" };
        static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac", ".wma", ".opus" };
        static readonly HashSet<string> Archives = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".iso" };
        static readonly HashSet<string> Programs = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".msi", ".bat", ".cmd", ".ps1", ".msix", ".appx", ".lnk" };

        public static ImageSource For(string path, bool isDir)
        {
            string key;
            var ext = isDir ? "" : Path.GetExtension(path ?? "");
            if (isDir) key = "dir";
            else if (Docs.ContainsKey(ext)) key = "doc" + ext.ToLowerInvariant();
            else if (Images.Contains(ext)) key = "img";
            else if (Videos.Contains(ext)) key = "vid";
            else if (Audio.Contains(ext)) key = "aud";
            else if (Archives.Contains(ext)) key = "zip";
            else if (Programs.Contains(ext)) key = "exe";
            else key = "gen" + (ext.Length is > 1 and <= 5 ? ext.ToLowerInvariant() : "");
            lock (_cache)
            {
                if (_cache.TryGetValue(key, out var img)) return img;
                img = Build(key, ext);
                _cache[key] = img;
                return img;
            }
        }

        static SolidColorBrush B(uint c, byte a = 255) { var b = new SolidColorBrush(Color.FromArgb(a, (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

        static ImageSource Build(string key, string ext)
        {
            var dg = new DrawingGroup();
            // área fixa 48×48 (mesma proporção de sempre, mesmo que o desenho não use tudo)
            dg.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 48, 48))));
            switch (key)
            {
                case "dir":
                    dg.Children.Add(new GeometryDrawing(B(0xF2B532), null, G("M5,12 A3,3 0 0 1 8,9 H19 L23,13 H40 A3,3 0 0 1 43,16 V37 A3,3 0 0 1 40,40 H8 A3,3 0 0 1 5,37 Z")));
                    dg.Children.Add(new GeometryDrawing(B(0xFCD34D), null, G("M5,18 H43 V37 A3,3 0 0 1 40,40 H8 A3,3 0 0 1 5,37 Z")));
                    break;
                case "img":
                    dg.Children.Add(new GeometryDrawing(B(0x60A5FA), null, G("M10,8 H38 A5,5 0 0 1 43,13 V35 A5,5 0 0 1 38,40 H10 A5,5 0 0 1 5,35 V13 A5,5 0 0 1 10,8 Z")));
                    dg.Children.Add(new GeometryDrawing(B(0xE0F2FE), null, new EllipseGeometry(new Point(16, 18), 4, 4)));
                    dg.Children.Add(new GeometryDrawing(B(0x1E40AF), null, G("M7,36 L18,25 L25,32 L30,27 L41,37 V38 A2,2 0 0 1 39,40 H9 A2,2 0 0 1 7,38 Z")));
                    break;
                case "vid":
                    dg.Children.Add(new GeometryDrawing(B(0xF472B6), null, G("M10,9 H38 A5,5 0 0 1 43,14 V34 A5,5 0 0 1 38,39 H10 A5,5 0 0 1 5,34 V14 A5,5 0 0 1 10,9 Z")));
                    dg.Children.Add(new GeometryDrawing(Brushes.White, null, G("M20,17 L31,24 L20,31 Z")));
                    break;
                case "aud":
                    dg.Children.Add(new GeometryDrawing(B(0xA78BFA), null, G("M10,6 H38 A4,4 0 0 1 42,10 V38 A4,4 0 0 1 38,42 H10 A4,4 0 0 1 6,38 V10 A4,4 0 0 1 10,6 Z")));
                    dg.Children.Add(new GeometryDrawing(Brushes.White, new Pen(Brushes.White, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                        G("M20,31 V15 L31,12 V28")));
                    dg.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(17, 31), 3.6, 3)));
                    dg.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(28, 28), 3.6, 3)));
                    break;
                case "zip":
                    dg.Children.Add(new GeometryDrawing(B(0xA78BFA), null, G("M11,5 H37 A4,4 0 0 1 41,9 V39 A4,4 0 0 1 37,43 H11 A4,4 0 0 1 7,39 V9 A4,4 0 0 1 11,5 Z")));
                    dg.Children.Add(new GeometryDrawing(null, new Pen(B(0xEDE9FE), 2.4), G("M22,5 V11 H26 V15 H22 V19 H26 V23 H22 V27")));
                    dg.Children.Add(new GeometryDrawing(B(0xEDE9FE), null, G("M22,29 H26 A2,2 0 0 1 28,31 V35 A2,2 0 0 1 26,37 H22 A2,2 0 0 1 20,35 V31 A2,2 0 0 1 22,29 Z")));
                    break;
                case "exe":
                    dg.Children.Add(new GeometryDrawing(B(0x64748B), null, G("M10,8 H38 A5,5 0 0 1 43,13 V35 A5,5 0 0 1 38,40 H10 A5,5 0 0 1 5,35 V13 A5,5 0 0 1 10,8 Z")));
                    dg.Children.Add(new GeometryDrawing(B(0x94A3B8), null, G("M10,8 H38 A5,5 0 0 1 43,13 V16 H5 V13 A5,5 0 0 1 10,8 Z")));
                    dg.Children.Add(new GeometryDrawing(null, new Pen(Brushes.White, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round },
                        G("M15,25 L20,29 L15,33 M24,33 H33")));
                    break;
                default:
                {
                    // folha com a dobra e a etiqueta colorida (PDF, DOC, XLS...)
                    uint color = 0x64748B; string label = null;
                    if (key.StartsWith("doc") && Docs.TryGetValue(ext, out var d)) { color = d.Color; label = d.Label; }
                    else if (ext.Length is > 1 and <= 5) label = ext.Substring(1).ToUpperInvariant();
                    dg.Children.Add(new GeometryDrawing(B(0xE8EDF3), null, G("M12,4 H29 L39,14 V42 A3,3 0 0 1 36,45 H12 A3,3 0 0 1 9,42 V7 A3,3 0 0 1 12,4 Z")));
                    dg.Children.Add(new GeometryDrawing(B(0xC3CCD8), null, G("M29,4 V14 H39 Z")));
                    if (label != null)
                    {
                        double w = label.Length <= 3 ? 27 : 31;
                        dg.Children.Add(new GeometryDrawing(B(color), null, new RectangleGeometry(new Rect(5, 21, w, 16), 2.5, 2.5)));
                        var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), label.Length <= 3 ? 9.5 : 8.5, Brushes.White, 1.0);
                        var tg = ft.BuildGeometry(new Point(5 + (w - ft.Width) / 2, 29 - ft.Height / 2));
                        dg.Children.Add(new GeometryDrawing(Brushes.White, null, tg));
                    }
                    else
                    {
                        dg.Children.Add(new GeometryDrawing(null, new Pen(B(0x94A3B8), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, G("M15,24 H33 M15,30 H33 M15,36 H27")));
                    }
                    break;
                }
            }
            dg.Freeze();
            var img = new DrawingImage(dg);
            img.Freeze();
            return img;
        }
    }
}
