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
        public readonly Dictionary<int, int> Forcas = new();
        /// <summary>As que a pessoa criou, que não estão no arquivo.</summary>
        public readonly List<NotaDaLicao> Novas = new();
        public double Velocidade = 1;
        /// <summary>As que dão um número inteiro de pontos por quadro do vídeo: com outras, a queda treme.</summary>
        public static readonly double[] Velocidades = { 0.25, 0.5, 0.75, 1, 1.25, 1.5, 2 };
        public bool Nada => Maos.Count + Fora.Count + Tempos.Count + Forcas.Count + Novas.Count == 0 && Velocidade == 1;

        /// <summary>O que há de diferente entre as notas do arquivo e as de agora.</summary>
        public static Edicoes Entre(IReadOnlyList<NotaDaLicao> antes, IReadOnlyList<NotaDaLicao> agora, double velocidade = 1)
        {
            var e = new Edicoes { Velocidade = velocidade };
            for (int i = 0; i < antes.Count; i++)
            {
                if (agora[i].Direita != antes[i].Direita) e.Maos[i] = agora[i].Direita;
                if (agora[i].Fora) e.Fora.Add(i);
                if (!agora[i].MesmoTamanho(antes[i])) e.Tempos[i] = (agora[i].De, agora[i].Ate);
                if (agora[i].Forca != antes[i].Forca) e.Forcas[i] = agora[i].Forca;
            }
            e.Novas.AddRange(agora.Skip(antes.Count).Where(n => !n.Fora));
            return e;
        }

        public void Por(List<NotaDaLicao> l)
        {
            foreach (var (n, d) in Maos) l[n] = l[n] with { Direita = d };
            foreach (var (n, t) in Tempos) l[n] = l[n] with { De = t.De, Ate = t.Ate };
            foreach (var (n, f) in Forcas) l[n] = l[n] with { Forca = f };
            foreach (int n in Fora) l[n] = l[n] with { Fora = true };
            l.AddRange(Novas);
        }
    }

    /// <summary>
    /// O que foi mudado no editor de mãos: quem toca cada nota, as movidas, encurtadas ou estendidas, a força, as excluídas, as criadas e a velocidade. Fica preso ao conteúdo do .mid, e não ao
    /// lugar dele: a música mudou de pasta ou de nome, e as mudanças continuam. O .mid nunca é mexido, e só entra aqui o que é diferente dele.
    /// </summary>
    static class HandOverrides
    {
        sealed class Trecho { public int Nota { get; set; } public double De { get; set; } public double Ate { get; set; } }
        sealed class Peso { public int Nota { get; set; } public int Forca { get; set; } }
        sealed class Criada { public int Tecla { get; set; } public double De { get; set; } public double Ate { get; set; } public bool Direita { get; set; } public int Forca { get; set; } }
        sealed class Guardado { public int Total { get; set; } public List<int> Esquerda { get; set; } = new(); public List<int> Direita { get; set; } = new(); public List<int> Fora { get; set; } = new(); public List<Trecho> Tempos { get; set; } = new(); public List<Peso> Forcas { get; set; } = new(); public List<Criada> Novas { get; set; } = new(); public double Velocidade { get; set; } = 1; }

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
                static bool Cabe(double de, double ate) => de >= 0 && ate > de && ate < 86400;
                foreach (var t in g.Tempos ?? new()) if (t != null && Ha(t.Nota) && Cabe(t.De, t.Ate)) r.Tempos[t.Nota] = (t.De, t.Ate);
                foreach (var f in g.Forcas ?? new()) if (f is { Forca: > 0 and < 128 } && Ha(f.Nota)) r.Forcas[f.Nota] = f.Forca;
                foreach (var c in g.Novas ?? new()) if (c is { Forca: > 0 and < 128, Tecla: >= 0 and < 128 } && Cabe(c.De, c.Ate)) r.Novas.Add(new(c.De, c.Ate, c.Tecla, c.Direita, c.Forca));
                if (Array.IndexOf(Edicoes.Velocidades, g.Velocidade) >= 0) r.Velocidade = g.Velocidade;
                foreach (int n in g.Fora ?? new()) if (Ha(n)) r.Fora.Add(n);
                if (r.Fora.Count == total && r.Novas.Count == 0) r.Fora.Clear();      // sem nenhuma nota não há o que mostrar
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
                Forcas = e.Forcas.OrderBy(f => f.Key).Select(f => new Peso { Nota = f.Key, Forca = f.Value }).ToList(), Novas = e.Novas.ConvertAll(n => new Criada { Tecla = n.Tecla, De = n.De, Ate = n.Ate, Direita = n.Direita, Forca = n.Forca }), Velocidade = e.Velocidade,
            }));
        }
    }
}
