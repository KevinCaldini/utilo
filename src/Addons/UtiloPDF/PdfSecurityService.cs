using System;
using PdfSharp.Pdf;

namespace Utilo.Addons.Pdf
{
    /// <summary>A senha escolhida em Proteger. Só na memória: nunca vai para rascunho, configuração ou registro.</summary>
    sealed record Protecao(string Abrir, string Dono, bool Imprimir, bool Copiar);

    /// <summary>
    /// Cifra o arquivo com AES de 256 bits (PDF 2.0, revisão 6), que é o que o PDFsharp 6.2 oferece de mais forte. Abre no Acrobat, no Foxit e nos
    /// navegadores atuais; leitor anterior a 2008 não abre.
    /// </summary>
    static class PdfSecurityService
    {
        public const string Cifra = "AES 256 bits";

        public static void Aplicar(PdfDocument d, Protecao p)
        {
            if (p == null || string.IsNullOrEmpty(p.Abrir) && string.IsNullOrEmpty(p.Dono)) return;
            d.SecurityHandler.SetEncryptionToV5(true);
            var s = d.SecuritySettings;
            if (!string.IsNullOrEmpty(p.Abrir)) s.UserPassword = p.Abrir;
            // sem senha de permissões, uma sorteada: com as duas iguais, quem abre o arquivo mandaria nas restrições
            s.OwnerPassword = string.IsNullOrEmpty(p.Dono) ? Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)) : p.Dono;
            s.PermitPrint = s.PermitFullQualityPrint = p.Imprimir;
            s.PermitExtractContent = p.Copiar;
            bool livre = p.Imprimir && p.Copiar;
            s.PermitModifyDocument = s.PermitAssembleDocument = s.PermitAnnotations = livre;
            s.PermitFormsFill = true;
        }
    }
}
