using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>Um instrumento achado num .vst3.</summary>
    sealed record PluginVst(string Arquivo, string Classe, string Nome, string Marca)
    {
        /// <summary>Splice INSTRUMENT, ou o LABS que veio antes dele.</summary>
        public bool Splice => Nome.Contains("Splice", StringComparison.OrdinalIgnoreCase) || Marca.Contains("Splice", StringComparison.OrdinalIgnoreCase) || Nome.StartsWith("LABS", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Os instrumentos VST3 deste PC. Cada .vst3 novo é lido uma vez por um programa à parte (o que trava ou cai na leitura não derruba nada)
    /// e o resultado fica guardado até o arquivo mudar. Tudo fora da linha da interface, e só quando a pessoa abre a lista.
    /// </summary>
    static class Vst3HostService
    {
        sealed class Lido { public string Arquivo { get; set; } public long Quando { get; set; } public bool Falhou { get; set; } public List<PluginVst> Plugins { get; set; } = new(); }

        const int Paciencia = 30000;
        static readonly SemaphoreSlim _um = new(1, 1);
        static List<Lido> _guardados;

        static string Arquivo => Path.Combine(SynthSettings.Local, "plugins.json");
        /// <summary>A pasta em que quase todo instalador põe os plugins.</summary>
        public static string PastaComum => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VST3");
        static IEnumerable<string> Pastas(string aMais) => new[] { PastaComum, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common", "VST3"), aMais }
            .Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Procura nas pastas. "diz" recebe o nome do plugin que está sendo lido agora; os já conhecidos não passam por ali.
        /// </summary>
        /// <param name="deNovo">Lê também os que falharam da outra vez.</param>
        public static async Task<List<PluginVst>> Procurar(string pastaAMais, bool deNovo, Action<string> diz, CancellationToken fim)
        {
            await _um.WaitAsync(fim).ConfigureAwait(false);
            try
            {
                _guardados ??= Disk.Load<List<Lido>>(Arquivo) ?? new();
                var achados = new List<string>();
                foreach (var p in Pastas(pastaAMais)) Achar(p, achados, 0);
                var r = new List<Lido>(); bool mudou = false;
                foreach (var a in achados)
                {
                    fim.ThrowIfCancellationRequested();
                    long quando = Quando(a);
                    if (_guardados.Find(x => x.Arquivo == a && x.Quando == quando) is { } g && !(g.Falhou && deNovo)) { r.Add(g); continue; }
                    diz(Path.GetFileNameWithoutExtension(a));
                    var l = await Ler(a, fim).ConfigureAwait(false); l.Quando = quando; r.Add(l); mudou = true;
                }
                if (mudou || r.Count != _guardados.Count)
                {
                    _guardados = r;
                    try { Disk.WriteAtomic(Arquivo, JsonSerializer.Serialize(r)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
                }
                return r.SelectMany(x => x.Plugins).OrderBy(x => !x.Splice).ThenBy(x => x.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            finally { _um.Release(); }
        }

        /// <summary>Um .vst3 é um arquivo ou uma pasta com esse fim de nome; dentro dele não se procura mais nada.</summary>
        static void Achar(string pasta, List<string> r, int fundo)
        {
            if (fundo > 5) return;
            try
            {
                foreach (var x in new DirectoryInfo(pasta) is { Exists: true } d ? d.EnumerateFileSystemInfos() : [])
                {
                    if (x.Extension.Equals(".vst3", StringComparison.OrdinalIgnoreCase)) { if (x is FileInfo || File.Exists(Dentro(x.FullName))) r.Add(x.FullName); }
                    else if (x is DirectoryInfo && (x.Attributes & FileAttributes.ReparsePoint) == 0) Achar(x.FullName, r, fundo + 1);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

        static string Dentro(string pacote) => Path.Combine(pacote, "Contents", "x86_64-win", Path.GetFileName(pacote));
        static long Quando(string a) => File.GetLastWriteTimeUtc(File.Exists(a) ? a : Dentro(a)).Ticks;

        static async Task<Lido> Ler(string arquivo, CancellationToken fim)
        {
            if (Resumo(arquivo) is { } pronto) return pronto;
            var l = new Lido { Arquivo = arquivo };
            try
            {
                var i = new ProcessStartInfo(VstVoice.Programa) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() };
                i.ArgumentList.Add("--listar"); i.ArgumentList.Add(arquivo);
                using var p = Process.Start(i);
                using var prazo = CancellationTokenSource.CreateLinkedTokenSource(fim); prazo.CancelAfter(Paciencia);
                bool inteiro = false;
                try
                {
                    while (await p.StandardOutput.ReadLineAsync(prazo.Token).ConfigureAwait(false) is { } s)
                    {
                        var c = s.Split('\t');
                        if (c[0] == "classe" && c.Length >= 5 && Toca(c[4])) l.Plugins.Add(new PluginVst(arquivo, c[1], c[2], c[3]));
                        else if (c[0] == "fim") { inteiro = true; break; }
                        else if (c[0] == "erro") { Shell.Log($"vst: {Path.GetFileName(arquivo)}: {s}"); break; }
                    }
                }
                finally { if (!p.HasExited) try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Falha.Registrar(ex); } }
                l.Falhou = !inteiro;
            }
            catch (OperationCanceledException) when (!fim.IsCancellationRequested) { l.Falhou = true; Shell.Log($"vst: {Path.GetFileName(arquivo)} não respondeu na leitura"); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { l.Falhou = true; Falha.Registrar(ex); }
            return l;
        }

        /// <summary>Só instrumentos: efeito não faz som sozinho.</summary>
        static bool Toca(string tipos) => tipos.Split('|').Any(t => t.Trim().Equals("Instrument", StringComparison.OrdinalIgnoreCase));

        /// <summary>Os plugins mais novos trazem um resumo em texto: aí nem é preciso abri-los.</summary>
        static Lido Resumo(string pacote)
        {
            try
            {
                var f = new[] { Path.Combine(pacote, "Contents", "Resources", "moduleinfo.json"), Path.Combine(pacote, "Contents", "moduleinfo.json") }.FirstOrDefault(File.Exists);
                if (f == null) return null;
                using var j = JsonDocument.Parse(File.ReadAllText(f), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                var l = new Lido { Arquivo = pacote };
                foreach (var c in j.RootElement.GetProperty("Classes").EnumerateArray())
                {
                    if (c.GetProperty("Category").GetString() != "Audio Module Class") continue;
                    string tipos = c.TryGetProperty("Sub Categories", out var s) ? string.Join("|", s.EnumerateArray().Select(x => x.GetString())) : "";
                    if (Toca(tipos)) l.Plugins.Add(new PluginVst(pacote, NoWindows(c.GetProperty("CID").GetString()), c.GetProperty("Name").GetString(), c.TryGetProperty("Vendor", out var v) ? v.GetString() ?? "" : ""));
                }
                return l;
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException or FormatException) { Falha.Registrar(ex); return null; }
        }

        /// <summary>
        /// O resumo escreve o número da classe em ordem de leitura; no Windows os primeiros oito bytes ficam na memória na ordem de um GUID, que é
        /// como o programa dos plugins os lê.
        /// </summary>
        static string NoWindows(string cid)
        {
            var b = Convert.FromHexString(cid);
            if (b.Length != 16) throw new FormatException(cid);
            Array.Reverse(b, 0, 4); Array.Reverse(b, 4, 2); Array.Reverse(b, 6, 2);
            return Convert.ToHexString(b);
        }
    }
}
