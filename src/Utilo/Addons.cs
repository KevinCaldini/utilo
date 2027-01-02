using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using Microsoft.Win32;

namespace Utilo
{
    /// <summary>Configurações salvas em %APPDATA%\Utilo\config.json.</summary>
    public sealed class Settings
    {
        /// <summary>Formato antigo (até a 1.1): lista do que estava ligado. Lido uma vez para migrar.</summary>
        public List<string> Enabled { get; set; }
        /// <summary>Extensões instaladas mas pausadas (não rodam).</summary>
        public List<string> Paused { get; set; } = new();
        /// <summary>Painel da bandeja na largura máxima da tela (em vez de se ajustar sozinho).</summary>
        public bool TrayWide { get; set; }
        /// <summary>Atalhos do menu rápido da barra: "padrao" (todas as extensões ligadas) ou "favoritos" (só as escolhidas).</summary>
        public string TrayModo { get; set; } = "padrao";
        /// <summary>Modo "favoritos": as extensões que aparecem no menu rápido (as outras continuam rodando, só não aparecem).</summary>
        public List<string> TrayFavoritos { get; set; }
        /// <summary>Ordem dos atalhos no menu rápido (ids); as que não estão aqui vêm depois, na ordem padrão.</summary>
        public List<string> TrayOrdem { get; set; } = new();
        /// <summary>A ordem dos atalhos é editada na Grade, igual ao menu rápido, em vez da Lista.</summary>
        public bool TrayGrade { get; set; }
        /// <summary>Extensões fixadas no menu lateral, na ordem.</summary>
        public List<string> Pinned { get; set; } = new();
        /// <summary>Categorias abertas em Meus Apps.</summary>
        public List<string> OpenCategories { get; set; } = new();
        /// <summary>Atalho de teclado para acionar cada extensão ("modificadores:tecla").</summary>
        public Dictionary<string, string> Hotkeys { get; set; } = new();
        /// <summary>Abre/fecha o menu rápido da barra de tarefas pelo atalho guardado em Hotkeys["utilo.menu"].</summary>
        public bool MenuHotkey { get; set; }
        /// <summary>Já recebeu o atalho padrão do menu rápido (Win + U): não volta se o usuário tirar.</summary>
        public bool MenuHotkeyPadrao { get; set; }
        /// <summary>Removidas com a DLL ainda carregada: a pasta é apagada na próxima vez que o Utilo abrir.</summary>
        public List<string> PendingRemoval { get; set; } = new();
        /// <summary>Menu lateral aberto (com os nomes) ou recolhido (só ícones).</summary>
        public bool NavExpanded { get; set; }
        /// <summary>Aparecer junto do aviso "Arquivo em Uso" do Windows.</summary>
        public bool AvisoArquivoEmUso { get; set; } = true;
        /// <summary>Procura sozinho, em segundo plano, e pergunta quando tem versão nova no GitHub.</summary>
        public bool AutoUpdate { get; set; } = true;
        /// <summary>"Instalar depois": a versão e quando (UTC). O aviso dela só volta um dia depois.</summary>
        public string VersaoAdiada { get; set; }
        public DateTime AdiadaEm { get; set; }
        /// <summary>Abre junto com o Windows (fica na setinha dos ícones ocultos).</summary>
        public bool StartWithWindows { get; set; } = true;
        /// <summary>Com o Windows, por uma tarefa de logon em vez da chave Run (veja Inicio.cs).</summary>
        public bool InicioRapido { get; set; } = true;
        /// <summary>Última versão que rodou: para avisar "Utilo atualizado".</summary>
        public string LastRunVersion { get; set; }
        /// <summary>Tema: "auto" (segue o Windows), "claro" ou "escuro".</summary>
        public string Theme { get; set; } = "auto";
        /// <summary>O tema próprio de cada extensão, pelo nome do assembly ("Utilo.Notas"). Quem não está aqui segue o <see cref="Theme"/>.</summary>
        public Dictionary<string, string> TemasDasJanelas { get; set; } = new();
        /// <summary>Tamanho da janela principal escolhido à mão (DIPs) e a versão desse formato (2: depois do tamanho novo padrão).</summary>
        public double HubW { get; set; }
        public double HubH { get; set; }
        public int HubSizeVer { get; set; }
        public static bool Existed => File.Exists(FilePath);

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo");
        public static string FilePath => Path.Combine(Folder, "config.json");

        public static Settings Load()
        {
            return global::Utilo.Addons.Disk.Load<Settings>(FilePath) ?? new Settings();
        }

        public void Save()
        {
            try
            {
                global::Utilo.Addons.Disk.WriteAtomic(FilePath, Texto());
            }
            catch (Exception ex) { Log.Write("config: " + ex.Message); }
        }

