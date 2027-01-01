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
        sealed class Lido
        {
            public string Arquivo { get; set; } public long Quando { get; set; } public bool Falhou { get; set; }
            public List<PluginVst> Plugins { get; set; } = new();
            /// <summary>"Nome (porquê)".</summary>
            public List<string> Fora { get; set; } = new();
        }

        const int Paciencia = 30000;
        static readonly SemaphoreSlim _um = new(1, 1);
        static List<Lido> _guardados;

        static string Arquivo => Path.Combine(SynthSettings.Local, "plugins.json");
        /// <summary>A pasta em que quase todo instalador põe os plugins.</summary>
        public static string PastaComum => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VST3");
        /// <summary>As pastas que o padrão VST3 manda olhar, a da variável VST3_PATH e a que a pessoa acrescentou.</summary>
        static IEnumerable<string> Pastas(string aMais) => new[]
            {
                PastaComum, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common", "VST3"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86), "VST3"),
            }
            .Concat((Environment.GetEnvironmentVariable("VST3_PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Append(aMais)
            .Where(p => !string.IsNullOrEmpty(p) && Path.IsPathRooted(p)).Select(p => p.TrimEnd(Path.DirectorySeparatorChar)).Distinct(StringComparer.OrdinalIgnoreCase);

        /// <summary>O que foi achado e não entrou na lista, com o porquê: "Nome (efeito)". Nada some calado.</summary>
        public static IReadOnlyList<string> DeFora { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// Procura nas pastas. "diz" recebe o nome do plugin que está sendo lido agora; os já conhecidos não passam por ali.
        /// </summary>
        /// <param name="deNovo">Esquece o que estava guardado e lê tudo outra vez do disco.</param>
        public static async Task<List<PluginVst>> Procurar(string pastaAMais, bool deNovo, Action<string> diz, CancellationToken fim)
        {
            await _um.WaitAsync(fim).ConfigureAwait(false);
            try
            {
                _guardados ??= Disk.Load<List<Lido>>(Arquivo) ?? new();
                if (deNovo) _guardados = new();
                var achados = new List<string>(); var fora = new List<string>(); var vistas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in Pastas(pastaAMais))
                {
                    int antes = achados.Count; Achar(p, achados, fora, vistas, 0);
                    if (deNovo) Shell.Log($"vst: {p}: {(Directory.Exists(p) ? (achados.Count - antes) + " arquivos .vst3" : "a pasta não existe")}");
                }
                var r = new List<Lido>(); bool mudou = false;
                foreach (var a in achados)
                {
                    fim.ThrowIfCancellationRequested();
                    long quando = Quando(a);
                    if (_guardados.Find(x => x.Arquivo == a && x.Quando == quando && x.Fora != null) is { } g) { r.Add(g); continue; }
                    diz(Path.GetFileNameWithoutExtension(a));
                    var l = await Ler(a, fim).ConfigureAwait(false); l.Quando = quando; r.Add(l); mudou = true;
                }
                if (mudou || r.Count != _guardados.Count)
                {
                    _guardados = r;
                    try { Disk.WriteAtomic(Arquivo, JsonSerializer.Serialize(r)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
                }
                fora.AddRange(r.SelectMany(x => x.Fora ?? new()));
                if (fora.Count > 0 && (deNovo || mudou)) foreach (var f in fora) Shell.Log("vst: ficou de fora: " + f);
                DeFora = fora;
                return r.SelectMany(x => x.Plugins).OrderBy(x => !x.Splice).ThenBy(x => x.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            finally { _um.Release(); }
        }

        /// <summary>Um .vst3 é um arquivo ou uma pasta com esse fim de nome; dentro dele não se procura mais nada.</summary>
        static void Achar(string pasta, List<string> r, List<string> fora, HashSet<string> vistas, int fundo)
        {
            if (fundo > 6) return;
            try
            {
                var d = new DirectoryInfo(pasta);
                // muita gente muda a pasta de plugins para outro disco com um atalho de pasta: ele é seguido, e a mesma pasta nunca é lida duas vezes
                if (!d.Exists || !vistas.Add((d.ResolveLinkTarget(true) ?? d).FullName)) return;
                foreach (var x in d.EnumerateFileSystemInfos())
                {
                    if (!x.Extension.Equals(".vst3", StringComparison.OrdinalIgnoreCase)) { if (x is DirectoryInfo) Achar(x.FullName, r, fora, vistas, fundo + 1); continue; }
                    string dll = x is FileInfo ? x.FullName : Dentro(x.FullName), nome = Path.GetFileNameWithoutExtension(x.Name);
                    if (dll == null) fora.Add(nome + " (não tem a versão para Windows de 64 bits)");
                    else if (De32(dll)) fora.Add(nome + " (é de 32 bits)");
                    // o pacote com outro nome por dentro é aberto pelo arquivo
                    else r.Add(x is FileInfo || Path.GetFileName(dll).Equals(x.Name, StringComparison.OrdinalIgnoreCase) ? x.FullName : dll);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); fora.Add(pasta + " (o Windows não deixou ler)"); }
        }

        /// <summary>O plugin dentro do pacote (nulo: não há um para este Windows).</summary>
        static string Dentro(string pacote)
        {
            var d = new DirectoryInfo(Path.Combine(pacote, "Contents", "x86_64-win"));
            if (!d.Exists) return null;
            string certo = Path.Combine(d.FullName, Path.GetFileName(pacote));
            return File.Exists(certo) ? certo : d.EnumerateFiles("*.vst3").FirstOrDefault()?.FullName;
        }

        /// <summary>O cabeçalho do arquivo diz para que processador ele foi feito.</summary>
        static bool De32(string dll)
        {
            using var f = new BinaryReader(new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            if (f.BaseStream.Length < 0x40 || f.ReadUInt16() != 0x5A4D) return false;
            f.BaseStream.Position = 0x3C; uint pe = f.ReadUInt32();
            if (pe + 6 > f.BaseStream.Length) return false;
            f.BaseStream.Position = pe + 4; return f.ReadUInt16() == 0x014C;
        }

        static long Quando(string a) => File.GetLastWriteTimeUtc(File.Exists(a) ? a : Dentro(a) ?? a).Ticks;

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
                bool inteiro = false; string nome = Path.GetFileNameWithoutExtension(arquivo), erro = null;
                try
                {
                    while (await p.StandardOutput.ReadLineAsync(prazo.Token).ConfigureAwait(false) is { } s)
                    {
                        var c = s.Split('\t');
                        if (c[0] == "classe" && c.Length >= 5) { if (Toca(c[4])) l.Plugins.Add(new PluginVst(arquivo, c[1], c[2], c[3])); else l.Fora.Add($"{c[2]} (é um efeito: {c[4]})"); }
                        else if (c[0] == "fim") { inteiro = true; break; }
                        else if (c[0] == "erro") { erro = string.Join(' ', c.Skip(1)); break; }
                    }
                }
                finally { if (!p.HasExited) try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Falha.Registrar(ex); } }
                l.Falhou = !inteiro;
                if (l.Falhou) l.Fora.Add($"{nome} (não abriu{(erro is { Length: > 0 } ? ": " + erro : ", fechou sozinho")})");
                else if (l.Plugins.Count == 0 && l.Fora.Count == 0) l.Fora.Add(nome + " (não tem nenhum instrumento dentro)");
            }
            catch (OperationCanceledException) when (!fim.IsCancellationRequested) { l.Falhou = true; l.Fora.Add(Path.GetFileNameWithoutExtension(arquivo) + " (não respondeu na leitura)"); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { l.Falhou = true; l.Fora.Add(Path.GetFileNameWithoutExtension(arquivo) + " (não deu para ler)"); Falha.Registrar(ex); }
            return l;
        }

        /// <summary>Só instrumentos: efeito não faz som sozinho. Quem não diz o que é entra, para a pessoa decidir.</summary>
        static bool Toca(string tipos)
        {
            var l = tipos.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return l.Length == 0 || l.Any(t => t.ToLowerInvariant() is "instrument" or "synth" or "sampler" or "piano" or "drum");
        }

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
                    if (!Toca(tipos)) l.Fora.Add($"{c.GetProperty("Name").GetString()} (é um efeito: {tipos})"); else l.Plugins.Add(new PluginVst(pacote, NoWindows(c.GetProperty("CID").GetString()), c.GetProperty("Name").GetString(), c.TryGetProperty("Vendor", out var v) ? v.GetString() ?? "" : ""));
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
