using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Notas
{
    /// <summary>Onde fica, do jeito curto: "Documentos › Financeiro" no lugar de C:\Users\...\Documents\Financeiro.</summary>
    public static class Places
    {
        static readonly (string Path, string Name)[] Known = Build();
        static (string, string)[] Build()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var list = new List<(string, string)>
            {
                (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Área de Trabalho"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documentos"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Imagens"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Músicas"),
                (Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Vídeos"),
                (System.IO.Path.Combine(home, "Downloads"), "Downloads"),
                (home, "Pasta pessoal")
            };
            return list.Where(x => !string.IsNullOrEmpty(x.Item1)).OrderByDescending(x => x.Item1.Length).ToArray();
        }

        public static string Short(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return "";
            foreach (var (p, n) in Known)
            {
                if (string.Equals(dir, p, StringComparison.OrdinalIgnoreCase)) return n;
                if (dir.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = dir.Substring(p.Length + 1).Split('\\');
                    return n + " › " + (rest.Length > 2 ? "… › " + string.Join(" › ", rest.Skip(rest.Length - 2)) : string.Join(" › ", rest));
                }
            }
            var parts = dir.TrimEnd('\\').Split('\\');
            if (parts.Length <= 3) return string.Join(" › ", parts);
            return parts[0] + " › … › " + string.Join(" › ", parts.Skip(parts.Length - 2));
        }
    }
}