        /// <summary>O que vai para o arquivo (também serve para saber se algo mudou).</summary>
        public string Texto() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Uma extensão da Loja. A lista vem do catálogo (extensoes/catalogo.json): uma cópia vai dentro do Utilo
    /// e a mais nova é lida do GitHub, então extensões novas e versões novas aparecem sem atualizar o Utilo.
    /// </summary>
    public sealed class Addon
    {
        public string Id, Title, Summary, Details, Glyph, Assembly, Shortcut, Version, ColorHex, Url, Sha256, Release, Category;
        /// <summary>Ícone colorido em camadas (desenho, preenchimento), no padrão das extensões.</summary>
        public List<string[]> Icon;
        /// <summary>Tamanho do pacote em bytes (o build escreve no catálogo).</summary>
        public long Size;
        /// <summary>Aparece em Recomendados.</summary>
        public bool Featured;
        public Brush Color;
        /// <summary>Tem uma tela para abrir (clicar na linha em Meus Apps aciona a ferramenta).</summary>
        public bool Opens;
        /// <summary>Removida nesta sessão (a DLL ainda está carregada; a pasta some na próxima abertura).</summary>
        public bool Removed;
        /// <summary>Instalada, mas ainda não publicada (veio de um teste): não há de onde baixar outra, então não se oferece "Atualizar".</summary>
        public bool SoNoPc;

        public const string CatalogUrl = "https://raw.githubusercontent.com/KevinCaldini/utilo/main/extensoes/catalogo.json";
        public const string ExtReleaseBase = "https://github.com/KevinCaldini/utilo/releases/download/extensoes/";
        public const string LegacyBase = "https://github.com/KevinCaldini/utilo/releases/latest/download/";
        public const string VideoBase = "https://raw.githubusercontent.com/KevinCaldini/utilo/main/installer/videos/";

        public static List<Addon> All { get; private set; } = LoadEmbedded();
        public static event Action CatalogChanged;
        public static Addon Find(string id) => All.FirstOrDefault(a => a.Id == id);

        // ---------------- catálogo ----------------

        static List<Addon> LoadEmbedded()
        {
            try
            {
                using var s = typeof(Addon).Assembly.GetManifestResourceStream("catalogo.json");
                using var r = new StreamReader(s);
                return Parse(r.ReadToEnd());
            }
            catch (Exception ex) { Log.Write("catálogo embutido: " + ex.Message); return new List<Addon>(); }
        }

        /// <summary>O catálogo que veio junto com o instalador de teste ganha do embutido e do GitHub.</summary>
        static string LocalCatalog => Path.Combine(AppContext.BaseDirectory, "complementos", "catalogo.json");

        static List<Addon> Parse(string json)
        {
            var list = new List<Addon>();
            using var doc = JsonDocument.Parse(json);
            foreach (var e in doc.RootElement.GetProperty("extensoes").EnumerateArray())
            {
                string S(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var a = new Addon
                {
                    Id = S("id"), Assembly = S("assembly"), Version = S("versao") ?? "1.0.0",
                    Title = S("titulo"), Summary = S("resumo"), Details = S("detalhes") ?? S("resumo"),
                    Shortcut = S("atalho"), Glyph = S("glyph") ?? "M4,4 H16 V16 H4 Z", ColorHex = S("cor") ?? "#4CC2FF",
                    Url = S("url"), Sha256 = S("sha256"),
                    Opens = e.TryGetProperty("abre", out var o) && o.ValueKind == JsonValueKind.True,
                    Featured = e.TryGetProperty("destaque", out var f) && f.ValueKind == JsonValueKind.True,
                    Size = e.TryGetProperty("tamanho", out var z) && z.ValueKind == JsonValueKind.Number ? z.GetInt64() : 0,
                    Release = S("lancamento"), Category = S("categoria"),
                    Icon = e.TryGetProperty("icone", out var ic) && ic.ValueKind == JsonValueKind.Array
                        ? ic.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.Array && l.GetArrayLength() == 2)
                            .Select(l => new[] { l[0].GetString(), l[1].GetString() }).ToList()
                        : null,
                };
                if (string.IsNullOrEmpty(a.Id) || string.IsNullOrEmpty(a.Assembly)) continue;
                try { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(a.ColorHex); b.Freeze(); a.Color = b; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); a.Color = Brushes_.Accent; }
                list.Add(a);
            }
            return list;
        }

        /// <summary>Lê o catálogo mais novo (do instalador de teste ou do GitHub). Sem internet, fica o embutido e devolve false.</summary>
        public static async Task<bool> RefreshCatalogAsync()
        {
            string json = null;
            try { if (File.Exists(LocalCatalog)) json = File.ReadAllText(LocalCatalog); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (json == null)
            {
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo/" + App.VersionText);
                    using var resp = await http.GetAsync(CatalogUrl + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute);
                    if (resp.IsSuccessStatusCode) json = await resp.Content.ReadAsStringAsync();
                }
                catch (Exception ex) { Log.Write("catálogo: " + ex.Message); }
            }
            if (json == null) return false;
            try
            {
                var fresh = Parse(json);
                if (fresh.Count == 0) return false;
                // extensões que sumiram do catálogo mas estão instaladas continuam aparecendo
                foreach (var old in All) if (!fresh.Any(f => f.Id == old.Id) && old.OnDisk) { old.SoNoPc = true; fresh.Add(old); }
                foreach (var f in fresh) f.Removed = All.FirstOrDefault(o => o.Id == f.Id)?.Removed ?? false;
                All = fresh;
                CatalogChanged?.Invoke();
                return true;
            }
            catch (Exception ex) { Log.Write("catálogo inválido: " + ex.Message); return false; }
        }

