using System;
using System.Collections.Generic;
using System.Linq;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>Um aparelho de som ligado. "Cabo" é o nome do cabo virtual (VB-CABLE) de que ele é uma das pontas.</summary>
    public sealed record Aparelho(string Id, string Nome, bool Captura, bool Padrao, string Cabo)
    {
        /// <summary>Ligado por Bluetooth.</summary>
        public bool Bluetooth { get; init; }
        /// <summary>O equipamento a que pertence: o fone e o microfone do mesmo headset têm o mesmo (nulo: o próprio PC ou não informado).</summary>
        public string Equipamento { get; init; }
        /// <summary>É o padrão de comunicação do Windows: o que as chamadas usam.</summary>
        public bool PadraoDeChamada { get; init; }
        /// <summary>A entrada extra dos cabos novos, "CABLE In 16ch": existe para outros usos e não é a que faz par com a CABLE Output.</summary>
        public bool De16Canais => Cabo != null && DezesseisCanais.IsMatch(Nome);
        static readonly System.Text.RegularExpressions.Regex DezesseisCanais = new(@"\b16\s*ch", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    /// <summary>Um cabo virtual completo: o que o Utilo toca na Entrada sai como microfone na Saída.</summary>
    public sealed record Cabo(string Nome, Aparelho Entrada, Aparelho Saida);

    /// <summary>Fotografia dos aparelhos num instante (imutável: qualquer linha pode ler).</summary>
    public sealed partial class Catalogo
    {
        /// <summary>
        /// No lugar do id: ainda não escolhido. As versões antigas ofereciam "Padrão do Windows"; hoje vira o aparelho de verdade
        /// na primeira leitura (<see cref="Mesa.FixarPadrao"/>).
        /// </summary>
        public const string Padrao = "padrao";

        public static readonly Catalogo Vazio = new(Array.Empty<Aparelho>());

        public IReadOnlyList<Aparelho> Todos { get; }
        public IReadOnlyList<Cabo> Cabos { get; }
        public IEnumerable<Aparelho> Microfones => Todos.Where(a => a.Captura && a.Cabo == null);
        public IEnumerable<Aparelho> Saidas => Todos.Where(a => !a.Captura);
        public bool TemCabo => Cabos.Count > 0;

        public Catalogo(IReadOnlyList<Aparelho> todos)
        {
            // a entrada comum vem sempre antes da de 16 canais, e é ela que faz par com a outra ponta
            Todos = todos = todos.OrderBy(a => a.De16Canais).ToList();
            Cabos = todos.Where(a => a.Cabo != null).GroupBy(a => a.Cabo)
                .Select(g => new Cabo(g.Key, g.FirstOrDefault(a => !a.Captura), g.FirstOrDefault(a => a.Captura)))
                .Where(c => c.Entrada != null)
                .OrderBy(c => c.Nome.Length).ThenBy(c => c.Nome, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Acha o aparelho escolhido (por id; se o id mudou, pelo nome guardado).</summary>
        public Aparelho Resolver(string id, string nome, bool captura)
        {
            if (id == null) return null;
            if (id == Padrao)
                return PadraoDoWindows(captura) is { Cabo: null } p ? p : Todos.FirstOrDefault(a => a.Captura == captura && a.Cabo == null);
            return Todos.FirstOrDefault(a => a.Id == id)
                ?? (nome == null ? null : Todos.FirstOrDefault(a => a.Captura == captura && a.Nome == nome));
        }

        /// <summary>O aparelho padrão do Windows agora, seja qual for (pode ser uma ponta do cabo).</summary>
        public Aparelho PadraoDoWindows(bool captura) => Todos.FirstOrDefault(a => a.Captura == captura && a.Padrao);

        /// <summary>O microfone que as chamadas usam agora.</summary>
        public Aparelho MicrofoneDeChamada => Todos.FirstOrDefault(a => a.Captura && a.PadraoDeChamada);

        public Cabo ResolverCabo(string nome) => Cabos.FirstOrDefault(c => c.Nome == nome) ?? Cabos.FirstOrDefault();

        public bool Igual(Catalogo o) => o != null && Todos.SequenceEqual(o.Todos);

        // ---------------- leitura do Windows (linha de controle ou tarefa de fundo, nunca a da interface) ----------------

        public static Catalogo Ler(MMDeviceEnumerator en)
        {
            var r = new List<Aparelho>();
            foreach (var fluxo in new[] { DataFlow.Capture, DataFlow.Render })
            {
                string padrao = null, chamada = null;
                if (en.TryGetDefaultAudioEndpoint(fluxo, Role.Multimedia, out var p)) using (p) padrao = p.ID;
                if (en.TryGetDefaultAudioEndpoint(fluxo, Role.Communications, out var q)) using (q) chamada = q.ID;
                using var lista = en.EnumerateAudioEndPoints(fluxo, DeviceState.Active);
                for (int i = 0; i < lista.Count; i++)
                    try
                    {
                        using var d = lista[i];
                        string id = d.ID, nome = d.FriendlyName;
                        string placa = "";
                        try { placa = d.DeviceFriendlyName ?? ""; } catch (Exception ex) { Falha.Registrar(ex); }
                        var (bt, equipamento) = Ligacao(d);
                        r.Add(new Aparelho(id, nome, fluxo == DataFlow.Capture, id == padrao, NomeDoCabo(nome, placa)) { Bluetooth = bt, Equipamento = equipamento, PadraoDeChamada = id == chamada });
                    }
                    catch (Exception ex) { Falha.Registrar(ex); }   // saiu no meio da leitura
            }
            return new Catalogo(r);
        }

        static readonly PropertyKey Barramento = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);   // PKEY_Device_EnumeratorName
        static readonly PropertyKey Recipiente = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);    // PKEY_Device_ContainerId
        static readonly Guid OProprioPc = new("00000000-0000-0000-ffff-ffffffffffff");

        /// <summary>É Bluetooth? E de que equipamento faz parte? Só lê propriedades: abrir o aparelho já mexeria no fone.</summary>
        static (bool, string) Ligacao(MMDevice d)
        {
            try
            {
                using var p = d.Properties;
                p.TryGetValue(Barramento, out string por);
                string de = p.TryGetValue(Recipiente, out Guid g) && g != Guid.Empty && g != OProprioPc ? g.ToString() : null;
                return (EhBluetooth(por, de != null), de);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException or NotSupportedException or NotImplementedException) { Falha.Registrar(ex); return (false, null); }
        }

        /// <summary>
        /// "BTHENUM", "BTHHFENUM", "BTHLEDEVICE"... são o Bluetooth do Windows. Em muitos notebooks o som Bluetooth passa pela
        /// placa da Intel ("INTELAUDIO"), que também cuida das caixas internas: aí, só o que não é do próprio PC conta.
        /// </summary>
        internal static bool EhBluetooth(string barramento, bool deFora) => barramento != null
            && (barramento.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) || deFora && barramento.Equals("INTELAUDIO", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Nome do cabo VB-CABLE a que o aparelho pertence, ou nulo. Vale para o gratuito ("VB-Audio Virtual Cable"), os
        /// pacotes A+B e C+D ("VB-Audio Cable A"...) e o Hi-Fi Cable; as entradas do VoiceMeeter não são cabos.
        /// </summary>
        public static string NomeDoCabo(string nome, string placa)
        {
            string onde = placa;
            if (string.IsNullOrEmpty(onde))
            {
                int a = nome.LastIndexOf('('), b = nome.LastIndexOf(')');
                onde = a >= 0 && b > a ? nome[(a + 1)..b] : nome;
            }
            if (!onde.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
                || !onde.Contains("Cable", StringComparison.OrdinalIgnoreCase)) return null;
            // "2- VB-Audio Virtual Cable": o Windows numera quando o cabo é reinstalado, e as duas pontas podem ganhar números diferentes
            int vb = onde.IndexOf("VB-Audio", StringComparison.OrdinalIgnoreCase);
            var r = onde[(vb + 8)..].Trim();
            return r.Equals("Virtual Cable", StringComparison.OrdinalIgnoreCase) ? "CABLE" : r.Replace("Cable ", "CABLE-", StringComparison.OrdinalIgnoreCase);
        }
    }
}
