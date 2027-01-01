using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Utilo.Addons;
using Utilo.Addons.Caixas;
using Utilo.Addons.Cursores;

namespace Utilo
{
    /// <summary>
    /// "Utilo.exe --limpar": desfaz o que o Utilo deixou no Windows desta conta. O desinstalador chama antes de apagar os
    /// programas. Nada aqui carrega extensões, mostra janela ou depende de elas estarem instaladas.
    ///
    /// O desinstalador roda como administrador, e esse administrador pode ser OUTRA conta (quem não é administrador digita a
    /// senha de um). HKEY_CURRENT_USER e a Área de Trabalho seriam os dele. Por isso, elevado, este modo só pede ao Explorer,
    /// que roda como a pessoa, para abrir outro "Utilo.exe --limpar" sem elevação, e espera a resposta por um pipe. Sem o
    /// Explorer, limpa com a permissão atual só se a conta for a mesma da sessão do Windows; se não for, não mexe em nada.
    ///
    /// Código de saída (somados): 0 tudo limpo; 1 ficaram arquivos em .caixas; 2 cursores ou registro não voltaram;
    /// 4 a pessoa da sessão não é a conta que desinstala; 8 a limpeza não rodou ou não terminou.
    /// </summary>
    static class Limpar
    {
        const int Arquivos = 1, Sistema = 2, OutraConta = 4, NaoRodou = 8;
        // somados ficam abaixo do limite de 120 s do instalador
        const int EsperaAbrir = 20_000, EsperaLimpar = 80_000;

        public static int Executar(string[] args, bool elevado)
        {
            Shell.LogName = "limpar";
            try
            {
                if (args.Length >= 2 && args[0] == "--resposta") return Atender(args[1]);
                if (!elevado) return Agora();
                // só um administrador vê a tarefa das outras contas e apaga a pasta protegida
                try { OpenRgbAdmin.Desfazer(); } catch (Exception ex) { Shell.Log("OpenRGB como administrador: " + ex.Message); }
                if (PeloExplorer() is int codigo) return codigo;
                if (!ContaDaSessao())
                {
                    Shell.Log("o Explorer não abriu a limpeza e a sessão é de outra conta: nada foi mexido");
                    return OutraConta | NaoRodou;
                }
                Shell.Log("o Explorer não abriu a limpeza: usando a permissão atual (mesma conta)");
                return Agora();
            }
            catch (Exception ex) { Shell.Log("falhou: " + ex); return NaoRodou; }
        }

        // ---------------- a limpeza ----------------

        /// <summary>Cada passo é independente: a falha de um não impede os outros.</summary>
        static int Agora()
        {
            // com o Utilo aberto, as extensões poriam tudo de volta. Também impede que ele abra durante a limpeza
            using var utilo = Reservar();
            if (utilo == null) { Shell.Log("o Utilo está aberto: feche antes de limpar"); return NaoRodou; }

            int codigo = 0;
            void Passo(string nome, int erro, Action a)
            {
                try { a(); }
                catch (Exception ex) { codigo |= erro; Shell.Log(nome + ": " + ex.Message); }
            }
            Passo("arquivos das Pastas", Arquivos, () =>
            {
                var r = Restaurar.Tudo();
                if (r.Ficaram.Count > 0) codigo |= Arquivos;
                Shell.Log($"arquivos das Pastas: {r.Movidos} de volta, {r.Ficaram.Count} ficaram");
            });
            Passo("cursores", Sistema, () =>
            {
                if (!Originais.Restaurar()) return;
                if (!Originais.Recarregar(avisar: false)) Shell.Log("recarregar cursores: " + Marshal.GetLastWin32Error());
                Shell.Log("cursores de antes de volta");
            });
            Passo("menu Novo", Sistema, NewMenu.Unregister);
            // sem o Utilo, os cabos voltam a ter os nomes da VB-Audio e a CABLE In 16ch volta a aparecer (em outro processo: veja NomesDoCabo)
            Passo("cabos da VB-Audio", 0, () => Shell.Log("cabos da VB-Audio: " + Task.Run(() => NomesDoCabo.Pedir(NomesDoCabo.Pedido.Originais, false, CancellationToken.None)).GetAwaiter().GetResult()));
            foreach (var chave in new[] { @"Software\Classes\*\shell\UtiloNota", @"Software\Classes\Directory\shell\UtiloNota", @"Software\Utilo" })
                Passo(chave, Sistema, () => Registry.CurrentUser.DeleteSubKeyTree(chave, false));
            Passo("iniciar com o Windows", Sistema, Inicio.Desfazer);
            Shell.Log("terminou com o código " + codigo);
            return codigo;
        }

