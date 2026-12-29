using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Synth
{
    /// <summary>Para onde vão os quadros e o som de um vídeo.</summary>
    interface ISaidaDeVideo : IDisposable
    {
        /// <summary>O próximo quadro, em NV12.</summary>
        void Quadro(ReadOnlySpan<byte> nv12);
        /// <summary>O próximo pedaço de som, em 16 bits, esquerda e direita.</summary>
        void Som(ReadOnlySpan<short> som);
        /// <summary>Termina o arquivo. Sem isto ele não abre.</summary>
        void Fechar();
    }

    /// <summary>
    /// Grava um .mp4 (H.264 e AAC) com os codificadores do próprio Windows, pela Media Foundation: nada a instalar nem a levar no pacote. A placa de
    /// vídeo codifica quando pode; quando não, o processador. As chamadas vão direto pela tabela de cada objeto, como em toda interface COM simples.
    /// </summary>
    sealed unsafe class VideoFile : ISaidaDeVideo
    {
        const int Versao = 0x20070, Kbps = 8000, QuadrosDeSom = 1024;
        readonly int _largura, _altura, _porSegundo, _taxa; readonly bool _ligou;
        IntPtr _escritor; bool _inteiro; uint _video, _som; long _quadros, _amostras;

        /// <param name="placa">Deixa a placa de vídeo codificar. Falso: só o processador.</param>
        public VideoFile(string arquivo, int largura, int altura, int porSegundo, int taxa, bool placa)
        {
            _largura = largura; _altura = altura; _porSegundo = porSegundo; _taxa = taxa;
            Certo(MFStartup(Versao, 0), "ligar"); _ligou = true;
            IntPtr a = default, vs = default, ve = default, ss = default, se = default;
            try
            {
                Certo(MFCreateAttributes(out a, 4), "atributos");
                Por(a, HARDWARE, placa ? 1u : 0);
                Certo(MFCreateSinkWriterFromURL(arquivo, IntPtr.Zero, a, out _escritor), "criar o arquivo");

                vs = Tipo(Video, H264); Quadro(vs); Por(vs, BITRATE, Kbps * 1000); Por(vs, PERFIL, 100); Por(vs, ENTRE_CHAVES, (uint)porSegundo * 2);
                Certo(((delegate* unmanaged<IntPtr, IntPtr, uint*, int>)Tabela(_escritor, 3))(_escritor, vs, P(ref _video)), "faixa de vídeo");
                ve = Tipo(Video, NV12); Quadro(ve); Por(ve, PASSO, (uint)largura); Por(ve, INDEPENDENTES, 1);
                Certo(((delegate* unmanaged<IntPtr, uint, IntPtr, IntPtr, int>)Tabela(_escritor, 4))(_escritor, _video, ve, IntPtr.Zero), "codificador de vídeo");

                ss = Tipo(Audio, AAC); Som(ss); Por(ss, BYTES, 24000);
                Certo(((delegate* unmanaged<IntPtr, IntPtr, uint*, int>)Tabela(_escritor, 3))(_escritor, ss, P(ref _som)), "faixa de som");
                se = Tipo(Audio, PCM); Som(se); Por(se, BLOCO, 4); Por(se, BYTES, (uint)taxa * 4); Por(se, INDEPENDENTES, 1);
                Certo(((delegate* unmanaged<IntPtr, uint, IntPtr, IntPtr, int>)Tabela(_escritor, 4))(_escritor, _som, se, IntPtr.Zero), "codificador de som");
                Certo(((delegate* unmanaged<IntPtr, int>)Tabela(_escritor, 5))(_escritor), "começar");
            }
            catch { Dispose(); throw; }
            finally { foreach (var x in new[] { a, vs, ve, ss, se }) if (x != IntPtr.Zero) Marshal.Release(x); }
        }

        void Quadro(IntPtr t)
        {
            Por64(t, TAMANHO, _largura, _altura); Por64(t, CADENCIA, _porSegundo, 1); Por64(t, PONTO, 1, 1); Por(t, ENTRELACO, 2);
            // as cores da TV de alta definição, escritas no arquivo: sem isso cada programa adivinha
            Por(t, MATRIZ, 1); Por(t, FAIXA, 2); Por(t, PRIMARIAS, 2); Por(t, CURVA, 5);
        }
        void Som(IntPtr t) { Por(t, CANAIS, 2); Por(t, TAXA, (uint)_taxa); Por(t, BITS, 16); }

        public void Quadro(ReadOnlySpan<byte> nv12)
        {
            // os instantes saem da conta inteira: somar 1/60 arredondado atrasaria o vídeo
            long de = _quadros * 10_000_000 / _porSegundo, ate = ++_quadros * 10_000_000 / _porSegundo;
            Mandar(_video, nv12, de, ate - de);
        }

        public void Som(ReadOnlySpan<short> som)
        {
            for (; som.Length > 0;)
            {
                var p = som[..Math.Min(som.Length, QuadrosDeSom * 2)]; som = som[p.Length..];
                long de = _amostras * 10_000_000 / _taxa; _amostras += p.Length / 2;
                Mandar(_som, MemoryMarshal.AsBytes(p), de, _amostras * 10_000_000 / _taxa - de);
            }
        }

        void Mandar(uint faixa, ReadOnlySpan<byte> dados, long de, long dura)
        {
            IntPtr m = default, a = default;
            try
            {
                Certo(MFCreateMemoryBuffer((uint)dados.Length, out m), "memória");
                byte* p; Certo(((delegate* unmanaged<IntPtr, byte**, uint*, uint*, int>)Tabela(m, 3))(m, &p, null, null), "memória");
                dados.CopyTo(new Span<byte>(p, dados.Length));
                Certo(((delegate* unmanaged<IntPtr, int>)Tabela(m, 4))(m), "memória"); Certo(((delegate* unmanaged<IntPtr, uint, int>)Tabela(m, 6))(m, (uint)dados.Length), "memória");
                Certo(MFCreateSample(out a), "amostra");
                Certo(((delegate* unmanaged<IntPtr, IntPtr, int>)Tabela(a, 42))(a, m), "amostra");
                Certo(((delegate* unmanaged<IntPtr, long, int>)Tabela(a, 36))(a, de), "amostra"); Certo(((delegate* unmanaged<IntPtr, long, int>)Tabela(a, 38))(a, dura), "amostra");
                Certo(((delegate* unmanaged<IntPtr, uint, IntPtr, int>)Tabela(_escritor, 6))(_escritor, faixa, a), "gravar");
            }
            finally { if (a != IntPtr.Zero) Marshal.Release(a); if (m != IntPtr.Zero) Marshal.Release(m); }
        }

        public void Fechar() { Certo(((delegate* unmanaged<IntPtr, int>)Tabela(_escritor, 11))(_escritor), "terminar o arquivo"); _inteiro = true; }

        public void Dispose()
        {
            if (_escritor != IntPtr.Zero && !_inteiro) Largar();
            if (_escritor != IntPtr.Zero) { Marshal.Release(_escritor); _escritor = IntPtr.Zero; }
            if (_ligou) MFShutdown();
        }

        /// <summary>Parou no meio: só soltar o escritor pode deixar o arquivo preso. Quem o fecha é o destino, que está por dentro.</summary>
        void Largar()
        {
            Guid nada = default, destino = DESTINO; IntPtr d = default;
            if (((delegate* unmanaged<IntPtr, uint, Guid*, Guid*, IntPtr*, int>)Tabela(_escritor, 12))(_escritor, uint.MaxValue, &nada, &destino, &d) < 0 || d == IntPtr.Zero) return;
            ((delegate* unmanaged<IntPtr, int>)Tabela(d, 11))(d); Marshal.Release(d);
        }

        // ---------------- a Media Foundation ----------------

        static void* Tabela(IntPtr objeto, int qual) => (*(void***)objeto)[qual];
        static uint* P(ref uint x) => (uint*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref x);
        static void Certo(int r, string fazendo) { if (r < 0) throw new COMException($"vídeo: {fazendo}: 0x{r:X8}", r); }

        static IntPtr Tipo(Guid qual, Guid como)
        {
            Certo(MFCreateMediaType(out var t), "tipo");
            Guid k = MAIOR; Certo(((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)Tabela(t, 24))(t, &k, &qual), "tipo");
            k = SUBTIPO; Certo(((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)Tabela(t, 24))(t, &k, &como), "tipo");
            return t;
        }
        static void Por(IntPtr t, Guid k, uint v) => Certo(((delegate* unmanaged<IntPtr, Guid*, uint, int>)Tabela(t, 21))(t, &k, v), "atributo");
        static void Por64(IntPtr t, Guid k, int a, int b) => Certo(((delegate* unmanaged<IntPtr, Guid*, ulong, int>)Tabela(t, 22))(t, &k, (ulong)(uint)a << 32 | (uint)b), "atributo");

        static readonly Guid MAIOR = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), SUBTIPO = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), TAMANHO = new("1652c33d-d6b2-4012-b834-72030849a37d"), CADENCIA = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            PONTO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), ENTRELACO = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), PERFIL = new("ad76a80b-2d5c-4e0b-b375-64e520137036"),
            MATRIZ = new("3e23d450-2c75-4d25-a00e-b91670d12327"), FAIXA = new("c21b8ee5-b956-4071-8daf-325edf5cab11"), PRIMARIAS = new("dbfbe4d7-0740-4ee0-8192-850ab0e21935"), CURVA = new("5fb0fce9-be5c-4935-a811-ec838f8eed93"),
            PASSO = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), INDEPENDENTES = new("c9173739-5e56-461c-b713-46fb995cb95f"), ENTRE_CHAVES = new("c16eb52b-73a1-476f-8d62-839d6a020652"), HARDWARE = new("a634a91c-822b-41b9-a494-4de4643612b0"),
            DESTINO = new("6ef2a660-47c0-4666-b13d-cbb717f2fa2c"), CANAIS = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), TAXA = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), BYTES = new("1aab75c8-cfef-451c-ab95-ac034b8e1731"), BLOCO = new("322de230-9eeb-43bd-ab7a-ff412251541d"), BITS = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            Video = new("73646976-0000-0010-8000-00AA00389B71"), Audio = new("73647561-0000-0010-8000-00AA00389B71"), H264 = new("34363248-0000-0010-8000-00AA00389B71"), NV12 = new("3231564E-0000-0010-8000-00AA00389B71"), AAC = new("00001610-0000-0010-8000-00AA00389B71"), PCM = new("00000001-0000-0010-8000-00AA00389B71");

        [DllImport("mfplat.dll")] static extern int MFStartup(int versao, int como);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr a, uint n);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr a);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(uint n, out IntPtr m);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string arquivo, IntPtr fluxo, IntPtr atributos, out IntPtr escritor);
    }
}