        // ---------------- arquivos ----------------

        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Complementos");
        public string Dir => Path.Combine(Root, Id);
        string StagingDir => Dir + ".novo";
        public string DllPath => Path.Combine(Dir, Assembly);
        /// <summary>Tem tela para vestir: as que só acrescentam algo ao Windows (rolagem, colar) não têm tema a escolher.</summary>
        public bool TemJanela => Id is not ("scrollsuave" or "colar" or "colagem" or "ditado");
        public bool OnDisk => File.Exists(DllPath);
        public bool Installed => OnDisk && !Removed;
        /// <summary>Versão nova já baixada, esperando o Utilo reabrir para trocar.</summary>
        public bool Staged => Directory.Exists(StagingDir);

        string StampPath => Path.Combine(Dir, ".versao");
        string LocalZip => Path.Combine(AppContext.BaseDirectory, "complementos", "Utilo-" + Id + ".zip");
        string WantedStamp()
        {
            try
            {
                var f = new FileInfo(LocalZip);
                if (f.Exists) return $"local:{f.Length}:{f.LastWriteTimeUtc.Ticks}";
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return Version;
        }

        public string InstalledStamp { get { try { return File.Exists(StampPath) ? File.ReadAllText(StampPath).Trim() : ""; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return ""; } } }

        /// <summary>Versão para mostrar na tela.</summary>
        public string InstalledVersionText
        {
            get
            {
                var s = InstalledStamp;
                if (System.Version.TryParse(s, out _)) return s;
                return s.StartsWith("local:") ? Version + " (teste)" : Version;
            }
        }

        public bool UpdateAvailable
        {
            get
            {
                if (!Installed || Staged || SoNoPc) return false;
                var have = InstalledStamp;
                var want = WantedStamp();
                if (have == want) return false;
                if (want.StartsWith("local:") || !System.Version.TryParse(have, out var h)) return true; // teste ou formato antigo ("v1.1.0")
                return System.Version.TryParse(want, out var w) && w > h;
            }
        }

        /// <summary>O Utilo ainda está trocando as cópias que vieram no instalador (logo ao abrir).</summary>
        public static bool Settling = true;

        /// <summary>Mostrar "Atualizar"? Não enquanto o Utilo troca sozinho as cópias do instalador ao abrir (era o botão que piscava).</summary>
        public bool ShowUpdate => UpdateAvailable && !(Settling && (LocalUpdate || InstalledStamp.StartsWith("v")));

        /// <summary>O instalador de teste trouxe uma cópia diferente da instalada.</summary>
        public bool LocalUpdate => Installed && File.Exists(LocalZip) && UpdateAvailable;

        /// <summary>Imagem de capa (um quadro do vídeo), do instalador ou do GitHub.</summary>
        public string PosterSource
        {
            get
            {
                var f = Path.Combine(AppContext.BaseDirectory, "videos", Id + ".jpg");
                return File.Exists(f) ? f : VideoBase + Id + ".jpg";
            }
        }

        /// <summary>"7 MB", "340 KB"... vazio quando o catálogo não diz.</summary>
        public string SizeText
        {
            get
            {
                if (Size <= 0) return "";
                if (Size < 1024 * 1024) return Math.Max(1, (int)Math.Round(Size / 1024.0)) + " KB";
                double mb = Size / (1024.0 * 1024.0);
                return (mb < 10 ? mb.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) : Math.Round(mb).ToString()) + " MB";
            }
        }

        public string VideoSource
        {
            get
            {
                var f = Path.Combine(AppContext.BaseDirectory, "videos", Id + ".mp4");
                return File.Exists(f) ? f : VideoBase + Id + ".mp4";
            }
        }

        static readonly System.Threading.SemaphoreSlim _umaPorVez = new(1, 1);

        /// <summary>
        /// Troca pela versão nova, uma extensão por vez: a procura de hora em hora e os botões podem pedir a mesma juntos,
        /// e dois downloads gravando na mesma pasta estragariam o pacote. Quem chega depois encontra pronto.
        /// </summary>
        public async Task<string> UpdateAsync(bool staged)
        {
            await _umaPorVez.WaitAsync();
            try { return UpdateAvailable ? await InstallAsync(staged) : null; }
            finally { _umaPorVez.Release(); }
        }

