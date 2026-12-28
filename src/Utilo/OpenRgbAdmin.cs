using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// O OpenRGB como administrador, com uma permissão só: as memórias RAM ficam num barramento que o Windows fecha a programas comuns. No clique da
    /// pessoa, um Utilo ajudante elevado cria uma tarefa do Agendador com o privilégio mais alto ("HighestAvailable") que abre o OpenRGB e mais nada. Daí
    /// em diante o Utilo comum só manda a tarefa rodar, e o Windows não pergunta de novo. O Utilo mesmo nunca roda elevado: isso quebraria o início
    /// rápido, o arrastar de arquivos e a conversa com o Explorador.
    ///
    /// Uma tarefa dessas não pode virar porta de entrada para outro programa ganhar administrador:
    /// - só serve um OpenRGB dentro de Arquivos de Programas, onde um programa comum não troca o .exe;
    /// - as configurações dele ficam numa pasta também protegida (<see cref="Dados"/>), porque o OpenRGB carrega plugins, que são DLLs, da pasta delas;
    /// - a conta pode rodar, ler e apagar a tarefa, nunca mudá-la.
    /// </summary>
    static class OpenRgbAdmin
    {
        public const string Argumento = "--openrgb-admin";
        /// <summary>O que a extensão recebe de volta. Os números estão combinados com o OpenRgbApp dela.</summary>
        enum Resultado { Pronto = 0, Falhou = 1, Recusou = 2, OutraConta = 3, LugarInseguro = 4 }

        const string Prefixo = "Utilo - OpenRGB como administrador ";
        /// <summary>Mudou algo na tarefa: suba, e a pessoa autoriza de novo.</summary>
        const string Versao = "1";
        const int NaoExiste = unchecked((int)0x80070002);

        static string Sid { get { using var eu = WindowsIdentity.GetCurrent(); return eu.User.Value; } }
        static string Dados => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Utilo", "OpenRGB");
        static string Linha => $"--config \"{Dados}\" --server --startminimized";

        /// <summary>
        /// O pedido da extensão Utilo RGB, sempre fora da linha da interface: "ver" (0: autorizado), "ligar" (o Windows pede a permissão), "abrir" e "desligar".
        /// </summary>
        public static int Pedir(string o, string exe)
        {
            try
            {
                dynamic t = o == "ligar" ? null : Tarefa();
                switch (o)
                {
                    case "ver": return (int)(t != null && Serve(t, exe) ? Resultado.Pronto : Resultado.Falhou);
                    case "ligar": return LugarSeguro(exe) ? Ajudante("ligar", exe) : (int)Resultado.LugarInseguro;
                    case "abrir":
                        if (t == null || !Serve(t, exe)) return (int)Resultado.Falhou;
                        t.Run(null);
                        return (int)Resultado.Pronto;
                    case "desligar":
                        if (t == null) return (int)Resultado.Pronto;
                        try { Pasta().DeleteTask(Prefixo + Sid, 0); return (int)Resultado.Pronto; }
                        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException) { Falha.Registrar(ex); return Ajudante("desligar", ""); }
                    default: return (int)Resultado.Falhou;
                }
            }
            // Agendador desligado ou proibido pela empresa: a extensão segue como antes, sem as memórias
            catch (Exception ex) { Falha.Registrar(ex); return (int)Resultado.Falhou; }
        }

        static int Ajudante(string o, string exe)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"{Argumento} {o} {Sid} \"{exe}\"") { UseShellExecute = true, Verb = "runas" });
                if (p == null || !p.WaitForExit(60_000)) return (int)Resultado.Falhou;
                return Enum.IsDefined((Resultado)p.ExitCode) ? p.ExitCode : (int)Resultado.Falhou;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return (int)Resultado.Recusou; }
        }

        // ---------------- o ajudante elevado ----------------

        /// <summary>"Utilo.exe --openrgb-admin ligar|desligar SID caminho": faz e sai, sem janela.</summary>
        public static int Executar(string[] a)
        {
            Shell.LogName = "rgb";
            try
            {
                if (a.Length < 2) return (int)Resultado.Falhou;
                // quem não é administrador digita a senha de outro, e a tarefa nasceria na conta errada
                if (a[1] != Sid) { Shell.Log("OpenRGB como administrador: a permissão veio de outra conta"); return (int)Resultado.OutraConta; }
                if (a[0] == "desligar") { Apagar(Prefixo + Sid); return (int)Resultado.Pronto; }
                var exe = a.Length > 2 ? a[2] : "";
                if (a[0] != "ligar" || !LugarSeguro(exe)) return (int)Resultado.LugarInseguro;
                Preparar();
                // o usuário só lê, roda e apaga (FR, FX e SD); mudar a tarefa é coisa de administrador
                Pasta().RegisterTask(Prefixo + Sid, Xml(exe), 6 /*criar ou atualizar*/, null, null, 3 /*só com a pessoa conectada*/, $"D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;FRFXSD;;;{Sid})");
                Shell.Log("OpenRGB como administrador: tarefa criada");
                return (int)Resultado.Pronto;
            }
            catch (Exception ex) { Falha.Registrar(ex); return (int)Resultado.Falhou; }
        }

        /// <summary>Na desinstalação, já elevado: a tarefa de todas as contas e a pasta das configurações.</summary>
        public static void Desfazer()
        {
            dynamic pasta = Pasta();
            var nomes = new System.Collections.Generic.List<string>();
            foreach (dynamic t in pasta.GetTasks(1))
            {
                if (!((string)t.Name).StartsWith(Prefixo, StringComparison.Ordinal)) continue;
                nomes.Add((string)t.Name);
                t.Stop(0);      // o OpenRGB aberto por ela prenderia a pasta
            }
            foreach (var n in nomes) Apagar(n);
            if (nomes.Count > 0) Shell.Log("OpenRGB como administrador: tarefa apagada");
            if (Directory.Exists(Dados)) Directory.Delete(Dados, true);
        }

        static void Apagar(string nome)
        {
            try { Pasta().DeleteTask(nome, 0); }
            catch (Exception ex) when (ex.HResult == NaoExiste) { }     // já não havia: é o que se queria
        }

        /// <summary>A pasta nasce com as escolhas que a pessoa já tinha no OpenRGB (LEDs, perfis), só arquivos de dados: nunca os plugins.</summary>
        static void Preparar()
        {
            if (File.Exists(Path.Combine(Dados, "OpenRGB.json"))) return;
            Directory.CreateDirectory(Dados);
            var antes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRGB");
            if (!Directory.Exists(antes)) return;
            foreach (var f in new DirectoryInfo(antes).EnumerateFiles().Where(f => f.Extension.ToLowerInvariant() is ".json" or ".ors" or ".orp" && f.Length < 4 << 20 && !f.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                f.CopyTo(Path.Combine(Dados, f.Name), true);
        }

        // ---------------- a tarefa ----------------

        static dynamic Pasta()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            s.Connect();
            return s.GetFolder("\\");
        }

        static dynamic Tarefa()
        {
            try { return Pasta().GetTask(Prefixo + Sid); }
            catch (Exception ex) when (ex.HResult == NaoExiste) { return null; }
        }

        /// <summary>É a nossa, ligada, desta versão e para o OpenRGB que está instalado agora.</summary>
        static bool Serve(dynamic t, string exe)
        {
            dynamic d = t.Definition, acao = d.Actions[1];
            return (bool)t.Enabled && (int)d.Principal.RunLevel == 1 && (string)d.RegistrationInfo.Version == Versao && (string)acao.Arguments == Linha
                && string.Equals((string)acao.Path, exe, StringComparison.OrdinalIgnoreCase) && LugarSeguro(exe);
        }

        static bool LugarSeguro(string exe)
        {
            if (string.IsNullOrEmpty(exe) || !Path.IsPathFullyQualified(exe)) return false;
            var f = Path.GetFullPath(exe);
            return Path.GetFileName(f).Equals("OpenRGB.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(f)
                && new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath)
                    .Any(p => p.Length > 0 && f.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Sem disparo próprio: é o Utilo que a chama, ao abrir com uma luz em uso ou com a janela do Utilo RGB.</summary>
        static string Xml(string exe) => $"""
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Version>{Versao}</Version><Description>Abre o OpenRGB como administrador para o Utilo RGB alcançar a luz das memórias RAM.</Description></RegistrationInfo>
              <Principals><Principal id="Pessoa"><UserId>{Sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Pessoa"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{SecurityElement.Escape(Linha)}</Arguments><WorkingDirectory>{SecurityElement.Escape(Path.GetDirectoryName(exe))}</WorkingDirectory></Exec></Actions>
            </Task>
            """;
    }
}
