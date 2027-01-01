using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Synth
{
    /// <summary>O que a tela mostra do som. Imutável: cada mudança é um objeto novo.</summary>
    sealed record EstadoDoSom
    {
        public IReadOnlyList<Saida> Saidas { get; init; } = Array.Empty<Saida>();
        /// <summary>A saída que está tocando (nulo: nenhuma).</summary>
        public Saida Atual { get; init; }
        /// <summary>O aparelho em que o som sai de verdade, quando <see cref="Atual"/> é virtual e o Utilo vai direto a ele. Nulo: sai na própria.</summary>
        public Saida Direto { get; init; }
        public double AtrasoMs { get; init; }
        public int Periodo { get; init; }
        public int Taxa { get; init; }
        public bool Exclusivo { get; init; }
        /// <summary>O menor bloco que a saída aceita de verdade no modo exclusivo. Zero: todos.</summary>
        public int MenorBloco { get; init; }
        /// <summary>O modo exclusivo foi pedido e não valeu, com o motivo.</summary>
        public string SemExclusivo { get; init; }
        /// <summary>Por que não há som.</summary>
        public string Erro { get; init; }
        /// <summary>Os timbres que tocam juntos, na ordem da lista.</summary>
        public IReadOnlyList<EstadoDoTimbre> Timbres { get; init; } = Array.Empty<EstadoDoTimbre>();
        public EstadoDoTimbre Timbre(string id) => Timbres.FirstOrDefault(t => t.Id == id);
    }

    /// <summary>
    /// O motor: junta o teclado, o instrumento, a saída e a gravação. A interface só diz o que quer; abrir, trocar e fechar acontece numa linha de
    /// fundo, um passo de cada vez, e o som sai de outra (<see cref="LinhaDeSom"/>). Dormindo, nada fica aberto.
    /// </summary>
    sealed class SynthEngine
    {
        readonly Serie _linha = new();
        readonly FilaMidi _teclas = new(), _doArquivo = new();
        readonly byte[] _apertadas = new byte[128];
        MMDeviceEnumerator _en; MMDeviceNotificationClient _avisos;
        LinhaDeSom _saida; Saida _saidaDe; string _saidaQuis; int _saidaBloco; bool _saidaSo;
        readonly LayerRack _sons;
        volatile bool _acordado, _reler; volatile Gravador _gravador; volatile Reprodutor _reprodutor; volatile MidiPlayer _musica;

        // o que a pessoa quer, escrito pela interface
        volatile string _querId, _querNome; volatile int _querBloco = Preferencias.BlocoRapido; volatile bool _querSo; volatile Instrumento[] _querSons = { new() };
        volatile Toque _toque = Toque.Puro; volatile float _volume = 0.8f;

        public MidiInputService Midi { get; }
        public MidiOutputService Pianos { get; } = new();
        /// <summary>O teclado da tela tocando também no piano ligado pela USB.</summary>
        public PianoAoVivo NoPiano { get; }
        public EstadoDoSom Estado { get; private set; } = new();
        /// <summary>O estado mudou (linha de fundo).</summary>
        public event Action Mudou;
        /// <summary>Uma tecla do teclado MIDI (linha do driver: só marque que há o que desenhar).</summary>
        public event Action Tocou;
        /// <summary>A gravação parou sem ninguém pedir, com o motivo.</summary>
        public event Action<Gravacao, string> GravacaoParou;

        public SynthEngine()
        {
            NoPiano = new PianoAoVivo(Pianos);
            _sons = new LayerRack(_linha, () => Mudar(e => e with { Timbres = _sons.Estado() })) { Tocando = () => _saida is { Parada: false } };
            _sons.Andou += () => AndouControle?.Invoke();
            Midi = new MidiInputService(m =>
            {
                if (NoPiano.Eco(m)) return;
                if (Mensagem.EhPedal(m) || m == Mensagem.Silencio)
                {
                    int antes = _pedal; _pedal = m == Mensagem.Silencio ? -1 : Mensagem.Dois(m);
                    NoPiano.Pedal(_pedal);
                    // o primeiro aviso conta como ele estava antes: quem começa soltando já sustentava sem ninguém pisar
                    if (antes < 0 && _pedal >= 0) PedalRevelado?.Invoke(_pedal < 64);
                }
                Receber(m); Tocou?.Invoke();
            });
        }

        /// <summary>As notas continuam ao soltar as teclas, pelo pedal ou pelo modo escolhido.</summary>
        public bool Sustentando => _toque.Sustenta(_pedal) >= 64;
        volatile int _pedal = -1;       // onde está o pedal do teclado; -1: ele ainda não disse nada
        /// <summary>O primeiro aviso do pedal; verdadeiro: o teclado já sustentava sozinho (linha do driver).</summary>
        public event Action<bool> PedalRevelado;

        /// <summary>A força com que a tecla está apertada agora, no teclado MIDI ou na tela (zero: solta).</summary>
        public int Apertada(int tecla) => _apertadas[tecla];
        public Reprodutor Reprodutor => _reprodutor;
        /// <summary>A música .mid que está no Reprodutor (tocando ou pausada).</summary>
        public MidiPlayer Musica => _musica;
        public bool Gravando => _gravador != null;
        public double SegundosGravados => _gravador?.Segundos ?? 0;
        public int Falhas => _saida?.Falhas ?? 0;

        // ---------------- a interface pede ----------------

        /// <summary>Uma tecla da tela: soa no PC e no piano da Saída MIDI. O que vem do teclado nunca passa por aqui.</summary>
        public void Tocar(uint m) { Receber(m); NoPiano.Tocar(m); }

        void Receber(uint m)
        {
            if (Mensagem.Aperta(m)) _apertadas[Mensagem.Um(m)] = (byte)Mensagem.Dois(m);
            else if (Mensagem.Solta(m)) _apertadas[Mensagem.Um(m)] = 0;
            else if (m == Mensagem.Silencio) Array.Clear(_apertadas);
            _teclas.Por(m);
        }

        /// <summary>Tudo de uma vez, sem abrir nada ainda.</summary>
        public void Preparar(Preferencias p, bool simples)
        {
            _querId = p.SaidaId; _querNome = p.SaidaNome; _querBloco = p.Bloco; _querSo = !simples && p.Exclusivo; Pianos.Mudo = p.PianoMudo; Volume(p.Volume); Modo(p, simples, false);
        }

        /// <summary>No Modo Simples o instrumento é o piano e a tecla vale como ela é; o que foi escolhido no avançado fica guardado.</summary>
        public void Modo(Preferencias p, bool simples, bool confere = true)
        {
            _querSons = simples ? _soOPiano : Copias(p.Sons); _querSo = !simples && p.Exclusivo;
            Ajustar(simples ? Toque.Simples(p.Pedal) : p.DoToque());
            if (confere) _linha.Por(Conferir);
        }

        public void EscolherSaida(string id, string nome) { _querId = id; _querNome = nome; _linha.Por(Conferir); }
        public void Bloco(int n) { _querBloco = n; _linha.Por(Conferir); }
        public void Exclusivo(bool sim) { _querSo = sim; _linha.Por(Conferir); }
        /// <summary>Na barra, metade do caminho é metade do volume que se ouve, não da onda.</summary>
        public void Volume(double v) { _volume = (float)(v * v); if (_saida is { } s) s.Volume = _volume; }
        public void Ajustar(Toque t) { _toque = t; NoPiano.Toque = t; if (_saida is { } s) s.Toque = t; }
        static readonly Instrumento[] _soOPiano = { new() };
        static Instrumento[] Copias(IEnumerable<Instrumento> l) => l.Select(i => i.Copia()).ToArray();
        /// <summary>Os timbres que tocam juntos. Os que já estavam continuam soando, sem falha.</summary>
        public void Escolher(IEnumerable<Instrumento> l) { _querSons = Copias(l); _linha.Por(Conferir); }
        /// <summary>O mesmo timbre, do começo: depois de um plugin que caiu ou de um arquivo que faltava.</summary>
        public void TentarDeNovo(string id) => _linha.Por(() => { _sons.Esquecer(id); Conferir(); });

        /// <summary>A janela apareceu: teclado e som prontos.</summary>
        public void Acordar(string midiId, string midiNome)
        {
            _acordado = true; _reler = true;
            Midi.Ligar(midiId, midiNome); Pianos.Reler();
            _linha.Por(Conferir);
        }

        /// <summary>A janela sumiu. Gravando ou com uma música tocando, tudo continua até acabar.</summary>
        public void Dormir()
        {
            _acordado = false;
            NoPiano.Usar(null, false);
            PararDeOuvir();
            if (_musica is { Tocando: false }) PararMusica();
            Adormecer();
        }

        /// <summary>Solta tudo, se a janela está escondida e nada mais precisa do som.</summary>
        void Adormecer()
        {
            if (_acordado || _gravador != null || _musica != null) return;
            Midi.Desligar();
            _linha.Por(Conferir);
        }

        /// <summary>A extensão vai parar: guarda a gravação em andamento e solta tudo antes de voltar.</summary>
        public void Encerrar()
        {
            _acordado = false; PararDeOuvir(); PararMusica();
            var p = NoPiano.Usar(null, false); var t = PararDeGravar();
            Midi.Desligar();
            _linha.Por(Conferir).Wait(8000);
            t.Wait(1000); p.Wait(1000);
        }

        /// <summary>Um aparelho entrou ou saiu do PC.</summary>
        public void Reler() { Midi.Reler(); NoPiano.TentarDeNovo(); Pianos.Reler(); }

        /// <summary>O programa é o de um dos plugins abertos: a janela dele em foco não faz o painel descer.</summary>
        public bool EhPlugin(int pid) => _sons.EhPlugin(pid);
        public void MostrarPlugin(string id, bool porCima) => _sons.Plugin(id)?.MostrarJanela(porCima);
        public void EsconderPlugin(string id) => _sons.Plugin(id)?.FecharJanela();
        /// <summary>O estado do plugin em disco, como está agora: o vídeo abre uma cópia dele.</summary>
        public Task GuardarPlugin(string id) => _sons.Plugin(id)?.Guardar() ?? Task.CompletedTask;
        /// <summary>Um ajuste de um timbre só (de 0 a 1): vale já no próximo bloco de som. Verdadeiro: é a tela que o guarda, não o plugin.</summary>
        public bool Ajustar(string id, Ajuste a, double v)
        {
            if (!_sons.Ajustar(id, a, v)) return false;
            Array.Find(_querSons, i => i.Id == id)?.Por(a, v);      // a mesma cópia volta se a saída reabrir
            return true;
        }
        public (double Valor, string Texto, double Padrao)? Valor(string id, Ajuste a) => _sons.Valor(id, a);
        /// <summary>Cala ou solta um timbre só, sem fechar nada.</summary>
        public void Calar(string id, bool sim) { if (Array.Find(_querSons, i => i.Id == id) is { } i) i.Mudo = sim; _sons.Calar(id, sim); }
        /// <summary>Um ajuste andou, venha de onde vier (linha de fundo, várias vezes por segundo).</summary>
        public event Action AndouControle;

        // ---------------- gravar e ouvir ----------------

        /// <summary>Falso: não há saída aberta, e sem ela não há o que gravar.</summary>
        public bool Gravar()
        {
            if (_gravador != null || _saida is not { Taxa: > 0 } s) return false;
            PararDeOuvir();
            var g = MidiRecorderService.Comecar(s.Taxa);
            s.Gravador = _gravador = g;
            return true;
        }

        public Task<Gravacao> PararDeGravar()
        {
            var g = _gravador;
            if (g == null) return Task.FromResult<Gravacao>(null);
            _gravador = null; if (_saida is { } s) s.Gravador = null;
            Adormecer();
            return Task.Run(g.Fechar);
        }

        /// <summary>A gravação encheu, ou o disco falhou? Chamado de tempos em tempos enquanto grava.</summary>
        public void ConferirGravacao() { if (_gravador?.Problema is { } p) Interromper(p); }

        async void Interromper(string motivo)
        {
            try { var g = await PararDeGravar().ConfigureAwait(false); if (g != null) GravacaoParou?.Invoke(g, motivo); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        public Reprodutor Ouvir(Gravacao g)
        {
            PararDeOuvir();
            if (_saida is not { Taxa: > 0 } s) return null;
            var r = new Reprodutor(g, s.Taxa);
            s.Reprodutor = _reprodutor = r;
            return r;
        }

        public void PararDeOuvir() { if (_saida is { } s) s.Reprodutor = null; _reprodutor?.Dispose(); _reprodutor = null; }

        // ---------------- músicas .mid ----------------

        /// <summary>Lê e começa a tocar um .mid. O que houver de errado vira <see cref="SemSom"/>, com o texto para a pessoa.</summary>
        /// <param name="editada">A música como está no editor de notas: toca nos sons dele (<see cref="AbrirAParte"/>), e não nos da tela.</param>
        public async Task<MidiPlayer> TocarMusica(string arquivo, Destino onde, PortaMidi piano, double de = 0, Musica editada = null)
        {
            PararMusica(); PararDeOuvir();
            if (onde != Destino.Pc && piano == null) throw new SemSom("Nenhum piano ligado pela USB. Escolha Som no PC, ou ligue o cabo.");
            if (onde != Destino.Piano && _saida == null) throw new SemSom("Nenhuma saída de som aberta.");
            long vez = Interlocked.Increment(ref _pedidos);
            var (m, porta) = await Task.Run(() =>
            {
                Musica lida;
                try { lida = editada ?? MidiFile.Abrir(arquivo); }
                catch (Exception ex) when (ex is System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException) { throw new SemSom("Esta música não está mais no PC."); }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.IO.InvalidDataException) { Falha.Registrar(ex); throw new SemSom("Este arquivo não é um MIDI (.mid) que dê para tocar."); }
                if (!lida.TemNotas) throw new SemSom("Este arquivo MIDI não tem nenhuma nota.");
                var p = onde == Destino.Pc ? null : Pianos.Abrir(piano);
                if (onde != Destino.Pc && p == null) throw new SemSom($"{piano.Nome} não abriu para tocar. Outro programa pode estar usando a saída dele.");
                return (lida, p);
            }).ConfigureAwait(false);
            // a pessoa já pediu outra, parou ou fechou a janela
            if (vez != Interlocked.Read(ref _pedidos) || !_acordado) { porta?.Dispose(); return null; }
            // o pedal do piano só é assunto dele quando as teclas também vêm de lá
            if (editada != null && _aParte is { } a) a.Conjunto.Segura = editada.TemCorte;
            var r = new MidiPlayer(m, arquivo, onde, _doArquivo.Por, porta, editada != null ? null : noPiano => !noPiano || piano.Id == Midi.Atual?.Id && _toque.DoTeclado ? _toque.Sustenta(_pedal) : 0);
            if (de > 0) r.Ir(de);
            _musica = r;
            return r;
        }
        long _pedidos;

        // ---------------- os sons do editor de notas ----------------

        sealed record SonsAParte(Conjunto Conjunto, List<Voz> Vozes);
        volatile SonsAParte _aParte;

        /// <summary>
        /// Abre estes sons à parte dos que estão tocando, cada plugin com uma cópia do estado dele, e manda a música do editor para eles. Nada da tela
        /// muda. Se já estão abertos, volta na hora.
        /// </summary>
        public async Task AbrirAParte(IReadOnlyList<Instrumento> sons, CancellationToken fim)
        {
            if (sons.Count == 0) throw new SemSom("Marque um som em Sons, no Vídeo tutorial, para ouvir a música aqui.");
            if (_saida is not { Taxa: > 0 and var taxa }) throw new SemSom("Nenhuma saída de som aberta.");
            if (_aParte is { } a && a.Conjunto.Taxa == taxa) return;
            await FecharAParte().ConfigureAwait(false);
            var n = new SonsAParte(new Conjunto(taxa), new()); var arquivos = new Dictionary<string, ArquivoSf2>(StringComparer.OrdinalIgnoreCase); bool entrou = false;
            try
            {
                foreach (var i in sons) { var v = await LayerRack.Avulso(i, taxa, arquivos, fim, false).ConfigureAwait(false); n.Vozes.Add(v); n.Conjunto.Entrar(v); }
                await _linha.Por(() => { if (fim.IsCancellationRequested || _saida is not { } s || s.Taxa != taxa) return; _aParte = n; s.AParte = n.Conjunto; entrou = true; }).ConfigureAwait(false);
            }
            finally { if (!entrou) foreach (var v in n.Vozes) v.Som.Dispose(); }
            fim.ThrowIfCancellationRequested();
            if (!entrou) throw new SemSom("A saída de som mudou. Toque de novo.");
        }

        public Task FecharAParte() => _linha.Por(SoltarAParte);

        void SoltarAParte()
        {
            if (_aParte is not { } a) return;
            _aParte = null;
            foreach (var v in a.Vozes) a.Conjunto.Tirar(v, _saida is { Parada: false } && _saida.AParte == a.Conjunto);
            if (_saida is { } s) s.AParte = null;
            foreach (var v in a.Vozes) v.Som.Dispose();
        }

        public void PararMusica()
        {
            Interlocked.Increment(ref _pedidos);
            var m = _musica; _musica = null;
            m?.Dispose();
            if (m != null) Adormecer();
        }

        // ---------------- linha de fundo ----------------

        void Mudar(Func<EstadoDoSom, EstadoDoSom> f) { lock (_linha) Estado = f(Estado); Mudou?.Invoke(); }

        /// <summary>Deixa o que está aberto igual ao que a pessoa quer.</summary>
        void Conferir()
        {
            if (!_acordado && _gravador == null && _musica == null) { FecharTudo(); return; }
            Vigiar();
            if (_reler || Estado.Saidas.Count == 0) { _reler = false; var l = OutputDevices.Listar(_en); Mudar(e => e with { Saidas = l }); }
            ConferirSaida();
            if (_saida is not { Taxa: > 0 } s) return;
            // o conjunto é outro quando a taxa muda; na mesma, os timbres entram e saem dele sem a saída perceber
            _sons.Conferir(_querSons, s.Taxa);
            s.Som = _sons.Conjunto;
        }

        void Vigiar()
        {
            if (_en != null) return;
            _en = new MMDeviceEnumerator();
            _avisos = _en.CreateNotificationClient(false);
            // um fone que entra gera vários avisos seguidos: vale um exame, um instante depois do último
            void Aviso() { _reler = true; long v = Interlocked.Increment(ref _aviso); Task.Delay(250).ContinueWith(_ => { if (v == Interlocked.Read(ref _aviso)) _linha.Por(Conferir); }); }
            _avisos.DeviceStateChanged += (_, _) => Aviso();
            _avisos.DeviceAdded += (_, _) => Aviso();
            _avisos.DeviceRemoved += (_, _) => Aviso();
            _avisos.DefaultDeviceChanged += (_, _) => Aviso();
        }
        long _aviso;

        void ConferirSaida()
        {
            var s = Estado.Saidas; string id = _querId, nome = _querNome;
            // a escolhida; se ela saiu, a padrão do Windows, até ela voltar
            var quer = id == null ? null : s.FirstOrDefault(x => x.Id == id) ?? s.FirstOrDefault(x => x.Nome == nome);
            quer ??= s.FirstOrDefault(x => x.Padrao) ?? s.FirstOrDefault();
            if (quer == null)
            {
                FecharSaida();
                Mudar(e => e with { Atual = null, Direto = null, AtrasoMs = 0, Taxa = 0, Erro = "Nenhuma saída de som ligada ao PC." });
                return;
            }
            // a saída virtual segura o som quase um décimo de segundo: vai direto ao aparelho em que ela acaba. Só não vai se a pessoa escolheu a
            // virtual na lista, a não ser no modo exclusivo, que é o de quem quer o menor atraso
            var direto = id == null || _querSo ? OutputDevices.PorTras(quer, s) : null;
            string vai = (direto ?? quer).Id;
            if (_saida != null && _saidaDe.Id == quer.Id && _saidaQuis == vai && _saidaBloco == _querBloco && _saidaSo == _querSo) return;

            FecharSaida();
            var l = Linha(direto ?? quer);
            if (l.Erro != null && direto != null) { l.Dispose(); direto = null; l = Linha(quer); }
            if (l.Erro is { } ex)
            {
                l.Dispose();
                Mudar(e => e with { Atual = quer, Direto = null, AtrasoMs = 0, Taxa = 0, Erro = (uint)ex.HResult == 0x8889000A ? "Outro programa está usando esta saída sozinho." : "Esta saída não abriu." });
                // quem prendeu pode soltar: tenta de novo daqui a pouco, enquanto a janela estiver aberta
                Task.Delay(3000).ContinueWith(_ => { if (_acordado && _saida == null) _linha.Por(Conferir); });
                return;
            }
            l.Caiu += () => { if (_saida == l) _linha.Por(() => { if (_saida != l) return; FecharSaida(); _reler = true; Conferir(); }); };
            _saida = l; _saidaDe = quer; _saidaQuis = vai; _saidaBloco = _querBloco; _saidaSo = _querSo;
            Shell.Log($"som: {(direto ?? quer).Nome}{(direto != null ? $" (direto, sem passar por {quer.Nome})" : "")}, {l.Taxa} Hz, bloco de {l.Periodo}, {l.AtrasoMs:0.0} ms{(l.Exclusivo ? ", exclusivo" : "")}");
            if (_gravador is { } g) { if (g.Taxa == l.Taxa) l.Gravador = g; else Interromper("A saída de som mudou, e a gravação foi guardada."); }
            if (_sons.Conjunto is { } c && c.Taxa == l.Taxa) l.Som = c;
            // noutra taxa os sons do editor não servem: a música para, e o próximo Tocar os abre de novo
            if (_aParte is { } a) { if (a.Conjunto.Taxa == l.Taxa) l.AParte = a.Conjunto; else { PararMusica(); SoltarAParte(); } }
            Mudar(e => e with { Atual = quer, Direto = direto, AtrasoMs = l.AtrasoMs, Periodo = l.Periodo, Taxa = l.Taxa, Exclusivo = l.Exclusivo, MenorBloco = l.MenorBloco, SemExclusivo = l.SemExclusivo, Erro = null });
        }

        LinhaDeSom Linha(Saida s)
        {
            var l = new LinhaDeSom(s.Id, s.Bluetooth, _querBloco, _querSo, _teclas, _doArquivo) { Volume = _volume, Toque = _toque, Pedal = _pedal };
            l.Abrir();
            return l;
        }

        void FecharSaida()
        {
            if (_saida == null) return;
            if (_saida.Falhas > 0) Shell.Log($"som: faltou {_saida.Falhas} vez(es) em {_saidaDe.Nome}, bloco de {_saidaBloco}; a reserva terminou em {_saida.AtrasoMs:0.0} ms");
            PararDeOuvir();
            var s = _saida; _saida = null; _saidaDe = null;
            s.Dispose();
        }

        void FecharTudo()
        {
            FecharSaida();
            SoltarAParte(); _sons.FecharTudo();
            _avisos?.Dispose(); _avisos = null; _en?.Dispose(); _en = null;
            Array.Clear(_apertadas);
            Mudar(e => new EstadoDoSom { Saidas = e.Saidas });
        }
    }
}
