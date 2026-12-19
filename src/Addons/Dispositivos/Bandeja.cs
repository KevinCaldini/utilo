using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Ícone da extensão na bandeja do Windows: lista os aparelhos salvos e mostra ou esconde cada um na tela
    /// sem fechar a página (os fechados abrem). Também abre o painel.
    /// </summary>
    static class Bandeja
    {
        static readonly Guid Id = new("9D4C2B71-6A3E-4F58-B0C7-3E81D5A2F64C");
        static GuidTrayIcon _tray;
        static System.Drawing.Icon _icon;
        public static Action AbrirPainel;

        public static void Start()
        {
            try
            {
                _tray = new GuidTrayIcon(Id, "Prévia de Dispositivos", visible: true);
                _tray.Clicked += b => Menu();
                _icon = Icone(Math.Max(16, Forms.SystemInformation.SmallIconSize.Width));
                Atualizar();
                Gerente.Mudou += Atualizar;
            }
            catch (Exception ex) { Shell.Log("bandeja: " + ex.Message); }
        }

        public static void Stop()
        {
            try { _tray?.Dispose(); } catch { }
            _tray = null;
            _icon?.Dispose(); _icon = null;
        }

        static void Atualizar()
        {
            if (_tray == null) return;
            int n = Gerente.Count, vis = Gerente.Abertos.Count(d => d.Visivel);
            string tip = n == 0 ? "Prévia de Dispositivos" : $"Prévia de Dispositivos: {vis} de {n} na tela";
            _tray.Update(_icon, tip);
        }

        static void Menu()
        {
            var items = new List<TrayMenu.Item>();
            foreach (var s in Settings.Current.Salvos)
            {
                var d = Gerente.De(s);
                // marcado: na tela; olho riscado: aberto mas escondido; vazio: fechado (abre ao clicar)
                string g = d == null ? "" : d.Visivel ? "\uE73E" : "\uED1A";
                var salvo = s;
                items.Add(new TrayMenu.Item { Glyph = g, Text = s.Titulo, Act = () => Gerente.Alternar(salvo) });
            }
            if (Gerente.Count > 0)
            {
                items.Add(TrayMenu.Item.Sep());
                if (Gerente.Abertos.Any(d => !d.Visivel)) items.Add(new TrayMenu.Item { Glyph = "\uE7B3", Text = "Mostrar todos", Act = () => Gerente.MostrarTodos(true) });
                if (Gerente.Abertos.Any(d => d.Visivel)) items.Add(new TrayMenu.Item { Glyph = "\uED1A", Text = "Esconder todos", Act = () => Gerente.MostrarTodos(false) });
                items.Add(new TrayMenu.Item { Glyph = "\uE711", Text = "Fechar todos", Act = () => Gerente.FecharTodos() });
            }
            items.Add(TrayMenu.Item.Sep());
            items.Add(new TrayMenu.Item { Glyph = "\uE8EA", Text = "Abrir o painel", Act = () => AbrirPainel?.Invoke() });
            TrayMenu.Show(items);
        }

        // o mesmo ícone da extensão no Utilo (tablet atrás, celular na frente), desenhado no tamanho da bandeja
        static readonly (string path, string fill)[] Layers =
        {
            ("M3.8,2.2 H12.2 A1.9,1.9 0 0 1 14.1,4.1 V15.4 A1.9,1.9 0 0 1 12.2,17.3 H3.8 A1.9,1.9 0 0 1 1.9,15.4 V4.1 A1.9,1.9 0 0 1 3.8,2.2 Z", "d"),
            ("M4,3.6 H12 A0.7,0.7 0 0 1 12.7,4.3 V15.2 A0.7,0.7 0 0 1 12,15.9 H4 A0.7,0.7 0 0 1 3.3,15.2 V4.3 A0.7,0.7 0 0 1 4,3.6 Z", "w5"),
            ("M11.4,6.2 H16.4 A1.7,1.7 0 0 1 18.1,7.9 V16.6 A1.7,1.7 0 0 1 16.4,18.3 H11.4 A1.7,1.7 0 0 1 9.7,16.6 V7.9 A1.7,1.7 0 0 1 11.4,6.2 Z", "g"),
            ("M11.8,7.4 H16 A0.7,0.7 0 0 1 16.7,8.1 V16.4 A0.7,0.7 0 0 1 16,17.1 H11.8 A0.7,0.7 0 0 1 11.1,16.4 V8.1 A0.7,0.7 0 0 1 11.8,7.4 Z", "w"),
            ("M13.1,8.1 H14.7 A0.45,0.45 0 0 1 14.7,9 H13.1 A0.45,0.45 0 0 1 13.1,8.1 Z", "dd"),
        };

        static System.Drawing.Icon Icone(int size)
        {
            var c = Color.FromRgb(0x22, 0xB8, 0xCF);
            Color Mix(Color x, Color y, double t) => Color.FromRgb((byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));
            Brush Fill(string f) => f switch
            {
                "g" => new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90),
                "d" => new SolidColorBrush(Mix(c, Colors.Black, 0.22)),
                "dd" => new SolidColorBrush(Mix(c, Colors.Black, 0.45)),
                "w5" => new SolidColorBrush(Color.FromArgb(0x8C, 255, 255, 255)),
                _ => Brushes.White,
            };
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double k = size / 20.0;
                dc.PushTransform(new ScaleTransform(k, k));
                foreach (var (path, fill) in Layers) dc.DrawGeometry(Fill(fill), null, Geometry.Parse(path));
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var px = new byte[size * size * 4];
            rtb.CopyPixels(px, size * 4, 0);
            using var bmp = new System.Drawing.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
            return System.Drawing.Icon.FromHandle(bmp.GetHicon());
        }
    }
}
