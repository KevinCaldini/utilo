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
        /// <summary>Aparecer junto do aviso "Arquivo em Uso" do Windows.</summary>
        public bool AvisoArquivoEmUso { get; set; } = true;
        /// <summary>Procura, baixa e avisa sozinho quando tem versão nova no GitHub.</summary>
        public bool AutoUpdate { get; set; } = true;
        /// <summary>Abre junto com o Windows (fica na setinha dos ícones ocultos).</summary>
        public bool StartWithWindows { get; set; } = true;
        /// <summary>Última versão que rodou: para avisar "Utilo atualizado".</summary>
        public string LastRunVersion { get; set; }
        public static bool Existed => File.Exists(FilePath);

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
        /// <summary>Tem tela própria: clicar no card abre ela no lugar do painel do Utilo.</summary>
        public bool Opens;

        public static readonly Addon[] All =
        {
            new Addon
            {
                Id = "historico", Assembly = "Utilo.Historico.dll", Opens = true,
                Title = "Histórico da área de transferência",
                Description = "Tudo o que você copia fica guardado, mesmo depois de desligar o PC. Windows + V abre com pesquisa e filtros.",
                Glyph = "M6,3.5 H4.5 C3.7,3.5 3,4.2 3,5 V16.5 C3,17.3 3.7,18 4.5,18 H15.5 C16.3,18 17,17.3 17,16.5 V5 C17,4.2 16.3,3.5 15.5,3.5 H14 M7,2 H13 V5 H7 Z M6.5,9 H13.5 M6.5,12 H13.5 M6.5,15 H10.5",
                Color = Brushes_.Teal
            },
            new Addon
            {
                Id = "historicopc", Assembly = "Utilo.HistoricoPC.dll", Opens = true,
                Title = "Histórico do PC",
                Description = "Windows + H com o que foi criado, baixado, renomeado, movido ou apagado no PC.",
                Glyph = "M3.2,10 A6.8,6.8 0 1 0 5.2,5.2 M2.6,2.8 V6.2 H6 M10,6.2 V10 L12.7,11.8",
                Color = Brushes_.Mint
            },
            new Addon
            {
                Id = "prateleira", Assembly = "Utilo.Prateleira.dll", Opens = true,
                Title = "Prateleira",
                Description = "Chacoalhe o mouse arrastando um arquivo e guarde arquivos, prints, links e textos para depois.",
                Glyph = "M2.8,11.2 H6.9 L8.3,13.5 H11.7 L13.1,11.2 H17.2 V15.5 C17.2,16.4 16.5,17.1 15.6,17.1 H4.4 C3.5,17.1 2.8,16.4 2.8,15.5 Z M10,2.8 V9.2 M7.4,6.7 L10,9.3 L12.6,6.7",
                Color = Brushes_.Teal
            },
            new Addon
            {
                Id = "atalhos", Assembly = "Utilo.Atalhos.dll", Opens = true,
                Title = "Atalhos de texto",
                Description = "Digite um código como /mcd em qualquer programa e ele vira o texto que você salvou.",
                Glyph = "M2.5,5 H17.5 V15 H2.5 Z M5.5,8 H6.5 M8.5,8 H9.5 M11.5,8 H12.5 M14,8 H14.5 M5.5,10.5 H6.5 M14,10.5 H14.5 M7.5,12.5 H12.5",
                Color = Brushes_.Pink
            },
            new Addon
            {
                Id = "notas", Assembly = "Utilo.Notas.dll", Opens = true,
                Title = "Notas em arquivos e pastas",
                Description = "Botão direito > Adicionar nota deixa um recado em qualquer arquivo ou pasta. Ele aparece ao passar o mouse.",
                Glyph = "M4,3 H16 C16.6,3 17,3.4 17,4 V12.5 L12.5,17 H4 C3.4,17 3,16.6 3,16 V4 C3,3.4 3.4,3 4,3 Z M17,12.5 H13.5 C12.9,12.5 12.5,12.9 12.5,13.5 V17 M6.5,7 H13.5 M6.5,10 H11",
                Color = Brushes_.Yellow
            },
            new Addon
            {
                Id = "cartao", Assembly = "Utilo.Cartao.dll",
                Title = "Cartão do arquivo",
                Description = "Parou o mouse num arquivo ou pasta, aparece um cartão com tipo, tamanho, autor, a nota com o prazo e de onde ele veio.",
                Glyph = "M4.5,3 H15.5 C16.3,3 17,3.7 17,4.5 V15.5 C17,16.3 16.3,17 15.5,17 H4.5 C3.7,17 3,16.3 3,15.5 V4.5 C3,3.7 3.7,3 4.5,3 Z M6.5,7 H9.5 M6.5,10 H13.5 M6.5,13 H11.5",
                Color = Brushes_.Accent
            },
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
                Title = "Microfone na barra de tarefas",
                Description = "Ícone de microfone perto do relógio com volume, mudo e a lista de entradas para trocar com um clique.",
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

        // Qual cópia está instalada: a que veio com o instalador (teste) ou a versão do Utilo.
        // Quando o Utilo é atualizado, o complemento é trocado também.
        string StampPath => System.IO.Path.Combine(Dir, ".versao");
        string LocalZip => System.IO.Path.Combine(AppContext.BaseDirectory, "complementos", ZipName);
        string WantedStamp()
        {
            try
            {
                var f = new FileInfo(LocalZip);
                if (f.Exists) return $"local:{f.Length}:{f.LastWriteTimeUtc.Ticks}";
            }
            catch { }
            return "v" + App.VersionText;
        }
        public bool Outdated
        {
            get
            {
                if (!Installed) return false;
                try { return !File.Exists(StampPath) || File.ReadAllText(StampPath).Trim() != WantedStamp(); }
                catch { return true; }
            }
        }

        /// <summary>Baixa e instala o complemento. Primeiro tenta o GitHub; se o instalador trouxe uma cópia (versões de teste), usa ela.</summary>
        public async Task<string> InstallAsync()
        {
            var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "utilo-" + Id + "-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                bool ok = false;
                var local = LocalZip;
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
                    File.WriteAllText(StampPath, WantedStamp());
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

    /// <summary>Carrega e descarrega as DLLs dos complementos dentro do Utilo.</summary>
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

        /// <summary>Abre a tela do complemento no lugar do painel do Utilo (mesma posição e tamanho, em pixels).</summary>
        public bool Open(Addon a, int x, int y, int w, int h, Action back)
        {
            if (!_running.TryGetValue(a.Id, out var t))
            {
                // ligado mas não carregou (erro ao iniciar): tenta de novo antes de desistir
                if (a.Installed) Start(a);
                if (!_running.TryGetValue(a.Id, out t)) { Log.Write("abrir " + a.Id + ": complemento não está rodando"); return false; }
            }
            try
            {
                var m = t.GetMethod("Open", BindingFlags.Public | BindingFlags.Static);
                if (m == null) return false;
                m.Invoke(null, new object[] { x, y, w, h, back });
                return true;
            }
            catch (Exception ex) { Log.Write("abrir " + a.Id + ": " + ex); return false; }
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
