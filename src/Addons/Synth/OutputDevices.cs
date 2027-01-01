using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Synth
{
    /// <summary>Uma saída de som do Windows ligada agora: fone, caixa, monitor, Bluetooth ou a do Utilo Sound.</summary>
    /// <param name="Virtual">Um cabo virtual ou outro aparelho que só existe em programa: o som ainda passa por outro lugar antes de chegar ao ouvido.</param>
    sealed record Saida(string Id, string Nome, bool Padrao, bool Bluetooth, bool Virtual = false);

    static class OutputDevices
    {
        static readonly PropertyKey Barramento = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);   // PKEY_Device_EnumeratorName
        static readonly PropertyKey Recipiente = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);    // PKEY_Device_ContainerId
        static readonly Guid OProprioPc = new("00000000-0000-0000-ffff-ffffffffffff");

        /// <summary>
        /// Todas as saídas, com a padrão primeiro. Só ficam de fora as pontes internas do Utilo Sound, que ele mesmo batiza de "Não usar": o que
        /// toca nelas vai parar no microfone virtual.
        /// </summary>
        public static List<Saida> Listar(MMDeviceEnumerator en)
        {
            string padrao = null;
            if (en.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var p)) using (p) padrao = p.ID;
            var r = new List<Saida>();
            using var lista = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            for (int i = 0; i < lista.Count; i++)
                try
                {
                    using var d = lista[i];
                    string id = d.ID, nome = d.FriendlyName ?? "";
                    if (id != padrao && nome.StartsWith("Utilo Sound", StringComparison.Ordinal) && nome.Contains("Não usar", StringComparison.Ordinal)) continue;
                    r.Add(new Saida(id, Limpo(nome), id == padrao, Bluetooth(d, out bool programa), programa));
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); }     // saiu no meio da leitura
            return r.OrderBy(x => !x.Padrao).ToList();
        }

        /// <summary>
        /// O aparelho de verdade em que uma saída virtual acaba. Os cabos da VB-Audio guardam de 80 a 130 ms de som por dentro, e nenhum ajuste
        /// daqui tira isso: para tocar no tempo, só indo direto ao fone. Quem sabe qual ele é são as saídas escolhidas no Utilo Sound. Nulo: não há
        /// como saber, e o som segue pelo cabo.
        /// </summary>
        public static Saida PorTras(Saida s, IReadOnlyList<Saida> todas, string config = null)
        {
            if (s is not { Virtual: true }) return null;
            try
            {
                var f = new FileInfo(config ?? Path.Combine(Disk.AppData("Sound"), "config.json"));
                if (!f.Exists || f.Length > 8 << 20) return null;
                using var j = JsonDocument.Parse(File.ReadAllText(f.FullName));
                bool Sim(JsonElement e, string nome) => e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.True;
                string Texto(JsonElement e, string nome) => e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                if (!j.RootElement.TryGetProperty("Canais", out var canais) || canais.ValueKind != JsonValueKind.Array) return null;
                bool avancado = Sim(j.RootElement, "Avancado");
                return canais.EnumerateArray()
                    .Where(c => c.TryGetProperty("Tipo", out var t) && t.ValueKind == JsonValueKind.Number && t.GetInt32() == SaidaNoSound && !Sim(c, "Mudo"))
                    .Select(c => (Numero: c.TryGetProperty("Numero", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0, Id: Texto(c, "AparelhoId"), Nome: Texto(c, "AparelhoNome"), OuveOPc: Sim(c, "OuvirHiFi") || Sim(c, "OuvirPc")))
                    // no Modo Simples dele só a primeira toca
                    .Where(c => c.OuveOPc && (avancado || c.Numero == 1)).OrderBy(c => c.Numero)
                    .Select(c => todas.FirstOrDefault(x => x.Id == c.Id) ?? todas.FirstOrDefault(x => x.Nome == c.Nome)).FirstOrDefault(x => x is { Virtual: false });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException) { Falha.Registrar(ex); return null; }
        }
        const int SaidaNoSound = 2;      // TipoCanal.Saida, em ChannelModels.cs

        /// <summary>"Utilo Sound - Saída (VB-Audio Hi-Fi Cable)": o nome já diz tudo.</summary>
        static string Limpo(string nome) => nome.StartsWith("Utilo Sound - ", StringComparison.Ordinal) && nome.IndexOf(" (", StringComparison.Ordinal) is > 0 and var i ? nome[..i] : nome;

        /// <summary>Só lê propriedades: abrir o aparelho já mexeria no fone.</summary>
        static bool Bluetooth(MMDevice d, out bool programa)
        {
            programa = false;
            try
            {
                using var p = d.Properties;
                p.TryGetValue(Barramento, out string por);
                programa = por != null && por.Equals("ROOT", StringComparison.OrdinalIgnoreCase);
                bool deFora = p.TryGetValue(Recipiente, out Guid g) && g != Guid.Empty && g != OProprioPc;
                // em muitos notebooks o som Bluetooth passa pela placa da Intel, que também cuida das caixas internas
                return por != null && (por.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) || deFora && por.Equals("INTELAUDIO", StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or NotSupportedException or NotImplementedException) { Falha.Registrar(ex); return false; }
        }
    }
}
