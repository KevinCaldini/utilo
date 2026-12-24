using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using static Utilo.Addons.SomDoWindows;

namespace Utilo.Addons
{
    /// <summary>
    /// Os nomes com que os cabos da VB-Audio aparecem no Windows, no Discord e nos jogos. A VB-Audio dá os nomes do ponto de
    /// vista do cabo; os nossos são do ponto de vista de quem escolhe:
    ///
    ///   VB-CABLE     CABLE Output (gravação)          Utilo Sound - Entrada      o microfone do Discord e dos jogos
    ///   VB-CABLE     CABLE Input (reprodução)         Utilo Sound - Não usar     por onde o Utilo manda a voz; não é caixa de som
    ///   HI-FI Cable  Hi-Fi Cable Input (reprodução)   Utilo Sound - Saída        a saída de som do Windows
    ///   HI-FI Cable  Hi-Fi Cable Output (gravação)    Utilo Sound - Não usar     de onde o Utilo pega o som do PC; não é microfone
    ///
    /// É o mesmo campo que "Renomear" muda nas Configurações de Som: só o nome que o Windows guarda para o aparelho. Os drivers
    /// da VB-Audio e a assinatura deles não são tocados, e o nome da VB-Audio continua à vista entre parênteses, posto pelo
    /// próprio Windows. Os quatro ficam sempre ATIVOS: o Windows não deixa tocar nem gravar em aparelho desativado. Só a
    /// "CABLE In 16ch", que não serve para nada aqui, é desativada ou, se o Windows não deixar, vira "Utilo Sound 16CH - Não
    /// usar" (veja <see cref="Cuidar16"/>).
    ///
    /// Dois aparelhos têm o mesmo nome "Utilo Sound - Não usar", e qualquer um pode ser renomeado à mão: aqui e no Utilo Sound,
    /// quem é quem sai sempre da placa, do sentido e do tipo da ponta, que são do driver. O nome só diz se falta trocar.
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
        public const string Retorno = "Utilo Sound - Não usar";
        /// <summary>A entrada extra do VB-CABLE, quando não dá para desativar.</summary>
        public const string Extra16 = "Utilo Sound 16CH - Não usar";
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
            new(0, true, "Hi-Fi Cable Input", Reproducao), new(1, true, "Hi-Fi Cable Output", Retorno, "Utilo Sound - Retorno PC"),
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

        /// <summary>
        /// A "CABLE In 16ch" está ativa: há o que fazer com ela? Sim enquanto ninguém tentou desativá-la ou enquanto ela não tiver
        /// o nome que avisa para não usar (o Windows recusou, ou a pessoa a ligou de novo).
        /// </summary>
        public static bool Falta16(string nome)
        {
            if (nome != Extra16) return true;
            using var k = Registry.CurrentUser.OpenSubKey(Chave);
            return k?.GetValue(Valor16) == null && k?.GetValue(Valor16Recusado) == null;
        }

        // a categoria de cada ponta de reprodução no .inf do VB-CABLE (VBCABLE.OUTPUTGUID1 e VBCABLE.OUTPUTGUID2)
        const string TipoComum = "B961F7FD-8C2D-4378-9DA3-5A3A89511B74", Tipo16 = "B961F7FD-8C2D-4378-9DA3-5A3A89511B75";

        /// <summary>
        /// Esta ponta de reprodução do VB-CABLE é a "CABLE In 16ch"? As duas têm a mesma placa e o mesmo formato (2 canais, 48000
        /// Hz), então quem diz é o tipo gravado no driver; sem ele, o nome de fábrica guardado por id antes de qualquer troca; e só
        /// num cabo nunca visto, o nome de agora. Um nome trocado não confunde as duas.
        /// </summary>
        public static bool Eh16(string id, string nome, string tipo)
        {
            if (tipo?.Contains(Tipo16, StringComparison.OrdinalIgnoreCase) == true) return true;
            if (tipo?.Contains(TipoComum, StringComparison.OrdinalIgnoreCase) == true) return false;
            return Eh16Canais(Original(id) ?? nome);
        }

