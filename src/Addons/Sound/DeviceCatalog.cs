using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Utilo.Addons.Sound
{
    /// <summary>Um aparelho de som ligado. "Cabo" é o nome do cabo virtual (VB-CABLE) de que ele é uma das pontas.</summary>
    public sealed record Aparelho(string Id, string Nome, bool Captura, bool Padrao, string Cabo)
    {
        /// <summary>Ligado por Bluetooth.</summary>
        public bool Bluetooth { get; init; }
        /// <summary>O equipamento a que pertence: o fone e o microfone do mesmo headset têm o mesmo (nulo: o próprio PC ou não informado).</summary>
        public string Equipamento { get; init; }
    }

    /// <summary>Um cabo virtual completo: o que o Utilo toca na Entrada sai como microfone na Saída.</summary>
    public sealed record Cabo(string Nome, Aparelho Entrada, Aparelho Saida);

    /// <summary>Um programa que está usando som agora.</summary>
    public sealed record Programa(string Exe, string Nome, string Caminho, bool Tocando);

    /// <summary>Fotografia dos aparelhos num instante (imutável: qualquer linha pode ler).</summary>
    public sealed class Catalogo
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

        static readonly System.Text.RegularExpressions.Regex De16 = new(@"\b16\s*ch", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public Catalogo(IReadOnlyList<Aparelho> todos)
        {
            // os cabos novos têm uma entrada extra, "CABLE In 16ch": a comum vem sempre antes, e é ela que faz par com a outra ponta
            Todos = todos = todos.OrderBy(a => a.Cabo != null && De16.IsMatch(a.Nome)).ToList();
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

        public Cabo ResolverCabo(string nome) => Cabos.FirstOrDefault(c => c.Nome == nome) ?? Cabos.FirstOrDefault();

        public bool Igual(Catalogo o) => o != null && Todos.SequenceEqual(o.Todos);

        // ---------------- leitura do Windows (linha de controle ou tarefa de fundo, nunca a da interface) ----------------

        public static Catalogo Ler(MMDeviceEnumerator en)
        {
            var r = new List<Aparelho>();
            foreach (var fluxo in new[] { DataFlow.Capture, DataFlow.Render })
            {
                string padrao = null;
                if (en.TryGetDefaultAudioEndpoint(fluxo, Role.Multimedia, out var p)) using (p) padrao = p.ID;
                using var lista = en.EnumerateAudioEndPoints(fluxo, DeviceState.Active);
                for (int i = 0; i < lista.Count; i++)
                    try
                    {
                        using var d = lista[i];
                        string id = d.ID, nome = d.FriendlyName;
                        string placa = "";
                        try { placa = d.DeviceFriendlyName ?? ""; } catch (Exception ex) { Falha.Registrar(ex); }
                        var (bt, equipamento) = Ligacao(d);
                        r.Add(new Aparelho(id, nome, fluxo == DataFlow.Capture, id == padrao, NomeDoCabo(nome, placa)) { Bluetooth = bt, Equipamento = equipamento });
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

        /// <summary>Onde (ids de aparelhos de saída) cada processo está tocando ou já abriu som.</summary>
        static IEnumerable<(uint Pid, string Aparelho, bool Tocando)> Sessoes(MMDeviceEnumerator en)
        {
            using var lista = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var r = new List<(uint, string, bool)>();
            for (int i = 0; i < lista.Count; i++)
                try
                {
                    using var d = lista[i];
                    string id = d.ID;
                    using var m = d.AudioSessionManager;
                    using var ss = m.Sessions;
                    for (int k = 0; ss != null && k < ss.Count; k++)
                    {
                        using var s = ss[k];
                        if (s.IsSystemSoundsSession) continue;
                        var estado = s.State;
                        if (estado == AudioSessionState.AudioSessionStateExpired) continue;
                        r.Add((s.GetProcessID, id, estado == AudioSessionState.AudioSessionStateActive));
                    }
                }
                catch (Exception ex) { Falha.Registrar(ex); }
            return r;
        }

        /// <summary>Programas com som aberto agora, um por executável, sem o próprio Utilo.</summary>
        public static List<Programa> Programas()
        {
            using var en = new MMDeviceEnumerator();
            var procs = Native.Processos();
            var r = new Dictionary<string, Programa>(StringComparer.OrdinalIgnoreCase);
            foreach (var (pid, _, tocando) in Sessoes(en))
            {
                if (pid == 0 || pid == (uint)Environment.ProcessId || !procs.TryGetValue(pid, out var p)) continue;
                if (r.TryGetValue(p.Exe, out var ja)) { if (tocando && !ja.Tocando) r[p.Exe] = ja with { Tocando = true }; continue; }
                var caminho = Native.Caminho(pid);
                r[p.Exe] = new Programa(p.Exe, NomeBonito(caminho) ?? p.Exe, caminho, tocando);
            }
            return r.Values.OrderByDescending(p => p.Tocando).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static string NomeBonito(string caminho)
        {
            if (caminho == null) return null;
            try
            {
                var d = FileVersionInfo.GetVersionInfo(caminho).FileDescription?.Trim();
                return string.IsNullOrEmpty(d) ? null : d;
            }
            catch (System.IO.IOException ex) { Falha.Registrar(ex); return null; }
        }

        /// <summary>O processo mais alto da árvore ainda com o mesmo executável (os navegadores tocam por um processo filho).</summary>
        static uint Raiz(Dictionary<uint, Native.Processo> procs, uint pid)
        {
            for (int i = 0; i < 32 && procs.TryGetValue(pid, out var p) && p.Pai != pid && procs.TryGetValue(p.Pai, out var pai)
                 && pai.Exe.Equals(p.Exe, StringComparison.OrdinalIgnoreCase); i++) pid = p.Pai;
            return pid;
        }

        /// <summary>
        /// Os processos a capturar para ter tudo o que os programas tocam nestas saídas, sem repetir nada: ficam de fora os que
        /// tocam direto em "alvo" (já se ouvem lá), os de "menos", o Utilo e quem o abriu. Quem já estava em "antes" fica até
        /// fechar: muitos programas largam o som nas pausas, e o começo do próximo se perderia.
        /// </summary>
        public static HashSet<uint> ProgramasEm(MMDeviceEnumerator en, ICollection<string> saidas, string alvo, ICollection<string> menos, IEnumerable<uint> antes) =>
            EscolherProgramas(Native.Processos(), (uint)Environment.ProcessId, Sessoes(en), saidas, alvo, menos, antes);

        internal static HashSet<uint> EscolherProgramas(Dictionary<uint, Native.Processo> procs, uint eu, IEnumerable<(uint Pid, string Aparelho, bool Tocando)> sessoes,
            ICollection<string> saidas, string alvo, ICollection<string> menos, IEnumerable<uint> antes)
        {
            IEnumerable<uint> Acima(uint pid)
            {
                for (int i = 0; i < 64 && procs.TryGetValue(pid, out var p) && p.Pai != pid && procs.ContainsKey(p.Pai); i++) yield return pid = p.Pai;
            }
            // a captura traz a árvore inteira do processo: a de quem abriu o Utilo (o Explorer) traria o próprio Utilo
            var fora = Acima(eu).Append(eu).ToHashSet();
            var r = antes.Where(procs.ContainsKey).ToHashSet();
            foreach (var (pid, onde, toca) in sessoes)
            {
                if (pid == 0 || !procs.ContainsKey(pid)) continue;
                uint raiz = Raiz(procs, pid);
                if (onde == alvo && toca) fora.Add(raiz);
                else if (saidas.Contains(onde)) r.Add(raiz);
            }
            bool Menos(uint pid) => menos.Contains(procs[pid].Exe);
            r.RemoveWhere(p => fora.Contains(p) || Menos(p) || Acima(p).Any(Menos));
            var todos = r.ToHashSet();
            r.RemoveWhere(p => Acima(p).Any(todos.Contains));      // já vem na árvore de outro
            return r;
        }

        /// <summary>
        /// O processo a capturar para um executável: o mais alto da árvore (os navegadores tocam por um processo filho),
        /// de preferência um que já tenha som aberto. 0: o programa não está aberto.
        /// </summary>
        public static uint RaizDoPrograma(MMDeviceEnumerator en, string exe, out HashSet<string> tocaEm)
        {
            var procs = Native.Processos();
            tocaEm = new HashSet<string>();
            var deles = new List<(uint raiz, string onde, bool toca)>();
            foreach (var s in Sessoes(en))
                if (procs.TryGetValue(s.Pid, out var p) && p.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))
                    deles.Add((Raiz(procs, s.Pid), s.Aparelho, s.Tocando));
            uint raiz = deles.OrderByDescending(d => d.toca).Select(d => d.raiz).FirstOrDefault();
            if (raiz == 0)
                raiz = procs.Values.Where(p => p.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)).Select(p => Raiz(procs, p.Pid)).FirstOrDefault();
            // pausado, vale onde ele tem som aberto; tocando, só onde toca (a sessão antiga continua lá depois de trocar de saída)
            bool algum = deles.Any(d => d.raiz == raiz && d.toca);
            foreach (var d in deles) if (d.raiz == raiz && (d.toca || !algum)) tocaEm.Add(d.onde);
            return raiz;
        }
    }
}
