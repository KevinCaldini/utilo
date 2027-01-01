using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>O que a tela mostra de um timbre. Imutável.</summary>
    sealed record EstadoDoTimbre(string Id)
    {
        public bool Abrindo { get; init; }
        /// <summary>Por que ele não toca (nulo: toca).</summary>
        public string Erro { get; init; }
        public bool TemJanela { get; init; }
        public bool JanelaAberta { get; init; }
        /// <summary>O que o plugin diz do som que está tocando (nulo: não é um plugin).</summary>
        public SomDoPlugin Som { get; init; }
        /// <summary>O som pedido já foi aberto dentro do plugin: daqui em diante, se ele mudar, foi a pessoa, na janela dele.</summary>
        public bool Pronto { get; init; }
        /// <summary>O plugin abriu, mas não foi para o som pedido: o que se ouve é outro.</summary>
        public bool NaoTrocou { get; init; }
        public bool ComProblema => Erro != null || NaoTrocou;
    }

    /// <summary>
    /// Os timbres que tocam juntos: abre, ajusta e fecha cada um sem mexer nos outros, e os põe no <see cref="Conjunto"/>. Um que falha não cala os
    /// outros. Tudo aqui acontece numa linha de fundo, um passo de cada vez; só os ajustes vêm direto da interface.
    /// </summary>
    sealed class LayerRack
    {
        sealed class Camada
        {
            public Instrumento De; public Som Som; public Voz Voz; public CancellationTokenSource Abrindo; public string Erro; public bool Pronto, JaPediu, NaoTrocou; public string Aprendido;
            /// <summary>Quem cuida de cada ajuste: um controle do plugin ou, sem ele, o Utilo.</summary>
            public volatile Dictionary<Ajuste, ControleDoPlugin> Controles = new();
        }

        static readonly Dictionary<string, Ajuste> _nomes = new() { ["Dinâmica"] = Ajuste.Dinamica, ["Reverberação"] = Ajuste.Reverberacao, ["Ganho"] = Ajuste.Ganho, ["Panorama"] = Ajuste.Panorama, ["Afinação"] = Ajuste.Afinacao };
        readonly Serie _linha; readonly Action _mudou;
        volatile Camada[] _camadas = Array.Empty<Camada>();
        // os SoundFonts em uso: o mesmo arquivo serve a vários timbres
        readonly Dictionary<string, ArquivoSf2> _arquivos = new(StringComparer.OrdinalIgnoreCase);
        Voz _reserva;

        public Conjunto Conjunto { get; private set; }
        /// <summary>A saída está aberta e tirando som do conjunto: sair de lá é com rampa.</summary>
        public Func<bool> Tocando { private get; init; } = () => false;
        /// <summary>Um ajuste andou, na tela, no teclado ou na janela do plugin (linha de fundo, várias vezes por segundo).</summary>
        public event Action Andou;

        /// <param name="linha">A linha de fundo em que tudo acontece.</param>
        public LayerRack(Serie linha, Action mudou) { _linha = linha; _mudou = mudou; }

        public IReadOnlyList<EstadoDoTimbre> Estado() => Array.ConvertAll(_camadas, c => new EstadoDoTimbre(c.De.Id)
        {
            Abrindo = c.Abrindo != null, Erro = c.Erro, TemJanela = c.Som is VstVoice { TemJanela: true }, JanelaAberta = c.Som is VstVoice { JanelaAberta: true }, Som = (c.Som as VstVoice)?.EmUso, Pronto = c.Pronto, NaoTrocou = c.NaoTrocou,
        });

        Camada Achar(string id) => Array.Find(_camadas, c => c.De.Id == id);

        // ---------------- a interface pede ----------------

        public bool EhPlugin(int pid) => Array.Exists(_camadas, c => c.Som is VstVoice v && v.Pid == pid);
        public VstVoice Plugin(string id) => Achar(id)?.Som as VstVoice;

        /// <summary>Muda um ajuste de um timbre só. Vale já no próximo bloco de som. Verdadeiro: quem cuida dele é o Utilo, que tem de guardá-lo.</summary>
        public bool Ajustar(string id, Ajuste a, double v)
        {
            if (Achar(id) is not { } c) return false;
            if (c.Som is VstVoice p && c.Controles.TryGetValue(a, out var k)) { p.Ajustar(k.Id, v); return false; }
            c.De.Por(a, v); Aplicar(c, a);
            return true;
        }

        /// <summary>Cala ou solta um timbre só. Os ajustes dele não mudam.</summary>
        public void Calar(string id, bool sim) { if (Achar(id) is { } c) { c.De.Mudo = sim; if (c.Voz is { } z) z.Mudo = sim; } }

        /// <summary>Onde está um ajuste, como se lê e o valor de fábrica. Nulo: este timbre não deixa mexer nele por fora.</summary>
        public (double Valor, string Texto, double Padrao)? Valor(string id, Ajuste a)
        {
            if (Achar(id) is not { Som: { } som } c) return null;
            if (som is VstVoice p)
            {
                if (c.Controles.TryGetValue(a, out var k)) return p.Valor(k.Id) is { } v ? (v.Valor, k.Escrever(v.Valor, v.Texto), k.Padrao) : null;
                if (a is Ajuste.Reverberacao or Ajuste.Afinacao) return null;
            }
            return (c.De.Valor(a), null, Instrumento.DeFabrica(a));
        }

        static void Aplicar(Camada c, Ajuste a)
        {
            if (c.Voz is not { } z) return;
            // o que o plugin cuida, o Utilo deixa no meio: os dois juntos dobrariam o efeito
            double v = c.Som is VstVoice && c.Controles.ContainsKey(a) ? Instrumento.DeFabrica(a) : c.De.Valor(a);
            switch (a) { case Ajuste.Dinamica: z.Forca = v; break; case Ajuste.Ganho: z.Ganho = v; break; case Ajuste.Pedal: z.Pedal = v; break; case Ajuste.Panorama: z.Lado = v; break; default: (c.Som as SoundFontVoice)?.Ajustar(a, v); break; }
        }

        static void AplicarTudo(Camada c) { c.Voz.Mudo = c.De.Mudo; foreach (var a in Enum.GetValues<Ajuste>()) Aplicar(c, a); }

        // ---------------- linha de fundo ----------------

        /// <summary>Deixa abertos exatamente estes timbres, na taxa da saída.</summary>
        public void Conferir(IReadOnlyList<Instrumento> quer, int taxa)
        {
            if (Conjunto?.Taxa != taxa) { FecharTudo(); Conjunto = new Conjunto(taxa); }
            foreach (var c in _camadas) if (!quer.Any(q => q.Id == c.De.Id && q.Igual(c.De))) Fechar(c);
            foreach (var q in quer)
            {
                if (Achar(q.Id) != null) continue;
                var c = new Camada { De = q };
                _camadas = [.. _camadas, c];
                if (q.Origem == OrigemDoSom.Plugin) AbrirPlugin(c, taxa); else AbrirArquivo(c, taxa);
            }
            // na ordem da lista da pessoa
            _camadas = quer.Select(q => Achar(q.Id)).Where(c => c != null).ToArray();
            foreach (var a in _arquivos.Keys.Where(a => !_camadas.Any(c => c.Som is SoundFontVoice && Caminho(c.De) == a)).ToList()) _arquivos.Remove(a);
            Reserva(taxa);
            _mudou();
        }

        public void FecharTudo()
        {
            foreach (var c in _camadas) Fechar(c);
            if (_reserva != null) { Conjunto.Tirar(_reserva, Tocando()); _reserva = null; }
            _arquivos.Clear(); Conjunto = null;
        }

        void Fechar(Camada c)
        {
            c.Abrindo?.Cancel(); c.Abrindo = null;
            _camadas = Array.FindAll(_camadas, x => x != c);
            if (c.Voz != null) Conjunto.Tirar(c.Voz, Tocando());
            c.Som?.Dispose(); c.Som = null; c.Voz = null;
        }

        static string Caminho(Instrumento i) => i.Origem == OrigemDoSom.SoundFont ? i.Arquivo : ArquivoSf2.DeFabrica;

        ArquivoSf2 Arquivo(string caminho)
        {
            if (!_arquivos.TryGetValue(caminho, out var a)) _arquivos[caminho] = a = ArquivoSf2.Ler(caminho);
            return a;
        }

        void AbrirArquivo(Camada c, int taxa)
        {
            try { c.Som = DeSoundFont(Arquivo(Caminho(c.De)), c.De, taxa); Entrar(c); }
            catch (SemSom ex) { c.Erro = ex.Message; }
        }

        public static SoundFontVoice DeSoundFont(ArquivoSf2 f, Instrumento i, int taxa)
        {
            var t = f.Timbres.FirstOrDefault(x => x.Banco == i.Banco && x.Numero == i.Timbre) ?? f.Timbres[0];
            var s = new SoundFontVoice(f.Dados, t.Banco, t.Numero, taxa) { Nome = i.Nome ?? t.Nome };
            s.Ajustar(Ajuste.Reverberacao, i.Reverberacao); s.Ajustar(Ajuste.Afinacao, i.Afinacao);
            return s;
        }

        void Entrar(Camada c)
        {
            c.Voz = new Voz(c.Som); AplicarTudo(c);
            if (c.Som is VstVoice) c.Voz.Calado = !c.Pronto; else c.Pronto = true;
            Conjunto.Entrar(c.Voz);
        }

        /// <summary>O arquivo de estado de um timbre novo. Sem nenhum, ele começa pelo que o plugin guardou por último: é nele que o som é trocado.</summary>
        static string Estado(Instrumento i)
        {
            string e = VstVoice.Estado(i.Estado ?? i.Classe);
            try
            {
                if (i.Som != null && PluginSounds.Molde(i.Classe, i.Som) is var m && File.Exists(m) && PluginSounds.SomDoEstado(e) != i.Som) File.Copy(m, e, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            if (i.Estado == null || File.Exists(e)) return e;
            try
            {
                string de = VstVoice.Estado(i.Classe);
                // só há os dos outros sons: serve o mais novo deles. Vazio, o plugin abre sem som nenhum escolhido, e não há o que trocar
                if (!File.Exists(de)) de = Directory.Exists(SynthSettings.Plugins) ? new DirectoryInfo(SynthSettings.Plugins).GetFiles(i.Classe + "-*.estado").MaxBy(f => f.LastWriteTimeUtc)?.FullName : null;
                if (de != null) File.Copy(de, e);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            return e;
        }

        async void AbrirPlugin(Camada c, int taxa)
        {
            var fim = c.Abrindo = new CancellationTokenSource(); var i = c.De;
            try
            {
                string estado = Estado(i);
                var v = await VstVoice.Abrir(i.Arquivo, i.Classe, i.Nome, taxa, estado, false, fim.Token).ConfigureAwait(false);
                await _linha.Por(() =>
                {
                    if (fim.IsCancellationRequested) { v.Dispose(); return; }
                    c.Abrindo = null; c.Som = v;
                    v.Caiu += () => _linha.Por(() =>
                    {
                        if (c.Som != v) return;
                        Shell.Log("vst: " + v.Nome + " fechou sozinho");
                        Conjunto.Tirar(c.Voz, Tocando()); v.Dispose(); c.Som = null; c.Voz = null; c.Erro = "O plugin fechou sozinho.";
                        Reserva(taxa); _mudou();
                    });
                    v.MudouJanela += _mudou;
                    v.MudouValor += () => Andou?.Invoke();
                    v.MudouSom += () => { Ligar(c, v); _mudou(); };
                    Entrar(c); Ligar(c, v);
                    // quem não conta que som está em uso não tem o que esperar
                    Task.Delay(i.Som != null ? 4000 : i.Programa >= 0 ? 1500 : 0).ContinueWith(_ => _linha.Por(() =>
                    {
                        if (c.Som != v || c.Pronto) return;
                        c.NaoTrocou = i.Som != null && v.EmUso.Arquivo != i.Som;
                        if (c.NaoTrocou) Shell.Log($"vst: {i.Nome}: o plugin não foi para este som (em uso: {v.EmUso.Nome ?? "nenhum"})");
                        Soltar(c);
                    }));
                    Reserva(taxa); _mudou();
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (SemSom ex) { await _linha.Por(() => { if (fim.IsCancellationRequested) return; c.Abrindo = null; c.Erro = ex.Message; Reserva(taxa); _mudou(); }).ConfigureAwait(false); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        static Dictionary<Ajuste, ControleDoPlugin> Dos(VstVoice v)
        {
            var d = new Dictionary<Ajuste, ControleDoPlugin>();
            foreach (var k in v.EmUso.Controles) if (_nomes.TryGetValue(k.Nome, out var a)) d.TryAdd(a, k);
            return d;
        }

        /// <summary>
        /// O mesmo timbre, com os mesmos ajustes, aberto à parte: para o vídeo, fora do tempo real, e para o editor de notas. O que está tocando não é mexido: o plugin abre
        /// outra vez, com uma cópia do estado dele. Quem pede solta a voz (<see cref="Som.Dispose"/>).
        /// </summary>
        /// <param name="arquivos">Os SoundFonts já lidos por quem pede.</param>
        /// <param name="semPressa">Fora do tempo real. Falso: toca ao vivo, num conjunto à parte.</param>
        public static async Task<Voz> Avulso(Instrumento i, int taxa, Dictionary<string, ArquivoSf2> arquivos, CancellationToken fim, bool semPressa = true)
        {
            var c = new Camada { De = i, Pronto = true };
            if (i.Origem != OrigemDoSom.Plugin)
            {
                string f = Caminho(i); if (!arquivos.TryGetValue(f, out var a)) arquivos[f] = a = ArquivoSf2.Ler(f);
                c.Som = DeSoundFont(a, i, taxa);
            }
            else
            {
                string copia = Path.Combine(Path.GetTempPath(), "Utilo.Synth." + Guid.NewGuid().ToString("N") + ".estado");
                VstVoice v = null;
                try
                {
                    if (Estado(i) is var e && File.Exists(e)) File.Copy(e, copia);
                    v = await VstVoice.Abrir(i.Arquivo, i.Classe, i.Nome, taxa, copia, semPressa, fim).ConfigureAwait(false);
                    bool Certo() => i.Som != null ? v.EmUso.Arquivo == i.Som : i.Programa < 0 || v.EmUso.Programa == i.Programa;
                    bool pediu = false;
                    // ele conta o que tem aos poucos; se não for o som certo, pede uma vez
                    for (int n = 0; n < 60 && !Certo(); n++)
                    {
                        await Task.Delay(100, fim).ConfigureAwait(false);
                        if (pediu || Certo()) continue;
                        if (i.Som != null && v.EmUso.Arquivo != null) { v.OutroSom(new SomInstalado(i.Som, i.VersaoDoSom, i.Nome, null)); pediu = true; }
                        else if (i.Som == null && v.EmUso.Programa >= 0 && v.EmUso.Programas.Count > i.Programa) { v.IrPara(i.Programa); pediu = true; }
                    }
                    await Task.Delay(300, fim).ConfigureAwait(false);
                    c.Som = v; c.Controles = Dos(v);
                }
                catch { v?.Dispose(); throw; }
                finally { try { File.Delete(copia); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } }
            }
            c.Voz = new Voz(c.Som); AplicarTudo(c);
            return c.Voz;
        }

        void Soltar(Camada c) { if (c.Pronto) return; c.Pronto = true; if (c.Voz is { } z) z.Calado = false; _mudou(); }

        /// <summary>O plugin contou o que tem: liga os ajustes da tela aos controles dele e confere se o som é o pedido.</summary>
        void Ligar(Camada c, VstVoice v)
        {
            var antes = c.Controles; var d = c.Controles = Dos(v);
            if (c.Voz != null && !antes.Keys.ToHashSet().SetEquals(d.Keys)) AplicarTudo(c);
            if (c.NaoTrocou && !string.IsNullOrEmpty(v.EmUso.Arquivo)) c.NaoTrocou = false;      // a pessoa escolheu um na janela do plugin, ou ele demorou
            Aprender(c, v);
            if (c.Pronto || c.Voz == null) return;
            var i = c.De;
            if (i.Som != null && v.EmUso.Arquivo != null)
            {
                if (v.EmUso.Arquivo == i.Som) Soltar(c);
                else if (!c.JaPediu) { c.JaPediu = true; v.OutroSom(new SomInstalado(i.Som, i.VersaoDoSom, i.Nome, null)); }
            }
            else if (i.Som == null && i.Programa >= 0 && v.EmUso.Programa >= 0 && v.EmUso.Programas.Count > i.Programa)
            {
                if (v.EmUso.Programa == i.Programa) Soltar(c);
                else if (!c.JaPediu) { c.JaPediu = true; v.IrPara(i.Programa); }
            }
        }

        /// <summary>A pessoa escolheu na janela do plugin um som que o Utilo não sabe pedir: guarda o estado dele, e da próxima vez ele abre pela lista.</summary>
        async void Aprender(Camada c, VstVoice v)
        {
            try
            {
                string som = v.EmUso.Arquivo;
                if (som == c.Aprendido || !PluginSounds.ValeMolde(v.EmUso)) return;
                c.Aprendido = som; string m = PluginSounds.Molde(c.De.Classe, som);
                if (File.Exists(m)) return;
                await Task.Delay(1500).ConfigureAwait(false);       // o plugin acaba de carregar, e quem só passa pelos sons não guarda todos
                if (c.Som != v || v.EmUso.Arquivo != som) { c.Aprendido = null; return; }
                await v.Guardar().ConfigureAwait(false);
                string e = VstVoice.Estado(c.De.Estado ?? c.De.Classe);
                if (PluginSounds.SomDoEstado(e) == som) { File.Copy(e, m, true); Shell.Log($"splice: aprendeu o som {som}"); } else c.Aprendido = null;
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>Nenhum dos escolhidos deu: o teclado não fica mudo, toca o piano do Utilo. Com a lista vazia, o silêncio é o que a pessoa quer.</summary>
        void Reserva(int taxa)
        {
            if (Conjunto == null) return;
            bool precisa = _camadas.Length > 0 && _camadas.All(c => c.Erro != null);
            if (precisa == (_reserva != null)) return;
            if (!precisa) { Conjunto.Tirar(_reserva, Tocando()); _reserva = null; return; }
            try { _reserva = new Voz(DeSoundFont(ArquivoSf2.Ler(ArquivoSf2.DeFabrica), new Instrumento(), taxa)); Conjunto.Entrar(_reserva); }
            catch (SemSom ex) { Shell.Log("som: " + ex.Message); }
        }

        /// <summary>O mesmo timbre, do começo: depois de um plugin que caiu ou de um arquivo que faltava.</summary>
        public void Esquecer(string id) { if (Achar(id) is { } c) Fechar(c); }
    }
}
