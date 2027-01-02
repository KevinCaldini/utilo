using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// O microfone do Ditado: WASAPI compartilhado, com o bloco comum do Windows, já convertido por ele para 16 kHz mono. O aparelho só fica aberto
    /// entre <see cref="Abrir"/> e <see cref="Dispose"/>, que só volta com ele solto.
    /// </summary>
    sealed class DitadoMicrofone : IDisposable
    {
        readonly Thread _linha;
        readonly ManualResetEvent _fim = new(false);

        /// <param name="id">O aparelho escolhido; vazio ou desligado agora: o padrão do Windows.</param>
        /// <param name="som">Cada bloco, na linha do microfone.</param>
        /// <param name="caiu">O microfone não abriu ou sumiu no meio (o código do Windows).</param>
        public static DitadoMicrofone Abrir(string id, Action<float[]> som, Action<int> caiu) => new(id, som, caiu);

        DitadoMicrofone(string id, Action<float[]> som, Action<int> caiu)
        {
            _linha = new Thread(() =>
            {
                try { Ouvir(id, som); }
                catch (Exception ex) { Falha.Registrar(ex); caiu(ex.HResult); }
            }) { IsBackground = true, Name = "Utilo.Ditado.Microfone" };
            _linha.Start();
        }

        public void Dispose() { _fim.Set(); if (_linha.Join(2000)) _fim.Dispose(); }

        /// <summary>Os microfones ligados agora. Fora da linha da interface.</summary>
        public static List<(string Id, string Nome)> Listar()
        {
            var r = new List<(string, string)>();
            var en = SomDoWindows.Enumerador();
            try
            {
                foreach (var (d, id) in SomDoWindows.Ativos(en, 1))
                    try
                    {
                        var nome = SomDoWindows.Texto(d, NomeInteiro) ?? "Microfone";
                        // as pontas internas do Utilo Sound não são microfones
                        if (!nome.Contains("Não usar", StringComparison.OrdinalIgnoreCase)) r.Add((id, nome));
                    }
                    finally { Marshal.ReleaseComObject(d); }
            }
            finally { Marshal.ReleaseComObject(en); }
            return r;
        }

        /// <summary>PKEY_Device_FriendlyName: "Microfone (Blue Yeti)", como nas Configurações do Windows.</summary>
        static readonly SomDoWindows.PROPERTYKEY NomeInteiro = new() { fmtid = new("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };

        void Ouvir(string id, Action<float[]> som)
        {
            object cliente = null, captura = null;
            SomDoWindows.IMMDevice d = null;
            var en = SomDoWindows.Enumerador();
            try
            {
                if (string.IsNullOrEmpty(id) || SomDoWindows.Estado(en, id) != SomDoWindows.ATIVO || en.GetDevice(id, out d) < 0)
                    Certo(en.GetDefaultAudioEndpoint(1, 0, out d));
                var qual = typeof(IAudioClient).GUID;
                Certo(((IAbrir)d).Activate(ref qual, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out cliente));
                var c = (IAudioClient)cliente;
                var f = new WAVEFORMATEX { Tag = 3 /*float*/, Canais = 1, Taxa = DitadoMotor.Taxa, BytesPorSegundo = DitadoMotor.Taxa * 4, Bloco = 4, Bits = 32 };
                const uint CONVERTE = 0x80000000, BOA_QUALIDADE = 0x08000000;
                Certo(c.Initialize(0 /*compartilhado*/, CONVERTE | BOA_QUALIDADE, 2_000_000 /*200 ms*/, 0, ref f, IntPtr.Zero));
                qual = typeof(IAudioCaptureClient).GUID;
                Certo(c.GetService(ref qual, out captura));
                var cap = (IAudioCaptureClient)captura;
                Certo(c.Start());
                try { do Ler(cap, som); while (!_fim.WaitOne(20)); Ler(cap, som); }
                finally { c.Stop(); }
            }
            finally
            {
                foreach (var o in new[] { captura, cliente, d, en }) if (o != null) Marshal.ReleaseComObject(o);
            }
        }

        static void Ler(IAudioCaptureClient cap, Action<float[]> som)
        {
            while (true)
            {
                int hr = cap.GetBuffer(out var p, out uint n, out uint marcas, IntPtr.Zero, IntPtr.Zero);
                Certo(hr);
                if (n == 0) return;
                var b = new float[n];
                if ((marcas & 2 /*SILENT*/) == 0) Marshal.Copy(p, b, 0, b.Length);
                Certo(cap.ReleaseBuffer(n));
                som(b);
            }
        }

        static void Certo(int hr) => Marshal.ThrowExceptionForHR(hr, new IntPtr(-1));

        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WAVEFORMATEX { public ushort Tag, Canais; public int Taxa, BytesPorSegundo; public ushort Bloco, Bits, Extra; }

        /// <summary>O IMMDevice outra vez, só pelo Activate (em SomDoWindows o lugar dele está vazio).</summary>
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAbrir { [PreserveSig] int Activate(ref Guid qual, uint contexto, IntPtr zero, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int modo, uint marcas, long reserva, long periodo, ref WAVEFORMATEX f, IntPtr sessao);
            [PreserveSig] int GetBufferSize(out uint n);
            [PreserveSig] int GetStreamLatency(out long t);
            [PreserveSig] int GetCurrentPadding(out uint n);
            [PreserveSig] int IsFormatSupported(int modo, IntPtr f, IntPtr perto);
            [PreserveSig] int GetMixFormat(out IntPtr f);
            [PreserveSig] int GetDevicePeriod(out long comum, out long minimo);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid qual, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr dados, out uint quadros, out uint marcas, IntPtr posicao, IntPtr hora);
            [PreserveSig] int ReleaseBuffer(uint quadros);
            [PreserveSig] int GetNextPacketSize(out uint quadros);
        }
    }
}
