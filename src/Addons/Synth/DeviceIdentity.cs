using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Quem é o aparelho de verdade por trás de uma porta MIDI. Com número de série de fábrica, a chave é dele e o acompanha em qualquer porta
    /// USB. Sem ele, o Windows só sabe o modelo e a porta em que está, e a chave é o par dos dois.
    /// </summary>
    /// <param name="Chave">Nunca o número da porta MIDI (0, 1, 2…), que muda a cada aparelho que entra ou sai.</param>
    /// <param name="Modelo">Fabricante e modelo (VID e PID), iguais em dois teclados do mesmo tipo.</param>
    sealed record Identidade(string Chave, string Modelo, bool TemSerie);

    static unsafe class DeviceIdentity
    {
        /// <summary>
        /// Do endereço do aparelho no Windows (o mesmo texto do DeviceInformation.Id: "\\?\usb#vid_0499&amp;pid_160f…") sobe até o aparelho USB
        /// inteiro, que é quem guarda o número de série.
        /// </summary>
        public static Identidade De(string endereco, string nome)
        {
            try
            {
                if (endereco != null && Instancia(endereco) is { } id)
                {
                    string acima = id;
                    if (CM_Locate_DevNodeW(out uint no, id, 0) == 0)
                        for (int i = 0; i < 8 && acima != null; i++)
                        {
                            if (Usb(acima) is { } u) return u;
                            acima = CM_Get_Parent(out no, no, 0) == 0 ? Id(no) : null;
                        }
                    return DaInstancia(id, nome);
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { Falha.Registrar(ex); }
            return new Identidade("nome:" + nome, "nome:" + nome, false);
        }

        /// <summary>"USB\VID_0499&amp;PID_160F\serial". A parte de um aparelho composto ("&amp;MI_00") não serve: o número dela é sempre inventado.</summary>
        public static Identidade Usb(string id)
        {
            var m = Regex.Match(id, @"^USB\\(VID_[0-9A-F]{4}&PID_[0-9A-F]{4})[^\\]*\\(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success || id.Contains("&MI_", StringComparison.OrdinalIgnoreCase)) return null;
            // o Windows inventa um número com "&" quando o aparelho não tem o dele
            string modelo = m.Groups[1].Value.ToUpperInvariant(), qual = m.Groups[2].Value.ToUpperInvariant();
            return new Identidade("usb:" + modelo + "\\" + qual, "usb:" + modelo, !qual.Contains('&'));
        }

        /// <summary>Os que não são USB (Bluetooth, rede, outros programas): o próprio endereço, que o Windows mantém entre uma ligação e outra.</summary>
        static Identidade DaInstancia(string id, string nome) => new("dev:" + id.ToUpperInvariant(), "nome:" + nome, true);

        static string Instancia(string endereco)
        {
            var chave = new DEVPROPKEY { fmtid = new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), pid = 256 };     // DEVPKEY_Device_InstanceId
            var b = stackalloc char[512]; uint n = 1024;
            return CM_Get_Device_Interface_PropertyW(endereco, &chave, out _, b, ref n, 0) == 0 ? new string(b) : null;
        }

        static string Id(uint no) { var b = stackalloc char[512]; return CM_Get_Device_IDW(no, b, 512, 0) == 0 ? new string(b) : null; }

        /// <summary>
        /// O Windows põe "2 - " na frente quando o mesmo teclado já esteve em outra porta USB. Fora o caso de dois iguais ligados juntos, isso
        /// só confunde.
        /// </summary>
        public static List<string> NomesLimpos(IReadOnlyList<string> nomes)
        {
            var limpos = nomes.Select(n => Regex.Replace(n, @"^\d{1,3}\s?-\s?(?=\S)", "")).ToList();
            var r = new List<string>();
            for (int i = 0; i < nomes.Count; i++)
            {
                string mostra = limpos.Count(x => x == limpos[i]) > 1 ? nomes[i] : limpos[i], unico = mostra;
                for (int k = 2; r.Contains(unico); k++) unico = $"{mostra} ({k})";
                r.Add(unico);
            }
            return r;
        }

        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_Interface_PropertyW(string endereco, DEVPROPKEY* chave, out uint tipo, void* b, ref uint bytes, uint opcoes);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Locate_DevNodeW(out uint no, string id, uint opcoes);
        [DllImport("cfgmgr32.dll")] static extern uint CM_Get_Parent(out uint pai, uint no, uint opcoes);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_IDW(uint no, char* b, uint n, uint opcoes);
    }

    /// <summary>O nome que a pessoa deu a um teclado.</summary>
    sealed class Apelido
    {
        public string Chave { get; set; }
        public string Modelo { get; set; }
        /// <summary>O nome de fábrica, para a lista fazer sentido a quem abrir o arquivo.</summary>
        public string Nome { get; set; }
        public string Texto { get; set; }
    }

    static class Apelidos
    {
        public const int Maximo = 40;
        static Preferencias P => SynthSettings.Valor;

        /// <summary>
        /// O apelido deste aparelho. Um sem número de série que mudou de porta USB chega com outra chave: se o apelido do mesmo modelo está sem
        /// dono (só um, e o aparelho dele não está ligado), é ele. Na dúvida entre dois iguais, nenhum é adivinhado.
        /// </summary>
        public static string De(PortaMidi t, IEnumerable<PortaMidi> ligadas)
        {
            var l = P.Apelidos;
            if (l.Find(a => a.Chave == t.Id) is { } certo) return certo.Texto;
            if (t.TemSerie) return null;
            var orfaos = l.Where(a => a.Modelo == t.Modelo && !ligadas.Any(x => x.Id == a.Chave)).ToList();
            if (orfaos.Count != 1 || ligadas.Count(x => x.Modelo == t.Modelo) != 1) return null;
            orfaos[0].Chave = t.Id; SynthSettings.Touch();
            return orfaos[0].Texto;
        }

        /// <summary>Vazio tira o apelido.</summary>
        public static void Dar(PortaMidi t, string texto)
        {
            texto = Regex.Replace(texto ?? "", @"\s+", " ").Trim();
            if (texto.Length > Maximo) texto = texto[..Maximo].Trim();
            P.Apelidos.RemoveAll(a => a.Chave == t.Id);
            if (texto.Length > 0 && texto != t.Nome) P.Apelidos.Add(new Apelido { Chave = t.Id, Modelo = t.Modelo, Nome = t.Nome, Texto = texto });
            SynthSettings.Touch();
        }

        /// <summary>O apelido ou, sem ele, o nome de fábrica.</summary>
        public static string Curto(PortaMidi t, IEnumerable<PortaMidi> ligadas) => De(t, ligadas) ?? t.Nome;

        /// <summary>"Meu Yamaha — Digital Piano-1": o apelido na frente, e o nome de fábrica sempre junto.</summary>
        public static string Mostrar(PortaMidi t, IEnumerable<PortaMidi> ligadas) => De(t, ligadas) is { } a ? a + " — " + t.Nome : t.Nome;
    }
}
