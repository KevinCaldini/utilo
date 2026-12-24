using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Utilo.Faixas.Motor.exe: separa uma música e sai. Quem chama é a extensão (WorkerProcess.cs), que lê uma linha por aviso na saída:
    /// "P 0.42" (parte feita), "E texto" (etapa), "L texto" (vai para o registro do Utilo), "R" (pronto) e "F tipo|texto" (não deu).
    /// A entrada fica aberta enquanto o Utilo quiser a separação: fechou, porque ele cancelou ou caiu, este processo acaba na hora.
    /// </summary>
    static class Program
    {
        static readonly object _trava = new();
        static StreamWriter _saida;

        static int Main(string[] a)
        {
            SetErrorMode(0x8003);       // uma falha nativa não abre a janela "parou de funcionar"
            _saida = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (a.Length != 6) { Dizer("F outro|argumentos"); return 2; }
            new Thread(Vigiar) { IsBackground = true, Name = "vigia" }.Start();
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception) { Registro.Log("prioridade: " + ex.Message); }
            try
            {
                Separacao.Fazer(a[0], a[1], a[2], a[3], int.Parse(a[4]), a[5]);
                using var p = Process.GetCurrentProcess();
                Registro.Log($"pronto; pico de memória deste processo: {p.PeakPagedMemorySize64 >> 20} MB");
                Dizer("R");
                return 0;
            }
            catch (Decodificador.SemSuporte ex) { return Falhar("arquivo", ex.Message, ex.InnerException); }
            catch (ModeloRuim ex) { return Falhar("modelo", ex.Message, null); }
            catch (PlacaFalhou ex) { return Falhar("placa", ex.Message, null); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 112 or 39) { return Falhar("espaco", ex.Message, null); }
            catch (Exception ex) { return Falhar("outro", ex.GetType().Name + ": " + ex.Message, ex); }
        }

        static int Falhar(string tipo, string texto, Exception ex)
        {
            if (ex != null) Registro.Log("falhou: " + ex);
            Dizer("F " + tipo + "|" + texto);
            return 10;
        }

        public static void Dizer(string linha)
        {
            linha = linha.Replace("\r", "").Replace("\n", " ");
            // o Utilo pode ter fechado a leitura agora mesmo: a Vigiar encerra em seguida
            lock (_trava) try { _saida.WriteLine(linha); } catch (IOException) { }
        }

        static double _dito = -1;
        /// <summary>De 0 a 1. Só avisa quando muda o bastante para se ver.</summary>
        public static void Andar(double p) { if (Math.Abs(p - _dito) < 0.002 && p < 1) return; _dito = p; Dizer("P " + p.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)); }
        public static void Etapa(string t) => Dizer("E " + t);

        static void Vigiar()
        {
            using var e = Console.OpenStandardInput();
            var b = new byte[16];
            try { while (e.Read(b, 0, b.Length) > 0) { } } catch (IOException) { }
            // sem esperar a placa de vídeo nem apagar nada: quem chamou limpa a pasta
            Process.GetCurrentProcess().Kill();
        }

        [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint m);
    }

    /// <summary>O registro do Utilo é de um processo só: daqui, as linhas vão pela saída.</summary>
    static class Registro { public static void Log(string t) => Program.Dizer("L " + t); }

    /// <summary>O arquivo do modelo não é o que foi conferido ao baixar.</summary>
    sealed class ModeloRuim : Exception { public ModeloRuim(string m) : base(m) { } }
    /// <summary>A placa de vídeo não deu conta, e a pessoa pediu só ela.</summary>
    sealed class PlacaFalhou : Exception { public PlacaFalhou(string m, Exception e) : base(m, e) { } }
}
