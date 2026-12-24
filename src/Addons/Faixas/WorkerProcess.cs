using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Chama o Utilo.Faixas.Motor.exe, que faz a separação à parte do Utilo, e traduz o que ele diz: uma linha por aviso (ver Motor/Program.cs).
    /// Cancelar encerra o processo na hora. Se o Utilo fechar ou cair, a entrada dele se fecha e ele acaba sozinho.
    /// </summary>
    static class WorkerProcess
    {
        /// <summary>Não deu, com um texto para mostrar. <see cref="NoProcessador"/>: vale tentar de novo sem a placa de vídeo.</summary>
        public class Falhou : Exception { public bool NoProcessador { get; init; } public Falhou(string m) : base(m) { } }
        /// <summary>O processo morreu sem se despedir: falha nativa, da IA ou do driver.</summary>
        public sealed class Caiu : Falhou { public Caiu() : base("A separação parou por uma falha na IA ou no driver da placa de vídeo. O Utilo não foi afetado.") { } }

        static readonly string Programa = Path.Combine(Path.GetDirectoryName(typeof(WorkerProcess).Assembly.Location) ?? "", "Utilo.Faixas.Motor.exe");

        public static async Task Rodar(string arquivo, string obra, Modelo m, string motor, IProgress<StemSeparationService.Etapa> diz, CancellationToken fim)
        {
            fim.ThrowIfCancellationRequested();
            var i = new ProcessStartInfo(Programa) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var a in new[] { arquivo, obra, m.Arquivo, m.Sha256, m.Faixas.ToString(CultureInfo.InvariantCulture), motor }) i.ArgumentList.Add(a);
            using var p = new Process { StartInfo = i };
            try { p.Start(); }
            catch (Win32Exception ex) { Falha.Registrar(ex); throw new Falhou("Falta uma parte do Utilo Faixas, ou o antivírus a bloqueou. Instale a extensão de novo."); }
            Shell.Log($"separação em {m.Faixas} faixas, motor \"{motor}\", processo {p.Id}");

            string falha = null, etapa = ""; double parte = 0; bool pronto = false;
            using (fim.Register(() => Encerrar(p)))
            {
                var erros = p.StandardError.ReadToEndAsync(CancellationToken.None);
                while (await p.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } l)
                {
                    if (l.Length == 0) continue;
                    var resto = l.Length > 2 ? l[2..] : "";
                    switch (l[0])
                    {
                        case 'P': if (double.TryParse(resto, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) parte = x; diz.Report(new(etapa, parte)); break;
                        case 'E': etapa = resto; diz.Report(new(etapa, parte)); break;
                        case 'L': Shell.Log(resto); break;
                        case 'F': falha = resto; break;
                        case 'R': pronto = true; break;
                    }
                }
                await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                fim.ThrowIfCancellationRequested();
                if (pronto) return;
                Shell.Log($"a separação não terminou: código 0x{p.ExitCode:X8}, {parte:P0} feito, motor \"{motor}\", falha: {falha ?? "nenhuma dita"}. {Final(await erros.ConfigureAwait(false))}");
            }
            if (falha == null) throw new Caiu { NoProcessador = motor != "cpu" };
            int k = falha.IndexOf('|'); string tipo = falha[..Math.Max(0, k)], texto = falha[(k + 1)..];
            switch (tipo)
            {
                case "arquivo": throw new Falhou(texto);
                case "espaco": throw new Falhou("Não há espaço livre no disco para separar esta música.");
                case "modelo":
                    // o disco estragou o arquivo: sem ele, a próxima tentativa baixa de novo
                    ModelDownloadService.Remover(m);
                    throw new Falhou("O arquivo do modelo de IA estava danificado e foi apagado. Abra a música de novo para baixar outro.");
                case "placa": throw new Falhou("A placa de vídeo não conseguiu separar esta música (" + texto + ").") { NoProcessador = true };
                default: throw new Falhou("Não deu para separar esta música. O motivo ficou no registro do Utilo.") { NoProcessador = motor != "cpu" };
            }
        }

        static void Encerrar(Process p)
        {
            try { p.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* já tinha acabado */ }
        }

        static string Final(string erros) { erros = erros.Trim().Replace("\r", "").Replace("\n", " / "); return erros.Length <= 800 ? erros : "..." + erros[^800..]; }
    }
}
