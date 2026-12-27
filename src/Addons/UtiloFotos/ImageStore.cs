using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// As fotos do projeto. Uma cópia de cada arquivo fica na pasta da sessão (o original pode mudar ou sumir), e os pixels só ficam na memória
    /// enquanto são usados: a mais esquecida sai e volta do disco quando fizer falta. A pasta some ao remover o projeto e ao abrir o Utilo.
    /// </summary>
    sealed class ImageStore : IDisposable
    {
        public sealed class Ficha { public string Chave, Nome, Origem; public int W, H; public ExifBlock Exif; internal string Arquivo; internal Imagem Pixels; internal long Uso; internal readonly object Vez = new(); }
        readonly Dictionary<string, Ficha> _fichas = new(); readonly Dictionary<string, (string Arquivo, Mapa M)> _mapas = new(); readonly string _pasta; readonly object _vez = new(); long _relogio;
        public long Teto { get; set; } = 1400L << 20;

        public ImageStore(string pasta) { _pasta = pasta; }
        string Novo(string ext) { Directory.CreateDirectory(_pasta); return Path.Combine(_pasta, Ids.Novo() + ext); }

        public Ficha Importar(string caminho, CancellationToken t)
        {
            var copia = Novo(Path.GetExtension(caminho).ToLowerInvariant());
            try
            {
                File.Copy(caminho, copia); File.SetAttributes(copia, FileAttributes.Normal); var im = ImageCodecs.Abrir(copia, t); ExifBlock e = null; var i = new FileInfo(copia); if (i.Length < 400L << 20) e = ExifBlock.Ler(File.ReadAllBytes(copia));
                return Por(new Ficha { Chave = Ids.Novo(), Nome = Path.GetFileNameWithoutExtension(caminho), Origem = caminho, W = im.W, H = im.H, Exif = e, Arquivo = copia, Pixels = im });
            }
            catch { Apagar(copia); throw; }
        }

        /// <summary>Uma foto feita aqui (o que a IA devolveu). Vai para o disco sem compressão: volta em um instante.</summary>
        public Ficha Guardar(Imagem im, Ficha de)
        {
            var a = Novo(".px"); try { using var f = File.Create(a); using var w = new BinaryWriter(f); var n = im.Niveis[0]; w.Write(n.W); w.Write(n.H); w.Write(n.B16 != null); w.Write(n.B8 != null ? n.B8 : MemoryMarshal.AsBytes(n.B16.AsSpan())); } catch { Apagar(a); throw; }
            return Por(new Ficha { Chave = Ids.Novo(), Nome = de?.Nome ?? "Imagem", Origem = de?.Origem, W = im.W, H = im.H, Exif = de?.Exif, Arquivo = a, Pixels = im });
        }
        Ficha Por(Ficha f) { lock (_vez) { _fichas[f.Chave] = f; f.Uso = ++_relogio; } Enxugar(f); return f; }

        public Ficha De(string k) { lock (_vez) return k != null && _fichas.TryGetValue(k, out var f) ? f : null; }

        public Imagem Pegar(string k)
        {
            var f = De(k); if (f == null) return null;
            lock (f.Vez) { f.Uso = Interlocked.Increment(ref _relogio); if (f.Pixels is { } p) return p; f.Pixels = f.Arquivo.EndsWith(".px", StringComparison.Ordinal) ? Cru(f.Arquivo) : ImageCodecs.Abrir(f.Arquivo, default); p = f.Pixels; Enxugar(f); return p; }
        }
        static Imagem Cru(string a) { using var f = File.OpenRead(a); using var r = new BinaryReader(f); int w = r.ReadInt32(), h = r.ReadInt32(); if (r.ReadBoolean()) { var u = new ushort[(long)w * h * 4]; f.ReadExactly(MemoryMarshal.AsBytes(u.AsSpan())); return new(w, h, null, u); } var b = new byte[(long)w * h * 4]; f.ReadExactly(b); return new(w, h, b, null); }

        // só solta a referência: quem estiver desenhando com ela termina em paz
        void Enxugar(Ficha menos) { lock (_vez) { long n = _fichas.Values.Sum(f => f.Pixels?.Bytes ?? 0); foreach (var f in _fichas.Values.Where(f => f != menos && f.Pixels != null).OrderBy(f => f.Uso)) { if (n <= Teto) break; n -= f.Pixels?.Bytes ?? 0; f.Pixels = null; } } }

        public string GuardarMapa(Mapa m) { var a = Novo(".mk"); using (var f = File.Create(a)) using (var z = new DeflateStream(f, CompressionLevel.Fastest)) { z.Write(BitConverter.GetBytes(m.W)); z.Write(BitConverter.GetBytes(m.H)); z.Write(m.V); } var k = Ids.Novo(); lock (_vez) _mapas[k] = (a, m); return k; }
        public Mapa PegarMapa(string k)
        {
            lock (_vez)
            {
                if (k == null || !_mapas.TryGetValue(k, out var x)) return null; if (x.M != null) return x.M;
                using var f = File.OpenRead(x.Arquivo); using var z = new DeflateStream(f, CompressionMode.Decompress); var c = new byte[8]; z.ReadExactly(c); var m = new Mapa(BitConverter.ToInt32(c, 0), BitConverter.ToInt32(c, 4)); z.ReadExactly(m.V); _mapas[k] = (x.Arquivo, m); return m;
            }
        }

        /// <summary>A janela foi escondida: os pixels saem da memória e voltam do disco.</summary>
        public void SoltarPixels() { lock (_vez) { foreach (var f in _fichas.Values) f.Pixels = null; foreach (var k in _mapas.Keys.ToArray()) _mapas[k] = (_mapas[k].Arquivo, null); } }

        /// <summary>Esquece as fotos que nenhuma edição, versão ou passo do desfazer usa mais.</summary>
        public void Limpar(HashSet<string> emUso)
        {
            lock (_vez)
            {
                foreach (var f in _fichas.Values.Where(f => !emUso.Contains(f.Chave)).ToArray()) { _fichas.Remove(f.Chave); Apagar(f.Arquivo); }
                foreach (var m in _mapas.Where(m => !emUso.Contains(m.Key)).ToArray()) { _mapas.Remove(m.Key); Apagar(m.Value.Arquivo); }
            }
        }
        static void Apagar(string a) { try { File.Delete(a); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } }
        public void Dispose() { Limpar(new()); try { if (Directory.Exists(_pasta) && !Directory.EnumerateFileSystemEntries(_pasta).Any()) Directory.Delete(_pasta); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } }
    }
}
