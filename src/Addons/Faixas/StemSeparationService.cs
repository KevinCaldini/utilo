using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Separa uma música em faixas no próprio PC. O resultado vai para o cache: abrir a mesma música de novo é imediato. A IA roda em outro
    /// processo (<see cref="WorkerProcess"/>): a memória dela nunca é do Utilo, e uma falha nativa não o derruba.
    /// </summary>
    static class StemSeparationService
    {
        /// <summary>
        /// Vai no nome da pasta guardada: mudou, a música é separada de novo. As de 4 e 6 faixas passaram para a 2 porque a placa de vídeo podia
        /// ter gravado ruído na 1; as de 2 faixas nunca tiveram o problema.
        /// </summary>
        static string Versao(int modo) => modo == 2 ? "v1" : "v2";
        static readonly SemaphoreSlim _uma = new(1, 1);
        public readonly record struct Etapa(string Texto, double Parte);

        /// <summary>A pasta das faixas prontas desta música, ou nulo se ela ainda não foi separada.</summary>
        static string Pronta(string chave, int modo)
        {
            var p = Path.Combine(Pastas.Cache, chave);
            if (!Directory.Exists(p)) return null;
            long tam = -1;
            foreach (var i in Modos.Instrumentos(modo))
            {
                var f = new FileInfo(Path.Combine(p, i + ".pcm"));
                if (!f.Exists || f.Length == 0 || tam >= 0 && f.Length != tam || !File.Exists(Path.Combine(p, i + ".onda"))) return null;
                tam = f.Length;
            }
            return p;
        }

        /// <param name="motor">"auto" (placa de vídeo, com o processador de reserva), "gpu" ou "cpu".</param>
        public static async Task<(Musica Musica, string Pasta)> Separar(string arquivo, int modo, string motor, IProgress<Etapa> diz, CancellationToken fim)
        {
            diz.Report(new("Lendo a música...", 0));
            var chave = await Task.Run(() => Chave(arquivo, modo), fim).ConfigureAwait(false);
            var pasta = Pronta(chave, modo);
            if (pasta == null)
            {
                var m = Modelo.De(modo);
                if (!m.Instalado) await ModelDownloadService.Garantir(m, new Direto<double>(p => diz.Report(new($"Baixando o modelo de IA ({m.Peso}, só na primeira vez)...", p))), fim).ConfigureAwait(false);
                // uma por vez: a que acabou de ser cancelada ainda leva um instante para largar os arquivos e a memória
                await _uma.WaitAsync(fim).ConfigureAwait(false);
                try { pasta = Pronta(chave, modo) ?? await Task.Run(() => Fazer(arquivo, m, chave, motor, diz, fim), fim).ConfigureAwait(false); }
                finally { _uma.Release(); }
            }
            return (await Task.Run(() => Abrir(arquivo, modo, pasta), fim).ConfigureAwait(false), pasta);
        }

        sealed class Direto<T>(Action<T> f) : IProgress<T> { public void Report(T v) => f(v); }

        static string Chave(string arquivo, int modo)
        {
            using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
            return Convert.ToHexString(SHA256.HashData(f))[..32].ToLowerInvariant() + "-" + modo + "-" + Versao(modo);
        }

        static Musica Abrir(string arquivo, int modo, string pasta)
        {
            var l = new List<Trilha>();
            try
            {
                foreach (var i in Modos.Instrumentos(modo))
                {
                    var g = new Gravada(Path.Combine(pasta, i + ".pcm"));
                    l.Add(new Trilha { Qual = i, Som = g, Quadros = g.Quadros, Onda = null });
                    l[^1] = new Trilha { Qual = i, Som = g, Quadros = g.Quadros, Onda = Picos.Abrir(Path.Combine(pasta, i + ".onda")) };
                }
                return new Musica { Arquivo = arquivo, Modo = modo, Trilhas = l };
            }
            catch { foreach (var t in l) t.Som.Dispose(); throw; }
        }

        static async Task<string> Fazer(string arquivo, Modelo m, string chave, string motor, IProgress<Etapa> diz, CancellationToken fim)
        {
            string obra = Path.Combine(Pastas.Cache, chave + ".parcial"), pronta = Path.Combine(Pastas.Cache, chave);
            void Limpa()
            {
                Directory.CreateDirectory(Pastas.Cache);
                // também as sobras de uma separação interrompida pelo desligamento do PC
                foreach (var d in Directory.GetDirectories(Pastas.Cache, "*.parcial")) Pastas.ApagarPasta(d);
                // e as separações de uma versão antiga, que ninguém mais abre
                foreach (var modo in Modos.Todos) foreach (var d in Directory.GetDirectories(Pastas.Cache, $"*-{modo}-v*")) if (!d.EndsWith("-" + Versao(modo))) Pastas.ApagarPasta(d);
                Directory.CreateDirectory(obra);
            }
            try
            {
                Limpa();
                try { await WorkerProcess.Rodar(arquivo, obra, m, motor, diz, fim).ConfigureAwait(false); }
                catch (WorkerProcess.Caiu) when (motor == "auto")
                {
                    // o driver derrubou o processo da separação: de novo, desde o começo, sem a placa
                    Limpa();
                    await WorkerProcess.Rodar(arquivo, obra, m, "cpu", new Direto<Etapa>(e => diz.Report(e with { Texto = e.Texto.StartsWith("Separando") ? "Separando no processador, porque a placa de vídeo não deu conta..." : e.Texto })), fim).ConfigureAwait(false);
                }
                Pastas.ApagarPasta(pronta);
                Directory.Move(obra, pronta);
                return pronta;
            }
            finally { Pastas.ApagarPasta(obra); }
        }
    }
}
