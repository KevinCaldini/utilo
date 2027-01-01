using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Utilo.Addons.Synth
{
    /// <summary>O que a pessoa mudou nas notas de uma música, pelo número de cada uma (na ordem em que são tocadas).</summary>
    sealed class Edicoes
    {
        public readonly Dictionary<int, bool> Maos = new(); public readonly HashSet<int> Fora = new(); public readonly Dictionary<int, (double De, double Ate)> Tempos = new();
        public bool Nada => Maos.Count + Fora.Count + Tempos.Count == 0;

        /// <summary>O que há de diferente entre as notas do arquivo e as de agora.</summary>
        public static Edicoes Entre(IReadOnlyList<NotaDaLicao> antes, IReadOnlyList<NotaDaLicao> agora)
        {
            var e = new Edicoes();
            for (int i = 0; i < antes.Count; i++)
            {
                if (agora[i].Direita != antes[i].Direita) e.Maos[i] = agora[i].Direita;
                if (agora[i].Fora) e.Fora.Add(i);
                if (!agora[i].MesmoTamanho(antes[i])) e.Tempos[i] = (agora[i].De, agora[i].Ate);
            }
            return e;
        }

        public void Por(List<NotaDaLicao> l)
        {
            foreach (var (n, d) in Maos) l[n] = l[n] with { Direita = d };
            foreach (var (n, t) in Tempos) l[n] = l[n] with { De = t.De, Ate = t.Ate };
            foreach (int n in Fora) l[n] = l[n] with { Fora = true };
        }
    }

    /// <summary>
    /// O que foi mudado no editor de mãos: quem toca cada nota, as encurtadas ou estendidas e as excluídas. Fica preso ao conteúdo do .mid, e não ao
    /// lugar dele: a música mudou de pasta ou de nome, e as mudanças continuam. O .mid nunca é mexido, e só entra aqui o que é diferente dele.
    /// </summary>
    static class HandOverrides
    {
        sealed class Trecho { public int Nota { get; set; } public double De { get; set; } public double Ate { get; set; } }
        sealed class Guardado { public int Total { get; set; } public List<int> Esquerda { get; set; } = new(); public List<int> Direita { get; set; } = new(); public List<int> Fora { get; set; } = new(); public List<Trecho> Tempos { get; set; } = new(); }

        static string Pasta => Path.Combine(Disk.AppData("Synth"), "maos");

        static string Arquivo(string musica)
        {
            using var f = new FileStream(musica, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Path.Combine(Pasta, Convert.ToHexString(SHA256.HashData(f))[..32].ToLowerInvariant() + ".json");
        }

        /// <param name="total">Quantas notas a música tem: se não bate, o que está guardado não serve.</param>
        public static Edicoes Ler(string musica, int total)
        {
            var r = new Edicoes();
            try
            {
                string a = Arquivo(musica);
                if (!File.Exists(a) || Disk.Load<Guardado>(a) is not { } g || g.Total != total) return r;
                bool Ha(int n) => n >= 0 && n < total;
                foreach (int n in g.Esquerda ?? new()) if (Ha(n)) r.Maos[n] = false;
                foreach (int n in g.Direita ?? new()) if (Ha(n)) r.Maos[n] = true;
                foreach (var t in g.Tempos ?? new()) if (t != null && Ha(t.Nota) && t.De >= 0 && t.Ate > t.De && t.Ate < 86400) r.Tempos[t.Nota] = (t.De, t.Ate);
                foreach (int n in g.Fora ?? new()) if (Ha(n)) r.Fora.Add(n);
                if (r.Fora.Count == total) r.Fora.Clear();      // sem nenhuma nota não há o que mostrar
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Falha.Registrar(ex); }
            return r;
        }

        public static void Guardar(string musica, int total, Edicoes e)
        {
            string a = Arquivo(musica);
            if (e.Nada) { File.Delete(a); return; }
            Directory.CreateDirectory(Pasta);
            Disk.WriteAtomic(a, JsonSerializer.Serialize(new Guardado
            {
                Total = total, Esquerda = e.Maos.Where(m => !m.Value).Select(m => m.Key).Order().ToList(), Direita = e.Maos.Where(m => m.Value).Select(m => m.Key).Order().ToList(),
                Fora = e.Fora.Order().ToList(), Tempos = e.Tempos.OrderBy(t => t.Key).Select(t => new Trecho { Nota = t.Key, De = t.Value.De, Ate = t.Value.Ate }).ToList(),
            }));
        }
    }
}
