using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// As mãos que a pessoa escolheu para as notas de uma música. Ficam presas ao conteúdo do .mid, e não ao lugar dele: a música mudou de pasta ou
    /// de nome, e as cores continuam. Só entra aqui o que é diferente do automático.
    /// </summary>
    static class HandOverrides
    {
        sealed class Guardado { public int Total { get; set; } public List<int> Esquerda { get; set; } = new(); public List<int> Direita { get; set; } = new(); }

        static string Pasta => Path.Combine(Disk.AppData("Synth"), "maos");

        static string Arquivo(string musica)
        {
            using var f = new FileStream(musica, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Path.Combine(Pasta, Convert.ToHexString(SHA256.HashData(f))[..32].ToLowerInvariant() + ".json");
        }

        /// <summary>O número da nota (na ordem em que são tocadas) e se ela é da direita. Vazio: tudo no automático.</summary>
        /// <param name="total">Quantas notas a música tem: se não bate, o que está guardado não serve.</param>
        public static IReadOnlyDictionary<int, bool> Ler(string musica, int total)
        {
            var r = new Dictionary<int, bool>();
            try
            {
                string a = Arquivo(musica);
                if (!File.Exists(a) || Disk.Load<Guardado>(a) is not { } g || g.Total != total) return r;
                foreach (int n in g.Esquerda ?? new()) if (n >= 0 && n < total) r[n] = false;
                foreach (int n in g.Direita ?? new()) if (n >= 0 && n < total) r[n] = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Falha.Registrar(ex); }
            return r;
        }

        public static void Guardar(string musica, int total, IReadOnlyDictionary<int, bool> maos)
        {
            string a = Arquivo(musica);
            if (maos.Count == 0) { File.Delete(a); return; }
            Directory.CreateDirectory(Pasta);
            Disk.WriteAtomic(a, JsonSerializer.Serialize(new Guardado { Total = total, Esquerda = maos.Where(m => !m.Value).Select(m => m.Key).Order().ToList(), Direita = maos.Where(m => m.Value).Select(m => m.Key).Order().ToList() }));
        }
    }
}
