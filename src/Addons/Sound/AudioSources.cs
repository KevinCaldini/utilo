using System;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Utilo.Addons.Sound
{
    /// <summary>O que a fonte aplica no som agora. Imutável: a interface troca o objeto inteiro de uma vez.</summary>
    public sealed record AjusteFonte(float Ganho, bool Mono, double Gate, double Comp, double Graves, double Medios, double Agudos, double Supressor = 0);

    /// <summary>Base de quem roda numa linha própria de áudio: abre, trabalha até pedirem para parar e avisa quando morre.</summary>
    public abstract class LinhaDeAudio
    {
        Thread _t;
        protected readonly ManualResetEvent Parar = new(false);
        internal Action Avisar;               // acorda a linha de controle (pronta ou morta)

        public string Chave { get; init; }
        /// <summary>Taxa em que trabalha (0: ainda abrindo).</summary>
        public int Taxa => _taxa;
        volatile int _taxa;
        public bool Morreu => _morreu;
        volatile bool _morreu;
        /// <summary>Por que morreu sozinha.</summary>
        public Situacao Motivo { get; protected set; } = Situacao.Erro;
        /// <summary>O cartão e o aparelho, para o registro.</summary>
        protected virtual string Quem => Chave;

        public void Iniciar(string nome)
        {
            _t = new Thread(Rodar) { IsBackground = true, Name = "Utilo Sound " + nome };
            _t.SetApartmentState(ApartmentState.MTA);
            _t.Start();
        }

        /// <summary>Pede para parar e espera a linha soltar o aparelho.</summary>
        public void Encerrar()
        {
            Parar.Set();
            if (_t != null && !_t.Join(2000)) Shell.Log("som: a linha " + _t.Name + " não parou a tempo");
        }

        void Rodar()
        {
            IntPtr prio = IntPtr.Zero;
            try
            {
                Abrir();
                prio = Native.PrioridadeDeAudio();
                Laco();
            }
            catch (Exception ex)
            {
                // desplugar no meio de uma chamada chega com vários códigos diferentes; o próximo exame decide o que fazer. Sempre com
                // registro, uma linha por minuto para cada rota: um aparelho que cai e volta em laço ficava mudo sem ninguém saber
                if (ex is AudioDeviceDisconnectedException) Motivo = Situacao.Desconectado;
                Falha.Registrar(ex, "linha de áudio " + Quem, _taxa > 0 ? "caiu tocando" : "não abriu", 0);
            }
            finally
            {
                Native.SoltarPrioridade(prio);
                try { Fechar(); } catch (Exception ex) { Falha.Registrar(ex); }
                _morreu = true;
                Avisar?.Invoke();
            }
        }

        protected void Pronta(int taxa) { _taxa = taxa; Avisar?.Invoke(); }
        protected abstract void Abrir();
        protected abstract void Laco();
        protected abstract void Fechar();
    }

    /// <summary>
    /// Uma origem de som (microfone, programa, arquivo ou cabo). Aplica os efeitos uma vez só e escreve o resultado em
    /// cada ligação (saídas, Utilo Sound, gravação).
    /// </summary>
    public abstract class Fonte : LinhaDeAudio
    {
        protected const int MaxQuadros = 4096;
        protected readonly float[] Bloco = new float[MaxQuadros * 2];
        volatile AjusteFonte _ajuste;
        volatile Elo[] _elos = Array.Empty<Elo>();
        NoiseGate _gate; Compressor _comp; Eq3 _eq; GanhoSuave _ganho;
        volatile Supressor _supressor;

        public Medidor Medidor { get; init; }
        public AjusteFonte Ajuste { get => _ajuste; set => _ajuste = value; }
        public Elo[] Elos { get => _elos; set => _elos = value; }

        protected void Preparar(int taxa)
        {
            _gate = new NoiseGate(taxa); _comp = new Compressor(taxa); _eq = new Eq3(2, taxa);
            // microfone que abre com o supressor já ligado: pronto antes do primeiro bloco
            if (_ajuste.Supressor > 0) _supressor = Supressor.Criar(taxa, true);
            Pronta(taxa);
        }

        /// <summary>
        /// Os ajustes novos, da linha de controle. O supressor nasce aqui, na primeira vez que é ligado: a linha de áudio nunca carrega
        /// nem aloca nada.
        /// </summary>
        internal void Ajustar(AjusteFonte a)
        {
            if (a.Supressor > 0 && _supressor == null && Taxa > 0 && !_semSupressor) _semSupressor = (_supressor = Supressor.Criar(Taxa, false)) == null;
            _ajuste = a;
        }
        bool _semSupressor;

        protected override void Fechar() => _supressor?.Dispose();

        /// <summary>
        /// Efeitos, medidor e entrega de um bloco estéreo já em <see cref="Bloco"/>. A ordem importa: o supressor vem antes do Noise
        /// Gate, que assim decide só pela voz, e do Comp, que não levanta o chiado.
        /// </summary>
        protected void Entregar(int quadros)
        {
            var a = _ajuste;
            var b = Bloco;
            if (a.Mono)
                for (int i = 0, n = quadros * 2; i < n; i += 2) b[i] = b[i + 1] = (b[i] + b[i + 1]) * 0.5f;
            float ruido = _supressor?.Processar(b, quadros, (float)(a.Supressor / 100)) ?? 0;
            float gate = _gate.Processar(b, quadros, a.Gate);
            float comp = _comp.Processar(b, quadros, a.Comp);
            _eq.Processar(b, quadros, a.Graves, a.Medios, a.Agudos);
            _ganho.Aplicar(b, quadros, 2, a.Ganho, Taxa);
            Medidor.Efeitos(gate, comp, ruido);
            Niveis.Medir(b, quadros, 2, Medidor);
            foreach (var e in _elos) e.Escrever(b, quadros);
        }
    }

    /// <summary>Converte o formato do aparelho para estéreo em número real.</summary>
    static unsafe class Formato
    {
        public enum Tipo { Real32, Int16, Int24, Int32 }

        public static Tipo De(WaveFormat f)
        {
            bool real = f.Encoding == WaveFormatEncoding.IeeeFloat
                || f is WaveFormatExtensible x && x.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            return real && f.BitsPerSample == 32 ? Tipo.Real32 : f.BitsPerSample switch
            {
                16 => Tipo.Int16, 24 => Tipo.Int24, 32 => Tipo.Int32,
                _ => throw new NotSupportedException("formato de áudio de " + f.BitsPerSample + " bits"),
            };
        }

        static float Amostra(byte* p, Tipo t) => t switch
        {
            Tipo.Real32 => *(float*)p,
            Tipo.Int16 => *(short*)p / 32768f,
            Tipo.Int24 => ((p[0] << 8 | p[1] << 16 | p[2] << 24) >> 8) / 8388608f,
            _ => *(int*)p / 2147483648f,
        };

        /// <summary>Aparelho para estéreo: mono vai para os dois lados; acima de 2 canais, valem os dois da frente.</summary>
        public static void ParaEstereo(byte* p, Tipo t, int canais, int quadros, float[] saida)
        {
            int bytes = t == Tipo.Int16 ? 2 : t == Tipo.Int24 ? 3 : 4, passo = bytes * canais, d = canais > 1 ? bytes : 0;
            for (int i = 0; i < quadros; i++, p += passo) { saida[i * 2] = Amostra(p, t); saida[i * 2 + 1] = Amostra(p + d, t); }
        }

        public static void ParaAparelho(float[] b, int n, byte* p, Tipo t)
        {
            for (int i = 0; i < n; i++)
            {
                float v = b[i];
                if (t == Tipo.Real32) { ((float*)p)[i] = v; continue; }
                v = v > 1 ? 1 : v < -1 ? -1 : v;      // um limitador acima de 0 dB deixa passar de 1, e o inteiro daria a volta
                switch (t)
                {
                    case Tipo.Int16: ((short*)p)[i] = (short)(v * 32767f); break;
                    case Tipo.Int24: { int x = (int)(v * 8388607f); p[i * 3] = (byte)x; p[i * 3 + 1] = (byte)(x >> 8); p[i * 3 + 2] = (byte)(x >> 16); break; }
                    default: ((int*)p)[i] = (int)(v * 2147483520f); break;
                }
            }
        }
    }

    static class Cliente
    {
        const long Folga = 800000;    // 80 ms, em unidades de 100 ns

        /// <summary>
        /// Abre sempre no modo compartilhado (nunca no exclusivo). Saída comum: com o menor atraso estável (~5 ms por bloco,
        /// IAudioClient3), se o aparelho aceitar. "Folgado" é o modo de todo programa, com blocos de 10 ms e reserva:
        /// - microfone: pedir blocos curtos muda o bloco do aparelho para TODOS os programas que o usam, e muda de volta quando o
        ///   Utilo o solta. Uma gravação em outro programa falhava bem nessa hora;
        /// - saída Bluetooth: o rádio já atrasa mais de 100 ms, então 5 ms a menos não se percebem, e o som ganha reserva.
        /// Devolve o tamanho do bloco em quadros.
        /// </summary>
        public static AudioClient Abrir(MMDevice d, EventWaitHandle ev, out WaveFormat f, out int periodo, bool folgado = false)
        {
            var c = d.CreateAudioClient();
            try
            {
                f = c.MixFormat;
                if (!folgado && c.SupportsAudioClient3)
                    try
                    {
                        var p = c.GetSharedModeEnginePeriod(f);
                        uint passo = Math.Max(1, p.FundamentalPeriodInFrames), quer = p.MinPeriodInFrames;
                        while (quer < f.SampleRate / 200 && quer + passo <= p.MaxPeriodInFrames) quer += passo;
                        c.InitializeSharedAudioStream(AudioClientStreamFlags.EventCallback, quer, f, Guid.Empty);
                        c.SetEventHandle(ev.SafeWaitHandle.DangerousGetHandle());
                        periodo = (int)quer;
                        return c;
                    }
                    catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException && ex is not AudioDeviceDisconnectedException)
                    {
                        // outro programa prendeu o período do aparelho: abre do jeito comum, num cliente novo
                        c.Dispose();
                        c = d.CreateAudioClient();
                    }
                c.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, folgado ? Folga : 0, 0, f, Guid.Empty);
                c.SetEventHandle(ev.SafeWaitHandle.DangerousGetHandle());
                periodo = f.SampleRate / 100;
                return c;
            }
            catch { c.Dispose(); throw; }
        }
    }

    /// <summary>Captura de um microfone (ou da ponta de saída de um cabo virtual).</summary>
    public class FonteCaptura : Fonte
    {
        protected AudioClient Cli;
        protected readonly AutoResetEvent Evento = new(false);
        protected WaveFormat F;
        Formato.Tipo _tipo;
        AudioCaptureClient _cap;
        readonly string _id;

        public FonteCaptura(string idAparelho) { _id = idAparelho; }
        protected override string Quem => Chave + " " + _id;

        protected virtual void AbrirCliente()
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDevice(_id);
            Cli = Cliente.Abrir(d, Evento, out F, out _, folgado: true);
        }

        protected override void Abrir()
        {
            AbrirCliente();
            _tipo = Formato.De(F);
            _cap = Cli.AudioCaptureClient;
            Cli.Start();
            Preparar(F.SampleRate);
        }

        protected override unsafe void Laco()
        {
            var esperas = new WaitHandle[] { Parar, Evento };
            while (true)
            {
                int w = WaitHandle.WaitAny(esperas, 1000);
                if (w == 0) return;
                // sem aviso por 1 s: pergunta ao aparelho (se ele saiu, a chamada abaixo diz)
                int n;
                while ((n = _cap.GetNextPacketSize()) > 0)
                {
                    var p = (byte*)_cap.GetBuffer(out int quadros, out var marca);
                    if (quadros == 0) break;
                    bool mudo = (marca & AudioClientBufferFlags.Silent) != 0;
                    for (int feito = 0; feito < quadros;)
                    {
                        int k = Math.Min(MaxQuadros, quadros - feito);
                        if (mudo) Array.Clear(Bloco, 0, k * 2);
                        else Formato.ParaEstereo(p + (long)feito * F.BlockAlign, _tipo, F.Channels, k, Bloco);
                        Entregar(k);
                        feito += k;
                    }
                    _cap.ReleaseBuffer(quadros);
                }
            }
        }

        protected override void Fechar()
        {
            try { Cli?.Stop(); } catch (System.Runtime.InteropServices.COMException) { /* o aparelho já saiu */ }
            _cap?.Dispose();
            Cli?.Dispose();
            Evento.Dispose();
            base.Fechar();
        }
    }

    /// <summary>
    /// Todo o som do computador, por um de dois caminhos, escolhido pelo motor para nunca haver eco:
    /// - o Utilo não toca nada na saída padrão do Windows: ouve essa saída inteira (WASAPI loopback do aparelho);
    /// - o Utilo toca alguma coisa nela: ouve tudo o que o Windows toca, menos o próprio Utilo. O som que sai daqui não tem
    ///   como voltar para cá.
    /// </summary>
    public sealed class FonteSistema : FonteCaptura
    {
        readonly string _saida;
        readonly int _pedida;
        /// <param name="saida">A saída a ouvir; nulo: tudo, menos o Utilo.</param>
        public FonteSistema(string saida, int taxa) : base(null) { _saida = saida; _pedida = taxa; }

        protected override void AbrirCliente()
        {
            var marcas = AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback;
            if (_saida == null)
            {
                Cli = AudioClient.ActivateProcessLoopbackAsync((uint)Environment.ProcessId, ProcessLoopbackMode.ExcludeTargetProcessTree).GetAwaiter().GetResult();
                F = WaveFormat.CreateIeeeFloatWaveFormat(_pedida, 2);
            }
            else
            {
                using var en = new MMDeviceEnumerator();
                using var d = en.GetDevice(_saida);
                Cli = d.CreateAudioClient();
                F = Cli.MixFormat;
            }
            Cli.Initialize(AudioClientShareMode.Shared, marcas, 200000, 0, F, Guid.Empty);
            Cli.SetEventHandle(Evento.SafeWaitHandle.DangerousGetHandle());
        }
    }

    /// <summary>
    /// Som de um programa só (e dos processos filhos dele), pela captura por processo do Windows. O som original continua
    /// tocando onde estava: o Windows não deixa um programa comum desviá-lo.
    /// </summary>
    public sealed class FontePrograma : FonteCaptura
    {
        readonly uint _pid;
        readonly int _pedida;
        public FontePrograma(uint pid, int taxa) : base(null) { _pid = pid; _pedida = taxa; }

        protected override void AbrirCliente()
        {
            Cli = AudioClient.ActivateProcessLoopbackAsync(_pid, ProcessLoopbackMode.IncludeTargetProcessTree).GetAwaiter().GetResult();
            // este aparelho virtual não informa formato: ele converte para o que for pedido
            F = WaveFormat.CreateIeeeFloatWaveFormat(_pedida, 2);
            Cli.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback, 200000, 0, F, Guid.Empty);
            Cli.SetEventHandle(Evento.SafeWaitHandle.DangerousGetHandle());
        }
    }
}
