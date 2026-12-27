using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;

namespace Utilo.Addons
{
    /// <summary>O que é igual para todo instalador de outra empresa que o Utilo baixa e roda: a pasta onde ele fica e quem o assinou.</summary>
    static class PacoteBaixado
    {
        /// <summary>Uma pasta nova, de nome sorteado, na pasta temporária.</summary>
        public static string NovaPasta(string comeco)
        {
            var pasta = new DirectoryInfo(Path.Combine(Path.GetTempPath(), comeco + Convert.ToHexString(RandomNumberGenerator.GetBytes(8))));
            using var eu = WindowsIdentity.GetCurrent();
            if (new WindowsPrincipal(eu).IsInRole(WindowsBuiltInRole.Administrator))
            {
                // rodando como administrador (o Utilo aberto assim): a pasta fica fechada para programas comuns
                var s = new DirectorySecurity();
                s.SetAccessRuleProtection(true, false);
                foreach (var quem in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                    s.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(quem, null), FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                pasta.Create(s);
            }
            else pasta.Create();
            return pasta.FullName;
        }

        /// <summary>A assinatura do Windows é válida, e o nome de quem assinou tem um destes textos.</summary>
        public static bool AssinadoPor(string exe, params string[] nomes)
        {
            if (!AssinaturaValida(exe)) return false;
#pragma warning disable SYSLIB0057 // CreateFromSignedFile: não há substituto para ler o certificado de um executável
            using var c = X509Certificate.CreateFromSignedFile(exe);
#pragma warning restore SYSLIB0057
            using var c2 = new X509Certificate2(c);
            var nome = c2.GetNameInfo(X509NameType.SimpleName, false);
            return nomes.Any(n => nome.Contains(n, StringComparison.OrdinalIgnoreCase));
        }

        static bool AssinaturaValida(string arquivo)
        {
            var acao = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var caminho = Marshal.StringToHGlobalUni(arquivo);
            var info = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
            try
            {
                Marshal.StructureToPtr(new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = caminho }, info, false);
                var d = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(), dwUIChoice = 2 /*nenhuma janela*/, dwUnionChoice = 1 /*arquivo*/,
                    pFile = info, dwStateAction = 1 /*conferir*/, dwProvFlags = 0x1000 /*só o que já está no cache da internet*/
                };
                int r = WinVerifyTrust(new IntPtr(-1), ref acao, ref d);
                d.dwStateAction = 2; // soltar
                WinVerifyTrust(new IntPtr(-1), ref acao, ref d);
                return r == 0;
            }
            finally { Marshal.FreeHGlobal(info); Marshal.FreeHGlobal(caminho); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_FILE_INFO { public uint cbStruct; public IntPtr pcwszFilePath, hFile, pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
        }
        [DllImport("wintrust.dll", ExactSpelling = true)] static extern int WinVerifyTrust(IntPtr janela, ref Guid acao, ref WINTRUST_DATA dados);
    }
}
