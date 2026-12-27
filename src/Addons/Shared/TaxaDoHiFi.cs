using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using static Utilo.Addons.SomDoWindows;

namespace Utilo.Addons
{
    /// <summary>
    /// Põe as duas pontas do HI-FI Cable em 48000 Hz. Ele não converte taxas: com uma diferente da outra o som sai na velocidade
    /// errada ou falhando. É o mesmo "Formato padrão" da aba Avançado do painel de Som.
    ///
    /// Só mexe no HI-FI Cable, achado pelo nome que o driver dá à placa e pelo sentido (reprodução ou captura), nunca pelo nome
    /// que aparece na lista. Usa IPolicyConfig::SetDeviceFormat, que não é documentada: por isso, como a dos nomes, a troca roda
    /// em outro processo ("Utilo.exe --hifi-48000"). O aparelho só vale por trocado quando o Windows devolve a taxa nova.
    /// </summary>
    public static class TaxaDoHiFi
    {
        public const int Taxa = 48000;
        public const string Argumento = "--hifi-48000";
        public enum Resultado { Pronto = 0, JaEstava = 1, Falhou = 2, SemHiFi = 3, SemPermissao = 5 }

        /// <summary>Roda o ajudante e espera por ele. Fora da linha da interface. "comoAdministrador" só num clique da pessoa.</summary>
        public static async Task<Resultado> Pedir(bool comoAdministrador, CancellationToken fim)
        {
            int c = await NomesDoCabo.Ajudante(Argumento, comoAdministrador, fim).ConfigureAwait(false);
            return Enum.IsDefined((Resultado)c) ? (Resultado)c : Resultado.Falhou;
        }

        /// <summary>"Utilo.exe --hifi-48000": troca, confere e devolve o código de saída.</summary>
        public static int Executar()
        {
            try { return (int)Acertar(); }
            catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { Falha.Registrar(ex); return (int)Resultado.Falhou; }
        }

        static Resultado Acertar()
        {
            var en = Enumerador();
            try
            {
                string entra = Achar(en, 0), sai = Achar(en, 1);
                if (entra == null || sai == null) return Resultado.SemHiFi;
                byte[] antes = Formato(en, entra), antesSai = Formato(en, sai);
                if (TaxaDe(antes) == Taxa && TaxaDe(antesSai) == Taxa) return Resultado.JaEstava;
                int hr = Trocar(en, entra, antes);
                if (hr >= 0)
                {
                    hr = Trocar(en, sai, antesSai);
                    // uma só trocada seria pior do que estava: volta
                    if (hr < 0 && TaxaDe(antes) != Taxa) Por(entra, antes);
                }
                Shell.Log($"HI-FI Cable: {TaxaDe(antes)} Hz e {TaxaDe(antesSai)} Hz para {Taxa} Hz: 0x{hr:X8}");
                return hr >= 0 ? Resultado.Pronto : hr == E_ACCESSDENIED ? Resultado.SemPermissao : Resultado.Falhou;
            }
            finally { Marshal.ReleaseComObject(en); }
        }

        /// <summary>A ponta do HI-FI Cable neste sentido, pela placa.</summary>
        static string Achar(IMMDeviceEnumerator en, int fluxo)
        {
            string achado = null;
            foreach (var (d, id) in Ativos(en, fluxo))
                try { if (achado == null && Texto(d, Placa) is { } placa && placa.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) && CaboVirtual.EhHiFi(placa)) achado = id; }
                finally { Marshal.ReleaseComObject(d); }
            return achado;
        }

