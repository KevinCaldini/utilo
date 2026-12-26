using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace Utilo
{
    public sealed class UpdateInfo
    {
        public Version Version;
        public string Notes;       // texto da versão nova (vem do GitHub)
        public string Url;         // instalador
        public string Sha256;      // conferência do arquivo (sem ele a versão não é instalada)
        public string Page;        // página da versão no GitHub
        public string LocalFile;   // instalador já baixado
    }

    /// <summary>
    /// Procura versões novas nos Releases do GitHub, baixa o instalador e roda em modo silencioso.
    /// O SHA-256 vem sempre da resposta do GitHub, nunca do disco: o instalador que já estava baixado só serve se bater com ela, e é conferido outra vez,
    /// travado, na hora de abrir.
    /// O Windows pede permissão de administrador uma vez; no fim o Utilo abre sozinho de novo.
    /// </summary>
    public static class Updater
    {
        public const string Repo = "KevinCaldini/utilo";
        public static string RepoUrl => "https://github.com/" + Repo;

        public static Version Current
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }
        public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

        public static UpdateInfo Ready { get; private set; }   // versão nova já baixada e conferida
        public static UpdateInfo Disponivel { get; private set; }   // versão nova que o GitHub tem, baixada ou não
        /// <summary>Terminou de baixar: a tela de configurações troca o botão.</summary>
        public static event Action<UpdateInfo> UpdateReady;

        // não é a pasta temporária: a versão guardada para depois não pode sumir na limpeza do Windows
        static string Pasta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Atualizacao");

        /// <summary>Por que a última tentativa falhou, para mostrar na tela. null: a pessoa clicou em "Não" no aviso do Windows.</summary>
        public static string Erro { get; private set; }

        // o instalador conferido fica travado até o Utilo fechar (ver Install)
        static FileStream _trava;

        static readonly HttpClient Http = MakeClient();
        static HttpClient MakeClient()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo-Updater/" + CurrentText);
            h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return h;
        }

        public enum Result { UpToDate, Found, NoReleases, Offline }

        /// <summary>Pergunta ao GitHub qual é a versão mais nova.</summary>
        public static async Task<(Result, UpdateInfo)> CheckAsync()
        {
            try
            {
                using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
                if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return (Result.NoReleases, null);
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var root = doc.RootElement;
                var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "";
                if (!Version.TryParse(tag, out var v)) return (Result.UpToDate, null);
                v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
                var info = new UpdateInfo
                {
                    Version = v,
                    Notes = root.TryGetProperty("body", out var b) ? b.GetString() : "",
                    Page = root.TryGetProperty("html_url", out var h) ? h.GetString() : RepoUrl + "/releases",
                };
                foreach (var a in root.GetProperty("assets").EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    if (!name.StartsWith("Utilo-Instalador", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    info.Url = a.GetProperty("browser_download_url").GetString();
                    if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String && d.GetString().StartsWith("sha256:"))
                        info.Sha256 = d.GetString().Substring(7);
                    break;
                }
                if (v <= Current || info.Url == null) { Disponivel = null; _ = Task.Run(() => Varrer(null)); return (Result.UpToDate, info); }
                if (Ready != null && (Ready.Version != v || Integridade.Normalizar(Ready.Sha256) != Integridade.Normalizar(info.Sha256))) Ready = null;    // saiu outra depois da que estava guardada
                Disponivel = info;
                if (Ready == null && await Task.Run(() => Guardado(info))) { info.LocalFile = Arquivo(info); Ready = info; Log.Write($"atualização {v}: já estava baixada e confere"); }
                return (Result.Found, info);
            }
            catch (Exception ex)
            {
                Log.Write("atualização: não consegui verificar (" + ex.Message + ")");
                return (Result.Offline, null);
            }
        }

        static string Arquivo(UpdateInfo info) => Path.Combine(Pasta, $"Utilo-Instalador-{info.Version}.exe");

        /// <summary>O instalador desta versão já está no disco, inteiro e igual ao publicado?</summary>
        static bool Guardado(UpdateInfo info)
        {
            try
            {
                if (!File.Exists(Arquivo(info))) return false;
                using var fs = Integridade.AbrirConferido(Arquivo(info), info.Sha256);
                return fs != null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("atualização: não consegui ler o instalador guardado (" + ex.Message + ")"); return false; }
        }

        /// <summary>Apaga os instaladores que não servem mais (o da versão já instalada, um download pela metade).</summary>
        static void Varrer(string menos)
        {
            foreach (var pasta in new[] { Pasta, Path.Combine(Path.GetTempPath(), "Utilo-atualizacao") })
            {
                if (!Directory.Exists(pasta)) continue;
                foreach (var f in Directory.GetFiles(pasta, "Utilo-Instalador-*"))
                    if (!string.Equals(f, menos, StringComparison.OrdinalIgnoreCase))
                        try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("atualização: instalador antigo em uso, fica para depois (" + ex.Message + ")"); }
            }
        }

        static Task<bool> _baixando;
        static UpdateInfo _qual;
        static Action<double> _andamento;

        /// <summary>
        /// Baixa e confere o instalador, ou aproveita o que já está pronto. Um download por vez: quem pede enquanto outro anda (o "Atualizar agora" no meio do
        /// download em segundo plano) espera o mesmo e vê o andamento dele. Chamado da linha da interface.
        /// </summary>
        public static async Task<bool> DownloadAsync(UpdateInfo info, IProgress<double> andamento = null)
        {
            if (Ready != null && Ready.Version == info.Version) return true;
            Action<double> ver = v => andamento?.Report(v);
            _andamento += ver;
            try
            {
                if (_baixando is { IsCompleted: false } && _qual.Version != info.Version) await _baixando;
                if (_baixando is not { IsCompleted: false }) { _qual = info; _baixando = Baixar(info); }
                return await _baixando;
            }
            finally { _andamento -= ver; }
        }

        static async Task<bool> Baixar(UpdateInfo info)
        {
            Erro = null;
            if (Integridade.Normalizar(info.Sha256) == null)
            {
                Log.Write($"atualização {info.Version}: o GitHub não informou o SHA-256, não baixei");
                Erro = "Não dá para conferir a versão nova (falta o código SHA-256 dela no GitHub), então ela não foi baixada.";
                return false;
            }
            try
            {
                Directory.CreateDirectory(Pasta);
                var file = Arquivo(info);
                var tmp = file + ".baixando";
                using (var resp = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead))
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? 0, veio = 0; int dito = -1;
                    using var de = await resp.Content.ReadAsStreamAsync();
                    using var fs = File.Create(tmp);
                    var parte = new byte[81920];
                    while (true)
                    {
                        // a conexão que para no meio não pode deixar o aviso preso em "Baixando"
                        using var parou = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(60));
                        int n = await de.ReadAsync(parte, parou.Token);
                        if (n == 0) break;
                        await fs.WriteAsync(parte.AsMemory(0, n));
                        veio += n;
                        if (total > 0 && (int)(veio * 100 / total) is var p && p != dito) { dito = p; _andamento?.Invoke(p / 100.0); }
                    }
                }
                bool confere = await Task.Run(() => { using var fs = Integridade.AbrirConferido(tmp, info.Sha256); return fs != null; });
                if (!confere)
                {
                    Log.Write("atualização: arquivo baixado não confere, descartado");
                    Erro = "O arquivo baixado não é igual ao publicado, então foi descartado. Tente de novo mais tarde.";
                    File.Delete(tmp);
                    return false;
                }
                File.Move(tmp, file, true);
                await Task.Run(() => Varrer(file));
                info.LocalFile = file;
                Ready = info;
                Log.Write($"atualização {info.Version} baixada");
                UpdateReady?.Invoke(info);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("atualização: falha ao baixar (" + ex.Message + ")");
                Erro = "Não consegui baixar a versão nova. Tente de novo mais tarde.";
                return false;
            }
        }

        /// <summary>
        /// Roda o instalador em modo silencioso. Ele fecha o Utilo, instala e abre de novo.
        /// O arquivo fica numa pasta da pessoa, onde qualquer programa do usuário grava: ele é travado, conferido de novo e
        /// só então executado como administrador, ainda travado, para ninguém trocá-lo entre a conferência e a execução.
        /// O instalador não tem assinatura digital hoje; quando tiver, a assinatura (WinVerifyTrust) entra aqui, com o
        /// arquivo travado, além do SHA-256.
        /// </summary>
        public static bool Install()
        {
            var info = Ready;
            Erro = null;
            if (info?.LocalFile == null) { Erro = "Não tem nenhuma atualização pronta. Procure atualizações de novo."; return false; }
            FileStream trava = null;
            try
            {
                trava = File.Exists(info.LocalFile) ? Integridade.AbrirConferido(info.LocalFile, info.Sha256) : null;
                if (trava == null)
                {
                    Log.Write($"atualização {info.Version}: o instalador sumiu ou não confere com o SHA-256, não executei");
                    Erro = "O instalador da atualização sumiu ou foi alterado depois de baixado, então não foi aberto. Procure atualizações para baixar de novo.";
                    Ready = null;
                    File.Delete(info.LocalFile);
                    return false;
                }
                var psi = new ProcessStartInfo(info.LocalFile, "/S /UPDATE") { UseShellExecute = true };
                if (!App.IsElevated) psi.Verb = "runas";
                Process.Start(psi);
                Log.Write($"atualização {info.Version}: instalador iniciado");
                // continua travado até o Utilo fechar: o instalador ainda vai ler o próprio arquivo
                _trava = trava;
                trava = null;
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // a pessoa clicou em "Não" no aviso do Windows
                Log.Write("atualização: instalador não iniciado (" + ex.Message + ")");
                return false;
            }
            catch (Exception ex)
            {
                Log.Write("atualização: instalador não iniciado (" + ex.Message + ")");
                Erro = "Não consegui abrir o instalador da atualização: " + ex.Message;
                return false;
            }
            finally { trava?.Dispose(); }
        }
    }
}
