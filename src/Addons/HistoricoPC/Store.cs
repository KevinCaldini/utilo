using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace Utilo.Addons.HistoricoPC
{
    /// <summary>O que aconteceu com o arquivo ou a pasta.</summary>
    public enum ActKind { Criou, Baixou, Renomeou, Moveu, Apagou }

    /// <summary>Uma linha do histórico.</summary>
    public sealed class Activity
    {
        public string Id { get; set; }
        public ActKind Kind { get; set; }
        public DateTime Time { get; set; }
        /// <summary>Onde o item está agora (no caso de apagado: onde estava).</summary>
        public string Path { get; set; }
        /// <summary>Renomeou/Moveu: o caminho de antes.</summary>
        public string OldPath { get; set; }
        public bool IsDir { get; set; }
        /// <summary>Apagou para a Lixeira: onde o Windows guardou ($Recycle.Bin\...\$R...).</summary>
        public string BinPath { get; set; }
        /// <summary>Já foi restaurado pelo Utilo.</summary>
        public bool Restored { get; set; }

        internal Activity Copia() => (Activity)MemberwiseClone();

        [JsonIgnore] public string Name => System.IO.Path.GetFileName(Path?.TrimEnd('\\') ?? "") is { Length: > 0 } n ? n : Path;
    }

    public sealed class PcSettings
    {
        /// <summary>Por quantos dias guardar. 0 = para sempre.</summary>
        public int Days { get; set; } = 30;
        /// <summary>Windows + H abre o histórico (no lugar da digitação por voz do Windows).</summary>
        public bool ReplaceWinH { get; set; } = true;
        /// <summary>Esconde pastas do Windows, de programas, caches e arquivos temporários.</summary>
        public bool HideSystem { get; set; } = true;
        /// <summary>Exibição avançada: mostra também programas, atalhos, configurações e arquivos internos.</summary>
        public bool Advanced { get; set; } = false;

        /// <summary>Tipos que fazem sentido para a pessoa: fotos, vídeos, músicas, documentos, planilhas, apresentações e compactados.</summary>
        public static readonly HashSet<string> UserTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".heif", ".avif", ".svg", ".ico", ".raw", ".cr2", ".nef", ".psd", ".ai", ".fig", ".xcf",
            ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".webm", ".m4v", ".flv", ".3gp",
            ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma", ".opus",
            ".pdf", ".doc", ".docx", ".odt", ".rtf", ".txt", ".md", ".epub",
            ".xls", ".xlsx", ".xlsm", ".ods", ".csv",
            ".ppt", ".pptx", ".odp", ".key",
            ".zip", ".rar", ".7z", ".tar", ".gz",
        };

        /// <summary>Aparece na lista? Pastas sempre; arquivos só dos tipos acima, a não ser na exibição avançada.</summary>
        public bool Shows(Activity a) => Advanced || a.IsDir || UserTypes.Contains(System.IO.Path.GetExtension(a.Path ?? ""));
        /// <summary>Nomes de pastas que nunca aparecem (em qualquer lugar).</summary>
        public List<string> IgnoredFolders { get; set; } = new() { "node_modules", ".git" };
        /// <summary>Discos desligados na engrenagem (ex.: "D:\").</summary>
        public List<string> OffDrives { get; set; } = new();
        public double PanelHeight { get; set; } = 0;
        /// <summary>Busca inteligente: lê o texto das imagens (desligada até a pessoa ativar).</summary>
        public bool SmartSearch { get; set; } = false;
        /// <summary>Fechou o aviso de "Ativar busca inteligente" na tela do histórico.</summary>
        public bool SmartBannerHidden { get; set; } = false;
        /// <summary>Pastas com imagens antigas para ler também.</summary>
        public List<string> OcrFolders { get; set; } = new();

        static string FilePath => System.IO.Path.Combine(Store.Root, "config.json");
        public static PcSettings Load()
        {
            return Disk.Load<PcSettings>(FilePath) ?? new();
        }
        public void Save()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("config: " + ex.Message); }
        }
    }

    /// <summary>O histórico salvo em %APPDATA%\Utilo\HistoricoPC. A lista só é mexida na linha da interface; a gravação roda fora dela, com um retrato.</summary>
    public static class Store
    {
        public const int MaxItems = 40000;
        public static string Root => Disk.AppData("HistoricoPC");
        static string IndexPath => System.IO.Path.Combine(Root, "historico.json");

        public static readonly List<Activity> Items = new();   // mais novo primeiro
        public static event Action Changed;
        static DispatcherTimer _save, _notify;

        public static void Load()
        {
            Items.Clear();
            var list = Disk.Load<List<Activity>>(IndexPath);
            if (list != null) Items.AddRange(list.Where(i => i?.Path != null).OrderByDescending(i => i.Time));
            Purge(false);
        }

        public static void Purge(bool notify = true)
        {
            int days = Entry.Settings?.Days ?? 30;
            var limit = days > 0 ? DateTime.Now.AddDays(-days) : DateTime.MinValue;
            int before = Items.Count;
            Items.RemoveAll(i => i.Time < limit);
            if (Items.Count > MaxItems) Items.RemoveRange(MaxItems, Items.Count - MaxItems);
            if (Items.Count != before) { SaveSoon(); if (notify) Changed?.Invoke(); }
        }

        public static void AddRange(IList<Activity> acts)
        {
            if (acts.Count == 0) return;
            // tudo de uma vez: inserir um por um empurraria a lista inteira a cada linha nova
            Items.InsertRange(0, acts.OrderBy(a => a.Time).Reverse());
            if (Items.Count > MaxItems) Items.RemoveRange(MaxItems, Items.Count - MaxItems);
            Touch();
        }

        /// <summary>Algo mudou: salva e avisa a tela (juntando várias mudanças seguidas).</summary>
        public static void Touch()
        {
            SaveSoon();
            if (_notify == null)
            {
                _notify = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _notify.Tick += (s, e) => { _notify.Stop(); Changed?.Invoke(); };
            }
            if (!_notify.IsEnabled) _notify.Start();
        }

        public static void Clear()
        {
            Items.Clear();
            SaveSoon();
            Changed?.Invoke();
        }

        public static void SaveSoon()
        {
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                _save.Tick += (s, e) => { _save.Stop(); SaveNow(); };
            }
            // espera 3 s de calma, mas com atividade sem parar não adia além de ~15 s
            if (!_save.IsEnabled) _firstPending = Environment.TickCount64;
            else if (Environment.TickCount64 - _firstPending < MaxSaveDelayMs) _save.Stop();
            _save.Start();
        }

        const int MaxSaveDelayMs = 12000;
        static long _firstPending;
        static readonly object _writeLock = new();
        static long _versao;    // só na linha da interface
        static long _gravada;   // só dentro de _writeLock

        public static void SaveNow(bool wait = false)
        {
            _save?.Stop();
            // retrato na linha da interface: cada linha é copiada, então o que mudar depois não chega pela metade ao arquivo.
            // O JSON e o disco, que são o caro, ficam na linha de fundo
            var retrato = Items.ConvertAll(i => i.Copia());
            long versao = ++_versao;
            void Write()
            {
                lock (_writeLock)
                {
                    // as gravações de fundo podem chegar fora de ordem: um retrato antigo nunca passa por cima de um novo
                    if (versao < _gravada) return;
                    try { Disk.WriteAtomic(IndexPath, JsonSerializer.Serialize(retrato)); _gravada = versao; }
                    catch (Exception ex) { Shell.Log("salvar histórico: " + ex.Message); }
                }
            }
            if (wait) Write(); else System.Threading.Tasks.Task.Run(Write);
        }
    }
}