        /// <summary>
        /// Baixa e instala. Primeiro a cópia do instalador de teste; senão o GitHub (versão da extensão e, se não achar,
        /// o arquivo do último lançamento). staged: a DLL está em uso, então fica em uma pasta ao lado até o Utilo reabrir.
        /// Venha de onde vier, o pacote só é aberto se o SHA-256 for o do catálogo; sem hash no catálogo, não instala.
        /// </summary>
        public async Task<string> InstallAsync(bool staged = false)
        {
            if (Integridade.Normalizar(Sha256) == null)
            {
                Log.Write("instalar " + Id + ": o catálogo não traz o SHA-256 da versão " + Version);
                return "Não dá para conferir esta extensão (falta o código SHA-256 dela no catálogo), então ela não foi instalada.";
            }
            var tmp = Path.Combine(Path.GetTempPath(), "utilo-" + Id + "-" + Guid.NewGuid().ToString("N") + ".zip");
            FileStream pacote = null; // aberto e travado desde a conferência até o fim da extração
            try
            {
                bool mismatch = false;
                if (File.Exists(LocalZip))
                {
                    pacote = await Task.Run(() => Integridade.AbrirConferido(LocalZip, Sha256));
                    if (pacote == null) { mismatch = true; Log.Write("pacote " + LocalZip + ": arquivo diferente do esperado"); }
                }
                else
                {
                    var urls = new List<string>();
                    if (!string.IsNullOrEmpty(Url)) urls.Add(Url);
                    urls.Add(ExtReleaseBase + $"Utilo-{Id}-{Version}.zip");
                    urls.Add(LegacyBase + $"Utilo-{Id}.zip");
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo/" + App.VersionText);
                    foreach (var u in urls)
                    {
                        try
                        {
                            using var resp = await http.GetAsync(u);
                            if (!resp.IsSuccessStatusCode) { Log.Write($"download {u}: HTTP {(int)resp.StatusCode}"); continue; }
                            await using (var fs = File.Create(tmp)) await resp.Content.CopyToAsync(fs);
                            pacote = await Task.Run(() => Integridade.AbrirConferido(tmp, Sha256));
                            if (pacote != null) break;
                            mismatch = true;
                            Log.Write("download " + u + ": arquivo diferente do esperado");
                        }
                        catch (Exception ex) { Log.Write("download " + u + ": " + ex.Message); }
                    }
                }
                if (pacote == null)
                    return mismatch ? "O arquivo não é igual ao publicado no catálogo, então não foi instalado. Procure atualizações e tente de novo."
                                    : "Não consegui baixar. Verifique a internet e tente de novo.";

                var target = staged ? StagingDir : Dir;
                var stamp = WantedStamp();
                await Task.Run(() =>
                {
                    if (Directory.Exists(target)) { try { Directory.Delete(target, true); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                    Directory.CreateDirectory(target);
                    ZipFile.ExtractToDirectory(pacote, target, true);
                    Integridade.GravarLista(target);
                    File.WriteAllText(Path.Combine(target, ".versao"), stamp);
                });
                if (!File.Exists(Path.Combine(target, Assembly))) return "O download veio incompleto. Tente de novo.";
                Removed = false;
                return null;
            }
            catch (Exception ex)
            {
                Log.Write("instalar " + Id + ": " + ex);
                return "Não consegui instalar: " + ex.Message;
            }
            finally { pacote?.Dispose(); try { File.Delete(tmp); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
        }

        /// <summary>
        /// A extensão Camadas trocava a pasta da Área de Trabalho. Ela saiu do Utilo: se a Área de Trabalho
        /// ficou apontando para uma camada (o Utilo fechou no meio), volta para a original. Os arquivos das
        /// camadas continuam em %USERPROFILE%\Camadas, nada é apagado.
        /// </summary>
        static void RestoreDesktopFromLayers()
        {
            try
            {
                var store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "Camadas", "camadas.json");
                if (!File.Exists(store)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(store));
                if (!doc.RootElement.TryGetProperty("OriginalDesktop", out var o) || o.ValueKind != JsonValueKind.String) return;
                var main = o.GetString();
                var cur = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var layers = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Camadas") + Path.DirectorySeparatorChar;
                if (string.IsNullOrEmpty(main) || !Directory.Exists(main) || !cur.StartsWith(layers, StringComparison.OrdinalIgnoreCase)) return;
                var id = new Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
                int hr = SHSetKnownFolderPath(ref id, 0, IntPtr.Zero, main);
                Log.Write("camadas: área de trabalho devolvida para " + main + " (" + hr + ")");
            }
            catch (Exception ex) { Log.Write("camadas: " + ex.Message); }
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SHSetKnownFolderPath(ref Guid id, uint flags, IntPtr token, string path);

        /// <summary>
        /// As "Pastas na barra de tarefas" saíram do Utilo: os botões de janela que elas tiraram da barra voltam (a lista
        /// ficou gravada) e as configurações delas são apagadas.
        /// </summary>
        static void RestoreTaskbarFromFolders()
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "PastasBarra");
                if (!Directory.Exists(dir)) return;
                var hidden = Path.Combine(dir, "escondidas.json");
                if (File.Exists(hidden))
                {
                    var list = JsonSerializer.Deserialize<List<long>>(File.ReadAllText(hidden)) ?? new();
                    var tb = (ITaskbarList)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090")));
                    tb.HrInit();
                    foreach (var h in list) if (IsWindow(new IntPtr(h))) tb.AddTab(new IntPtr(h));
                    Log.Write($"pastas na barra: {list.Count} botões devolvidos à barra");
                }
                // a parte que ficou presa no Explorer só sai quando ele reiniciar: o que não der para apagar fica
                try { Directory.Delete(dir, true); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            catch (Exception ex) { Log.Write("pastas na barra: " + ex.Message); }
        }

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        /// <summary>
        /// A parte das "Pastas na barra" que entrou no Explorer só sai quando ele reinicia. Se ela ainda estiver lá,
        /// pede espaço zero (a margem extra no ícone da barra some) e esquece o Utilo antigo.
        /// </summary>
        static void ResetFoldersTap()
        {
            IntPtr map = IntPtr.Zero, view = IntPtr.Zero, ev = IntPtr.Zero;
            try
            {
                map = OpenFileMapping(0xF001F, false, @"Local\UtiloPastasBarra4");
                if (map == IntPtr.Zero) return;
                view = MapViewOfFile(map, 0xF001F, 0, 0, (UIntPtr)20);
                if (view == IntPtr.Zero) return;
                System.Runtime.InteropServices.Marshal.WriteInt32(view, 4, 0);  // espaço pedido
                System.Runtime.InteropServices.Marshal.WriteInt32(view, 8, 0);  // sem animação
                System.Runtime.InteropServices.Marshal.WriteInt32(view, 12, 0); // nenhum Utilo
                ev = OpenEvent(0x0002 /*EVENT_MODIFY_STATE*/, false, @"Local\UtiloPastasBarraWant4");
                if (ev != IntPtr.Zero) SetEvent(ev);
                int tap = System.Runtime.InteropServices.Marshal.ReadInt32(view, 20);
                Log.Write($"pastas na barra: a parte que ficou no Explorer ({tap}) devolveu o espaço da barra");
                // a margem pode ter ficado presa num ícone que ela já não acompanha: o Explorer reinicia uma vez e ela sai de vez
                var mark = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "explorer-reiniciado.txt");
                string done = File.Exists(mark) ? File.ReadAllText(mark).Trim() : "";
                if (tap > 0 && done != tap.ToString())
                {
                    File.WriteAllText(mark, tap.ToString());
                    System.Threading.Tasks.Task.Run(() => RestartExplorer(tap));
                }
            }
            catch (Exception ex) { Log.Write("pastas na barra (Explorer): " + ex.Message); }
            finally
            {
                if (view != IntPtr.Zero) UnmapViewOfFile(view);
                if (map != IntPtr.Zero) CloseHandle(map);
                if (ev != IntPtr.Zero) CloseHandle(ev);
            }
        }

        static void RestartExplorer(int pid)
        {
            try
            {
                System.Threading.Thread.Sleep(4000);
                using var p = System.Diagnostics.Process.GetProcessById(pid);
                if (!string.Equals(p.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase)) return;
                p.Kill();
                p.WaitForExit(5000);
                // o Windows costuma abrir o Explorer sozinho; se não abrir, abre aqui
                System.Threading.Thread.Sleep(2500);
                if (System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true });
                Log.Write("pastas na barra: Explorer reiniciado para tirar a parte que tinha ficado nele");
            }
            catch (Exception ex) { Log.Write("pastas na barra (reiniciar Explorer): " + ex.Message); }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr OpenFileMapping(uint access, bool inherit, string name);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint hi, uint lo, UIntPtr bytes);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr view);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr OpenEvent(uint access, bool inherit, string name);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static readonly string[] Retired = { "print", "camadas", "pastasbarra" };

