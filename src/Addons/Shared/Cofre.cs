using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Utilo.Addons
{
    /// <summary>
    /// Cifra o que é sensível antes de ir para o disco (notificações, linhas de comando, área de transferência) com a
    /// DPAPI do Windows: só esta conta, neste PC, consegue abrir. O que foi gravado antes, sem cifra, continua sendo
    /// lido como está e é cifrado na primeira gravação.
    /// </summary>
    static class Cofre
    {
        const string Prefixo = "dpapi:1:";
        static readonly byte[] Marca = Encoding.ASCII.GetBytes("\0UtiloDPAPI1\0");
        static readonly byte[] Extra = Encoding.ASCII.GetBytes("Utilo.Cofre.1");

        public static byte[] Fechar(byte[] claro) => ProtectedData.Protect(claro, Extra, DataProtectionScope.CurrentUser);
        public static byte[] Abrir(byte[] cifrado) => ProtectedData.Unprotect(cifrado, Extra, DataProtectionScope.CurrentUser);

        public static bool Cifrado(string gravado) => gravado != null && gravado.StartsWith(Prefixo, StringComparison.Ordinal);

        public static string FecharTexto(string claro) => Prefixo + Convert.ToBase64String(Fechar(Encoding.UTF8.GetBytes(claro)));
        public static string AbrirTexto(string gravado) => Encoding.UTF8.GetString(Abrir(Convert.FromBase64String(gravado.Substring(Prefixo.Length))));

        // ---------------- arquivos (formatação e imagens copiadas) ----------------

        static bool Cifrado(byte[] b) => b.AsSpan().StartsWith(Marca);

        public static void Gravar(string path, byte[] claro)
        {
            byte[] cifrado;
            try { cifrado = Fechar(claro); }
            // a DPAPI falhou (perfil com problema): melhor gravar como antes do que perder o que foi copiado
            catch (Exception ex) { Falha.Registrar(ex); File.WriteAllBytes(path, claro); return; }
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            fs.Write(Marca);
            fs.Write(cifrado);
        }

        static bool TemMarca(string path)
        {
            using var fs = File.OpenRead(path);
            var b = new byte[Marca.Length];
            return fs.ReadAtLeast(b, b.Length, false) == b.Length && Cifrado(b);
        }

        /// <summary>O conteúdo de um arquivo nosso, cifrado ou de antes da cifra.</summary>
        public static byte[] Ler(string path)
        {
            var b = File.ReadAllBytes(path);
            return Cifrado(b) ? Abrir(b.AsSpan(Marca.Length).ToArray()) : b;
        }

        public static string LerTexto(string path)
        {
            using var r = new StreamReader(new MemoryStream(Ler(path)), Encoding.UTF8); // tira a marca de ordem (BOM) dos antigos
            return r.ReadToEnd();
        }

        /// <summary>Cifra no lugar um arquivo antigo. Só troca depois de conferir que o novo abre igual ao original.</summary>
        public static void Selar(string path)
        {
            try
            {
                if (!File.Exists(path) || TemMarca(path)) return;
                var claro = File.ReadAllBytes(path);
                var tmp = path + ".cifrando";
                Gravar(tmp, claro);
                try
                {
                    if (!Ler(tmp).AsSpan().SequenceEqual(claro)) return;
                    // Replace falha se o original sumiu no meio (item apagado): não o traz de volta
                    File.Replace(tmp, path, null);
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }
    }

    /// <summary>
    /// Um texto sensível de um arquivo de dados. Na memória vale o texto; no disco, cifrado. Só decifra quando alguém lê
    /// (abrir um histórico grande não custa nada) e só cifra uma vez (gravar de novo reaproveita).
    /// </summary>
    sealed class Segredo
    {
        string _claro, _gravado;

        public static Segredo DeClaro(string s) => s == null ? null : new Segredo { _claro = s };

        /// <summary>O que veio do arquivo: cifrado, ou o texto puro de uma versão anterior.</summary>
        public static Segredo DeGravado(string s) =>
            s == null ? null : Cofre.Cifrado(s) ? new Segredo { _gravado = s } : new Segredo { _claro = s };

        /// <summary>Veio em texto puro do arquivo e ainda não foi cifrado.</summary>
        public bool Aberto => _gravado == null;

        public string Claro
        {
            get
            {
                if (_claro != null) return _claro;
                try { return _claro = Cofre.AbrirTexto(_gravado); }
                // de outra conta ou outro PC: não mostra, mas o que está gravado continua como está
                catch (Exception ex) { Falha.Registrar(ex); return _claro = ""; }
            }
        }

        public string Gravado
        {
            get
            {
                if (_gravado != null) return _gravado;
                try { return _gravado = Cofre.FecharTexto(_claro); }
                // a DPAPI falhou (perfil com problema): melhor gravar como antes do que perder o histórico
                catch (Exception ex) { Falha.Registrar(ex); return _claro; }
            }
        }
    }
}
