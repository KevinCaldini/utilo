using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace Utilo.Addons.Historico
{
    public enum ClipKind { Text, Link, Image, Files }

    /// <summary>Um item copiado. O texto formatado (HTML/RTF) e as imagens ficam em arquivos ao lado.</summary>
    public sealed class ClipItem
    {
        public string Id { get; set; }
        public ClipKind Kind { get; set; }
        public DateTime Time { get; set; }
        public bool Pinned { get; set; }
        // o texto e os caminhos copiados vão cifrados para o disco (Segredo); o resto do programa usa Text e Files
        Segredo _text;
        List<Segredo> _files;
        List<string> _filesClaro;
        [JsonIgnore] public string Text { get => _text?.Claro; set => _text = Segredo.DeClaro(value); }
        [JsonPropertyName("Text")] public string TextGravado { get => _text?.Gravado; set => _text = Segredo.DeGravado(value); }
        public bool HasHtml { get; set; }
        public bool HasRtf { get; set; }
        [JsonIgnore]
        public List<string> Files
        {
            get => _filesClaro ??= _files?.Select(f => f?.Claro).ToList();
            set { _filesClaro = value; _files = value?.Select(Segredo.DeClaro).ToList(); }
        }
        [JsonPropertyName("Files")]
        public List<string> FilesGravado
        {
            get => _files?.Select(f => f?.Gravado).ToList();
            set { _files = value?.Select(Segredo.DeGravado).ToList(); _filesClaro = null; }
        }
        /// <summary>Veio do arquivo em texto puro (gravado por uma versão anterior).</summary>
        internal bool Aberto => _text?.Aberto == true || _files?.Any(f => f?.Aberto == true) == true;
        public int ImageW { get; set; }
        public int ImageH { get; set; }
        public string Hash { get; set; }

        /// <summary>Cópia para gravar. A lista Files não muda depois de criada, então pode ser a mesma.</summary>
        internal ClipItem Copia() => (ClipItem)MemberwiseClone();

        [JsonIgnore] public string ImagePath => Path.Combine(Store.ImagesDir, Id + ".png");
        [JsonIgnore] public string HtmlPath => Path.Combine(Store.DataDir, Id + ".html");
        [JsonIgnore] public string RtfPath => Path.Combine(Store.DataDir, Id + ".rtf");
    }

    public sealed class HistSettings
    {
        /// <summary>Por quantos dias guardar. 0 = para sempre.</summary>
        public int Days { get; set; } = 30;
        /// <summary>Windows + V abre o histórico do Utilo no lugar do Windows.</summary>
        public bool ReplaceWinV { get; set; } = true;
        /// <summary>Altura do painel (a mesma da tela do Utilo da última vez).</summary>
        public double PanelHeight { get; set; } = 0;
        /// <summary>Período do filtro de datas (FiltroDeData.Preset). Primeira vez: "hoje"; depois, o último escolhido.</summary>
        public string Periodo { get; set; } = "hoje";

        static string FilePath => Path.Combine(Store.Root, "config.json");
        public static HistSettings Load()
        {
            return Disk.Load<HistSettings>(FilePath) ?? new();
        }
        public void Save()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("config: " + ex.Message); }
        }
    }

    /// <summary>O histórico salvo em %APPDATA%\Utilo\Historico. Sobrevive a desligar o PC.</summary>
    public static class Store
    {
        public const int MaxItems = 20000;
        public static string Root => Disk.AppData("Historico");
        public static string ImagesDir => Path.Combine(Root, "imagens");
        public static string DataDir => Path.Combine(Root, "dados");
        static string IndexPath => Path.Combine(Root, "historico.json");

        public static readonly List<ClipItem> Items = new();   // mais novo primeiro
        public static event Action Changed;
        static DispatcherTimer _save;

        public static void Load()
        {
            Items.Clear();
            var list = Disk.Load<List<ClipItem>>(IndexPath);
            if (list != null) Items.AddRange(list.Where(i => i != null && i.Id != null));
            Directory.CreateDirectory(ImagesDir);
            Directory.CreateDirectory(DataDir);
            Purge(false);
            Migrar();
        }

        /// <summary>Histórico gravado antes da cifra: cifra o índice agora e os arquivos ao lado em segundo plano.</summary>
        static void Migrar()
        {
            var abertos = Items.Where(i => i.Aberto).ToList();
            // a marca antiga era o SHA-1 do texto: de um código de 6 dígitos ela entrega o próprio código
            foreach (var i in abertos.Where(i => i.Kind != ClipKind.Image && i.Text != null))
                i.Hash = Marca(i.Kind == ClipKind.Files ? "f:" + i.Text.ToLowerInvariant() : "t:" + i.Text);
            // duas gravações: a segunda tira o texto puro também da cópia .bak
            if (abertos.Count > 0) SaveNow(vezes: 2);
            string images = ImagesDir, data = DataDir;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(images, "*.png").Concat(Directory.EnumerateFiles(data, "*.html")).Concat(Directory.EnumerateFiles(data, "*.rtf")).ToList())
                        Cofre.Selar(f);
                }
                catch (Exception ex) { Falha.Registrar(ex); }
            });
        }

        static byte[] _chave;
        static readonly object _chaveLock = new();

        /// <summary>
        /// Marca para reconhecer o mesmo texto copiado de novo. Leva uma chave só desta conta: sem ela não dá para
        /// descobrir o texto testando todas as possibilidades.
        /// </summary>
        public static string Marca(string s)
        {
            lock (_chaveLock)
            {
                if (_chave == null)
                {
                    var f = Path.Combine(Root, "chave.bin");
                    try { if (File.Exists(f)) _chave = Cofre.Ler(f); }
                    catch (Exception ex) { Falha.Registrar(ex); }
                    if (_chave?.Length != 32)
                    {
                        // perder a chave não perde nada: só deixa de juntar um item antigo com a cópia nova dele
                        _chave = RandomNumberGenerator.GetBytes(32);
                        try { Cofre.Gravar(f, _chave); } catch (Exception ex) { Falha.Registrar(ex); }
                    }
                }
                return Convert.ToHexString(HMACSHA256.HashData(_chave, Encoding.UTF8.GetBytes(s)));
            }
        }

        /// <summary>Tira o que passou do prazo escolhido (os fixados ficam sempre).</summary>
        public static void Purge(bool notify = true)
        {
            int days = HistSettings.Load().Days;
            var limit = days > 0 ? DateTime.Now.AddDays(-days) : DateTime.MinValue;
            var old = Items.Where(i => !i.Pinned && i.Time < limit).ToList();
            var extra = Items.Where(i => !i.Pinned).Skip(MaxItems).ToList();
            foreach (var i in old.Concat(extra).Distinct()) Remove(i, false);
            if (old.Count + extra.Count > 0) { SaveSoon(); if (notify) Changed?.Invoke(); }
        }

        public static void Add(ClipItem item)
        {
            var same = Items.FirstOrDefault(i => i.Hash == item.Hash && i.Kind == item.Kind);
            if (same != null)
            {
                // já existe: só sobe para o topo (a imagem nova é igual, apaga a cópia)
                if (item.Kind == ClipKind.Image && item.Id != same.Id) TryDelete(item.ImagePath);
                DeleteExtras(item, same);
                Items.Remove(same);
                same.Time = item.Time;
                Items.Insert(0, same);
            }
            else Items.Insert(0, item);
            var extra = Items.Where(i => !i.Pinned).Skip(MaxItems).ToList();
            foreach (var i in extra) Remove(i, false);
            SaveSoon();
            Changed?.Invoke();
        }

        static void DeleteExtras(ClipItem fresh, ClipItem keep)
        {
            if (fresh.Id == keep.Id) return;
            // o HTML/RTF novo vale mais que o antigo (mesmo texto, formatação talvez diferente)
            try
            {
                if (fresh.HasHtml) { File.Move(fresh.HtmlPath, keep.HtmlPath, true); keep.HasHtml = true; }
                if (fresh.HasRtf) { File.Move(fresh.RtfPath, keep.RtfPath, true); keep.HasRtf = true; }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        public static void Bump(string id)
        {
            var it = Items.FirstOrDefault(i => i.Id == id);
            if (it == null) return;
            Items.Remove(it);
            it.Time = DateTime.Now;
            Items.Insert(0, it);
            SaveSoon();
            Changed?.Invoke();
        }

        public static void Remove(ClipItem item, bool notify = true)
        {
            Items.Remove(item);
            TryDelete(item.ImagePath);
            TryDelete(item.HtmlPath);
            TryDelete(item.RtfPath);
            if (notify) { SaveSoon(); Changed?.Invoke(); }
        }

        public static void ClearUnpinned()
        {
            foreach (var i in Items.Where(i => !i.Pinned).ToList()) Remove(i, false);
            SaveSoon();
            Changed?.Invoke();
        }

        public static void TogglePin(ClipItem item)
        {
            item.Pinned = !item.Pinned;
            SaveSoon();
            Changed?.Invoke();
        }

        static void TryDelete(string p) { try { if (File.Exists(p)) File.Delete(p); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }

        public static void SaveSoon()
        {
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                _save.Tick += (s, e) => { _save.Stop(); SaveNow(); };
            }
            _save.Stop();
            _save.Start();
        }

        static readonly object _writeLock = new();
        static long _versao;    // só na linha da interface
        static long _gravada;   // só dentro de _writeLock

        public static void SaveNow(bool wait = false, int vezes = 1)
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
                    try
                    {
                        var json = JsonSerializer.Serialize(retrato);
                        for (int i = 0; i < vezes; i++) Disk.WriteAtomic(IndexPath, json);
                        _gravada = versao;
                    }
                    catch (Exception ex) { Shell.Log("salvar histórico: " + ex.Message); }
                }
            }
            if (wait) Write(); else System.Threading.Tasks.Task.Run(Write);
        }
    }
}