        /// <summary>
        /// Antes de carregar qualquer DLL: troca as versões baixadas e apaga as removidas. O disco fica fora da linha da
        /// interface; as configurações só são mexidas nela.
        /// </summary>
        public static async Task Housekeeping(Settings st)
        {
            try
            {
                if (!Directory.Exists(Root)) return;
                foreach (var id in Retired) { st.Pinned.Remove(id); st.Hotkeys.Remove(id); st.Paused.Remove(id); }
                var apagar = st.PendingRemoval.Union(Retired).ToList();
                foreach (var id in await Task.Run(() => Arrumar(apagar))) st.PendingRemoval.Remove(id);
            }
            catch (Exception ex) { Log.Write("arrumar extensões: " + ex.Message); }
        }

        /// <summary>Devolve as que não têm mais nada no disco.</summary>
        static List<string> Arrumar(List<string> apagar)
        {
            // extensões que saíram do Utilo de vez (o Windows já faz o mesmo): somem do PC na próxima abertura
            RestoreDesktopFromLayers();
            RestoreTaskbarFromFolders();
            ResetFoldersTap();
            var foram = new List<string>();
            foreach (var id in apagar)
            {
                try { var d = Path.Combine(Root, id); if (Directory.Exists(d)) Directory.Delete(d, true); foram.Add(id); }
                catch (Exception ex) { Log.Write("remover " + id + ": " + ex.Message); }
            }
            foreach (var staged in Directory.GetDirectories(Root, "*.novo"))
            {
                var dir = staged.Substring(0, staged.Length - 5);
                // o Utilo anterior pode estar terminando de fechar: tenta algumas vezes
                for (int i = 0; i < 6; i++)
                {
                    try
                    {
                        if (Directory.Exists(dir)) Directory.Delete(dir, true);
                        Directory.Move(staged, dir);
                        Log.Write("extensão atualizada: " + Path.GetFileName(dir));
                        break;
                    }
                    catch (Exception ex) { if (i == 5) Log.Write("trocar " + dir + ": " + ex.Message); else System.Threading.Thread.Sleep(400); }
                }
            }
            return foram;
        }

