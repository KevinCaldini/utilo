using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Utilo.Addons.Pdf
{
    /// <summary>Um momento do documento, para voltar a ele. O estado é o mesmo objeto do desfazer: nenhum byte dos PDFs é copiado.</summary>
    sealed class Rascunho
    {
        public string Id { get; init; } = DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
        public string Nome { get; set; }
        public DateTime Quando { get; init; } = DateTime.Now;
        public Estado Estado { get; init; }
        /// <summary>Os PDFs que ele usa: preenchido só quando veio do disco, com o documento ainda fechado.</summary>
        public List<OrigemGuardada> Origens { get; init; }
        public bool NoDisco { get; set; }
    }

    sealed class OrigemGuardada { public string Id { get; set; } public string Caminho { get; set; } public long Tamanho { get; set; } public DateTime Quando { get; set; } }

    /// <summary>
    /// Os rascunhos do documento aberto. Com "Salvar em disco até concluir", cada um vira um .utilodraft pequeno em %AppData%\Utilo\UtiloPDF\drafts:
    /// só o que foi feito e o caminho dos PDFs, cifrado pelo Windows para esta conta. Nunca leva senha nem os PDFs.
    /// </summary>
    static class DraftSnapshotStore
    {
        static readonly byte[] Marca = Encoding.ASCII.GetBytes("UTILO-DRAFT1\0");
        static string Pasta => Disk.AppData(Path.Combine("UtiloPDF", "drafts"));

        sealed class Guardado
        {
            public int Versao { get; set; } = 1;
            public string Nome { get; set; }
            public DateTime Quando { get; set; }
            public Estado Estado { get; set; }
            public List<OrigemGuardada> Origens { get; set; }
            public Dictionary<string, byte[]> Midias { get; set; }
        }

        public static byte[] Fechar(Rascunho r, PdfDocumentSession s)
        {
            var origens = r.Estado.Folhas.SelectMany(f => new[] { f.Origem, f.Fundo?.Fonte == FonteDoFundo.Pdf ? f.Fundo.Chave : null }).Where(x => x != null).Distinct().Select(s.De).Where(o => o != null)
                .Select(o => new OrigemGuardada { Id = o.Id, Caminho = o.Caminho, Tamanho = o.Tamanho, Quando = o.Quando }).ToList();
            var midias = r.Estado.Folhas.SelectMany(f => f.Itens.Select(i => i.Imagem).Append(f.Fundo?.Fonte == FonteDoFundo.Imagem ? f.Fundo.Chave : null)).Where(k => k != null).Distinct().Where(k => Midia.Bytes(k) != null).ToDictionary(k => k, Midia.Bytes);
            using var m = new MemoryStream();
            using (var z = new GZipStream(m, CompressionLevel.Fastest, true)) JsonSerializer.Serialize(z, new Guardado { Nome = r.Nome, Quando = r.Quando, Estado = r.Estado, Origens = origens, Midias = midias });
            return Marca.Concat(Cofre.Fechar(m.ToArray())).ToArray();
        }

        public static Rascunho Abrir(string id, byte[] b)
        {
            if (!b.AsSpan().StartsWith(Marca)) throw new InvalidDataException("rascunho desconhecido");
            using var z = new GZipStream(new MemoryStream(Cofre.Abrir(b[Marca.Length..])), CompressionMode.Decompress);
            var g = JsonSerializer.Deserialize<Guardado>(z);
            if (g?.Estado == null || g.Estado.Folhas.IsDefaultOrEmpty || g.Origens == null) throw new InvalidDataException("rascunho vazio");
            foreach (var x in g.Midias?.Values ?? Enumerable.Empty<byte[]>()) Midia.Guardar(x);
            return new Rascunho { Id = id, Nome = g.Nome, Quando = g.Quando, Estado = g.Estado, Origens = g.Origens, NoDisco = true };
        }

        public static async Task Gravar(Rascunho r, PdfDocumentSession s)
        {
            await Task.Run(() =>
            {
                var ate = Path.Combine(Pasta, r.Id + ".utilodraft"); var tmp = ate + ".tmp";
                File.WriteAllBytes(tmp, Fechar(r, s)); File.Move(tmp, ate, true);
            });
            r.NoDisco = true;
        }

        /// <summary>Os que sobraram de um documento que não foi concluído, do mais novo para o mais velho.</summary>
        public static Task<List<Rascunho>> Sobras() => Task.Run(() =>
        {
            var l = new List<Rascunho>();
            foreach (var a in Directory.EnumerateFiles(Pasta, "*.utilodraft").OrderByDescending(x => x))
                try { l.Add(Abrir(Path.GetFileNameWithoutExtension(a), File.ReadAllBytes(a))); }
                catch (Exception ex) { Falha.Registrar(ex); }       // de outra conta ou estragado: não aparece
            return l;
        });

        public static void Apagar(IEnumerable<Rascunho> quais)
        {
            var ids = quais.Where(r => r.NoDisco).Select(r => r.Id).ToList(); foreach (var r in quais) r.NoDisco = false;
            if (ids.Count == 0) return;
            Task.Run(() => { foreach (var id in ids) try { File.Delete(Path.Combine(Pasta, id + ".utilodraft")); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } });
        }
    }
}
