using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Utilo.Addons
{
    /// <summary>
    /// Os nomes com que os cabos da VB-Audio aparecem no Windows, no Discord e nos jogos. A VB-Audio dá os nomes do ponto de
    /// vista do cabo; os nossos são do ponto de vista de quem escolhe:
    ///
    ///   VB-CABLE     CABLE Output (gravação)          Utilo Sound - Entrada      o microfone do Discord e dos jogos
    ///   VB-CABLE     CABLE Input (reprodução)         Utilo Sound - Não usar     por onde o Utilo manda a voz; não é caixa de som
    ///   HI-FI Cable  Hi-Fi Cable Input (reprodução)   Utilo Sound - Saída        a saída de som do Windows
    ///   HI-FI Cable  Hi-Fi Cable Output (gravação)    Utilo Sound - Retorno PC   de onde o Utilo pega o som do PC
    ///
    /// É o mesmo campo que "Renomear" muda nas Configurações de Som: só o nome que o Windows guarda para o aparelho. Os drivers
    /// da VB-Audio e a assinatura deles não são tocados, e o nome da VB-Audio continua à vista entre parênteses, posto pelo
    /// próprio Windows. Os quatro ficam sempre ATIVOS: o Windows não deixa tocar nem gravar em aparelho desativado. Só a
    /// "CABLE In 16ch", que não serve para nada aqui, é desativada (veja <see cref="Esconder16"/>).
    ///
    /// Com administrador, usa o caminho documentado (IMMDevice::OpenPropertyStore para escrita). Sem, usa a interface do
    /// painel de Som do Windows, que não é documentada: por isso a troca roda sempre em outro processo
    /// ("Utilo.exe --nomes-do-cabo"). Se um dia o Windows mudar essa interface, quem cai é o ajudante, não o Utilo.
    /// </summary>
    public static class NomesDoCabo
    {
        /// <summary>O microfone virtual (captura): o que se escolhe como dispositivo de entrada no Discord e nos jogos.</summary>
        public const string Microfone = "Utilo Sound - Entrada";
        /// <summary>A ponta de reprodução do VB-CABLE: recebe a mixagem que sai no microfone. Não é para escolher no Windows.</summary>
        public const string Interna = "Utilo Sound - Não usar";
        /// <summary>A ponta de reprodução do HI-FI Cable: a saída de som do Windows.</summary>
        public const string Reproducao = "Utilo Sound - Saída";
        /// <summary>A ponta de captura do HI-FI Cable: o som do PC, que o Utilo leva às saídas.</summary>
        public const string Retorno = "Utilo Sound - Retorno PC";
        public const string Argumento = "--nomes-do-cabo";

        /// <summary>Automatico: dá os nomes do Utilo, a não ser que a pessoa já tenha pedido os originais de volta.</summary>
        public enum Pedido { Automatico, Utilo, Originais }
        public enum Resultado { Trocado = 0, NadaAFazer = 1, Falhou = 2, SemPermissao = 5 }

        /// <summary>Fluxo: 0 = reprodução, 1 = captura. "Antigos": os nomes que versões anteriores deram a esta ponta.</summary>
        sealed record Ponta(int Fluxo, bool HiFi, string Original, string Novo, params string[] Antigos)
        {
            public bool Trocavel(string nome) => nome != null && (nome.Equals(Original, StringComparison.OrdinalIgnoreCase) || Array.IndexOf(Antigos, nome) >= 0);
        }
        static readonly Ponta[] Pontas =
        {
            new(0, false, "CABLE Input", Interna, Reproducao, Microfone), new(1, false, "CABLE Output", Microfone, Reproducao),
            new(0, true, "Hi-Fi Cable Input", Reproducao), new(1, true, "Hi-Fi Cable Output", Retorno),
        };

        /// <summary>Esta ponta está com o nome de fábrica ou com o de uma versão antiga do Utilo? "Nome" sem o que o Windows põe entre parênteses.</summary>
        public static bool FaltaTrocar(string nome, bool captura, bool hifi)
        {
            foreach (var p in Pontas) if (p.Fluxo == (captura ? 1 : 0) && p.HiFi == hifi) return p.Trocavel(nome);
            return false;
        }

        /// <summary>O nome nosso e o de fábrica desta ponta.</summary>
        public static (string Nosso, string Original) Nomes(bool captura, bool hifi)
        {
            foreach (var p in Pontas) if (p.Fluxo == (captura ? 1 : 0) && p.HiFi == hifi) return (p.Novo, p.Original);
            return default;
        }

        /// <summary>O Utilo já desativou alguma "CABLE In 16ch"? Se ela está à vista de novo, foi a pessoa que quis.</summary>
        public static bool Escondeu16() { using var k = Registry.CurrentUser.OpenSubKey(Chave); return k?.GetValue(Valor16) != null; }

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
                Falha.Registrar(new InvalidOperationException($"Nomes dos cabos: o ajudante caiu (0x{p.ExitCode:X8})"));
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return Resultado.SemPermissao; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OperationCanceledException or InvalidOperationException) { Falha.Registrar(ex); }
            return Resultado.Falhou;
        }

        // ---------------- o ajudante ----------------

        const string Chave = @"Software\Utilo", Valor = "NomesDoCabo", Valor16 = "Cabo16chDesativado", ChaveOriginais = Chave + @"\NomesOriginais";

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
                foreach (var fluxo in new[] { 0, 1 })
                    foreach (var (d, id) in Ativos(en, fluxo))
                        try
                        {
                            // só os cabos da VB-Audio e só com um nome esperado: um nome que a pessoa deu fica como está
                            var placa = Ler(d, Placa); var atual = Ler(d, Nome);
                            bool hifi = CaboVirtual.EhHiFi(placa);
                            if (atual == null || placa?.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) != true || !hifi && !placa.Contains("Virtual Cable", StringComparison.OrdinalIgnoreCase)) continue;
                            var p = Array.Find(Pontas, x => x.Fluxo == fluxo && x.HiFi == hifi);
                            if (nossos ? !p.Trocavel(atual) : atual != p.Novo && Array.IndexOf(p.Antigos, atual) < 0) continue;
                            if (nossos && atual.Equals(p.Original, StringComparison.OrdinalIgnoreCase)) GuardarOriginal(id, atual);
                            var deu = Renomear(d, atual, nossos ? p.Novo : Original(id) ?? p.Original);
                            if (deu > r || r == Resultado.NadaAFazer) r = deu;
                        }
                        finally { Marshal.ReleaseComObject(d); }
                // o que não der certo aqui não atrapalha os nomes: a entrada de 16 canais só fica à vista
                try { if (nossos) Esconder16(en); else Devolver16(en); }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); }
            }
            finally { Marshal.ReleaseComObject(en); }
            return r;
        }

        /// <summary>Os aparelhos ativos deste fluxo. Quem recebe solta cada um.</summary>
        static List<(IMMDevice Aparelho, string Id)> Ativos(IMMDeviceEnumerator en, int fluxo)
        {
            var r = new List<(IMMDevice, string)>();
            if (en.EnumAudioEndpoints(fluxo, ATIVO, out var lista) < 0) return r;
            try
            {
                Marshal.ThrowExceptionForHR(lista.GetCount(out uint n));
                for (uint i = 0; i < n; i++)
                    if (lista.Item(i, out var d) >= 0) { if (d.GetId(out var id) >= 0) r.Add((d, id)); else Marshal.ReleaseComObject(d); }
            }
            finally { Marshal.ReleaseComObject(lista); }
            return r;
        }

        // o nome de fábrica exato de cada aparelho, para voltar a ele
        static void GuardarOriginal(string id, string nome) { using var k = Registry.CurrentUser.CreateSubKey(ChaveOriginais); k.SetValue(id, nome); }
        static string Original(string id) { using var k = Registry.CurrentUser.OpenSubKey(ChaveOriginais); return k?.GetValue(id) as string; }

        // ---------------- a CABLE In 16ch ----------------

        const uint ATIVO = 1;   // DEVICE_STATE_ACTIVE

        /// <summary>
        /// Desativa no Windows a "CABLE In 16ch", uma entrada extra dos pacotes novos do VB-CABLE que só confunde. Uma vez só: se
        /// a pessoa a ligar de novo, fica ligada. Se ela estiver em uso como padrão, não mexe. Depois confere que as duas pontas
        /// do microfone virtual continuam ativas; se alguma caiu junto, desfaz.
        /// </summary>
        static void Esconder16(IMMDeviceEnumerator en)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Chave);
            if (k.GetValue(Valor16) != null) return;
            string alvo = null;
            var pontas = new List<string>();
            foreach (var fluxo in new[] { 0, 1 })
                foreach (var (d, id) in Ativos(en, fluxo))
                    try
                    {
                        if (Ler(d, Placa)?.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase) != true) continue;
                        if (fluxo == 0 && Eh16Canais(Ler(d, Nome))) alvo = id; else pontas.Add(id);
                    }
                    finally { Marshal.ReleaseComObject(d); }
            if (alvo == null || pontas.Count < 2) return;
            for (int papel = 0; papel < 3; papel++) if (AparelhoPadrao.Ler(AparelhoPadrao.Saida, papel) == alvo) return;

            if (Mostrar(alvo, false) is var hr && hr < 0) { Falha.Registrar(new COMException("CABLE In 16ch: o Windows não deixou desativar", hr)); return; }
            k.SetValue(Valor16, alvo);
            Thread.Sleep(400);
            if (pontas.TrueForAll(p => Estado(en, p) == ATIVO)) return;
            Falha.Registrar(new InvalidOperationException("CABLE In 16ch: o microfone virtual caiu junto; desfeito"));
            Mostrar(alvo, true);
        }

        /// <summary>Liga de novo a que o Utilo desativou (desinstalação ou nomes originais de volta).</summary>
        static void Devolver16(IMMDeviceEnumerator en)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Chave);
            if (k.GetValue(Valor16) is not string id) return;
            // sem ela no Windows (o VB-CABLE foi removido), não há o que devolver
            if (Estado(en, id) is { } e && e != ATIVO && Mostrar(id, true) is var hr && hr < 0) { Falha.Registrar(new COMException("CABLE In 16ch: o Windows não deixou ligar de novo", hr)); return; }
            k.DeleteValue(Valor16, false);
        }

        internal static bool Eh16Canais(string nome) => nome != null && Dezesseis.IsMatch(nome);
        static readonly Regex Dezesseis = new(@"\b16\s*ch", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static uint? Estado(IMMDeviceEnumerator en, string id)
        {
            if (en.GetDevice(id, out var d) < 0 || d == null) return null;
            try { return d.GetState(out uint e) < 0 ? null : e; }
            finally { Marshal.ReleaseComObject(d); }
        }

        static int Mostrar(string id, bool sim)
        {
            var pol = (IPolicyConfig)new PolicyConfigClient();
            try { return pol.SetEndpointVisibility(id, sim ? 1 : 0); }
            finally { Marshal.ReleaseComObject(pol); }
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
            void GetDefaultAudioEndpoint();
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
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
            [PreserveSig] int GetState(out uint estado);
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

        // a mesma do AparelhoPadrao.cs, com os dois métodos de propriedade e o de ativar ou desativar (o segundo argumento: 0 = propriedades do aparelho, 1 = efeitos)
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7(); void M8();
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int efeitos, ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int efeitos, ref PROPERTYKEY k, ref PROPVARIANT v);
            void SetDefaultEndpoint();
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visivel);
        }
    }
}