        /// <summary>Até a 1.1 havia um botão de ligar/desligar por complemento: o que estava desligado vira pausado.</summary>
        public static void Migrate(Settings st)
        {
            if (st.Enabled == null) return;
            foreach (var a in All)
                if (a.OnDisk && !st.Enabled.Contains(a.Id) && !st.Paused.Contains(a.Id)) st.Paused.Add(a.Id);
            st.Enabled = null;
        }
    }

    /// <summary>Carrega as DLLs das extensões dentro do Utilo e chama o que cada uma oferece.</summary>
    public sealed class AddonHost
    {
        readonly Dictionary<string, Type> _running = new();
        readonly Dictionary<string, Type> _loaded = new();

        public bool IsLoaded(string id) => _loaded.ContainsKey(id);
        public bool IsRunning(string id) => _running.ContainsKey(id);

        public const string BlockedElevated = "O Utilo está aberto como administrador. Por segurança, as extensões só rodam sem essa permissão: saia do Utilo e abra de novo normalmente.";
        public const string BlockedChanged = "Os arquivos foram alterados ou estão corrompidos. Remova a extensão e instale de novo.";
        readonly Dictionary<string, string> _blocked = new();

        /// <summary>Por que o Utilo se recusou a carregar a extensão (null: não recusou).</summary>
        public string Blocked(Addon a) => _blocked.TryGetValue(a.Id, out var why) ? why : null;

        /// <summary>
        /// Como administrador, nada de DLL de pasta onde o usuário grava: qualquer programa sem permissão poderia trocá-la
        /// e ganhar a do Utilo. Fora isso, só recusa a DLL que mudou desde a instalação.
        /// </summary>
        bool Allowed(Addon a, Func<bool?> confere = null)
        {
            string why = null;
            if (App.IsElevated && !Integridade.PastaProtegida(a.DllPath)) why = BlockedElevated;
            else
            {
                var same = confere != null ? confere() : Integridade.ListaConfere(a.Dir, a.Assembly);
                if (same == false) why = BlockedChanged;
                else if (same == null) Log.Write("extensão " + a.Id + ": instalada antes de existir a lista de hashes, carregada sem conferir");
            }
            if (why == null) { _blocked.Remove(a.Id); return true; }
            if (Blocked(a) != why) Log.Write("extensão " + a.Id + " não carregada (" + a.DllPath + "): " + why);
            _blocked[a.Id] = why;
            return false;
        }

        /// <summary>Só a tela, sem nada rodando por trás: a DLL entra na memória quando a pessoa abre (veja <see cref="Running"/>).</summary>
        static readonly HashSet<string> Dormentes = new() { "faixas", "docs", "pdf", "fotos", "synth", "teletexto", "pip", "contagotas" };
        /// <summary>As do teclado, as primeiras a fazer falta: não dependem da barra de tarefas.</summary>
        static readonly string[] DoTeclado = { "colagem", "colar", "historico", "copia", "espiar", "atalhos" };

        bool _subindo;

        static bool Quer(Addon a, Settings st) => a.Installed && !st.Paused.Contains(a.Id);

        public void Apply(Settings st)
        {
            foreach (var a in Addon.All)
            {
                if (!Quer(a, st)) Stop(a);
                // enquanto o Utilo sobe, quem liga é o SubirAsync, uma por vez
                else if (!_subindo && !_running.ContainsKey(a.Id) && (!Dormentes.Contains(a.Id) || _loaded.ContainsKey(a.Id))) Start(a);
            }
        }

        /// <summary>
        /// Ao abrir o Utilo: uma extensão por vez, devolvendo a interface entre uma e outra, com a conferência das DLLs em
        /// segundo plano. Primeiro as do teclado; as outras esperam a barra de tarefas existir. Quem for pedida antes da vez
        /// (atalho, menu rápido, ícone fixado) entra na hora por <see cref="Running"/>.
        /// </summary>
        public async Task SubirAsync(Settings st)
        {
            _subindo = true;
            try
            {
                var todas = Addon.All.Where(a => !Dormentes.Contains(a.Id))
                    .Select(a => a.Id).OrderBy(id => { int i = Array.IndexOf(DoTeclado, id); return i < 0 ? DoTeclado.Length : i; }).ToList();
                bool barra = false;
                foreach (var id in todas)
                {
                    if (Addon.Find(id) is not { } a || !Quer(a, st) || _running.ContainsKey(a.Id)) continue;
                    if (!barra && !DoTeclado.Contains(a.Id)) { await BarraDeTarefas(); barra = true; }
                    bool? confere = null;
                    if (!_loaded.ContainsKey(a.Id))
                        try { confere = await Task.Run(() => Integridade.ListaConfere(a.Dir, a.Assembly)); }
                        catch (Exception ex) { Log.Write("conferir " + a.Id + ": " + ex.Message); continue; }
                    if (!Quer(a, st) || _running.ContainsKey(a.Id)) continue; // mudou enquanto conferia
                    Start(a, () => confere);
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                }
            }
            finally { _subindo = false; }
        }

