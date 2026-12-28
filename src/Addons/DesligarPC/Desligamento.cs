using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>
    /// O desligamento em si, pelo shutdown.exe do próprio Windows. Sem forçar, o programa com trabalho não salvo ainda pode segurá-lo, na tela em que o Windows mostra
    /// quem está impedindo. Nada fica rodando aqui depois do pedido.
    /// </summary>
    static class Desligamento
    {
        public static void Agora(bool forcar)
        {
            Shell.Log("desligando o PC" + (forcar ? ", fechando o que segurar" : ""));
            // o Windows avisa todos os programas antes de responder: fora da linha da interface
            Task.Run(() =>
            {
                try
                {
                    // o caminho inteiro: nunca um "shutdown" achado em outra pasta
                    var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shutdown.exe");
                    var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
                    foreach (var a in new[] { "/s", "/t", "0" }) i.ArgumentList.Add(a);
                    if (forcar) i.ArgumentList.Add("/f");
                    using var p = Process.Start(i);
                    if (p.WaitForExit(30_000) && p.ExitCode != 0) Shell.Log("o Windows recusou o desligamento: código " + p.ExitCode);
                }
                catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            });
        }
    }
}
