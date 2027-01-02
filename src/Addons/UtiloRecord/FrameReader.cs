using System;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Windows;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A memória que o motor e a tela dividem (<see cref="Mural"/>): a números e os medidores. A imagem não passa por aqui: ela tem linha
    /// própria (<see cref="Superficie"/>). Fechada, não sobra nada.
    /// </summary>
    static unsafe class Quadros
    {
        static MemoryMappedFile _m; static MemoryMappedViewAccessor _v; static byte* _p;

        /// <summary>O nome da memória do motor de agora (nulo: ele está fechado).</summary>
        public static string Nome { get; private set; }
        public static bool Aberto => _p != null;

        public static void Abrir(string nome)
        {
            Fechar();
            _m = MemoryMappedFile.CreateOrOpen(nome, Mural.Tamanho); _v = _m.CreateViewAccessor(0, Mural.Tamanho);
            byte* p = null; _v.SafeMemoryMappedViewHandle.AcquirePointer(ref p); _p = p; Nome = nome;
        }

        public static void Fechar()
        {
            if (_p == null) return;
            _p = null; _v.SafeMemoryMappedViewHandle.ReleasePointer(); _v.Dispose(); _m.Dispose(); _v = null; _m = null; Nome = null;
        }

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
        /// <summary>O tamanho da fonte da cena à vista, e o da webcam (0: não há).</summary>
        public static Size Tela => new(Int(Mural.TelaW), Int(Mural.TelaH));
        public static Size Cam => new(Int(Mural.CamW), Int(Mural.CamH));
        /// <summary>Quantos milésimos a última imagem levou do instante em que foi pega até chegar aqui.</summary>
        public static double Atraso { get; internal set; }
        public static bool TemCam => Int(Mural.TemCam) != 0;

        /// <summary>O tamanho da imagem que está na prévia (vazio: ainda não chegou nenhuma).</summary>
        public static (int W, int H) Imagem => Int(Mural.Vez) == 0 ? default : (Int(Mural.Largura), Int(Mural.Altura));
    }
}
