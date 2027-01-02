using System;
using System.IO;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace Utilo.Addons.Record
{
    /// <summary>Uma chamada do FFmpeg que não deu certo.</summary>
    sealed class FfErro : Exception { public int Codigo { get; } public FfErro(string onde, int c) : base(onde + ": " + Ff.Texto(c)) { Codigo = c; } }

    /// <summary>O FFmpeg: abrir as DLLs, erros e opções. As DLLs do pacote são as LGPL; as do x264 (GPL) ficam noutra pasta, só se a pessoa baixar.</summary>
    static unsafe class Ff
    {
        static av_log_set_callback_callback _registro;      // o FFmpeg guarda o ponteiro: a delegada não pode ser recolhida
        static string _ultima;

        public static void Preparar(string pasta)
        {
            // a avdevice puxa a avfilter e as outras: com a pasta na lista, o Windows acha todas
            SetDllDirectory(pasta);
            Environment.SetEnvironmentVariable("SVT_LOG", "1");
            ffmpeg.RootPath = pasta;
            DynamicallyLoadedBindings.Initialize();
            ffmpeg.avdevice_register_all();
            _registro = Registrar;
            ffmpeg.av_log_set_level(ffmpeg.AV_LOG_WARNING);
            ffmpeg.av_log_set_callback(_registro);
        }

        static void Registrar(void* de, int nivel, string formato, byte* args)
        {
            if (nivel > ffmpeg.AV_LOG_WARNING) return;
            const int n = 1024; var b = stackalloc byte[n]; int prefixo = 1;
            ffmpeg.av_log_format_line(de, nivel, formato, args, b, n, &prefixo);
            var t = Marshal.PtrToStringUTF8((IntPtr)b)?.Trim();
            if (string.IsNullOrEmpty(t) || t == _ultima || t.Contains("Could not enumerate") || t.Contains("[OpenH264]")) return;      // sem webcam não é erro
            _ultima = t;
            Fala.Registro("ffmpeg: " + t);
        }

        public static string Texto(int c)
        {
            const int n = 256; var b = stackalloc byte[n];
            ffmpeg.av_strerror(c, b, n);
            return Marshal.PtrToStringUTF8((IntPtr)b) + " (" + c + ")";
        }

        public static int Ok(int c, string onde) => c < 0 ? throw new FfErro(onde, c) : c;

        /// <summary>Opção própria de um codificador. A que ele não conhece só fica no registro: os nomes mudam de uma marca para outra.</summary>
        public static void Opcao(void* priv, string nome, string valor)
        {
            int r = ffmpeg.av_opt_set(priv, nome, valor, 0);
            if (r < 0) Fala.Registro($"opção {nome}={valor}: {Texto(r)}");
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetDllDirectory(string p);
    }

    /// <summary>O que o motor diz ao Utilo: uma linha de JSON por aviso, na saída; o registro vai na linha de erros.</summary>
    static class Fala
    {
        static readonly object _vez = new();
        static readonly Stream _saida = Console.OpenStandardOutput(), _erros = Console.OpenStandardError();
        static readonly System.Text.Json.JsonSerializerOptions _json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        static void Linha(Stream s, string t)
        {
            var b = System.Text.Encoding.UTF8.GetBytes(t + "\n");
            lock (_vez) { try { s.Write(b); s.Flush(); } catch (IOException) { /* o Utilo já fechou */ } }
        }

        public static void Dizer(object aviso) => Linha(_saida, System.Text.Json.JsonSerializer.Serialize(aviso, _json));
        public static void Registro(string t) => Linha(_erros, t.Replace('\n', ' ').Replace("\r", ""));
        public static void Aviso(string texto) => Dizer(new { e = "aviso", texto });
        public static void Falha(string onde, Exception ex) => Registro($"{onde}: {ex.GetType().Name}: {ex.Message} em {ex.StackTrace?.Split('\n')[0].Trim()}");
    }
}
