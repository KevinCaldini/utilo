using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O motor do Utilo Record. Recebe um pedido em JSON por linha na entrada e responde na saída. Entrada fechada quer dizer que o Utilo saiu: a
    /// gravação é fechada direito, o arquivo é embalado e o programa acaba sozinho.
    /// </summary>
    static class Program
    {
        [MTAThread]
        static int Main(string[] args)
        {
            string Arg(string n, string padrao) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : padrao; }
            AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Fala.Falha("fim inesperado", ex); };
            SetProcessDpiAwarenessContext(-4);
            try { Ff.Preparar(Arg("--ffmpeg", AppContext.BaseDirectory)); }
            catch (Exception ex) when (ex is DllNotFoundException or NotSupportedException or EntryPointNotFoundException) { Fala.Falha("FFmpeg", ex); Fala.Dizer(new { e = "erro", texto = "Faltam arquivos do Utilo Record. Instale a extensão de novo." }); return 2; }

            System.Threading.Tasks.Task.Run(Gpu.Aquecer);
            using var g = new Gravador(Arg("--mural", "UtiloRecord"), Arg("--pasta", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Record")));
            var laco = new Thread(g.Rodar) { Name = "motor", Priority = ThreadPriority.AboveNormal }; laco.SetApartmentState(ApartmentState.MTA); laco.Start();
            Fala.Dizer(new { e = "pronto" });

            using var entrada = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            while (entrada.ReadLine() is { } l)
            {
                if (l.Length == 0) continue;
                try
                {
                    using var d = JsonDocument.Parse(l); var r = d.RootElement;
                    bool Sim() => r.TryGetProperty("on", out var x) && x.GetBoolean();
                    int Num(string n) => r.TryGetProperty(n, out var x) ? x.GetInt32() : 0;
                    switch (r.GetProperty("c").GetString())
                    {
                        case "ajustes": g.Ajustar(r.GetProperty("a").Deserialize<Ajustes>()); break;
                        case "previa": g.Previa(Sim(), Num("w"), Num("h")); break;
                        case "ensaiar": g.Ensaiar(r.GetProperty("de").GetString()); break;
                        case "gravar": g.Gravar(); break;
                        case "parar": g.Parar(); break;
                        case "pausar": g.Pausar(Sim()); break;
                        case "replay": g.LigarReplay(Sim()); break;
                        case "salvarReplay": g.SalvarReplay(); break;
                        case "foto": g.Fotografar(); break;
                        case "testar": g.Testar(); break;
                        case "aparelhos": g.Listar(); break;
                        case "recuperar": g.Recuperar(r.GetProperty("mkv").GetString()); break;
                    }
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException) { Fala.Falha("pedido", ex); }
            }
            g.Sair(); laco.Join();
            return 0;      // as linhas que ainda embalam um arquivo não são de fundo: o programa espera por elas
        }

        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(nint v);
    }
}
