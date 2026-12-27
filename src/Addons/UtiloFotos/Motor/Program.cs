using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Utilo.Fotos.Motor.exe: faz um trabalho de IA numa foto e sai, e com ele sai da memória tudo o que a IA usou. Quem chama é a extensão
    /// (IA/WorkerProcess.cs), que lê uma linha por aviso na saída: "P 0.42" (parte feita), "E texto" (etapa), "L texto" (vai para o registro do
    /// Utilo), "R" (pronto) e "F tipo|texto" (não deu). A entrada fica aberta enquanto o Utilo quiser o trabalho: fechou, este processo acaba.
    /// </summary>
    static class Program
    {
        static readonly object _trava = new(); static StreamWriter _saida; static double _dito = -1;

        static int Main(string[] a)
        {
            _saida = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (a.Length != 8) { Dizer("F outro|argumentos"); return 2; } if (OperatingSystem.IsWindows()) SetErrorMode(0x8003);      // uma falha nativa não abre a janela "parou de funcionar"
            new Thread(Vigiar) { IsBackground = true, Name = "vigia" }.Start(); try { using var eu = Process.GetCurrentProcess(); eu.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (System.ComponentModel.Win32Exception ex) { Registro("prioridade: " + ex.Message); }
            try
            {
                Trabalhos.Fazer(a[0], Conferido(a[1], a[2]), a[3], a[4], a[5] == "-" ? null : a[5], a[6], int.Parse(a[7], CultureInfo.InvariantCulture)); using var p = Process.GetCurrentProcess(); Registro($"pronto; pico de memória deste processo: {p.PeakPagedMemorySize64 >> 20} MB"); Dizer("R"); return 0;
            }
            catch (SemMemoria) { return Falhar("leve", "sem memória para o preciso", null); }
            catch (ModeloRuim ex) { return Falhar("modelo", ex.Message, null); }
            catch (PlacaFalhou ex) { return Falhar("placa", ex.Message, null); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 112 or 39) { return Falhar("espaco", ex.Message, null); }
            catch (OutOfMemoryException ex) { return Falhar("memoria", ex.Message, ex); }
            catch (Exception ex) { return Falhar("outro", ex.GetType().Name + ": " + ex.Message, ex); }
        }

        static byte[] Conferido(string arquivo, string sha) { var b = File.ReadAllBytes(arquivo); return Convert.ToHexString(SHA256.HashData(b)).Equals(sha, StringComparison.OrdinalIgnoreCase) ? b : throw new ModeloRuim(Path.GetFileName(arquivo)); }
        static int Falhar(string tipo, string texto, Exception ex) { if (ex != null) Registro("falhou: " + ex); Dizer("F " + tipo + "|" + texto); return 10; }
        // o Utilo pode ter fechado a leitura agora mesmo: a Vigiar encerra em seguida
        static void Dizer(string l) { l = l.Replace("\r", "").Replace("\n", " "); lock (_trava) try { _saida.WriteLine(l); } catch (IOException) { } }
        public static void Registro(string t) => Dizer("L " + t);
        public static void Etapa(string t) => Dizer("E " + t);
        public static void Andar(double p) { if (Math.Abs(p - _dito) < 0.004 && p < 1) return; _dito = p; Dizer("P " + p.ToString("0.0000", CultureInfo.InvariantCulture)); }
        static void Vigiar() { using var e = Console.OpenStandardInput(); var b = new byte[16]; try { while (e.Read(b, 0, b.Length) > 0) { } } catch (IOException) { } Process.GetCurrentProcess().Kill(); }
        [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint m);
    }

    /// <summary>O arquivo do modelo não é o que foi conferido ao baixar.</summary>
    sealed class ModeloRuim : Exception { public ModeloRuim(string m) : base(m) { } }
    /// <summary>A placa de vídeo não deu conta, e a pessoa pediu só ela.</summary>
    sealed class PlacaFalhou : Exception { public PlacaFalhou(string m, Exception e) : base(m, e) { } }
}

// a OnnxNative.cs é a do Utilo Faixas, e o registro dela sai por aqui
namespace Utilo.Addons.Faixas { static class Registro { public static void Log(string t) => Fotos.Program.Registro(t); } }
