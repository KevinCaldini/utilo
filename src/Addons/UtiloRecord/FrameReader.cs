using System;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A memória que o motor e a tela dividem (<see cref="Mural"/>): a prévia e os medidores. A tela só olha se há imagem nova e a copia; quem desenha
    /// é o motor. Fechada, não sobra nada.
    /// </summary>
    static unsafe class Quadros
    {
        static MemoryMappedFile _m; static MemoryMappedViewAccessor _v; static byte* _p; static int _vez;

        public static WriteableBitmap Imagem { get; private set; }
        public static bool Aberto => _p != null;

        public static void Abrir(string nome)
        {
            Fechar();
            _m = MemoryMappedFile.CreateOrOpen(nome, Mural.Tamanho); _v = _m.CreateViewAccessor(0, Mural.Tamanho);
            byte* p = null; _v.SafeMemoryMappedViewHandle.AcquirePointer(ref p); _p = p; _vez = 0;
        }

        public static void Fechar()
        {
            if (_p == null) return;
            _p = null; _v.SafeMemoryMappedViewHandle.ReleasePointer(); _v.Dispose(); _m.Dispose(); _v = null; _m = null; Imagem = null;
        }

        /// <summary>A janela se escondeu: a imagem guardada é solta, e a próxima abertura começa com uma nova.</summary>
        public static void Largar() => Imagem = null;

        static int Int(int onde) => _p == null ? 0 : Volatile.Read(ref *(int*)(_p + onde));
        static float Num(int onde) => _p == null ? 0 : Volatile.Read(ref *(float*)(_p + onde));

        public static double Tempo => _p == null ? 0 : Volatile.Read(ref *(double*)(_p + Mural.Tempo));
        public static long Bytes => _p == null ? 0 : Volatile.Read(ref *(long*)(_p + Mural.Bytes));
        public static float NivelMic => Num(Mural.NivelMic);
        public static float NivelSaida => Num(Mural.NivelSaida);
        public static float Fps => Num(Mural.Fps);
        public static float Cpu => Num(Mural.Cpu);
        public static float RamMB => Num(Mural.RamMB);
        public static int Perdidos => Int(Mural.Perdidos);
        public static int ReplaySeg => Int(Mural.ReplaySeg);
        public static int ReplayMB => Int(Mural.ReplayMB);
        public static Size Fonte => new(Int(Mural.FonteW), Int(Mural.FonteH));
        public static bool TemCam => Int(Mural.TemCam) != 0;

        /// <summary>Copia a imagem mais nova, se houver uma. Verdadeiro: mudou.</summary>
        public static bool Ler()
        {
            int vez = Int(Mural.Vez); if (_p == null || vez == _vez) return false;
            _vez = vez;
            // avisa qual está lendo: o motor nunca escreve nela enquanto isso
            int qual = Int(Mural.Qual), w = Int(Mural.Largura), h = Int(Mural.Altura);
            if (qual is < 0 or >= Mural.Imagens || w < 2 || h < 2 || (long)w * h * 4 > Mural.UmaImagem) return false;
            Volatile.Write(ref *(int*)(_p + Mural.Lendo), qual + 1);
            try
            {
                if (Imagem == null || Imagem.PixelWidth != w || Imagem.PixelHeight != h) Imagem = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                Imagem.WritePixels(new Int32Rect(0, 0, w, h), (IntPtr)(_p + Mural.Cabecalho + (long)qual * Mural.UmaImagem), w * h * 4, w * 4);
            }
            finally { Volatile.Write(ref *(int*)(_p + Mural.Lendo), 0); }
            return true;
        }
    }
}
