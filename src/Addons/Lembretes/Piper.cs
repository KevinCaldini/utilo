using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Lembretes
{
    /// <summary>
    /// Voz natural masculina (Piper, a mesma da Sexta-feira). Roda no próprio PC; o programa e a voz são baixados
    /// uma vez só, para a pasta da extensão, na primeira vez que alguém liga "Ler em voz alta".
    /// </summary>
    public static class Piper
    {
        public sealed record VoiceInfo(string Id, string File);
        static readonly VoiceInfo[] Voices =
        {
            new("faber", "pt_BR-faber-medium.onnx"),
            new("cadu", "pt_BR-cadu-medium.onnx"),
            new("jeff", "pt_BR-jeff-medium.onnx"),
        };
        const string PiperUrl = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";
        const string VoicesBase = "https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/pt/pt_BR";
        static readonly SemaphoreSlim Gate = new(1, 1);
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

        static CancellationTokenSource _stop = new();

        /// <summary>A extensão vai parar: encerra a voz que estiver sendo gerada.</summary>
        public static void Cancel()
        {
            var old = Interlocked.Exchange(ref _stop, new CancellationTokenSource());
            old.Cancel(); // o Kill roda aqui mesmo (registrado em SynthAsync), antes de o Utilo terminar de fechar
        }

        static void Kill(Process p)
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
            catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
        }

        static string Dir => Path.Combine(Store.Root, "voz");
        static string Exe => Directory.Exists(Dir) ? Directory.EnumerateFiles(Dir, "piper.exe", SearchOption.AllDirectories).FirstOrDefault() : null;

        public static VoiceInfo Find(string id) => Voices.FirstOrDefault(v => v.Id == id) ?? Voices[0];
        static string Model(VoiceInfo v) => Path.Combine(Dir, v.File);

        public static bool Ready(string id)
        {
            var v = Find(id);
            return Exe != null && File.Exists(Model(v)) && File.Exists(Model(v) + ".json");
        }

        public static async Task<bool> EnsureAsync(string id)
        {
            var v = Find(id);
            await Gate.WaitAsync();
            try
            {
                Directory.CreateDirectory(Dir);
                if (Exe == null)
                {
                    var zip = Path.Combine(Dir, "piper.zip");
                    await Download(PiperUrl, zip);
                    ZipFile.ExtractToDirectory(zip, Dir, true);
                    File.Delete(zip);
                    Shell.Log("Piper baixado");
                }
                var name = v.File.Replace("pt_BR-", "").Replace("-medium.onnx", "");
                if (!File.Exists(Model(v))) await Download($"{VoicesBase}/{name}/medium/{v.File}", Model(v));
                if (!File.Exists(Model(v) + ".json")) await Download($"{VoicesBase}/{name}/medium/{v.File}.json", Model(v) + ".json");
                return Exe != null;
            }
            catch (Exception ex)
            {
                Shell.Log("baixar voz " + v.Id + ": " + ex.Message);
                return false;
            }
            finally { Gate.Release(); }
        }

        static async Task Download(string url, string path)
        {
            var tmp = path + ".baixando";
            using (var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                res.EnsureSuccessStatusCode();
                using var f = File.Create(tmp);
                await res.Content.CopyToAsync(f);
            }
            File.Move(tmp, path, true);
        }

        /// <summary>Gera o áudio (WAV temporário) ou null se a voz não estiver disponível.</summary>
        public static async Task<string> SynthAsync(string text, string id)
        {
            if (!Ready(id) && !await EnsureAsync(id)) return null;
            var exe = Exe;
            var wav = Path.Combine(Path.GetTempPath(), $"utilo-lembrete-{Guid.NewGuid():N}.wav");
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false), WorkingDirectory = Path.GetDirectoryName(exe)
            };
            foreach (var a in new[] { "--model", Model(Find(id)), "--output_file", wav, "--length_scale", "1.05", "--sentence_silence", "0.3" })
                psi.ArgumentList.Add(a);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            cts.CancelAfter(TimeSpan.FromSeconds(60));
            using var p = Process.Start(psi);
            bool ok = false;
            try
            {
                using var kill = cts.Token.Register(() => Kill(p));
                _ = p.StandardError.ReadToEndAsync();
                var line = text.Replace('\n', ' ').Replace('\r', ' ');
                await p.StandardInput.WriteLineAsync(line.AsMemory(), cts.Token);
                p.StandardInput.Close();
                await p.WaitForExitAsync(cts.Token);
                ok = File.Exists(wav) && new FileInfo(wav).Length > 1000;
            }
            finally
            {
                // cancelado, demorou demais ou deu erro: não deixa piper.exe órfão nem o áudio pela metade
                Kill(p);
                if (!ok)
                {
                    try { p.WaitForExit(2000); File.Delete(wav); }
                    catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
                }
            }
            return ok ? wav : null;
        }
    }
}
