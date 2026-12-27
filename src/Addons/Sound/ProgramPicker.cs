using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Sound
{
    /// <summary>"Selecionar programa (.exe)": a janela de escolher e o caminho de um atalho (.lnk) até o programa de verdade.</summary>
    static class EscolhaDePrograma
    {
        public static Microsoft.Win32.OpenFileDialog Janela(string id) => new()
        {
            Title = "Escolher programa para " + id, CheckFileExists = true,
            Filter = "Programas e atalhos (*.exe, *.lnk)|*.exe;*.lnk",
            // o Windows devolveria só o alvo do atalho, sem os argumentos, e em alguns programas (Discord) eles dizem qual é o .exe
            DereferenceLinks = false,
        };

        /// <summary>O programa do arquivo escolhido, com o ícone já guardado. Nulo: o arquivo não leva a um .exe.</summary>
        public static Task<ProgramaGuardado> Ler(string arquivo)
        {
            var r = new TaskCompletionSource<ProgramaGuardado>(TaskCreationOptions.RunContinuationsAsynchronously);
            // os atalhos do Windows só se abrem numa linha STA
            var t = new Thread(() =>
            {
                ProgramaGuardado p = null;
                try
                {
                    string exe = Alvo(arquivo);
                    if (exe != null)
                    {
                        string nome = Path.GetFileNameWithoutExtension(exe);
                        p = new ProgramaGuardado(Catalogo.NomeBonito(exe) ?? nome, nome, exe);
                        IconesDePrograma.Ler(exe, true);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException or NotSupportedException) { Falha.Registrar(ex); }
                finally { r.SetResult(p); }
            }) { IsBackground = true, Name = "Utilo Sound atalho" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return r.Task;
        }

        static string Alvo(string arquivo)
        {
            if (Path.GetExtension(arquivo).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var (alvo, args) = Atalho(arquivo);
                arquivo = DeVerdade(alvo, args, Directory.Exists, p => Directory.GetDirectories(p, "app-*"), File.Exists);
            }
            if (arquivo == null || !Path.GetExtension(arquivo).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(arquivo)) return null;
            // o Windows diz o caminho de verdade de um programa aberto: atalhos de sistema de arquivos não bateriam com ele
            return new FileInfo(arquivo).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(arquivo);
        }

        /// <summary>
        /// Alguns atalhos abrem um ajudante que abre o programa e fecha: o "Update.exe --processStart Discord.exe" e o
        /// "chrome_proxy.exe" dos apps instalados pelo navegador.
        /// </summary>
        internal static string DeVerdade(string alvo, string args, Func<string, bool> haPasta, Func<string, string[]> versoes, Func<string, bool> ha)
        {
            if (string.IsNullOrEmpty(alvo)) return null;
            string pasta = Path.GetDirectoryName(alvo), nome = Path.GetFileName(alvo);
            if (pasta == null) return alvo;
            if (nome.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase))
            {
                string navegador = Path.Combine(pasta, nome[..^"_proxy.exe".Length] + ".exe");
                return ha(navegador) ? navegador : alvo;
            }
            var m = Regex.Match(args ?? "", "--processStart[= ]+\"?([^\"\\s]+\\.exe)\"?", RegexOptions.IgnoreCase);
            if (!m.Success || !haPasta(pasta)) return alvo;
            string quem = Path.GetFileName(m.Groups[1].Value);
            return versoes(pasta).Select(v => Path.Combine(v, quem)).Append(Path.Combine(pasta, quem)).Where(ha)
                .OrderByDescending(x => System.Version.TryParse(Regex.Match(Path.GetFileName(Path.GetDirectoryName(x)), @"\d+(\.\d+)+").Value, out var v) ? v : new System.Version(0, 0))
                .FirstOrDefault() ?? alvo;
        }

        static (string Alvo, string Args) Atalho(string arquivo)
        {
            var l = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)l).Load(arquivo, 0);
                var alvo = new StringBuilder(1024); var args = new StringBuilder(2048);
                Marshal.ThrowExceptionForHR(l.GetPath(alvo, alvo.Capacity, IntPtr.Zero, 0));
                if (l.GetArguments(args, args.Capacity) != 0) args.Clear();
                return (Environment.ExpandEnvironmentVariables(alvo.ToString()), args.ToString());
            }
            finally { Marshal.ReleaseComObject(l); }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistFile
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string arquivo, uint modo);
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arquivo, int n, IntPtr dados, uint opcoes);
            void GetIDList(out IntPtr id);
            void SetIDList(IntPtr id);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder texto, int n);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string texto);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pasta, int n);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pasta);
            [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int n);
        }
    }
}