        /// <summary>O formato do aparelho agora (o da mistura, se o Windows não guardou nenhum).</summary>
        static byte[] Formato(IMMDeviceEnumerator en, string id)
        {
            if (en.GetDevice(id, out var d) < 0 || d == null) return null;
            try { if (Bytes(d, SomDoWindows.Formato) is { } b && Valido(b)) return b; }
            finally { Marshal.ReleaseComObject(d); }
            var pol = Politica();
            try
            {
                if (pol.GetMixFormat(id, out var p) < 0 || p == IntPtr.Zero) return null;
                try
                {
                    var b = new byte[Cabeca + (ushort)Marshal.ReadInt16(p, 16)];
                    Marshal.Copy(p, b, 0, b.Length);
                    return Valido(b) ? b : null;
                }
                finally { Marshal.FreeCoTaskMem(p); }
            }
            finally { Marshal.ReleaseComObject(pol); }
        }

        static int Trocar(IMMDeviceEnumerator en, string id, byte[] atual)
        {
            if (TaxaDe(atual) == Taxa) return 0;
            if (ComTaxa(atual, Taxa) is not { } novo) return E_UNEXPECTED;      // formato que não se reconhece: nada é escrito
            int hr = Por(id, novo);
            if (hr < 0) { Falha.Registrar(new COMException("HI-FI Cable: o Windows não deixou trocar a taxa de " + id, hr)); return hr; }
            for (int i = 0; i < 20; i++) { if (TaxaDe(Formato(en, id)) == Taxa) return 0; Thread.Sleep(100); }
            Falha.Registrar(new InvalidOperationException("HI-FI Cable: o Windows aceitou, mas não trocou a taxa de " + id));
            return E_UNEXPECTED;
        }

        static int Por(string id, byte[] formato)
        {
            var p = Marshal.AllocCoTaskMem(formato.Length);
            var pol = Politica();
            try
            {
                Marshal.Copy(formato, 0, p, formato.Length);
                return pol.SetDeviceFormat(id, p, IntPtr.Zero);
            }
            finally { Marshal.ReleaseComObject(pol); Marshal.FreeCoTaskMem(p); }
        }

        // ---------------- WAVEFORMATEX, em bytes ----------------

        const int Cabeca = 18, Extensao = 22;                      // sizeof(WAVEFORMATEX) e o que a WAVEFORMATEXTENSIBLE tem a mais
        const ushort Extensivel = 0xFFFE, Pcm = 1, Real = 3;

        /// <summary>
        /// Uma cópia do formato só com a taxa trocada: canais, bits, bits válidos, máscara de canais, SubFormat e cbSize ficam
        /// byte a byte como estavam. nBlockAlign e nAvgBytesPerSec são refeitos. Nulo: os bytes não são um formato válido.
        /// </summary>
        public static byte[] ComTaxa(byte[] f, int taxa)
        {
            if (!Valido(f) || taxa <= 0) return null;
            var r = (byte[])f.Clone();
            int bloco = Le16(f, 2) * (Le16(f, 14) / 8);
            BitConverter.TryWriteBytes(r.AsSpan(4), taxa);
            BitConverter.TryWriteBytes(r.AsSpan(8), taxa * bloco);
            BitConverter.TryWriteBytes(r.AsSpan(12), (ushort)bloco);
            return r;
        }

        public static int TaxaDe(byte[] f) => Valido(f) ? BitConverter.ToInt32(f, 4) : 0;

        /// <summary>Tamanho, cbSize, canais, bits e bloco combinam entre si?</summary>
        static bool Valido(byte[] f)
        {
            if (f == null || f.Length < Cabeca) return false;
            ushort marca = Le16(f, 0), canais = Le16(f, 2), bits = Le16(f, 14), extra = Le16(f, 16);
            if (f.Length < Cabeca + extra || canais is 0 or > 64 || bits is not (8 or 16 or 24 or 32 or 64) || BitConverter.ToInt32(f, 4) <= 0) return false;
            if (marca == Extensivel ? extra < Extensao || Le16(f, 18) > bits : marca is not (Pcm or Real)) return false;
            return Le16(f, 12) == canais * (bits / 8);
        }

        static ushort Le16(byte[] f, int i) => BitConverter.ToUInt16(f, i);
    }
}
