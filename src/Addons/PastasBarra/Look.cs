using System;
using System.Windows.Media;
using Microsoft.Win32;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>Cores das pastas na barra, conforme o estilo escolhido e o tema da barra do Windows.</summary>
    sealed class Look
    {
        public Brush Fill, FillHover, Border, Text, Badge, BadgeText, Running, Active, PreviewBack, PreviewLine;
        public bool Light;

        /// <summary>A barra de tarefas segue o "modo do Windows" (não o dos apps).</summary>
        public static bool SystemLight()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch { return false; }
        }

        static SolidColorBrush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

        public static Look For(Config c)
        {
            bool sys = SystemLight();
            var k = new Look();
            switch (c.Style)
            {
                case "escuro":
                    k.Light = false;
                    k.Fill = B(255, 0x18, 0x1A, 0x1F); k.FillHover = B(255, 0x22, 0x25, 0x2C); k.Border = B(255, 0x2C, 0x30, 0x38);
                    break;
                case "claro":
                    k.Light = true;
                    k.Fill = B(255, 0xF3, 0xF5, 0xF8); k.FillHover = B(255, 0xFF, 0xFF, 0xFF); k.Border = B(255, 0xD9, 0xDD, 0xE4);
                    break;
                case "cor":
                    var col = (Color)ColorConverter.ConvertFromString(c.Color);
                    byte a = (byte)Math.Round(c.Opacity / 100.0 * 255);
                    // texto e detalhes acompanham a claridade da cor escolhida
                    k.Light = (0.299 * col.R + 0.587 * col.G + 0.114 * col.B) > 150;
                    k.Fill = B(a, col.R, col.G, col.B);
                    k.FillHover = B((byte)Math.Min(255, a + 30), (byte)Math.Min(255, col.R + 18), (byte)Math.Min(255, col.G + 18), (byte)Math.Min(255, col.B + 18));
                    k.Border = k.Light ? B(0x30, 0, 0, 0) : B(0x30, 255, 255, 255);
                    break;
                default:
                    // vidro fosco: véu translúcido por cima do acrílico da própria barra, com o fio de luz de dentro
                    k.Light = sys;
                    if (sys) { k.Fill = B(0x80, 0xFF, 0xFF, 0xFF); k.FillHover = B(0xB0, 0xFF, 0xFF, 0xFF); k.Border = B(0x1A, 0, 0, 0); }
                    else { k.Fill = B(0x14, 0xFF, 0xFF, 0xFF); k.FillHover = B(0x22, 0xFF, 0xFF, 0xFF); k.Border = B(0x1F, 0xFF, 0xFF, 0xFF); }
                    break;
            }
            k.Text = k.Light ? B(255, 0x1A, 0x1A, 0x1A) : B(255, 0xF2, 0xF2, 0xF2);
            k.Badge = k.Light ? B(0xE6, 0x2B, 0x2B, 0x2B) : B(0xE6, 0xF2, 0xF2, 0xF2);
            k.BadgeText = k.Light ? B(255, 0xFF, 0xFF, 0xFF) : B(255, 0x1A, 0x1A, 0x1A);
            k.Running = k.Light ? B(0xA0, 0x5F, 0x5F, 0x5F) : B(0xA0, 0xC8, 0xC8, 0xC8);
            k.Active = sys ? B(255, 0x00, 0x5F, 0xB8) : B(255, 0x4C, 0xC2, 0xFF);
            k.PreviewBack = sys ? B(255, 0xF3, 0xF3, 0xF3) : B(255, 0x2B, 0x2B, 0x2B);
            k.PreviewLine = sys ? B(0x1A, 0, 0, 0) : B(0x1A, 0xFF, 0xFF, 0xFF);
            return k;
        }
    }
}
