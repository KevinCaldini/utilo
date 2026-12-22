using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Utilo
{
    /// <summary>Conferência por SHA-256 do que o Utilo baixa e das DLLs de extensões que ele carrega.</summary>
    public static class Integridade
    {
        /// <summary>Hashes das DLLs instaladas, gravados na pasta da extensão a partir do pacote já conferido.</summary>
        const string Lista = ".sha256";

        /// <summary>O hash em 64 dígitos hexadecimais, ou null quando falta ou não é um SHA-256.</summary>
        public static string Normalizar(string sha256)
        {
            var s = sha256?.Trim();
            return s != null && s.Length == 64 && s.All(Uri.IsHexDigit) ? s.ToUpperInvariant() : null;
        }

        /// <summary>
        /// Abre o arquivo travado (enquanto estiver aberto ninguém grava, apaga ou renomeia) e confere o conteúdo.
        /// Devolve null se não conferir ou se não houver hash para comparar. Quem chama usa o arquivo e só depois fecha.
        /// </summary>
        public static FileStream AbrirConferido(string arquivo, string sha256)
        {
            var esperado = Normalizar(sha256);
            if (esperado == null) return null;
            var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (Convert.ToHexString(SHA256.HashData(fs)) != esperado) { fs.Dispose(); return null; }
                fs.Position = 0;
                return fs;
            }
            catch { fs.Dispose(); throw; }
        }

        /// <summary>Depois de extrair um pacote conferido: guarda o hash de cada DLL.</summary>
        public static void GravarLista(string pasta)
        {
            var linhas = new List<string>();
            foreach (var f in Directory.GetFiles(pasta, "*.dll", SearchOption.AllDirectories))
            {
                using var fs = File.OpenRead(f);
                linhas.Add(Convert.ToHexString(SHA256.HashData(fs)) + " " + Path.GetRelativePath(pasta, f));
            }
            File.WriteAllLines(Path.Combine(pasta, Lista), linhas);
        }

        /// <summary>
        /// As DLLs continuam iguais às do pacote? null = instalada antes de existir a lista. Pega arquivo corrompido ou
        /// trocado por engano; não é barreira contra quem já roda como o usuário (a lista fica na mesma pasta). Para o
        /// administrador a barreira é a <see cref="PastaProtegida"/>.
        /// </summary>
        public static bool? ListaConfere(string pasta, string dll)
        {
            var lista = Path.Combine(pasta, Lista);
            if (!File.Exists(lista)) return null;
            bool achou = false;
            foreach (var linha in File.ReadAllLines(lista))
            {
                if (linha.Length < 66) return false;
                var nome = linha.Substring(65);
                var f = Path.Combine(pasta, nome);
                if (!File.Exists(f)) return false;
                using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (Convert.ToHexString(SHA256.HashData(fs)) != Normalizar(linha.Substring(0, 64))) return false;
                achou |= string.Equals(nome, dll, StringComparison.OrdinalIgnoreCase);
            }
            return achou;
        }

        /// <summary>
        /// O arquivo está em Arquivos de Programas, onde só o administrador grava? %AppData%, %LocalAppData%, a pasta
        /// temporária e qualquer outra são tratadas como graváveis pelo usuário.
        /// </summary>
        public static bool PastaProtegida(string arquivo)
        {
            var cheio = Path.GetFullPath(arquivo);
            foreach (var p in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                var raiz = Environment.GetFolderPath(p);
                if (raiz.Length > 0 && cheio.StartsWith(Path.TrimEndingDirectorySeparator(raiz) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