        // ---------------- quem pede (o Utilo aberto, o desinstalador) ----------------

        /// <summary>Roda o ajudante e espera por ele. Fora da linha da interface.</summary>
        public static async Task<Resultado> Pedir(Pedido o, bool comoAdministrador, CancellationToken fim)
        {
            int c = await Ajudante(Argumento + " " + o, comoAdministrador, fim).ConfigureAwait(false);
            return Enum.IsDefined((Resultado)c) ? (Resultado)c : Resultado.Falhou;
        }

        /// <summary>O Utilo em outro processo, só para conversar com a parte não documentada do Windows. Devolve o código de saída.</summary>
        internal static async Task<int> Ajudante(string argumentos, bool comoAdministrador, CancellationToken fim)
        {
            var exe = Environment.ProcessPath;
            if (exe == null || !Path.GetFileName(exe).Equals("Utilo.exe", StringComparison.OrdinalIgnoreCase)) return (int)Resultado.Falhou;
            try
            {
                var i = new ProcessStartInfo(exe, argumentos) { UseShellExecute = comoAdministrador, CreateNoWindow = true };
                if (comoAdministrador) i.Verb = "runas";
                using var p = Process.Start(i);
                if (p == null) return (int)Resultado.Falhou;
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(fim);
                limite.CancelAfter(TimeSpan.FromSeconds(comoAdministrador ? 60 : 15));
                try { await p.WaitForExitAsync(limite.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!comoAdministrador) { p.Kill(); throw; }   // preso: não fica para trás
                if (p.ExitCode is >= 0 and < 16) return p.ExitCode;
                Falha.Registrar(new InvalidOperationException($"{argumentos}: o ajudante caiu (0x{p.ExitCode:X8})"));
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223 /*ERROR_CANCELLED*/) { return (int)Resultado.SemPermissao; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OperationCanceledException or InvalidOperationException) { Falha.Registrar(ex); }
            return (int)Resultado.Falhou;
        }

        // ---------------- o ajudante ----------------

        const string Chave = @"Software\Utilo", Valor = "NomesDoCabo", Valor16 = "Cabo16chDesativado", Valor16Recusado = "Cabo16chRecusado", ChaveOriginais = Chave + @"\NomesOriginais";

        /// <summary>"Utilo.exe --nomes-do-cabo Pedido": troca, confere e devolve o código de saída.</summary>
        public static int Executar(string pedido)
        {
            if (!Enum.TryParse<Pedido>(pedido, true, out var o)) o = Pedido.Automatico;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Chave))
                    if (o == Pedido.Originais) k.SetValue(Valor, "originais");
                    else if (o == Pedido.Utilo) { k.DeleteValue(Valor, false); k.DeleteValue(Valor16Recusado, false); }   // pediu: vale tentar de novo
                    else if (k.GetValue(Valor) as string == "originais") return (int)Resultado.NadaAFazer;
                return (int)Trocar(o != Pedido.Originais);
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or IOException or System.Security.SecurityException) { Falha.Registrar(ex); return (int)Resultado.Falhou; }
        }

        static Resultado Trocar(bool nossos)
        {
            var en = Enumerador();
            var r = Resultado.NadaAFazer;
            try
            {
                foreach (var fluxo in new[] { 0, 1 })
                    foreach (var (d, id) in Ativos(en, fluxo))
                        try
                        {
                            // só os cabos da VB-Audio e só com um nome esperado: um nome que a pessoa deu fica como está
                            var placa = Texto(d, Placa); var atual = Texto(d, Nome);
                            bool hifi = CaboVirtual.EhHiFi(placa);
                            if (atual == null || placa?.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) != true || !hifi && !placa.Contains("Virtual Cable", StringComparison.OrdinalIgnoreCase)) continue;
                            if (fluxo == 0 && !hifi && Eh16(id, atual, Texto(d, Tipo))) continue;      // essa tem um cuidado só dela
                            var p = Array.Find(Pontas, x => x.Fluxo == fluxo && x.HiFi == hifi);
                            if (nossos ? !p.Trocavel(atual) : atual != p.Novo && Array.IndexOf(p.Antigos, atual) < 0) continue;
                            if (nossos && atual.Equals(p.Original, StringComparison.OrdinalIgnoreCase)) GuardarOriginal(id, atual);
                            var deu = Renomear(d, atual, nossos ? p.Novo : Original(id) ?? p.Original);
                            if (deu > r || r == Resultado.NadaAFazer) r = deu;
                        }
                        finally { Marshal.ReleaseComObject(d); }
                // o que não der certo aqui não atrapalha os nomes: a entrada de 16 canais só fica à vista
                try { var deu = nossos ? Cuidar16(en) : Devolver16(en); if (r == Resultado.NadaAFazer) r = deu; }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); }
            }
            finally { Marshal.ReleaseComObject(en); }
            return r;
        }

        // o nome de fábrica exato de cada aparelho, para voltar a ele
        static void GuardarOriginal(string id, string nome) { using var k = Registry.CurrentUser.CreateSubKey(ChaveOriginais); k.SetValue(id, nome); }
        static string Original(string id) { using var k = Registry.CurrentUser.OpenSubKey(ChaveOriginais); return k?.GetValue(id) as string; }

        // ---------------- a CABLE In 16ch ----------------

        /// <summary>
        /// Desativa no Windows a "CABLE In 16ch", uma entrada extra dos pacotes novos do VB-CABLE que só confunde. Se ela estiver em
        /// uso como padrão, se o Windows recusar ou se o microfone virtual cair junto (aí desfaz), ela fica ativa com o nome
        /// "Utilo Sound 16CH - Não usar". Se a pessoa a ligar de novo, fica ligada, também com esse nome.
        /// </summary>
        static Resultado Cuidar16(IMMDeviceEnumerator en)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Chave);
            var (alvo, nome, pontas) = Achar16(en);
            if (alvo == null) return Resultado.NadaAFazer;
            if (Original(alvo) == null && Eh16Canais(nome) && nome != Extra16) GuardarOriginal(alvo, nome);

            if (k.GetValue(Valor16) == null && k.GetValue(Valor16Recusado) == null)
            {
                if (Desativar16(en, alvo, pontas) is { } porque) { k.SetValue(Valor16Recusado, porque); Shell.Log("CABLE In 16ch: continua ativa, só com outro nome: " + porque); }
                else { k.SetValue(Valor16, alvo); Shell.Log("CABLE In 16ch: desativada no Windows " + alvo); return Resultado.Trocado; }
            }
            return nome == Extra16 ? Resultado.NadaAFazer : RenomearPorId(en, alvo, nome, Extra16);
        }

        /// <summary>Nulo: desativada, com as duas pontas do microfone virtual ainda ativas. Senão, por que não deu.</summary>
        static string Desativar16(IMMDeviceEnumerator en, string alvo, List<string> pontas)
        {
            if (pontas.Count < 2) return "o microfone virtual não está inteiro";
            for (int papel = 0; papel < 3; papel++) if (AparelhoPadrao.Ler(AparelhoPadrao.Saida, papel) == alvo) return "é a saída padrão do Windows";
            int hr = Mostrar(alvo, false);
            if (hr < 0) return $"SetEndpointVisibility 0x{hr:X8}";
            uint? e = ATIVO;
            for (int i = 0; i < 15 && e == ATIVO; i++) { Thread.Sleep(100); e = Estado(en, alvo); }
            if (e == ATIVO) return $"SetEndpointVisibility 0x{hr:X8}, mas continuou ativa";
            if (pontas.TrueForAll(p => Estado(en, p) == ATIVO)) return null;
            Mostrar(alvo, true);
            Thread.Sleep(400);
            return "o microfone virtual caiu junto; desfeito";
        }

        /// <summary>A "CABLE In 16ch" ativa (nulo: não há) e as duas pontas do microfone virtual.</summary>
        static (string Id, string Nome, List<string> Pontas) Achar16(IMMDeviceEnumerator en)
        {
            string alvo = null, dela = null;
            var pontas = new List<string>();
            foreach (var fluxo in new[] { 0, 1 })
                foreach (var (d, id) in Ativos(en, fluxo))
                    try
                    {
                        if (Texto(d, Placa)?.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase) != true) continue;
                        var nome = Texto(d, Nome);
                        if (fluxo == 0 && Eh16(id, nome, Texto(d, Tipo))) (alvo, dela) = (id, nome); else pontas.Add(id);
                    }
                    finally { Marshal.ReleaseComObject(d); }
            return (alvo, dela, pontas);
        }

        /// <summary>Liga de novo a que o Utilo desativou e devolve o nome dela (desinstalação ou nomes originais de volta).</summary>
        static Resultado Devolver16(IMMDeviceEnumerator en)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Chave);
            if (k.GetValue(Valor16) is string id)
            {
                // sem ela no Windows (o VB-CABLE foi removido), não há o que devolver
                if (Estado(en, id) is { } e && e != ATIVO)
                {
                    if (Mostrar(id, true) is var hr && hr < 0) { Falha.Registrar(new COMException("CABLE In 16ch: o Windows não deixou ligar de novo", hr)); return Resultado.Falhou; }
                    for (int i = 0; i < 15 && Estado(en, id) != ATIVO; i++) Thread.Sleep(100);
                }
                k.DeleteValue(Valor16, false);
            }
            k.DeleteValue(Valor16Recusado, false);
            var (alvo, nome, _) = Achar16(en);
            return nome == Extra16 ? RenomearPorId(en, alvo, nome, Original(alvo) ?? "CABLE In 16ch") : Resultado.NadaAFazer;
        }

        internal static bool Eh16Canais(string nome) => nome != null && Dezesseis.IsMatch(nome);
        static readonly Regex Dezesseis = new(@"\b16\s*ch", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static int Mostrar(string id, bool sim)
        {
            var pol = Politica();
            try { return pol.SetEndpointVisibility(id, sim ? 1 : 0); }
            finally { Marshal.ReleaseComObject(pol); }
        }

        static Resultado RenomearPorId(IMMDeviceEnumerator en, string id, string de, string para)
        {
            if (en.GetDevice(id, out var d) < 0 || d == null) return Resultado.Falhou;
            try { return Renomear(d, de, para); }
            finally { Marshal.ReleaseComObject(d); }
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
            for (int i = 0; i < 10; i++) { if (Texto(d, Nome) == para) return Resultado.Trocado; Thread.Sleep(100); }
            Falha.Registrar(new InvalidOperationException($"VB-CABLE: o Windows aceitou, mas não trocou \"{de}\""));
            return Resultado.Falhou;
        }

        static int PeloCaminhoDocumentado(IMMDevice d, string para)
        {
            int hr = d.OpenPropertyStore(2 /*STGM_READWRITE*/, out var s);
            if (hr < 0) return hr;
            var v = PROPVARIANT.De(para);
            try
            {
                var nome = Nome;
                hr = s.SetValue(ref nome, ref v);
                return hr < 0 ? hr : s.Commit();
            }
            finally { PropVariantClear(ref v); Marshal.ReleaseComObject(s); }
        }

        static int PeloPainelDeSom(IMMDevice d, string de, string para)
        {
            int hr = d.GetId(out var id);
            if (hr < 0) return hr;
            var pol = Politica();
            try
            {
                var nome = Nome;
                // lê primeiro: se não vier o nome que já se conhece, a interface não é a esperada e nada é escrito
                hr = pol.GetPropertyValue(id, 0, ref nome, out var atual);
                if (hr < 0) return hr;
                bool certo = atual.Texto == de;
                PropVariantClear(ref atual);
                if (!certo) return E_UNEXPECTED;
                var v = PROPVARIANT.De(para);
                try { return pol.SetPropertyValue(id, 0, ref nome, ref v); }
                finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(pol); }
        }
    }
}
