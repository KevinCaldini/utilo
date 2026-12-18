using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace Utilo.Addons.PastasBarra
{
    /// <summary>Atalhos e programas soltos numa pasta (da Área de Trabalho, do Explorador ou do menu Iniciar).</summary>
    static class Drops
    {
        /// <summary>Os atalhos (.lnk) e programas (.exe) que estão sendo arrastados; vazio quando não serve.</summary>
        public static List<string> Paths(IDataObject data)
        {
            var list = new List<string>();
            try
            {
                if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return list;
                if (data.GetData(DataFormats.FileDrop) is not string[] files) return list;
                foreach (var f in files)
                {
                    var ext = Path.GetExtension(f);
                    if ((ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)) && File.Exists(f))
                        list.Add(f);
                }
            }
            catch { }
            return list;
        }

        /// <summary>Põe na pasta (sem repetir). Devolve quantos entraram.</summary>
        public static int Add(Folder f, IEnumerable<string> paths)
        {
            int n = 0;
            foreach (var p in paths)
            {
                if (f.Apps.Any(a => string.Equals(a.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
                f.Apps.Add(new AppRef { Path = p, Name = NameOf(p) });
                n++;
            }
            if (n > 0) Settings.Touch();
            return n;
        }

        /// <summary>Põe um app já identificado (veio da barra). Falso se já estava.</summary>
        public static bool Add(Folder f, AppRef app)
        {
            if (f.Apps.Any(a => string.Equals(a.Path, app.Path, StringComparison.OrdinalIgnoreCase))) { Settings.Touch(); return false; }
            f.Apps.Add(app);
            Settings.Touch();
            return true;
        }

        static string NameOf(string path)
        {
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
                }
                catch { }
            }
            return Path.GetFileNameWithoutExtension(path);
        }

        public static DragDropEffects Effect(DragEventArgs e)
        {
            if (Paths(e.Data).Count == 0) return DragDropEffects.None;
            return (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
        }

        /// <summary>Liga soltar atalhos num elemento das opções (o card de uma pasta).</summary>
        public static void Attach(FrameworkElement target, Folder f, Action done)
        {
            target.AllowDrop = true;
            void Over(object _, DragEventArgs e)
            {
                e.Effects = Effect(e);
                e.Handled = true;
            }
            target.DragEnter += Over;
            target.DragOver += Over;
            target.Drop += (_, e) =>
            {
                e.Handled = true;
                if (Add(f, Paths(e.Data)) > 0) done?.Invoke();
            };
        }
    }
}
