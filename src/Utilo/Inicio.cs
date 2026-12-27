using System;
using System.Security;
using System.Security.Principal;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Utilo
{
    /// <summary>
    /// Abrir com o Windows. No início rápido, uma tarefa do Agendador presa ao logon desta conta: começa junto com a área de
    /// trabalho, sem administrador, sem a espera que o Windows impõe aos programas da chave Run. Sem o início rápido (ou se o
    /// Windows recusar a tarefa), a chave Run de sempre. Nunca as duas, para não abrir dois Utilos.
    /// </summary>
    static class Inicio
    {
        /// <summary>O que o Windows passa ao abrir no logon: só a bandeja e os atalhos, o resto entra aos poucos.</summary>
        public const string Argumento = "--background";
        const string Valor = "Utilo";
        const string Aprovadas = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        /// <summary>Mudou algo na tarefa (disparo, limites): suba, e a de quem já tem é refeita.</summary>
        const string Versao = "1";

        static readonly object _vez = new();
        static Task _fila = Task.CompletedTask;
        static (bool, bool)? _feito;

        /// <summary>
        /// Deixa o Windows de acordo com as configurações, fora da linha da interface e só se algo mudou.
        /// pelaPessoa: ela acabou de mexer na opção, então vale por cima de um "Desativado" antigo nas configurações do Windows.
        /// </summary>
        public static void Acertar(Settings st, bool pelaPessoa = false)
        {
            var quer = (st.StartWithWindows, st.InicioRapido);
            lock (_vez)
            {
                if (_feito == quer && !pelaPessoa) return;
                _feito = quer;
                _fila = _fila.ContinueWith(_ =>
                {
                    try { Aplicar(quer.StartWithWindows, quer.InicioRapido, pelaPessoa); }
                    catch (Exception ex) { Log.Write("iniciar com o Windows: " + ex.Message); }
                }, TaskScheduler.Default);
            }
        }

        static void Aplicar(bool ligado, bool rapido, bool pelaPessoa)
        {
            if (!ligado) { Desfazer(); return; }
            if (pelaPessoa) Reaprovar();
            // desligado em Configurações > Aplicativos > Inicialização: a tarefa passaria por cima dessa escolha
            bool recusado = !pelaPessoa && DesativadoNoWindows();
            // aberto como administrador, a tarefa nasceria dele e depois o Utilo comum não conseguiria mexer nela
            if (rapido && !recusado && (App.IsElevated ? ExisteTarefa() : CriarTarefa())) { TirarDaRun(); return; }
            if (!rapido || recusado) ApagarTarefa();
            using var k = Registry.CurrentUser.CreateSubKey(App.RunKey);
            var linha = $"\"{Environment.ProcessPath}\" {Argumento}";
            if (k.GetValue(Valor) as string != linha) k.SetValue(Valor, linha);
        }

        /// <summary>Tira tudo (desligado nas configurações ou desinstalação).</summary>
        public static void Desfazer()
        {
            ApagarTarefa();
            TirarDaRun();
        }

        static void TirarDaRun()
        {
            using var k = Registry.CurrentUser.OpenSubKey(App.RunKey, true);
            k?.DeleteValue(Valor, false);
        }

        static bool DesativadoNoWindows()
        {
            using var k = Registry.CurrentUser.OpenSubKey(Aprovadas);
            return k?.GetValue(Valor) is byte[] { Length: > 0 } b && (b[0] & 1) == 1;
        }

        static void Reaprovar()
        {
            using var k = Registry.CurrentUser.OpenSubKey(Aprovadas, true);
            k?.DeleteValue(Valor, false);
        }

        // ---------------- a tarefa ----------------

        const int NaoExiste = unchecked((int)0x80070002);
        static string Sid { get { using var eu = WindowsIdentity.GetCurrent(); return eu.User.Value; } }
        // o nome leva a conta: o Agendador é um só para todas as contas do PC
        static string Nome => "Utilo - Iniciar com o Windows " + Sid;

        static dynamic Pasta()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            s.Connect();
            return s.GetFolder("\\");
        }

        static dynamic Tarefa(dynamic pasta)
        {
            try { return pasta.GetTask(Nome); }
            catch (Exception ex) when (ex.HResult == NaoExiste) { return null; }
        }

        static bool ExisteTarefa()
        {
            try { return Tarefa(Pasta()) != null; }
            catch (Exception ex) { Log.Write("início rápido (procurar): " + ex.Message); return false; }
        }

        static bool CriarTarefa()
        {
            try
            {
                dynamic pasta = Pasta();
                dynamic atual = Tarefa(pasta);
                if (atual != null)
                {
                    dynamic acao = atual.Definition.Actions[1];
                    if ((string)atual.Definition.RegistrationInfo.Version == Versao && (string)acao.Arguments == Argumento
                        && string.Equals((string)acao.Path, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return true;
                }
                pasta.RegisterTask(Nome, Xml(Environment.ProcessPath, Sid), 6 /*criar ou atualizar*/, null, null, 3 /*só com a pessoa conectada*/, null);
                Log.Write("início rápido: tarefa " + (atual == null ? "criada" : "atualizada"));
                return true;
            }
            catch (Exception ex)
            {
                // Agendador desligado ou proibido pela empresa: a chave Run continua servindo
                Log.Write($"início rápido: o Windows recusou a tarefa (0x{ex.HResult:X8}), ficou a chave Run: {ex.Message}");
                return false;
            }
        }

        static void ApagarTarefa()
        {
            try
            {
                dynamic pasta = Pasta();
                if (Tarefa(pasta) != null) pasta.DeleteTask(Nome, 0);
            }
            catch (Exception ex) { Log.Write("início rápido (apagar): " + ex.Message); }
        }

        /// <summary>Só no logon desta conta, sem permissão a mais, também na bateria, sem limite de tempo e em prioridade normal.</summary>
        static string Xml(string exe, string sid) => $"""
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Version>{Versao}</Version><Description>Abre o Utilo na bandeja junto com o Windows.</Description></RegistrationInfo>
              <Triggers><LogonTrigger><UserId>{sid}</UserId></LogonTrigger></Triggers>
              <Principals><Principal id="Pessoa"><UserId>{sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Pessoa"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{Argumento}</Arguments></Exec></Actions>
            </Task>
            """;
    }
}
