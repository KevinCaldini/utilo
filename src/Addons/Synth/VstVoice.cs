using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Um instrumento VST3 tocando no Utilo.Synth.Vst.exe, um programa à parte: plugin que trava ou cai não leva o Utilo junto. A cada bloco
    /// as notas vão e o som volta por uma memória dividida entre os dois, com dois sinais do Windows no lugar de qualquer espera.
    /// </summary>
    sealed class VstVoice : Som
    {
        /// <summary>Igual ao Vst/Troca.h: mudou lá, mude aqui e suba a Versao dos dois.</summary>
        [StructLayout(LayoutKind.Sequential)]
        unsafe struct Troca
        {
            public const uint VersaoAtual = 1;
            public const int MaxQuadros = 1024, MaxEventos = 512;
            public uint Versao; public int Taxa, Quadros, Eventos, Pedido, Resposta, Vazio1, Vazio2;
            public fixed uint Midi[MaxEventos];
            public fixed float Esquerda[MaxQuadros], Direita[MaxQuadros];
        }

        public static string Programa => Path.Combine(Path.GetDirectoryName(typeof(VstVoice).Assembly.Location) ?? "", "Utilo.Synth.Vst.exe");

        readonly MemoryMappedFile _mapa; readonly MemoryMappedViewAccessor _vista; readonly unsafe Troca* _t;
        readonly EventWaitHandle _pede, _pronto;
        readonly Process _p;
        readonly TaskCompletionSource<string> _abriu = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly uint[] _midi = new uint[Troca.MaxEventos];
        int _quantos, _volta; bool _devendo;
        volatile bool _morreu, _saindo, _travou; readonly bool _semPressa;
        /// <summary>Fechou sozinho ou, fora do tempo real, ficou um minuto sem responder.</summary>
        public bool Morreu => _morreu || _travou;

        /// <summary>O plugin tem uma tela própria.</summary>
        public bool TemJanela { get; private set; }
        public bool JanelaAberta { get; private set; }
        public int Pid { get; private init; }
        /// <summary>O plugin fechou sem ninguém pedir.</summary>
        public event Action Caiu;
        /// <summary>A janela do plugin abriu ou fechou.</summary>
        public event Action MudouJanela;

        unsafe VstVoice(string arquivo, string classe, string nome, int taxa, string estado, bool semPressa)
        {
            Taxa = taxa; Nome = nome; _semPressa = semPressa;
            string id = "Utilo.Synth." + Guid.NewGuid().ToString("N");
            _mapa = MemoryMappedFile.CreateNew("Local\\" + id, sizeof(Troca)); _vista = _mapa.CreateViewAccessor();
            byte* b = null; _vista.SafeMemoryMappedViewHandle.AcquirePointer(ref b); _t = (Troca*)b;
            _t->Versao = Troca.VersaoAtual; _t->Taxa = taxa;
            _pede = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + id + ".pede");
            _pronto = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + id + ".pronto");

            Directory.CreateDirectory(SynthSettings.Plugins);
            var i = new ProcessStartInfo(Programa) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false), WorkingDirectory = SynthSettings.Plugins };
            foreach (var a in new[] { semPressa ? "--escrever" : "--tocar", arquivo, classe, id, estado }) i.ArgumentList.Add(a);
            i.Environment["UTILO_SYNTH_TITULO"] = nome + " – Utilo Synth";
            _p = new Process { StartInfo = i, EnableRaisingEvents = true };
            _p.OutputDataReceived += (_, e) => { if (e.Data != null) Linha(e.Data); };
            _p.Exited += (_, _) => { _morreu = true; _abriu.TrySetResult("O plugin fechou enquanto abria."); if (!_saindo) Caiu?.Invoke(); };
            _p.Start(); Pid = _p.Id; _p.BeginOutputReadLine();
        }

        /// <summary>O que a pessoa escolheu e ajustou dentro do plugin, um arquivo por timbre.</summary>
        public static string Estado(string nome) => Path.Combine(SynthSettings.Plugins, nome + ".estado");

        /// <summary>Abre e espera o plugin responder. Os grandes levam dezenas de segundos na primeira vez (linha de fundo).</summary>
        /// <param name="estado">O arquivo com o estado dele.</param>
        /// <param name="semPressa">O som vai para um arquivo, fora do tempo real, e o estado não é guardado de volta.</param>
        public static async Task<VstVoice> Abrir(string arquivo, string classe, string nome, int taxa, string estado, bool semPressa, CancellationToken fim)
        {
            if (!File.Exists(arquivo) && !Directory.Exists(arquivo)) throw new SemSom("O plugin não está mais na pasta em que estava.");
            VstVoice v;
            try { v = new VstVoice(arquivo, classe, nome, taxa, estado, semPressa); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { Falha.Registrar(ex); throw new SemSom("Não deu para abrir o programa que carrega os plugins."); }
            string erro;
            try { erro = await v._abriu.Task.WaitAsync(TimeSpan.FromSeconds(120), fim).ConfigureAwait(false); }
            catch (TimeoutException) { erro = "O plugin não respondeu em 2 minutos."; }
            catch (OperationCanceledException) { v.Dispose(); throw; }
            if (erro == null) return v;
            v.Dispose();
            Shell.Log($"vst: {nome}: {erro}");
            throw new SemSom(erro);
        }

        void Linha(string s)
        {
            var c = s.Split('\t');
            switch (c[0])
            {
                case "pronto": TemJanela = c.Length > 1 && c[1] == "1"; _abriu.TrySetResult(null); break;
                case "erro": if (!_abriu.TrySetResult("O plugin não abriu: " + (c.Length > 1 ? c[1] : "sem motivo") + ".")) Shell.Log($"vst: {Nome}: {s}"); break;
                case "janela": JanelaAberta = c.Length > 1 && c[1] == "1"; MudouJanela?.Invoke(); break;
                case "guardado": Interlocked.Exchange(ref _guardou, null)?.TrySetResult(); break;
                case "semjanela": TemJanela = false; MudouJanela?.Invoke(); break;
                case "programas": _programas = new List<string>(); _faltam = c.Length > 1 && int.TryParse(c[1], out int n) ? n : 0; if (_faltam == 0) Contar(EmUso with { Programas = Array.Empty<string>(), Programa = -1 }); break;
                case "programa": if (_faltam > 0) { _programas.Add(c.Length > 1 ? c[1] : ""); if (--_faltam == 0) Contar(EmUso with { Programas = _programas }); } break;
                case "atual": Contar(EmUso with { Programa = c.Length > 1 && int.TryParse(c[1], out int i) ? i : -1 }); break;
                case "controles": _controles = new(); _faltamControles = c.Length > 1 && int.TryParse(c[1], out int q) ? q : 0; if (_faltamControles == 0) Contar(EmUso with { Controles = Array.Empty<ControleDoPlugin>() }); break;
                case "controle" when c.Length > 7 && _faltamControles > 0 && uint.TryParse(c[1], out uint id):
                    _valores[id] = (Numero(c[6]), c[7]); _controles.Add(new ControleDoPlugin(id, c[2], c[3], int.TryParse(c[4], out int passos) ? passos : 0, Numero(c[5])));
                    if (--_faltamControles == 0) { Contar(EmUso with { Controles = _controles }); MudouValor?.Invoke(); }
                    break;
                case "valor" when c.Length > 3 && uint.TryParse(c[1], out uint qual): _valores[qual] = (Numero(c[2]), c[3]); MudouValor?.Invoke(); break;
                case "som" when c.Length > 2:
                    // sem a dinâmica e a reverberação do som, o instrumento pedido não existe: o plugin diz o nome e fica mudo
                    bool mudo = c.Length > 4 && c[3].StartsWith('-') && c[4].StartsWith('-');
                    Contar(EmUso with { Nome = c[1], Patch = c[2], Arquivo = mudo ? "" : PluginSounds.SomDoPatch(c[2], c[1]) }); break;
            }
        }

        List<string> _programas; int _faltam;
        /// <summary>O som em uso dentro do plugin, até onde ele conta.</summary>
        public SomDoPlugin EmUso { get; private set; } = new();
        /// <summary>Vem da linha que lê a saída do outro programa.</summary>
        public event Action MudouSom;
        static double Numero(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? Math.Clamp(v, 0, 1) : 0;

        List<ControleDoPlugin> _controles; int _faltamControles;
        readonly ConcurrentDictionary<uint, (double, string)> _valores = new();
        /// <summary>Onde está um controle do plugin e como ele escreve esse valor (nulo: ele não tem esse controle).</summary>
        public (double Valor, string Texto)? Valor(uint id) => _valores.TryGetValue(id, out var v) ? v : null;
        /// <summary>Um controle andou, aqui ou na janela do plugin. Vem da linha que lê a saída do outro programa, até 20 vezes por segundo.</summary>
        public event Action MudouValor;

        readonly ConcurrentDictionary<uint, double> _pedidos = new(); int _mandando;
        /// <summary>
        /// Muda um controle. Um arrasto pede dezenas por segundo: numa linha de fundo vai sempre o último de cada um, e a tela nunca espera o plugin.
        /// </summary>
        public void Ajustar(uint id, double v)
        {
            _pedidos[id] = v;
            if (Interlocked.Exchange(ref _mandando, 1) != 0) return;
            _ordens.Por(() =>
            {
                Volatile.Write(ref _mandando, 0);
                foreach (var k in _pedidos.Keys) if (_pedidos.TryRemove(k, out var x)) Escrever("ajuste " + k + " " + x.ToString("0.#####", CultureInfo.InvariantCulture));
            });
        }

        void Contar(SomDoPlugin s) { EmUso = s; MudouSom?.Invoke(); }

        public void IrPara(int qual) => Ordem("programa " + qual);
        public void OutroSom(SomInstalado s) => Ordem($"som\t{string.Join('|', PluginSounds.Patches(s.Arquivo))}\t{s.Versao}\t{s.Nome}");

        // uma ordem de cada vez, na sequência em que foram pedidas, e nunca na linha da interface: um plugin travado não lê o que lhe mandam
        readonly Serie _ordens = new();
        Task Ordem(string o) => _ordens.Por(() => Escrever(o));
        void Escrever(string o)
        {
            try { _p.StandardInput.Write(o + "\n"); _p.StandardInput.Flush(); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException) { if (!_morreu) Falha.Registrar(ex); }
        }

        /// <param name="porCima">O painel fica por cima de tudo, e a janela do plugin tem de ficar também.</param>
        public void MostrarJanela(bool porCima) { AllowSetForegroundWindow(_p.Id); Ordem(porCima ? "janela 1" : "janela 0"); }
        public void FecharJanela() => Ordem("fechar");
        /// <summary>Guarda em disco o que a pessoa ajustou no plugin. A tarefa acaba quando o arquivo está pronto, ou em 5 s.</summary>
        public Task Guardar()
        {
            var t = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _guardou, t)?.TrySetResult();
            Ordem("guardar");
            return Task.WhenAny(t.Task, Task.Delay(5000));
        }
        TaskCompletionSource _guardou;

        // ---------------- linha do áudio ----------------

        public override void Midi(uint m)
        {
            if (_quantos < Troca.MaxEventos) _midi[_quantos++] = m;
            // cheia de propósito ninguém enche; se acontecer, soltar tudo é o que não pode faltar
            else if (m == Mensagem.Silencio) { _midi[0] = m; _quantos = 1; }
        }

        public override void Gerar(Span<float> e, Span<float> d)
        {
            if (!Pedir(e.Length) || !Receber(e, d, _semPressa ? long.MaxValue : Stopwatch.GetTimestamp() + Stopwatch.Frequency * Math.Max(3, 1000L * e.Length / Taxa) / 1000)) { e.Clear(); d.Clear(); }
        }

        /// <summary>Manda as notas e pede os próximos quadros (até <see cref="Troca.MaxQuadros"/>), sem esperar. Falso: o plugin não está respondendo.</summary>
        public unsafe bool Pedir(int n)
        {
            if (_morreu || _travou) { _quantos = 0; return false; }
            // o bloco de antes não ficou pronto a tempo: enquanto ele não voltar, a memória é do plugin
            if (_devendo) { if (!_pronto.WaitOne(0)) return false; _devendo = false; }
            fixed (uint* m = _midi) Buffer.MemoryCopy(m, _t->Midi, Troca.MaxEventos * 4, _quantos * 4);
            _t->Eventos = _quantos; _t->Quadros = n; _t->Pedido = ++_volta; _quantos = 0;
            Thread.MemoryBarrier();
            _pede.Set();
            return true;
        }

        /// <param name="prazo">Até quando esperar, no relógio do <see cref="Stopwatch"/>.</param>
        public unsafe bool Receber(Span<float> e, Span<float> d, long prazo)
        {
            for (int voltas = 0; ; voltas++)
            {
                int resta = prazo == long.MaxValue ? 200 : (int)Math.Clamp((prazo - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency, 0, 1000);
                if (_pronto.WaitOne(resta) && _t->Resposta == _volta) break;
                if (prazo == long.MaxValue && !_morreu) { if (voltas < 300) continue; _travou = true; }
                _devendo = _t->Resposta != _volta;
                return false;
            }
            new ReadOnlySpan<float>(_t->Esquerda, e.Length).CopyTo(e); new ReadOnlySpan<float>(_t->Direita, d.Length).CopyTo(d);
            return true;
        }

        // ---------------- fim ----------------

        /// <summary>Pede para o plugin guardar o que tem e sair; se ele não sair, é encerrado (linha de fundo).</summary>
        public override void Dispose()
        {
            if (_saindo) return;
            _saindo = true; Caiu = null; MudouJanela = null; MudouSom = null; MudouValor = null;
            try
            {
                if (!_morreu) { Ordem("sair").Wait(2000); if (!_p.WaitForExit(5000)) { Shell.Log($"vst: {Nome} não saiu sozinho"); _p.Kill(); _p.WaitForExit(2000); } }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Falha.Registrar(ex); }
            _p.Dispose(); _pede.Dispose(); _pronto.Dispose();
            _vista.SafeMemoryMappedViewHandle.ReleasePointer(); _vista.Dispose(); _mapa.Dispose();
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    }
}
