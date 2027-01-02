using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// Há alguém falando? Só contas simples no processador, sem modelo nenhum: a cada 10 ms, o volume contra o ruído de fundo da própria sala e se o som tem o tom de uma
    /// voz (repete-se de 70 a 400 vezes por segundo). Teclado, clique e cadeira são altos mas não têm tom; ventilador tem tom mas não varia, e vira o próprio fundo.
    /// </summary>
    sealed class VoiceDetector
    {
        public const int Taxa = 8000, Bloco = Taxa / 100;       // 10 ms
        const int Janela = Bloco * 4, MenorVolta = Taxa / 400, MaiorVolta = Taxa / 70, Baldes = 10, PorBalde = 25;
        const double Acima = 9, Tom = 0.5, MaisAlto = -40, Mudo = -62;
        const int Comeca = 6, De = 12, Segura = 55;             // blocos: 60 ms de voz em 120 para começar, 550 ms sem voz para parar

        readonly float[] _j = new float[Janela]; readonly float[] _b = new float[Bloco]; int _n;
        readonly double[] _minimos = Enumerable.Repeat(0.0, Baldes).ToArray(); int _balde, _noBalde;
        uint _vozes; int _parado = Segura;
        double _soma; int _quantas; double _fase; int _taxa;

        public bool Falando { get; private set; }

        public VoiceDetector(int taxaDoMicrofone) { _taxa = taxaDoMicrofone; }

        /// <summary>Uma amostra do microfone, em qualquer taxa. Volta verdadeiro quando a resposta mudou.</summary>
        public bool Por(float x)
        {
            // desce para 8000 Hz pela média: sobra de sobra para o volume e o tom da voz
            _soma += x; _quantas++; _fase += Taxa;
            if (_fase < _taxa) return false;
            _fase -= _taxa; _b[_n++] = (float)(_soma / _quantas); _soma = 0; _quantas = 0;
            if (_n < Bloco) return false;
            _n = 0;
            Array.Copy(_j, Bloco, _j, 0, Janela - Bloco); Array.Copy(_b, 0, _j, Janela - Bloco, Bloco);
            return Pensar();
        }

        bool Pensar()
        {
            double media = 0; foreach (var v in _j) media += v; media /= Janela;
            double e = 0; foreach (var v in _j) e += (v - media) * (v - media);
            double db = 10 * Math.Log10(e / Janela + 1e-12);

            // o fundo é o momento mais quieto dos últimos 2,5 s: quem fala sempre dá uma folga entre as sílabas, e um barulho constante não
            _minimos[_balde] = Math.Min(_minimos[_balde], db);
            double fundo = Math.Min(MaisAlto, _minimos.Min());
            if (++_noBalde >= PorBalde) { _noBalde = 0; _balde = (_balde + 1) % Baldes; _minimos[_balde] = db; }

            bool alto = db > Math.Max(Mudo, fundo + Acima), voz = alto && Periodico(media);
            _vozes = (_vozes << 1 | (voz ? 1u : 0)) & ((1u << De) - 1);
            bool antes = Falando;
            if (!Falando) { if (System.Numerics.BitOperations.PopCount(_vozes) >= Comeca) { Falando = true; _parado = 0; } }
            else if (voz) _parado = 0;
            else if (++_parado >= Segura) Falando = false;
            return Falando != antes;
        }

        /// <summary>O som se parece com ele mesmo um instante depois?</summary>
        bool Periodico(double media)
        {
            const int n = Janela - MaiorVolta;
            for (int volta = MenorVolta; volta <= MaiorVolta; volta++)
            {
                double xy = 0, xx = 0, yy = 0;
                for (int i = 0; i < n; i++) { double a = _j[i] - media, b = _j[i + volta] - media; xy += a * b; xx += a * a; yy += b * b; }
                if (xy > Tom * Math.Sqrt(xx * yy) + 1e-12) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// O modo inteligente: ouve o microfone só enquanto o teleprompter está andando. Ligar abre o aparelho numa linha própria; desligar o solta na hora. Nada é gravado nem sai
    /// do PC. Sempre no modo compartilhado e com o bloco comum de 10 ms, para não mexer no ritmo do microfone dos outros programas.
    /// </summary>
    sealed class VoiceActivityService : IDisposable
    {
        const long Folga = 800000;      // 80 ms, em unidades de 100 ns
        readonly ManualResetEvent _parar = new(false);
        readonly Action<VoiceActivityService> _mudou;
        volatile bool _falando; volatile string _erro; volatile bool _pronto;

        public bool Falando => _falando;
        /// <summary>O microfone abriu e está mandando som.</summary>
        public bool Ouvindo => _pronto;
        /// <summary>Por que não deu, em português. Nulo: tudo certo.</summary>
        public string Erro => _erro;

        /// <param name="aparelho">Nulo: o microfone padrão do Windows.</param>
        /// <param name="mudou">Chamado de outra linha quando a resposta muda ou o microfone falha.</param>
        public VoiceActivityService(string aparelho, Action<VoiceActivityService> mudou)
        {
            _mudou = mudou;
            new Thread(() => Ouvir(aparelho)) { IsBackground = true, Name = "Teletexto: microfone" }.Start();
        }

        /// <summary>Solta o microfone. Não espera: a linha dele acorda já e fecha o aparelho.</summary>
        public void Dispose() { _falando = false; _parar.Set(); }

        void Ouvir(string aparelho)
        {
            using var evento = new AutoResetEvent(false);
            try
            {
                using var en = new MMDeviceEnumerator();
                using var d = aparelho == null ? en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console) : en.GetDevice(aparelho);
                using var cli = d.CreateAudioClient();
                var f = cli.MixFormat;
                cli.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, Folga, 0, f, Guid.Empty);
                cli.SetEventHandle(evento.SafeWaitHandle.DangerousGetHandle());
                using var cap = cli.AudioCaptureClient;
                if (_parar.WaitOne(0)) return;
                cli.Start();
                try { Laco(cap, f, evento); }
                finally { try { cli.Stop(); } catch (COMException) { /* o aparelho já saiu */ } }
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException)
            {
                Falha.Registrar(ex);
                _erro = (uint)ex.HResult switch
                {
                    0x80070005 => "O Windows não deixou usar o microfone (Privacidade e segurança, Microfone).",
                    0x80070490 => aparelho == null ? "Nenhum microfone encontrado." : "O microfone escolhido não está conectado.",
                    0x88890004 => "O microfone foi desconectado.",
                    _ => "Não foi possível abrir o microfone.",
                };
            }
            finally
            {
                _falando = false; _pronto = false;
                if (_erro != null && !_parar.WaitOne(0)) _mudou(this);
            }
        }

        unsafe void Laco(AudioCaptureClient cap, WaveFormat f, AutoResetEvent evento)
        {
            var det = new VoiceDetector(f.SampleRate);
            bool real = f.Encoding == WaveFormatEncoding.IeeeFloat || f is WaveFormatExtensible x && x.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            int bytes = f.BitsPerSample / 8, passo = f.BlockAlign;
            if (!(real && bytes == 4) && bytes is not (2 or 3 or 4)) throw new NotSupportedException("formato de microfone de " + f.BitsPerSample + " bits");
            var esperas = new WaitHandle[] { _parar, evento };
            while (WaitHandle.WaitAny(esperas, 1000) != 0)
            {
                while (cap.GetNextPacketSize() > 0)
                {
                    var p = (byte*)cap.GetBuffer(out int quadros, out var marca);
                    if (quadros == 0) break;
                    bool mudo = (marca & AudioClientBufferFlags.Silent) != 0, outra = false;
                    for (int i = 0; i < quadros; i++, p += passo)
                    {
                        // só o primeiro canal: numa voz, o segundo é o mesmo som
                        float a = mudo ? 0 : real ? *(float*)p : bytes == 2 ? *(short*)p / 32768f : bytes == 3 ? ((p[0] << 8 | p[1] << 16 | p[2] << 24) >> 8) / 8388608f : *(int*)p / 2147483648f;
                        outra |= det.Por(a);
                    }
                    cap.ReleaseBuffer(quadros);
                    bool novo = !_pronto; _pronto = true;
                    if ((outra || novo) && !_parar.WaitOne(0)) { _falando = det.Falando; _mudou(this); }
                }
            }
        }

        /// <summary>Os microfones ligados agora. Fora da linha da interface: o Windows demora a responder com um aparelho Bluetooth.</summary>
        public static Task<(string Id, string Nome)[]> Microfones() => Task.Run(() =>
        {
            var r = new List<(string, string)>();
            try
            {
                using var en = new MMDeviceEnumerator();
                foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)) using (d) r.Add((d.ID, d.FriendlyName));
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { Falha.Registrar(ex); }
            return r.ToArray();
        });
    }
}
