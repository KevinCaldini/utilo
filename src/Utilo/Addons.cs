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
        public List<string> Enabled { get; set; } = new();

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo");
        public static string FilePath => Path.Combine(Folder, "config.json");

        public static Settings Load()
        {
            try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
            catch { }
            return new Settings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex) { Log.Write("config: " + ex.Message); }
        }
    }

    /// <summary>Um complemento opcional. Só é baixado na primeira vez que a pessoa ativa.</summary>
    public sealed class Addon
    {
        public string Id, Title, Description, Glyph, Assembly;
        public Brush Color;

        public static readonly Addon[] All =
        {
            new Addon
            {
                Id = "espiar", Assembly = "Utilo.Espiar.dll",
                Title = "Espiar com a barra de espaço",
                Description = "Selecione um arquivo no Explorador e aperte Espaço para ver uma prévia. Espaço de novo fecha.",
                Glyph = "M1.5,10 C3.6,5.9 6.6,4 10,4 C13.4,4 16.4,5.9 18.5,10 C16.4,14.1 13.4,16 10,16 C6.6,16 3.6,14.1 1.5,10 Z M12.6,10 A2.6,2.6 0 1 1 7.4,10 A2.6,2.6 0 1 1 12.6,10 Z",
                Color = Brushes_.Accent
            },
            new Addon
            {
                Id = "colar", Assembly = "Utilo.Colar.dll",
                Title = "Colar print como arquivo",
                Description = "Com uma imagem copiada, Ctrl+V numa pasta do Explorador cria um arquivo .png ali.",
                Glyph = "M6,3.5 H4.5 C3.7,3.5 3,4.2 3,5 V16.5 C3,17.3 3.7,18 4.5,18 H15.5 C16.3,18 17,17.3 17,16.5 V5 C17,4.2 16.3,3.5 15.5,3.5 H14 M7,2 H13 V5 H7 Z M6,15 L8.8,11.5 L10.8,13.6 L12.3,12 L14,15 Z",
                Color = Brushes_.Green
            },
            new Addon
            {
                Id = "copia", Assembly = "Utilo.Copia.dll",
                Title = "Cópia confiável",
                Description = "Copie arquivos e aperte Ctrl+Shift+V numa pasta do Explorador. Dá para pausar e continuar, os erros não param a cópia e no fim tudo é conferido.",
                Glyph = "M7,2.5 H14.5 L17.5,5.5 V14 H7 Z M4.5,6 V17.5 H13 M10,9.5 L11.6,11.1 L14.6,8.1",
                Color = Brushes_.Yellow
            },
            new Addon
            {
                Id = "microfone", Assembly = "Utilo.Microfone.dll",
                Title = "Microfone na bandeja",
                Description = "Ícone de microfone ao lado do relógio com volume, botão de mudo e a lista de entradas para trocar com um clique.",
                Glyph = "M10,2 C8.6,2 7.5,3.1 7.5,4.5 V9.5 C7.5,10.9 8.6,12 10,12 C11.4,12 12.5,10.9 12.5,9.5 V4.5 C12.5,3.1 11.4,2 10,2 Z M4.5,9 C4.5,12.1 7,14.5 10,14.5 C13,14.5 15.5,12.1 15.5,9 M10,14.5 V18",
                Color = Brushes_.Purple
            }
        };

        public const string ReleaseBase = "https://github.com/KevinCaldini/utilo/releases/latest/download/";

        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Complementos");
        public string Dir => System.IO.Path.Combine(Root, Id);
        public string DllPath => System.IO.Path.Combine(Dir, Assembly);
        public string ZipName => "Utilo-" + Id + ".zip";
        public bool Installed => File.Exists(DllPath);

        /// <summary>Baixa e instala o complemento. Primeiro tenta o GitHub; se o instalador trouxe uma cópia (versões de teste), usa ela.</summary>
        public async Task<string> InstallAsync()
        {
            var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "utilo-" + Id + "-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                bool ok = false;
                var local = System.IO.Path.Combine(AppContext.BaseDirectory, "complementos", ZipName);
                if (File.Exists(local)) { File.Copy(local, tmp, true); ok = true; }
                else
                {
                    try
                    {
                        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("Utilo/" + App.VersionText);
                        using var resp = await http.GetAsync(ReleaseBase + ZipName);
                        if (resp.IsSuccessStatusCode)
                        {
                            await using var fs = File.Create(tmp);
                            await resp.Content.CopyToAsync(fs);
                            ok = true;
                        }
                        else Log.Write($"download {ZipName}: HTTP {(int)resp.StatusCode}");
                    }
                    catch (Exception ex) { Log.Write("download " + ZipName + ": " + ex.Message); }
                }
                if (!ok) return "Não consegui baixar. Verifique a internet e tente de novo.";

                await Task.Run(() =>
                {
                    if (Directory.Exists(Dir)) { try { Directory.Delete(Dir, true); } catch { } }
                    Directory.CreateDirectory(Dir);
                    ZipFile.ExtractToDirectory(tmp, Dir, true);
                });
                return Installed ? null : "O download veio incompleto. Tente de novo.";
            }
            catch (Exception ex)
            {
                Log.Write("instalar " + Id + ": " + ex);
                return "Não consegui instalar: " + ex.Message;
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
    }

    /// <summary>Processo em segundo plano (Utilo.exe --agent) que roda os complementos ativados.</summary>
    public static class Agent
    {
        public const string MutexName = "Local\\Utilo.Agent.5C1E";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsRunning()
        {
            try { using var m = Mutex.OpenExisting(MutexName); return true; } catch { return false; }
        }

        /// <summary>Depois de mudar as configurações: liga/desliga o início com o Windows e abre o agente se precisar.</summary>
        public static void Sync(Settings st)
        {
            bool any = st.Enabled.Any(id => Addon.All.Any(a => a.Id == id));
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                if (any) k.SetValue("Utilo", $"\"{Environment.ProcessPath}\" --agent");
                else k.DeleteValue("Utilo", false);
            }
            catch (Exception ex) { Log.Write("run key: " + ex.Message); }
            // o agente percebe sozinho a mudança no config.json; só precisa abrir se não estiver rodando
            if (any && !IsRunning())
            {
                try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--agent") { UseShellExecute = false }); }
                catch (Exception ex) { Log.Write("agente: " + ex.Message); }
            }
        }
    }

    /// <summary>Carrega e descarrega as DLLs dos complementos dentro do agente.</summary>
    public sealed class AddonHost
    {
        readonly Dictionary<string, Type> _running = new();

        public bool Apply(Settings st)
        {
            foreach (var a in Addon.All)
            {
                bool want = st.Enabled.Contains(a.Id) && a.Installed;
                if (want && !_running.ContainsKey(a.Id)) Start(a);
                else if (!want && _running.TryGetValue(a.Id, out var t)) { Call(t, "Stop", a); _running.Remove(a.Id); }
            }
            return _running.Count > 0;
        }

        void Start(Addon a)
        {
            try
            {
                var asm = Assembly.LoadFrom(a.DllPath);
                var t = asm.GetTypes().FirstOrDefault(x => x.Name == "Entry" && x.GetMethod("Start") != null);
                if (t == null) { Log.Write("complemento sem Entry: " + a.Id); return; }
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

        public void StopAll()
        {
            foreach (var a in Addon.All)
                if (_running.TryGetValue(a.Id, out var t)) Call(t, "Stop", a);
            _running.Clear();
        }
    }

    public static class Log
    {
        static readonly object _lock = new();
        public static void Write(string msg)
        {
            try
            {
                lock (_lock)
                {
                    var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo");
                    Directory.CreateDirectory(dir);
                    var f = Path.Combine(dir, "utilo.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
                    File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{Environment.ProcessId}] {msg}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }
}
