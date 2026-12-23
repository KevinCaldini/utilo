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
        /// <summary>É uma ponta do HI-FI Cable, que só leva o som do Windows: nunca é microfone virtual.</summary>
        public bool HiFi => Cabo == Catalogo.NomeHiFi;
        /// <summary>
        /// Peça interna: existe no Windows, mas não é para escolher na mesa. O que toca na ponta do VB-CABLE sai no microfone
        /// virtual, e o que toca no HI-FI Cable volta como som do PC.
        /// </summary>
        public bool Interno => HiFi || De16Canais || Cabo == Catalogo.NomeDoVbCable && !Captura;
        /// <summary>A taxa em que o Windows trabalha com ele. Só é lida nas pontas do HI-FI Cable (0: não lida).</summary>
        public int Taxa { get; init; }
        /// <summary>
        /// A entrada extra dos cabos novos, "CABLE In 16ch": existe para outros usos e não é a que faz par com a CABLE Output. Sai do
        /// tipo da ponta no driver, não do nome (<see cref="NomesDoCabo.Eh16"/>).
        /// </summary>
        public bool De16Canais { get; init; }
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

        public const string NomeDoVbCable = "CABLE", NomeHiFi = "HI-FI";

        public IReadOnlyList<Aparelho> Todos { get; }
        /// <summary>O HI-FI Cable, à parte dos microfones virtuais (nulo: não está no Windows). A Saida pode faltar.</summary>
        public Cabo HiFi { get; }
        /// <summary>Os cabos que servem de microfone virtual. O HI-FI Cable nunca está aqui.</summary>
        public IReadOnlyList<Cabo> Cabos { get; }
        public IEnumerable<Aparelho> Microfones => Todos.Where(a => a.Captura && a.Cabo == null);
        public IEnumerable<Aparelho> Saidas => Todos.Where(a => !a.Captura);
        public bool TemCabo => Cabos.Count > 0;

        public Catalogo(IReadOnlyList<Aparelho> todos)
        {
            // a entrada comum vem sempre antes da de 16 canais, e é ela que faz par com a outra ponta
            Todos = todos = todos.OrderBy(a => a.De16Canais).ToList();
            if (todos.FirstOrDefault(a => a.HiFi && !a.Captura) is { } hifi) HiFi = new Cabo(NomeHiFi, hifi, todos.FirstOrDefault(a => a.HiFi && a.Captura));
            Cabos = todos.Where(a => a.Cabo != null && !a.HiFi).GroupBy(a => a.Cabo)
                .Select(g => new Cabo(g.Key, g.FirstOrDefault(a => !a.Captura), g.FirstOrDefault(a => a.Captura)))
                .Where(c => c.Entrada != null)
                .OrderBy(c => c.Nome.Length).ThenBy(c => c.Nome, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Acha o aparelho escolhido: por id; se o id mudou, pelo nome guardado. Uma ponta de cabo nunca é procurada pelo nome, que
        /// muda e se repete ("Utilo Sound - Não usar" são dois): vale a placa entre parênteses, posta pelo driver.
        /// </summary>
        public Aparelho Resolver(string id, string nome, bool captura)
        {
            if (id == null) return null;
            if (id == Padrao)
                return PadraoDoWindows(captura) is { Cabo: null } p ? p : Todos.FirstOrDefault(a => a.Captura == captura && a.Cabo == null);
            if (Todos.FirstOrDefault(a => a.Id == id) is { } dele) return dele;
            if (nome == null) return null;
            return NomeDoCabo(nome, null) is { } cabo ? Todos.FirstOrDefault(a => a.Captura == captura && a.Cabo == cabo && !a.De16Canais)
                : Todos.FirstOrDefault(a => a.Captura == captura && a.Cabo == null && a.Nome == nome);
        }

        /// <summary>O aparelho padrão do Windows agora, seja qual for (pode ser uma ponta do cabo).</summary>
        public Aparelho PadraoDoWindows(bool captura) => Todos.FirstOrDefault(a => a.Captura == captura && a.Padrao);

        /// <summary>O aparelho que as chamadas usam agora.</summary>
        public Aparelho PadraoDeChamadas(bool captura) => Todos.FirstOrDefault(a => a.Captura == captura && a.PadraoDeChamada);

        /// <summary>O Windows toca no HI-FI Cable agora?</summary>
        public bool WindowsNoHiFi => PadraoDoWindows(false)?.HiFi == true;
        /// <summary>Algum som do Windows vai para o HI-FI Cable: o geral ou só o das chamadas.</summary>
        public bool AlgoNoHiFi => WindowsNoHiFi || PadraoDeChamadas(false)?.HiFi == true;

        /// <summary>As duas pontas do HI-FI Cable estão em 48000 Hz (falso também quando a taxa não foi lida).</summary>
        public bool HiFiEm48 => HiFi is { Entrada.Taxa: TaxaDoHiFi.Taxa, Saida.Taxa: TaxaDoHiFi.Taxa };
        /// <summary>
        /// As taxas das duas pontas do HI-FI Cable são diferentes? Ele não converte (não tem SRC, como o VB-CABLE tem): com
        /// taxas diferentes o som sai na velocidade errada ou falhando.
        /// </summary>
        public bool TaxasDiferentes => HiFi is { Entrada.Taxa: > 0 and var a, Saida.Taxa: > 0 and var b } && a != b;

        /// <summary>O microfone virtual com este nome, ou o primeiro.</summary>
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
                        string cabo = NomeDoCabo(nome, placa);
                        bool extra = cabo == NomeDoVbCable && fluxo == DataFlow.Render && NomesDoCabo.Eh16(id, Motor.Texto(d, SomDoWindows.Nome) ?? nome, Motor.Texto(d, SomDoWindows.Tipo));
                        var (bt, equipamento) = Ligacao(d);
                        r.Add(new Aparelho(id, nome, fluxo == DataFlow.Capture, id == padrao, cabo) { Bluetooth = bt, Equipamento = equipamento, PadraoDeChamada = id == chamada, Taxa = cabo == NomeHiFi ? TaxaDe(d) : 0,
                            De16Canais = extra });
                    }
                    catch (Exception ex) { Falha.Registrar(ex); }   // saiu no meio da leitura
            }
            return new Catalogo(r);
        }

        /// <summary>A taxa nativa. Só pergunta o formato: nenhum som é aberto.</summary>
        static int TaxaDe(MMDevice d)
        {
            try { using var c = d.CreateAudioClient(); return c.MixFormat.SampleRate; }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException) { Falha.Registrar(ex); return 0; }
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
        /// Nome do cabo da VB-Audio a que o aparelho pertence, ou nulo. Vale para o VB-CABLE ("VB-Audio Virtual Cable"), os
        /// pacotes A+B e C+D ("VB-Audio Cable A"...) e o HI-FI Cable; as entradas do VoiceMeeter não são cabos.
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
            if (CaboVirtual.EhHiFi(onde)) return NomeHiFi;
            // "2- VB-Audio Virtual Cable": o Windows numera quando o cabo é reinstalado, e as duas pontas podem ganhar números diferentes
            int vb = onde.IndexOf("VB-Audio", StringComparison.OrdinalIgnoreCase);
            var r = onde[(vb + 8)..].Trim().TrimEnd(')');
            return r.Equals("Virtual Cable", StringComparison.OrdinalIgnoreCase) ? NomeDoVbCable : r.Replace("Cable ", "CABLE-", StringComparison.OrdinalIgnoreCase);
        }
    }
}