        /// <summary>No logon o Utilo pode chegar antes do Explorer.</summary>
        static async Task BarraDeTarefas()
        {
            for (int i = 0; i < 200 && FindWindow("Shell_TrayWnd", null) == IntPtr.Zero; i++) await Task.Delay(100);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);

        void Start(Addon a, Func<bool?> confere = null)
        {
            try
            {
                if (!_loaded.TryGetValue(a.Id, out var t))
                {
                    if (!Allowed(a, confere)) return;
                    var asm = System.Reflection.Assembly.LoadFrom(a.DllPath);
                    t = asm.GetTypes().FirstOrDefault(x => x.Name == "Entry" && x.GetMethod("Start") != null);
                    if (t == null) { Log.Write("extensão sem Entry: " + a.Id); return; }
                    _loaded[a.Id] = t;
                }
                if (Call(t, "Start", a)) _running[a.Id] = t;
            }
            catch (Exception ex) { Log.Write("carregar " + a.Id + ": " + ex); }
        }

        static bool Call(Type t, string method, Addon a)
        {
            try
            {
                var m = t.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
                var ps = m.GetParameters();
                m.Invoke(null, ps.Length == 1 ? new object[] { a.Dir } : null);
                return true;
            }
            catch (Exception ex) { Log.Write(method + " " + a.Id + ": " + ex); return false; }
        }

        Type Running(Addon a)
        {
            if (_running.TryGetValue(a.Id, out var t)) return t;
            if (a.Installed) Start(a);
            return _running.TryGetValue(a.Id, out t) ? t : null;
        }

        /// <summary>Tem uma tela própria para abrir (a linha em Meus Apps aciona).</summary>
        public bool CanLaunch(Addon a)
        {
            if (!_loaded.TryGetValue(a.Id, out var t)) return a.Opens;
            return t.GetMethod("Launch", BindingFlags.Public | BindingFlags.Static) != null || t.GetMethod("Open", BindingFlags.Public | BindingFlags.Static) != null;
        }

        /// <summary>
        /// As configurações da extensão para ir dentro da tela dela no Utilo (método estático "Embed" que devolve
        /// um elemento). Extensões sem ele abrem as opções na tela própria.
        /// </summary>
        public System.Windows.FrameworkElement Embed(Addon a)
        {
            var t = Running(a);
            var m = t?.GetMethod("Embed", BindingFlags.Public | BindingFlags.Static);
            if (m == null) return null;
            try { return m.Invoke(null, null) as System.Windows.FrameworkElement; }
            catch (Exception ex) { Log.Write("embutir " + a.Id + ": " + ex); return null; }
        }

        /// <summary>Cuida do próprio atalho (método estático "Atalho", que recebe se a tecla ainda está apertada) e mostra a caixa dele entre as opções.</summary>
        public bool AtalhoProprio(Addon a) =>
            _loaded.TryGetValue(a.Id, out var t) && t.GetMethod("Atalho", new[] { typeof(Func<bool>) }) != null;

        /// <summary>Tem tela de opções própria.</summary>
        public bool HasOwnSettings(Addon a) =>
            _loaded.TryGetValue(a.Id, out var t) && t.GetMethod("Options", BindingFlags.Public | BindingFlags.Static) != null;

        /// <summary>Abre a tela de opções da extensão (sobe da barra de tarefas).</summary>
        public bool OpenOptions(Addon a)
        {
            var t = Running(a);
            var m = t?.GetMethod("Options", BindingFlags.Public | BindingFlags.Static);
            if (m == null) return false;
            try { m.Invoke(null, null); return true; }
            catch (Exception ex) { Log.Write("opções " + a.Id + ": " + ex); return false; }
        }

        /// <summary>Aciona a ferramenta: o painel dela sobe da barra de tarefas, como os do Windows.</summary>
        public bool Launch(Addon a, Func<bool> apertada = null)
        {
            var t = Running(a);
            if (t == null) { Log.Write("acionar " + a.Id + ": não está rodando"); return false; }
            try
            {
                if (apertada != null && AtalhoProprio(a)) { t.GetMethod("Atalho").Invoke(null, new object[] { apertada }); return true; }
                var m = t.GetMethod("Launch", BindingFlags.Public | BindingFlags.Static);
                if (m != null) { m.Invoke(null, null); return true; }
                // extensão antiga, sem Launch: abre a tela dela no canto do relógio
                var r = FlyoutRect();
                return Open(a, r.X, r.Y, r.Width, r.Height);
            }
            catch (Exception ex) { Log.Write("acionar " + a.Id + ": " + ex); return false; }
        }

        /// <summary>Abre a tela própria da extensão no lugar pedido (pixels da tela).</summary>
        public bool Open(Addon a, int x, int y, int w, int h, Action back = null)
        {
            var t = Running(a);
            if (t == null) return false;
            try
            {
                var m = t.GetMethod("Open", BindingFlags.Public | BindingFlags.Static);
                if (m == null) return false;
                m.Invoke(null, new object[] { x, y, w, h, back });
                return true;
            }
            catch (Exception ex) { Log.Write("abrir " + a.Id + ": " + ex); return false; }
        }

