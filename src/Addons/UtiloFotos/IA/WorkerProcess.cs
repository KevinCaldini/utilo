using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>Sem placa de vídeo, o recorte preciso não cabe na memória livre: é a vez do modo leve.</summary>
    sealed class FaltaMemoria : Exception { }

    /// <summary>
    /// Chama o Utilo.Fotos.Motor.exe, que roda a IA à parte do Utilo, e traduz o que ele diz (ver Motor/Program.cs). Acabou, a memória da IA some
    /// com ele. Cancelar encerra o processo na hora; se o Utilo cair, a entrada dele se fecha e ele acaba sozinho.
    /// </summary>
    static class WorkerProcess
    {
        static readonly string Programa = Path.Combine(Path.GetDirectoryName(typeof(WorkerProcess).Assembly.Location) ?? "", "Utilo.Fotos.Motor.exe");

        /// <returns>Verdadeiro: a placa de vídeo não deu conta e quem fez foi o processador.</returns>
        public static async Task<bool> Rodar(Modelo m, OndeAIA onde, string entrada, string mascara, string saida, int fator, IProgress<double> anda, CancellationToken fim)
        {
            string motor = onde switch { OndeAIA.Placa => "gpu", OndeAIA.Processador => "cpu", _ => "auto" };
            try { return await Uma(m, motor, entrada, mascara, saida, fator, anda, fim).ConfigureAwait(false); }
            // morreu sem se despedir: falha nativa, da IA ou do driver. No automático, começa de novo sem a placa
            catch (Caiu) when (motor == "auto") { await Uma(m, "cpu", entrada, mascara, saida, fator, anda, fim).ConfigureAwait(false); return true; }
            catch (Caiu ex) { throw new ErroDeFoto(motor == "gpu" ? "A placa de vídeo parou no meio. Em Configurações, escolha Automático ou Processador para a IA." : "A IA parou no meio. O Utilo não foi afetado; tente de novo.", ex); }
        }
        sealed class Caiu : Exception { }

        static async Task<bool> Uma(Modelo m, string motor, string entrada, string mascara, string saida, int fator, IProgress<double> anda, CancellationToken fim)
        {
            fim.ThrowIfCancellationRequested(); var i = new ProcessStartInfo(Programa) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var a in new[] { m.Qual.ToString(), m.Arquivo, m.Sha256, motor, entrada, mascara ?? "-", saida, fator.ToString(CultureInfo.InvariantCulture) }) i.ArgumentList.Add(a); using var p = new Process { StartInfo = i };
            try { p.Start(); } catch (Win32Exception ex) { Falha.Registrar(ex); throw new ErroDeFoto("Falta uma parte do Utilo Fotos, ou o antivírus a bloqueou. Instale a extensão de novo.", ex); }
            Shell.Log($"IA: {m.Id}, motor \"{motor}\", processo {p.Id}"); string falha = null; bool pronto = false, cpu = false;
            using (fim.Register(() => { try { p.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { Shell.Log("a IA já tinha acabado"); } }))
            {
                var erros = p.StandardError.ReadToEndAsync(CancellationToken.None);
                while (await p.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } l)
                {
                    if (l.Length == 0) continue; var resto = l.Length > 2 ? l[2..] : "";
                    switch (l[0]) { case 'P': if (double.TryParse(resto, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) anda?.Report(x); break; case 'E': cpu |= resto == "cpu"; break; case 'L': Shell.Log(resto); break; case 'F': falha = resto; break; case 'R': pronto = true; break; }
                }
                await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); fim.ThrowIfCancellationRequested(); if (pronto) return cpu; var e = (await erros.ConfigureAwait(false)).Trim().ReplaceLineEndings(" / "); Shell.Log($"a IA não terminou: código 0x{p.ExitCode:X8}, falha: {falha ?? "nenhuma dita"}. {(e.Length > 800 ? e[^800..] : e)}");
            }
            if (falha == null) throw new Caiu(); int k = falha.IndexOf('|'); string tipo = falha[..Math.Max(0, k)], texto = falha[(k + 1)..];
            switch (tipo)
            {
                case "espaco": throw new ErroDeFoto("Não há espaço livre no disco para a IA trabalhar.");
                case "modelo": ModelDownloadService.Remover(m); throw new ErroDeFoto("O módulo estava danificado e foi apagado. Baixe de novo.");      // o disco estragou o arquivo
                case "leve": throw new FaltaMemoria();
                case "placa": throw new ErroDeFoto("A placa de vídeo não deu conta (" + texto + "). Em Configurações, escolha Automático ou Processador para a IA.");
                case "memoria": throw new ErroDeFoto("Falta memória para a IA trabalhar nesta foto. Feche outros programas ou use uma foto menor.");
                default: throw new ErroDeFoto("A IA não conseguiu terminar. O motivo ficou no registro do Utilo.");
            }
        }
    }
}
