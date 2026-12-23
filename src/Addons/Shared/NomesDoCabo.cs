using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Utilo.Addons
{
    /// <summary>
    /// O nome com que o VB-CABLE aparece no Windows, no Discord e nos jogos: "CABLE Output", o microfone que se escolhe no
    /// Discord, vira "Utilo Sound - Entrada", e "CABLE Input", que aparece entre as saídas do Windows, "Utilo Sound - Saída".
    /// A VB-Audio dá os nomes do ponto de vista do cabo; os nossos são do ponto de vista de quem escolhe. É o mesmo campo que "Renomear" muda nas Configurações de Som: só o nome que o
    /// Windows guarda para o aparelho. O driver da VB-Audio e a assinatura dele não são tocados, e o nome da VB-Audio
    /// continua à vista entre parênteses, posto pelo próprio Windows.
    ///
    /// Com administrador, usa o caminho documentado (IMMDevice::OpenPropertyStore para escrita). Sem, usa a interface do
    /// painel de Som do Windows, que não é documentada: por isso a troca roda sempre em outro processo
    /// ("Utilo.exe --nomes-do-cabo"). Se um dia o Windows mudar essa interface, quem cai é o ajudante, não o Utilo.
    /// </summary>
    public static class NomesDoCabo
    {
        /// <summary>O microfone virtual (captura): o que se escolhe como dispositivo de entrada no Discord e nos jogos.</summary>
        public const string Microfone = "Utilo Sound - Entrada";
        /// <summary>A ponta de reprodução: a que aparece entre as saídas do Windows e recebe a mixagem.</summary>
        public const string Reproducao = "Utilo Sound - Saída";
        public const string Argumento = "--nomes-do-cabo";

        /// <summary>Automatico: dá os nomes do Utilo, a não ser que a pessoa já tenha pedido os originais de volta.</summary>
        public enum Pedido { Automatico, Utilo, Originais }
        public enum Resultado { Trocado = 0, NadaAFazer = 1, Falhou = 2, SemPermissao = 5 }

        // Fluxo: 0 = reprodução, 1 = captura. "Trocado" é o nome que as primeiras versões davam, com as pontas invertidas
        static readonly (int Fluxo, string Original, string Novo, string Trocado)[] Pontas =
            { (0, "CABLE Input", Reproducao, Microfone), (1, "CABLE Output", Microfone, Reproducao) };

        /// <summary>Esta ponta está com o nome da outra, posto por uma versão antiga?</summary>
        public static bool Invertido(string nome, bool captura) => nome != null && nome.StartsWith(Pontas[captura ? 1 : 0].Trocado, StringComparison.Ordinal);

        // ---------------- quem pede (o Utilo aberto, o desinstalador) ----------------

        /// <summary>Roda o ajudante e espera por ele. Fora da linha da interface.</summary>
        public static async Task<Resultado> Pedir(Pedido o, bool comoAdministrador, CancellationToken fim)
        {
            var exe = Environment.ProcessPath;
            if (exe == null || !Path.GetFileName(exe).Equals("Utilo.exe", StringComparison.OrdinalIgnoreCase)) return Resultado.Falhou;
            try
            {
                var i = new ProcessStartInfo(exe, Argumento + " " + o) { UseShellExecute = comoAdministrador, CreateNoWindow = true };
                if (comoAdministrador) i.Verb = "runas";
                using var p = Process.Start(i);
                if (p == null) return Resultado.Falhou;
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(fim);
                limite.CancelAfter(TimeSpan.FromSeconds(comoAdministrador ? 60 : 15));
                try { await p.WaitForExitAsync(limite.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!comoAdministrador) { p.Kill(); throw; }   // preso: não fica para trás
                if (Enum.IsDefined((Resultado)p.ExitCode)) return (Resultado)p.ExitCode;
                Falha.Registrar(new InvalidOperationException($"Nomes do VB-CABLE: o ajudante caiu (0x{p.ExitCode:X8})"));
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return Resultado.SemPermissao; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OperationCanceledException or InvalidOperationException) { Falha.Registrar(ex); }
            return Resultado.Falhou;
        }

        // ---------------- o ajudante ----------------

        const string Chave = @"Software\Utilo", Valor = "NomesDoCabo";

        /// <summary>"Utilo.exe --nomes-do-cabo Pedido": troca, confere e devolve o código de saída.</summary>
        public static int Executar(string pedido)
        {
            if (!Enum.TryParse<Pedido>(pedido, true, out var o)) o = Pedido.Automatico;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Chave))
                    if (o == Pedido.Originais) k.SetValue(Valor, "originais");
                    else if (o == Pedido.Utilo) k.DeleteValue(Valor, false);
                    else if (k.GetValue(Valor) as string == "originais") return (int)Resultado.NadaAFazer;
                return (int)Trocar(o != Pedido.Originais);
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or IOException or System.Security.SecurityException) { Falha.Registrar(ex); return (int)Resultado.Falhou; }
        }

        static Resultado Trocar(bool nossos)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            var r = Resultado.NadaAFazer;
            try
            {
                foreach (var (fluxo, original, novo, trocado) in Pontas)
                {
                    string de = nossos ? original : novo, para = nossos ? novo : original;   // "trocado" vale nos dois sentidos
                    if (en.EnumAudioEndpoints(fluxo, 1 /*DEVICE_STATE_ACTIVE*/, out var lista) < 0) continue;
                    try
                    {
                        Marshal.ThrowExceptionForHR(lista.GetCount(out uint n));
                        for (uint i = 0; i < n; i++)
                        {
                            if (lista.Item(i, out var d) < 0) continue;
                            try
                            {
                                // só o cabo comum da VB-Audio e só com o nome esperado: um nome que a pessoa deu fica como está
                                var atual = Ler(d, Nome);
                                if (atual != de && atual != trocado || Ler(d, Placa) is not { } placa || !placa.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase)) continue;
                                var deu = Renomear(d, atual, para);
                                if (deu > r || r == Resultado.NadaAFazer) r = deu;
                            }
                            finally { Marshal.ReleaseComObject(d); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(lista); }
                }
            }
            finally { Marshal.ReleaseComObject(en); }
            return r;
        }

        static Resultado Renomear(IMMDevice d, string de, string para)
        {
            int hr = PeloCaminhoDocumentado(d, para);
            if (hr < 0) hr = PeloPainelDeSom(d, de, para);
            if (hr < 0)
            {
                Falha.Registrar(new COMException($"VB-CABLE: o Windows não deixou trocar \"{de}\"", hr));
                return hr == E_ACCESSDENIED ? Resultado.SemPermissao : Resultado.Falhou;
            }
            // só vale o que o Windows passou a mostrar
            for (int i = 0; i < 10; i++) { if (Ler(d, Nome) == para) return Resultado.Trocado; Thread.Sleep(100); }
            Falha.Registrar(new InvalidOperationException($"VB-CABLE: o Windows aceitou, mas não trocou \"{de}\""));
            return Resultado.Falhou;
        }

        const int E_ACCESSDENIED = unchecked((int)0x80070005), E_UNEXPECTED = unchecked((int)0x8000FFFF);

        static int PeloCaminhoDocumentado(IMMDevice d, string para)
        {
            int hr = d.OpenPropertyStore(2 /*STGM_READWRITE*/, out var s);
            if (hr < 0) return hr;
            var v = PROPVARIANT.De(para);
            try
            {
                hr = s.SetValue(ref Nome, ref v);
                return hr < 0 ? hr : s.Commit();
            }
            finally { PropVariantClear(ref v); Marshal.ReleaseComObject(s); }
        }

        static int PeloPainelDeSom(IMMDevice d, string de, string para)
        {
            int hr = d.GetId(out var id);
            if (hr < 0) return hr;
            var pol = (IPolicyConfig)new PolicyConfigClient();
            try
            {
                // lê primeiro: se não vier o nome que já se conhece, a interface não é a esperada e nada é escrito
                hr = pol.GetPropertyValue(id, 0, ref Nome, out var atual);
                if (hr < 0) return hr;
                bool certo = atual.Texto == de;
                PropVariantClear(ref atual);
                if (!certo) return E_UNEXPECTED;
                var v = PROPVARIANT.De(para);
                try { return pol.SetPropertyValue(id, 0, ref Nome, ref v); }
                finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(pol); }
        }

        static string Ler(IMMDevice d, PROPERTYKEY k)
        {
            if (d.OpenPropertyStore(0 /*STGM_READ*/, out var s) < 0) return null;
            try
            {
                if (s.GetValue(ref k, out var v) < 0) return null;
                var t = v.Texto;
                PropVariantClear(ref v);
                return t;
            }
            finally { Marshal.ReleaseComObject(s); }
        }

        // ---------------- Windows ----------------

        static PROPERTYKEY Nome = new() { fmtid = new("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 2 };           // PKEY_Device_DeviceDesc
        static readonly PROPERTYKEY Placa = new() { fmtid = new("026e516e-b814-414b-83cd-856d6fef4822"), pid = 2 }; // PKEY_DeviceInterface_FriendlyName

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Sequential)]
        struct PROPVARIANT
        {
            public ushort vt, r1, r2, r3; public IntPtr p, q;
            const ushort VT_LPWSTR = 31;
            public readonly string Texto => vt == VT_LPWSTR ? Marshal.PtrToStringUni(p) : null;
            public static PROPVARIANT De(string t) => new() { vt = VT_LPWSTR, p = Marshal.StringToCoTaskMemUni(t) };
        }

        [DllImport("ole32.dll", ExactSpelling = true)] static extern int PropVariantClear(ref PROPVARIANT v);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int fluxo, uint estados, out IMMDeviceCollection lista);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int Item(uint i, out IMMDevice d);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate();
            [PreserveSig] int OpenPropertyStore(uint modo, out IPropertyStore s);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount();
            void GetAt();
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }

        // a mesma do CaboVirtual.cs, com os dois métodos de propriedade (o segundo argumento: 0 = propriedades do aparelho, 1 = efeitos)
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7(); void M8();
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int efeitos, ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int efeitos, ref PROPERTYKEY k, ref PROPVARIANT v);
        }
    }
}
