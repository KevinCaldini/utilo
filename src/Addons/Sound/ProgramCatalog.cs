using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Utilo.Addons.Sound
{
    /// <summary>Um programa aberto agora. "ComSom": já abriu o som do Windows nesta sessão, mesmo que esteja calado.</summary>
    public sealed record Programa(string Exe, string Nome, string Caminho, bool Tocando, bool ComSom = true)
    {
        /// <summary>O navegador em que este app instalado roda (nulo: programa comum). A captura traz o navegador inteiro.</summary>
        public string Navegador { get; init; }
    }

    // Os programas: quem está com som, de quem é o som de um processo ajudante e qual processo capturar
    public sealed partial class Catalogo
    {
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

        // ---------------- de quem é o som ----------------

        // quem abre os outros programas: nunca é "o dono" do som deles
        static readonly HashSet<string> Cascas = new(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "svchost", "services", "sihost", "userinit", "winlogon", "wininit", "system", "dllhost", "runtimebroker", "taskhostw", "applicationframehost",
            "cmd", "powershell", "pwsh", "conhost", "openconsole", "windowsterminal",
        };
        // processos que só existem para servir outro programa: o WebView2, o CEF, o Qt e os "helpers" do Electron
        static readonly Regex Ajudante = new(@"^msedgewebview2$|cefsharp|cef.*process|subprocess|webengineprocess|webhelper|helper\b|helper$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// O programa que a pessoa reconhece, a partir do processo que toca. Os apps feitos com páginas da web (WebView2, Electron,
        /// CEF) tocam por um processo filho com outro nome: sem subir até o pai, "MyInstants" aparecia como "Microsoft Edge
        /// WebView2". Um filho com janela própria (o jogo aberto por uma loja) é um programa à parte.
        /// </summary>
        internal static uint Dono(Dictionary<uint, Native.Processo> procs, uint pid, ICollection<uint> comJanela, Func<uint, string> pasta, Func<uint, uint, bool> filho)
        {
            for (int i = 0; i < 16; i++)
            {
                pid = Raiz(procs, pid);
                if (!procs.TryGetValue(pid, out var p) || p.Pai == pid || !procs.TryGetValue(p.Pai, out var pai) || Cascas.Contains(pai.Exe) || !filho(pid, pai.Pid)) return pid;
                if (!Ajudante.IsMatch(p.Exe))
                {
                    if (comJanela.Contains(pid)) return pid;
                    string dele = pasta(pid);
                    if (dele == null || !dele.Equals(pasta(pai.Pid), StringComparison.OrdinalIgnoreCase)) return pid;
                }
                pid = pai.Pid;
            }
            return pid;
        }

        /// <summary>
        /// Os programas abertos agora, um por executável, sem o próprio Utilo: primeiro os que estão com som (o Windows só os
        /// conhece depois que tocam alguma coisa), depois os que têm janela aberta e ainda não tocaram.
        /// </summary>
        public static List<Programa> Programas()
        {
            using var en = new MMDeviceEnumerator();
            var procs = Native.Processos();
            var janelas = Native.Janelas();
            var comJanela = janelas.Select(j => j.Pid).ToHashSet();
            var caminhos = new Dictionary<uint, string>();
            string Onde(uint pid) => caminhos.TryGetValue(pid, out var c) ? c : caminhos[pid] = Native.Caminho(pid);
            uint De(uint pid) => Dono(procs, pid, comJanela, p => Path.GetDirectoryName(Onde(p)), Native.Filho);

            uint eu = (uint)Environment.ProcessId;
            var r = new Dictionary<string, Programa>(StringComparer.OrdinalIgnoreCase);
            foreach (var (pid, _, tocando) in Sessoes(en))
            {
                if (pid == 0 || !procs.ContainsKey(pid)) continue;
                uint dono = De(pid);
                if (dono == eu) continue;
                string exe = procs[dono].Exe, caminho = Onde(dono), k = caminho ?? exe;
                if (r.TryGetValue(k, out var ja)) { if (tocando && !ja.Tocando) r[k] = ja with { Tocando = true }; continue; }
                r[k] = new Programa(exe, NomeBonito(caminho) ?? exe, caminho, tocando);
            }
            // o título costuma ser "documento - programa"; nos apps de navegador, "app - página"
            foreach (var j in janelas)
            {
                if (!procs.ContainsKey(j.Pid)) continue;
                uint dono = De(j.Pid);
                if (dono == eu || Cascas.Contains(procs[dono].Exe)) continue;
                string exe = procs[dono].Exe, caminho = Onde(dono), k = caminho ?? exe, nome = NomeBonito(caminho);
                if (AppDeNavegador(exe, j.App)) { r["app|" + j.App] = new Programa(exe, j.Titulo.Split(" - ")[0], caminho, r.TryGetValue(k, out var nav) && nav.Tocando, nav != null) { Navegador = nome ?? exe }; continue; }
                if (!r.ContainsKey(k)) r[k] = new Programa(exe, nome ?? j.Titulo.Split(" - ")[^1], caminho, false, false);
            }
            return r.Values.OrderByDescending(p => p.Tocando).ThenByDescending(p => p.ComSom).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>
        /// Uma janela de app instalado pelo navegador (PWA, inclusive os que vêm da Microsoft Store): roda dentro do Edge ou do
        /// Chrome, e só o identificador dela na barra de tarefas diz que é um app à parte.
        /// </summary>
        internal static bool AppDeNavegador(string exe, string app) => app != null && exe.ToLowerInvariant() is "msedge" or "chrome" or "brave" or "vivaldi"
            && (app.Contains("_crx_", StringComparison.OrdinalIgnoreCase) || app.Contains('!'));

        /// <summary>O nome que o próprio programa se dá (nulo: não tem, ou não dá para ler).</summary>
        public static string NomeBonito(string caminho)
        {
            if (caminho == null) return null;
            try
            {
                var v = FileVersionInfo.GetVersionInfo(caminho);
                // "Electron" é o nome de fábrica de quem não preencheu o seu
                return new[] { v.FileDescription?.Trim(), v.ProductName?.Trim() }.FirstOrDefault(n => !string.IsNullOrEmpty(n) && n != "Electron");
            }
            catch (IOException ex) { Falha.Registrar(ex); return null; }
        }

        // ---------------- o que capturar ----------------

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

        static readonly Regex Versao = new(@"\d+(\.\d+)+", RegexOptions.CultureInvariant);

        /// <summary>
        /// Este processo é o programa escolhido? Vale o caminho inteiro do .exe, com duas folgas para quem se atualiza sozinho: o
        /// número da versão na pasta pode mudar ("app-1.0.9" e "app-1.1.0"), e o .exe de fora pode abrir o de mesmo nome que está
        /// numa pasta de dentro.
        /// </summary>
        internal static bool Combina(string escolhido, string real)
        {
            if (escolhido == null || real == null) return escolhido == null;
            string a = escolhido.Replace('/', '\\'), b = real.Replace('/', '\\');
            if (Versao.Replace(a, "#").Equals(Versao.Replace(b, "#"), StringComparison.OrdinalIgnoreCase)) return true;
            int i = a.LastIndexOf('\\'), j = b.LastIndexOf('\\');
            return i > 2 && j > i && b.AsSpan(j).Equals(a.AsSpan(i), StringComparison.OrdinalIgnoreCase) && b.StartsWith(a[..(i + 1)], StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// O processo a capturar para um programa: o mais alto da árvore dele, que leva junto todos os filhos (é por um deles que os
        /// navegadores e os apps de página da web tocam). De preferência o que está tocando, depois o de antes. 0: não está aberto,
        /// e aí nem pergunta ao Windows pelas sessões de som.
        /// </summary>
        public static uint RaizDoPrograma(MMDeviceEnumerator en, string exe, string caminho, uint antes, out HashSet<string> tocaEm)
        {
            var procs = Native.Processos();
            uint pid = EscolherRaiz(procs, () => Sessoes(en), exe, caminho, Native.Caminho, File.Exists, antes, out tocaEm);
            return pid != 0 && Contem(procs, pid, (uint)Environment.ProcessId) ? ComOUtilo : pid;
        }

        /// <summary>
        /// No lugar do processo: o escolhido é o próprio Utilo ou quem o abriu (o Explorador, um lançador). A captura leva os
        /// filhos junto, então o som do Utilo entraria nela e daria a volta.
        /// </summary>
        public const uint ComOUtilo = uint.MaxValue;

        internal static bool Contem(Dictionary<uint, Native.Processo> procs, uint raiz, uint pid)
        {
            for (int i = 0; i < 64; i++)
            {
                if (pid == raiz) return true;
                if (!procs.TryGetValue(pid, out var p) || p.Pai == pid) return false;
                pid = p.Pai;
            }
            return false;
        }

        internal static uint EscolherRaiz(Dictionary<uint, Native.Processo> procs, Func<IEnumerable<(uint Pid, string Aparelho, bool Tocando)>> sessoes, string exe, string caminho,
            Func<uint, string> onde, Func<string, bool> existe, uint antes, out HashSet<string> tocaEm)
        {
            tocaEm = new HashSet<string>();
            var raizes = procs.Values.Where(p => p.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)).Select(p => Raiz(procs, p.Pid)).Distinct().ToList();
            if (raizes.Count > 0 && caminho != null)
            {
                // sem permissão para ver o caminho de um processo, vale o nome
                var certas = raizes.Where(p => onde(p) is not { } c || Combina(caminho, c)).ToList();
                // o programa mudou de pasta (reinstalado): o de mesmo nome é ele
                if (certas.Count > 0 || existe(caminho)) raizes = certas;
            }
            if (raizes.Count == 0) return 0;

            uint RaizDe(uint pid)
            {
                for (int i = 0; i < 64; i++)
                {
                    if (raizes.Contains(pid)) return pid;
                    if (!procs.TryGetValue(pid, out var p) || p.Pai == pid) return 0;
                    pid = p.Pai;
                }
                return 0;
            }
            var deles = sessoes().Select(s => (Raiz: RaizDe(s.Pid), s.Aparelho, s.Tocando)).Where(s => s.Raiz != 0).ToList();
            uint raiz = raizes.OrderByDescending(p => deles.Any(d => d.Raiz == p && d.Tocando)).ThenByDescending(p => p == antes).ThenByDescending(p => deles.Any(d => d.Raiz == p)).First();
            // pausado, vale onde ele tem som aberto; tocando, só onde toca (a sessão antiga continua lá depois de trocar de saída)
            bool algum = deles.Any(d => d.Raiz == raiz && d.Tocando);
            foreach (var d in deles) if (d.Raiz == raiz && (d.Tocando || !algum)) tocaEm.Add(d.Aparelho);
            return raiz;
        }
    }
}
