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
        public double AtrasoMs { get; init; }
        public int Periodo { get; init; }
        public int Taxa { get; init; }
        /// <summary>Por que não há som.</summary>
        public string Erro { get; init; }
        /// <summary>O instrumento está abrindo.</summary>
        public bool Abrindo { get; init; }
        /// <summary>O escolhido não abriu ou caiu, e quem toca é o piano do Utilo.</summary>
        public string ErroDoInstrumento { get; init; }
        /// <summary>Os timbres do SoundFont aberto.</summary>
        public IReadOnlyList<ArquivoSf2.Timbre> Timbres { get; init; } = Array.Empty<ArquivoSf2.Timbre>();
        public bool TemJanela { get; init; }
        public bool JanelaAberta { get; init; }
    }

    /// <summary>
    /// O motor: junta o teclado, o instrumento, a saída e a gravação. A interface só diz o que quer; abrir, trocar e fechar acontece numa linha de
    /// fundo, um passo de cada vez, e o som sai de outra (<see cref="LinhaDeSom"/>). Dormindo, nada fica aberto.
    /// </summary>
    sealed class SynthEngine
    {
        readonly Serie _linha = new();
        readonly FilaMidi _teclas = new();
        readonly byte[] _apertadas = new byte[128];
        MMDeviceEnumerator _en; MMDeviceNotificationClient _avisos;
        LinhaDeSom _saida; Saida _saidaDe; int _saidaBloco;
        ArquivoSf2 _sf; Som _som; Instrumento _somDe;
        CancellationTokenSource _abrindo;
        volatile bool _acordado, _reler; volatile Gravador _gravador; volatile Reprodutor _reprodutor;

        // o que a pessoa quer, escrito pela interface
        volatile string _querId, _querNome; volatile int _querBloco = Preferencias.BlocoRapido; volatile Instrumento _querSom = new();
        volatile Toque _toque = Toque.Puro; volatile float _volume = 0.8f;

        public MidiInputService Midi { get; }
        public EstadoDoSom Estado { get; private set; } = new();
        /// <summary>O estado mudou (linha de fundo).</summary>
        public event Action Mudou;
        /// <summary>Uma tecla do teclado MIDI (linha do driver: só marque que há o que desenhar).</summary>
        public event Action Tocou;
        /// <summary>A gravação parou sem ninguém pedir, com o motivo.</summary>
        public event Action<Gravacao, string> GravacaoParou;

        public SynthEngine() => Midi = new MidiInputService(m => { Receber(m); Tocou?.Invoke(); });

        /// <summary>A força com que a tecla está apertada agora, no teclado MIDI ou na tela (zero: solta).</summary>
        public int Apertada(int tecla) => _apertadas[tecla];
        public Reprodutor Reprodutor => _reprodutor;
        public bool Gravando => _gravador != null;
        public double SegundosGravados => _gravador?.Segundos ?? 0;
        public int Falhas => _saida?.Falhas ?? 0;
        public int PidDoPlugin => (_som as VstVoice)?.Pid ?? 0;

        // ---------------- a interface pede ----------------

        /// <summary>Toca uma tecla pela tela, ou recebe uma do teclado.</summary>
        public void Receber(uint m)
        {
            if (Mensagem.Aperta(m)) _apertadas[Mensagem.Um(m)] = (byte)Mensagem.Dois(m);
            else if (Mensagem.Solta(m)) _apertadas[Mensagem.Um(m)] = 0;
            else if (m == Mensagem.Silencio) Array.Clear(_apertadas);
            _teclas.Por(m);
        }

        /// <summary>Tudo de uma vez, sem abrir nada ainda.</summary>
        public void Preparar(Preferencias p, bool simples)
        {
            _querId = p.SaidaId; _querNome = p.SaidaNome; _querBloco = p.Bloco; Volume(p.Volume); Modo(p, simples, false);
        }

        /// <summary>No Modo Simples o instrumento é o piano e a tecla vale como ela é; o que foi escolhido no avançado fica guardado.</summary>
        public void Modo(Preferencias p, bool simples, bool confere = true)
        {
            _querSom = simples ? new Instrumento() : p.Instrumento.Copia();
            Ajustar(simples ? Toque.Puro : new Toque(p.Curva, p.Pedal, p.Tom));
            if (confere) _linha.Por(Conferir);
        }

        public void EscolherSaida(string id, string nome) { _querId = id; _querNome = nome; _linha.Por(Conferir); }
        public void Bloco(int n) { _querBloco = n; _linha.Por(Conferir); }
        /// <summary>Na barra, metade do caminho é metade do volume que se ouve, não da onda.</summary>
        public void Volume(double v) { _volume = (float)(v * v); if (_saida is { } s) s.Volume = _volume; }
        public void Ajustar(Toque t) { _toque = t; if (_saida is { } s) s.Toque = t; }
        public void Escolher(Instrumento i) { _querSom = i.Copia(); _linha.Por(Conferir); }
        /// <summary>O mesmo instrumento, do começo: depois de um plugin que caiu ou de um arquivo que faltava.</summary>
        public void TentarDeNovo() => _linha.Por(() => { _somDe = null; Conferir(); });

        /// <summary>A janela apareceu: teclado e som prontos.</summary>
        public void Acordar(string midiId, string midiNome)
        {
            _acordado = true; _reler = true;
            Midi.Ligar(midiId, midiNome);
            _linha.Por(Conferir);
        }

        /// <summary>A janela sumiu. Gravando, tudo continua até a gravação parar.</summary>
        public void Dormir()
        {
            _acordado = false;
            PararDeOuvir();
            if (Gravando) return;
            Midi.Desligar();
            _linha.Por(Conferir);
        }

        /// <summary>A extensão vai parar: guarda a gravação em andamento e solta tudo antes de voltar.</summary>
        public void Encerrar()
        {
            _acordado = false; PararDeOuvir();
            var t = PararDeGravar();
            Midi.Desligar();
            _linha.Por(Conferir).Wait(8000);
            t.Wait(1000);
        }

        /// <summary>Um aparelho entrou ou saiu do PC.</summary>
        public void Reler() { Midi.Reler(); }

        public void MostrarPlugin(bool porCima) => (_som as VstVoice)?.MostrarJanela(porCima);
        public void EsconderPlugin() => (_som as VstVoice)?.FecharJanela();
        public void GuardarPlugin() => (_som as VstVoice)?.Guardar();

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
            if (!_acordado) { Midi.Desligar(); _linha.Por(Conferir); }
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

        // ---------------- linha de fundo ----------------

        void Mudar(Func<EstadoDoSom, EstadoDoSom> f) { lock (_linha) Estado = f(Estado); Mudou?.Invoke(); }

        /// <summary>Deixa o que está aberto igual ao que a pessoa quer.</summary>
        void Conferir()
        {
            if (!_acordado && _gravador == null) { FecharTudo(); return; }
            Vigiar();
            if (_reler || Estado.Saidas.Count == 0) { _reler = false; var l = OutputDevices.Listar(_en); Mudar(e => e with { Saidas = l }); }
            ConferirSaida();
            ConferirSom();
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
                Mudar(e => e with { Atual = null, AtrasoMs = 0, Taxa = 0, Erro = "Nenhuma saída de som ligada ao PC." });
                return;
            }
            if (_saida != null && _saidaDe.Id == quer.Id && _saidaBloco == _querBloco) return;

            FecharSaida();
            var l = new LinhaDeSom(quer.Id, quer.Bluetooth, _querBloco, _teclas) { Volume = _volume, Toque = _toque };
            if (!l.Abrir())
            {
                var ex = l.Erro; l.Dispose();
                Mudar(e => e with { Atual = quer, AtrasoMs = 0, Taxa = 0, Erro = (uint)ex.HResult == 0x8889000A ? "Outro programa está usando esta saída sozinho." : "Esta saída não abriu." });
                // quem prendeu pode soltar: tenta de novo daqui a pouco, enquanto a janela estiver aberta
                Task.Delay(3000).ContinueWith(_ => { if (_acordado && _saida == null) _linha.Por(Conferir); });
                return;
            }
            l.Caiu += () => { if (_saida == l) _linha.Por(() => { if (_saida != l) return; FecharSaida(); _reler = true; Conferir(); }); };
            _saida = l; _saidaDe = quer; _saidaBloco = _querBloco;
            Shell.Log($"som: {quer.Nome}, {l.Taxa} Hz, bloco de {l.Periodo}, {l.AtrasoMs:0.0} ms");
            if (_gravador is { } g) { if (g.Taxa == l.Taxa) l.Gravador = g; else Interromper("A saída de som mudou, e a gravação foi guardada."); }
            if (_som != null && _som.Taxa == l.Taxa) l.Som = _som;
            Mudar(e => e with { Atual = quer, AtrasoMs = l.AtrasoMs, Periodo = l.Periodo, Taxa = l.Taxa, Erro = null });
        }

        void FecharSaida()
        {
            if (_saida == null) return;
            PararDeOuvir();
            var s = _saida; _saida = null; _saidaDe = null;
            s.Dispose();
        }

        void FecharTudo()
        {
            _abrindo?.Cancel(); _abrindo = null;
            FecharSaida();
            Trocar(null, null, false); _sf = null;
            _avisos?.Dispose(); _avisos = null; _en?.Dispose(); _en = null;
            Array.Clear(_apertadas);
            Mudar(e => new EstadoDoSom { Saidas = e.Saidas });
        }

        // ---------------- instrumento ----------------

        void ConferirSom()
        {
            if (_saida == null) return;
            var quer = _querSom; int taxa = _saida.Taxa;
            if (_somDe != null && quer.Igual(_somDe) && (_abrindo != null || _som?.Taxa == taxa)) return;
            _abrindo?.Cancel(); _abrindo = null; _somDe = quer;
            Mudar(e => e with { Abrindo = true, ErroDoInstrumento = null });
            if (quer.Origem == OrigemDoSom.Plugin) { AbrirPlugin(quer, taxa); return; }
            try
            {
                var caminho = quer.Origem == OrigemDoSom.SoundFont ? quer.Arquivo : ArquivoSf2.DeFabrica;
                if (_sf?.Caminho != caminho) { _sf = null; _sf = ArquivoSf2.Ler(caminho); }
                var t = _sf.Timbres.FirstOrDefault(x => x.Banco == quer.Banco && x.Numero == quer.Timbre) ?? _sf.Timbres[0];
                Trocar(new SoundFontVoice(_sf.Dados, t.Banco, t.Numero, taxa) { Nome = quer.Nome ?? t.Nome }, null, quer.Origem == OrigemDoSom.SoundFont);
            }
            catch (SemSom ex) { Reserva(ex.Message); }
        }

        async void AbrirPlugin(Instrumento quer, int taxa)
        {
            var fim = _abrindo = new CancellationTokenSource();
            try
            {
                // o mesmo plugin em outra taxa: o antigo sai antes, para guardar o que a pessoa ajustou
                if (_som is VstVoice) Trocar(null, null, false);
                var v = await VstVoice.Abrir(quer.Arquivo, quer.Classe, quer.Nome, taxa, fim.Token).ConfigureAwait(false);
                await _linha.Por(() =>
                {
                    if (fim.IsCancellationRequested || _saida == null) { v.Dispose(); return; }
                    _abrindo = null; _sf = null;
                    v.Caiu += () => _linha.Por(() => { if (_som == v) { Shell.Log("vst: " + v.Nome + " fechou sozinho"); Reserva("O plugin fechou sozinho. O Utilo Synth continua com o piano."); } });
                    v.MudouJanela += () => Mudar(e => e with { TemJanela = v.TemJanela, JanelaAberta = v.JanelaAberta });
                    Trocar(v, v, false);
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (SemSom ex) { await _linha.Por(() => { if (!fim.IsCancellationRequested) { _abrindo = null; Reserva(ex.Message); } }).ConfigureAwait(false); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>O escolhido não deu: o teclado não fica mudo, toca o piano do Utilo.</summary>
        void Reserva(string motivo)
        {
            try
            {
                if (_saida == null) return;
                if (_sf?.Caminho != ArquivoSf2.DeFabrica) _sf = ArquivoSf2.Ler(ArquivoSf2.DeFabrica);
                Trocar(new SoundFontVoice(_sf.Dados, 0, 0, _saida.Taxa) { Nome = Timbres.Nomes[0] }, null, false);
            }
            catch (SemSom ex) { Trocar(null, null, false); motivo = ex.Message; }
            Mudar(e => e with { ErroDoInstrumento = motivo });
        }

        void Trocar(Som novo, VstVoice v, bool comTimbres)
        {
            var velho = _som; _som = novo;
            if (_saida is { } s) { s.Som = novo; if (velho != null) s.Largar(velho); }
            velho?.Dispose();
            Mudar(e => e with { Abrindo = novo == null && _abrindo != null, TemJanela = v?.TemJanela == true, JanelaAberta = false, Timbres = comTimbres ? _sf.Timbres : Array.Empty<ArquivoSf2.Timbre>() });
        }
    }
}
