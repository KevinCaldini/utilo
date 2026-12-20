using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;

namespace Utilo
{
    /// <summary>
    /// Vigia da interface: uma linha à parte pergunta à interface a cada 250 ms se ela está respondendo. Se ficar
    /// parada mais de 1,5 s, grava no registro quando parou e quanto tempo durou (para achar travamentos que só
    /// acontecem no PC de quem usa).
    /// </summary>
    static class Vigia
    {
        static long _resposta;

        public static void Start(Dispatcher ui)
        {
            var relogio = Stopwatch.StartNew();
            Interlocked.Exchange(ref _resposta, relogio.ElapsedMilliseconds);
            var th = new Thread(() =>
            {
                long parouEm = -1;
                while (true)
                {
                    Thread.Sleep(250);
                    long agora = relogio.ElapsedMilliseconds;
                    long ultima = Interlocked.Read(ref _resposta);
                    if (ui.HasShutdownStarted) return;
                    ui.BeginInvoke(DispatcherPriority.Send, new Action(() => Interlocked.Exchange(ref _resposta, relogio.ElapsedMilliseconds)));
                    long parada = agora - ultima;
                    if (parada > 1500 && parouEm < 0) { parouEm = ultima; Log.Write($"interface parada há {parada} ms"); }
                    else if (parada <= 500 && parouEm >= 0) { Log.Write($"interface voltou depois de {agora - parouEm} ms"); parouEm = -1; }
                }
            }) { IsBackground = true, Name = "Utilo.Vigia", Priority = ThreadPriority.BelowNormal };
            th.Start();
        }
    }
}