        /// <summary>Lugar do painel flutuante: canto do relógio, 460 de largura, acima da barra de tarefas.</summary>
        public static System.Drawing.Rectangle FlyoutRect()
        {
            Native.GetCursorPos(out var p);
            var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y));
            var wa = scr.WorkingArea;
            double sc = Native.GetMonitorScale(new Native.POINT { X = wa.Right - 10, Y = wa.Bottom - 10 });
            int gap = (int)Math.Round(12 * sc);
            int w = (int)Math.Round(460 * sc);
            int h = (int)Math.Min(Math.Round(640 * sc), wa.Height - 2 * gap);
            return new System.Drawing.Rectangle(wa.Right - gap - w, wa.Bottom - gap - h, w, h);
        }

        /// <summary>Desliga porque a pessoa pausou ou removeu a extensão (ela desfaz o que deixou no Windows).</summary>
        public void Stop(Addon a)
        {
            if (!_running.TryGetValue(a.Id, out var t)) return;
            AppDomain.CurrentDomain.SetData(Utilo.Addons.Desligamento.Chave, "pessoa");
            try { Call(t, "Stop", a); }
            finally { AppDomain.CurrentDomain.SetData(Utilo.Addons.Desligamento.Chave, null); }
            _running.Remove(a.Id);
        }

        /// <summary>O Utilo está fechando: as extensões continuam ligadas e mantêm a integração com o Windows.</summary>
        public void StopAll()
        {
            AppDomain.CurrentDomain.SetData(Utilo.Addons.Desligamento.Chave, "fechando");
            foreach (var a in Addon.All)
                if (_running.TryGetValue(a.Id, out var t)) Call(t, "Stop", a);
            _running.Clear();
        }
    }

    /// <summary>Atalhos de teclado globais que acionam extensões (RegisterHotKey).</summary>
    public sealed class Hotkeys : IDisposable
    {
        readonly System.Windows.Interop.HwndSource _src;
        readonly Dictionary<int, string> _ids = new();
        int _next = 0x5100;
        public event Action<string> Pressed;

        public Hotkeys()
        {
            var p = new System.Windows.Interop.HwndSourceParameters("UtiloHotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 };
            _src = new System.Windows.Interop.HwndSource(p);
            _src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x0312 && _ids.TryGetValue(w.ToInt32(), out var id)) { handled = true; Pressed?.Invoke(id); }
                return IntPtr.Zero;
            });
        }

        /// <summary>Registra de novo todos os atalhos. Devolve os que o Windows recusou (já usados por outro programa).</summary>
        public List<string> Apply(Dictionary<string, string> map)
        {
            foreach (var k in _ids.Keys) UnregisterHotKey(_src.Handle, k);
            _ids.Clear();
            Utilo.Addons.Teclado.RemoverDe(_src.Handle);
            var failed = new List<string>();
            foreach (var kv in map)
            {
                if (!TryParse(kv.Value, out int mods, out int vk)) continue;
                if (Utilo.Addons.Teclado.Proibido(mods, vk) != null) { failed.Add(kv.Key); continue; }
                int id = _next++;
                // com a tecla Windows (Win + U...): o Windows é dono da combinação; vai pelo gancho de teclado, que a
                // pega antes dele. As outras: RegisterHotKey, que não custa nada.
                if ((mods & Utilo.Addons.Teclado.Win) != 0) { Utilo.Addons.Teclado.Definir(id, mods, vk, _src.Handle); _ids[id] = kv.Key; }
                else if (RegisterHotKey(_src.Handle, id, mods | 0x4000 /*NOREPEAT*/, vk)) _ids[id] = kv.Key;
                else failed.Add(kv.Key);
            }
            return failed;
        }

        public static bool TryParse(string s, out int mods, out int vk)
        {
            mods = vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            var p = s.Split(':');
            return p.Length == 2 && int.TryParse(p[0], out mods) && int.TryParse(p[1], out vk) && vk != 0;
        }

        public static string Text(string s)
        {
            if (!TryParse(s, out int mods, out int vk)) return null;
            return Utilo.Addons.Teclado.Texto(mods, vk);
        }

        public void Dispose()
        {
            foreach (var k in _ids.Keys) UnregisterHotKey(_src.Handle, k);
            Utilo.Addons.Teclado.RemoverDe(_src.Handle);
            _src.Dispose();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    }

    /// <summary>Registro do Utilo: o mesmo arquivo diário (logs\\utilo-AAAAMMDD.log), gravado em segundo plano.</summary>
    public static class Log
    {
        public static void Write(string msg) => Utilo.Addons.RegistroDisco.Escrever("utilo:" + Environment.ProcessId, msg);
        /// <summary>Entra no registro mesmo com o limite por minuto estourado.</summary>
        public static void Fatal(string msg) => Utilo.Addons.RegistroDisco.Escrever("utilo:" + Environment.ProcessId, msg, true);
    }
}