        static Mutex Reservar()
        {
            try
            {
                var m = new Mutex(false, App.ResidentMutex);
                try { if (m.WaitOne(3000)) return m; }
                catch (AbandonedMutexException) { return m; }
                m.Dispose();
            }
            catch (UnauthorizedAccessException ex) { Falha.Registrar(ex); } // Utilo aberto como administrador
            return null;
        }

        // ---------------- do administrador para a pessoa ----------------

        /// <summary>Lado elevado. Nulo se o Explorer não abriu nada: aí é seguro limpar por aqui, porque o outro lado só começa
        /// depois de conectar neste pipe.</summary>
        static int? PeloExplorer()
        {
            var nome = "Utilo.Limpar." + Guid.NewGuid().ToString("N");
            // o outro lado pode ser outra conta: aceita quem está usando o PC. Só passam por aqui o SID e o código
            var acesso = new PipeSecurity();
            using var eu = WindowsIdentity.GetCurrent();
            acesso.AddAccessRule(new PipeAccessRule(eu.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            using var pipe = NamedPipeServerStreamAcl.Create(nome, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, acesso);

            try { AbrirPeloExplorer("--limpar --resposta " + nome); }
            catch (Exception ex) { Shell.Log("abrir pelo Explorer: " + ex.Message); return null; }

            using (var limite = new CancellationTokenSource(EsperaAbrir))
            {
                try { pipe.WaitForConnectionAsync(limite.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { Shell.Log("o Explorer não abriu a limpeza a tempo"); return null; }
            }
            using (var limite = new CancellationTokenSource(EsperaLimpar))
            {
                try
                {
                    using var r = new StreamReader(pipe, Encoding.UTF8);
                    var partes = (r.ReadLineAsync(limite.Token).AsTask().GetAwaiter().GetResult() ?? "").Split('|');
                    if (partes.Length != 2 || !int.TryParse(partes[1], out int codigo)) return NaoRodou;
                    return codigo | (partes[0] == eu.User.Value ? 0 : OutraConta);
                }
                catch (OperationCanceledException) { Shell.Log("a limpeza não terminou a tempo"); return NaoRodou; }
            }
        }

        /// <summary>Lado da pessoa, aberto pelo Explorer: conecta primeiro; sem ninguém esperando, não faz nada.</summary>
        static int Atender(string nome)
        {
            using var pipe = new NamedPipeClientStream(".", nome, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification);
            try { pipe.Connect(3000); }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { Shell.Log("o desinstalador não está esperando: " + ex.Message); return NaoRodou; }
            int codigo = NaoRodou;
            try { codigo = Agora(); }
            catch (Exception ex) { Shell.Log("falhou: " + ex); }
            // o desinstalador apaga a pasta do registro (logs) assim que recebe a resposta
            RegistroDisco.Descarregar();
            using var eu = WindowsIdentity.GetCurrent();
            var b = Encoding.UTF8.GetBytes(eu.User.Value + "|" + codigo + "\n");
            try { pipe.Write(b, 0, b.Length); pipe.Flush(); } catch (IOException) { } // o desinstalador desistiu de esperar
            return codigo;
        }

        /// <summary>Pede à Área de Trabalho (objeto COM do Explorer) para abrir o Utilo: ele nasce com a conta e a permissão do
        /// Explorer, não com as deste processo.</summary>
        static void AbrirPeloExplorer(string args)
        {
            dynamic area = Shell.ActiveView(IntPtr.Zero, ExplorerKind.Desktop);
            if (area == null) throw new InvalidOperationException("a Área de Trabalho do Explorer não respondeu");
            area.Document.Application.ShellExecute(Environment.ProcessPath, args, Path.GetDirectoryName(Environment.ProcessPath), "open", 0);
        }

        /// <summary>A conta deste processo é a que entrou nesta sessão do Windows?</summary>
        static bool ContaDaSessao()
        {
            var usuario = DaSessao(5 /*WTSUserName*/);
            return !string.IsNullOrEmpty(usuario)
                && string.Equals(usuario, Environment.UserName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(DaSessao(7 /*WTSDomainName*/), Environment.UserDomainName, StringComparison.OrdinalIgnoreCase);
        }

        static string DaSessao(int campo)
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1 /*WTS_CURRENT_SESSION*/, campo, out var p, out _)) return null;
            try { return Marshal.PtrToStringUni(p); }
            finally { WTSFreeMemory(p); }
        }

        [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
        static extern bool WTSQuerySessionInformation(IntPtr servidor, int sessao, int campo, out IntPtr dados, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
    }
}
