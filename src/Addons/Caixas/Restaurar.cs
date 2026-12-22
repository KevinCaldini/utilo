using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Utilo.Addons.Caixas
{
    /// <summary>
    /// Devolve à Área de Trabalho os arquivos guardados na pasta oculta .caixas. Usado ao excluir uma pasta e na
    /// desinstalação ("Utilo.exe --limpar"; este arquivo também é compilado dentro do Utilo).
    /// Só renomeia, no mesmo disco: nunca copia, sobrescreve nem apaga arquivo da pessoa. O que não puder sair (arquivo
    /// aberto em outro programa) fica inteiro onde está, e só pasta vazia é removida.
    /// </summary>
    static class Restaurar
    {
        public const string Oculta = ".caixas";

        public sealed class Resultado
        {
            public int Movidos;
            public readonly List<string> Ficaram = new();
        }

        /// <summary>Todas as pastas .caixas desta conta: a da Área de Trabalho atual e as das que o Utilo já usou.</summary>
        public static Resultado Tudo()
        {
            var r = new Resultado();
            foreach (var desk in AreasDeTrabalho())
            {
                var raiz = Path.Combine(desk, Oculta);
                if (!Directory.Exists(raiz)) continue;
                int antes = r.Ficaram.Count;
                try
                {
                    // cada subpasta é uma caixa, mesmo que caixas.json não a conheça mais; arquivo solto também volta
                    foreach (var p in Directory.EnumerateFileSystemEntries(raiz).ToList())
                    {
                        if (Directory.Exists(p) && new DirectoryInfo(p).LinkTarget == null) Esvaziar(p, desk, r, 4);
                        else if (!Sobra(p)) Mover(p, desk, r, 4);
                    }
                    RemoverVazia(raiz);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Shell.Log("restaurar " + raiz + ": " + ex.Message);
                    r.Ficaram.Add(raiz);
                }
                // sobrou algo: a pasta deixa de ser oculta, para a pessoa achar os arquivos sem o Utilo
                if (r.Ficaram.Count > antes) Mostrar(raiz);
            }
            return r;
        }

        /// <summary>Passa tudo o que está dentro de "pasta" para "destino" e remove a pasta se ela ficou vazia.</summary>
        public static Resultado Esvaziar(string pasta, string destino, Resultado r = null, int tentativas = 1)
        {
            r ??= new Resultado();
            try
            {
                foreach (var p in Directory.EnumerateFileSystemEntries(pasta).ToList())
                    if (!Sobra(p)) Mover(p, destino, r, tentativas);
                RemoverVazia(pasta);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Shell.Log("restaurar " + pasta + ": " + ex.Message);
                r.Ficaram.Add(pasta);
            }
            return r;
        }

        static void Mover(string origem, string destino, Resultado r, int tentativas)
        {
            for (int i = 1; ; i++)
            {
                try { Files.MoveInto(origem, destino); r.Movidos++; return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // antivírus ou sincronização podem segurar o arquivo por um instante
                    if (i < tentativas) { System.Threading.Thread.Sleep(250); continue; }
                    Shell.Log("não saiu da pasta: " + origem + ": " + ex.Message);
                    r.Ficaram.Add(origem);
                    return;
                }
            }
        }

        /// <summary>desktop.ini e Thumbs.db que o próprio Windows cria (ocultos e de sistema) não são arquivos da pessoa.</summary>
        static bool Sobra(string p)
        {
            var nome = Path.GetFileName(p);
            if (!nome.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) && !nome.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)) return false;
            const FileAttributes doWindows = FileAttributes.Hidden | FileAttributes.System;
            return (File.GetAttributes(p) & (doWindows | FileAttributes.Directory)) == doWindows;
        }

        /// <summary>Remove a pasta só se não há mais nada da pessoa nela (Directory.Delete sem recursão falha se houver).</summary>
        static void RemoverVazia(string pasta)
        {
            try
            {
                var resto = Directory.EnumerateFileSystemEntries(pasta).ToList();
                if (!resto.All(Sobra)) return;
                foreach (var f in resto) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
                new DirectoryInfo(pasta).Attributes = FileAttributes.Directory;
                Directory.Delete(pasta, false);
            }
            // pasta vazia aberta em outro programa: não há nada da pessoa nela, pode ficar
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Shell.Log("pasta vazia não removida: " + pasta + ": " + ex.Message); }
        }

        static void Mostrar(string pasta)
        {
            try { new DirectoryInfo(pasta).Attributes &= ~FileAttributes.Hidden; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

        static IEnumerable<string> AreasDeTrabalho()
        {
            var areas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Juntar(string d) { if (!string.IsNullOrWhiteSpace(d) && Path.IsPathFullyQualified(d)) areas.Add(Path.TrimEndingDirectorySeparator(d)); }
            Juntar(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolderOption.DoNotVerify));
            // a Área de Trabalho de antes de o OneDrive (ou a pessoa) mudá-la de lugar
            var perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (perfil.Length > 0) Juntar(Path.Combine(perfil, "Desktop"));
            var json = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Utilo", "Caixas", "caixas.json");
            Disk.ReadWithBackup(json, t =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(t);
                    foreach (var b in doc.RootElement.GetProperty("Boxes").EnumerateArray())
                        if (b.TryGetProperty("Desktop", out var d) && d.ValueKind == JsonValueKind.String) Juntar(d.GetString());
                    return true;
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { Falha.Registrar(ex); return false; }
            });
            return areas;
        }
    }

    public static partial class Files
    {
        /// <summary>Move arquivo ou pasta para dentro de uma pasta, sem sobrescrever (ganha " (2)").</summary>
        public static string MoveInto(string src, string folder)
        {
            var name = Path.GetFileName(src.TrimEnd('\\'));
            var dest = Unique(Path.Combine(folder, name));
            if (Directory.Exists(src)) Directory.Move(src, dest); else File.Move(src, dest);
            return dest;
        }

        static string Unique(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            if (Directory.Exists(path)) { stem = Path.GetFileName(path); ext = ""; }
            for (int i = 2; ; i++)
            {
                var p = Path.Combine(dir, $"{stem} ({i}){ext}");
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }
    }
}
