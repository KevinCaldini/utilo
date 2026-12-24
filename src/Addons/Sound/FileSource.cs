using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Toca um arquivo de áudio local. Uma linha comum lê o disco e decodifica com folga de ~1,4 s; a linha de áudio só tira
    /// da fila no ritmo do relógio, sem nunca esperar pelo disco.
    /// </summary>
    public sealed class FonteArquivo : Fonte
    {
        /// <summary>Só áudio: recipientes de vídeo (.mkv, .mp4...) não entram.</summary>
        public static readonly string[] Extensoes = { ".mp3", ".wav", ".flac", ".ogg", ".m4a" };
        public static bool Aceita(string arquivo) => arquivo != null && Extensoes.Contains(Path.GetExtension(arquivo), StringComparer.OrdinalIgnoreCase);

        // os arquivos que alguma linha está lendo agora: a cópia de um botão só pode ser apagada depois que todas soltarem
        static readonly Dictionary<string, int> _abertos = new(StringComparer.OrdinalIgnoreCase);
        public static bool Aberto(string arquivo) { lock (_abertos) return _abertos.ContainsKey(arquivo); }
        static void Lendo(string arquivo, int d) { lock (_abertos) if ((_abertos[arquivo] = _abertos.GetValueOrDefault(arquivo) + d) == 0) _abertos.Remove(arquivo); }

        readonly string _arquivo;
        readonly int _pedida;
        readonly double _inicio;
        readonly Fila _fila = new(17);        // 65536 quadros estéreo
        readonly ManualResetEventSlim _cheia = new(false);
        volatile bool _repetir, _acabou, _esvaziar;
        double _novoPonto;                    // escrito antes de _esvaziar ligar, lido depois
        volatile Exception _erro;
        Leitor _leitor;
        Thread _decodifica;
        Native.Relogio _relogio;

        public FonteArquivo(string arquivo, int taxa, bool repetir, double inicio)
        {
            _arquivo = arquivo; _pedida = taxa; _repetir = repetir; _inicio = inicio;
            Lendo(arquivo, 1);
        }

        /// <summary>A vez do cartão em que esta fonte nasceu: um fim que chega atrasado não para o som seguinte.</summary>
        public int Vez { get; init; }
        public bool Repetir { get => _repetir; set => _repetir = value; }

        protected override void Abrir()
        {
            if (!File.Exists(_arquivo)) { Motivo = Situacao.SemFonte; throw new FileNotFoundException("arquivo de áudio não encontrado"); }
            _leitor = new Leitor(_arquivo, _pedida, () => _repetir);
            float pulo = Medidor.PegarPulo();
            double inicio = pulo >= 0 ? pulo : _inicio;
            if (inicio > 0 && inicio < _leitor.Duracao - 0.5) _leitor.Ir(inicio);
            Medidor.Duracao = (float)_leitor.Duracao;
            _relogio = new Native.Relogio(5);
            _decodifica = new Thread(Decodificar) { IsBackground = true, Name = "Utilo Sound arquivo", Priority = ThreadPriority.AboveNormal };
            _decodifica.SetApartmentState(ApartmentState.MTA);
            _decodifica.Start();
            // começa com a fila já servida
            for (int i = 0; i < 100 && _fila.Tem < _pedida / 2 && !_acabou; i++) if (Parar.WaitOne(10)) return;
            Preparar(_pedida);
        }

        void Decodificar()
        {
            try
            {
                var b = new float[8192];
                while (!Parar.WaitOne(0))
                {
                    if (Medidor.PegarPulo() is >= 0 and var pulo && !Ir(pulo)) return;
                    if (_fila.Livre < b.Length) { _cheia.Wait(20); _cheia.Reset(); continue; }
                    int n = _leitor.Ler(b);
                    if (n > 0) { _fila.Escrever(b.AsSpan(0, n)); continue; }
                    // fim do arquivo, mas ainda há som na fila: a pessoa pode voltar a um ponto enquanto ele toca
                    _acabou = true;
                    while (!Medidor.TemPulo) if (Parar.WaitOne(15)) return;
                }
            }
            catch (Exception ex) { _erro = ex; Falha.Registrar(ex); }
            finally { _acabou = true; }
        }

        /// <summary>
        /// Vai a outro ponto do arquivo sem parar de tocar: pede para a linha de áudio jogar fora o que estava na fila e só
        /// então lê do ponto novo. Falso: mandaram parar no meio.
        /// </summary>
        bool Ir(double segundos)
        {
            _novoPonto = Math.Clamp(segundos, 0, Math.Max(0, _leitor.Duracao - 0.5));
            _acabou = false;
            _esvaziar = true;
            while (_esvaziar) if (Parar.WaitOne(2)) return false;
            _leitor.Ir(_novoPonto);
            return true;
        }

        protected override void Laco()
        {
            var esperas = new WaitHandle[] { Parar, _relogio };
            long inicio = Stopwatch.GetTimestamp(), feitos = 0, tocados = (long)(_leitor.Posicao0 * _pedida);
            while (true)
            {
                if (WaitHandle.WaitAny(esperas, 200) == 0) return;
                if (_esvaziar)
                {
                    _fila.Esvaziar();
                    tocados = (long)(_novoPonto * _pedida);
                    _esvaziar = false;
                }
                long devidos = (long)((Stopwatch.GetTimestamp() - inicio) * (double)_pedida / Stopwatch.Frequency) - feitos;
                // o computador dormiu ou travou: segue daqui em vez de despejar tudo de uma vez
                if (devidos > _pedida / 4) { feitos += devidos - _pedida / 100; devidos = _pedida / 100; }
                while (devidos > 0)
                {
                    int k = (int)Math.Min(devidos, 1024), n = _fila.Ler(Bloco.AsSpan(0, k * 2)) / 2;
                    if (n < k)
                    {
                        if (_acabou && _fila.Tem == 0 && n == 0)
                        {
                            Motivo = _erro != null ? Situacao.Erro : Situacao.Parado;
                            if (_erro == null) Medidor.Posicao = 0;
                            return;
                        }
                        Array.Clear(Bloco, n * 2, (k - n) * 2);
                    }
                    Entregar(k);
                    feitos += k; devidos -= k; tocados += n;
                }
                double pos = (double)tocados / _pedida, dur = _leitor.Duracao;
                Medidor.Posicao = (float)(dur > 0 ? pos % dur : pos);
                if (!_cheia.IsSet) _cheia.Set();
            }
        }

        protected override void Fechar()
        {
            Parar.Set();
            _decodifica?.Join(1500);
            try { _leitor?.Dispose(); } finally { Lendo(_arquivo, -1); }
            _relogio?.Dispose();
        }

        /// <summary>Lê o arquivo em estéreo na taxa pedida; repetindo, emenda o começo no fim sem intervalo.</summary>
        sealed class Leitor : IDisposable
        {
            readonly IDisposable _dono;
            readonly ISampleProvider _saida;
            readonly Action<double> _ir;
            public double Duracao { get; }
            public double Posicao0 { get; private set; }

            public Leitor(string arquivo, int taxa, Func<bool> repetir)
            {
                ISampleProvider bruto;
                if (Path.GetExtension(arquivo).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
                {
                    var v = new NVorbis.VorbisReader(arquivo);
                    _dono = v;
                    Duracao = v.TotalTime.TotalSeconds;
                    _ir = s => v.TimePosition = TimeSpan.FromSeconds(s);
                    bruto = new Vorbis(v);
                }
                else
                {
                    var m = new MediaFoundationReader(arquivo, new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = true, SingleReaderObject = true, RepositionInRead = false });
                    _dono = m;
                    Duracao = m.TotalTime.TotalSeconds;
                    _ir = s => { if (s <= 0) m.Position = 0; else m.CurrentTime = TimeSpan.FromSeconds(s); };
                    bruto = m.ToSampleProvider();
                }
                // o recomeço fica antes da conversão de taxa: o filtro atravessa a emenda sem estalo
                ISampleProvider p = new Estereo(new Repete(bruto, repetir, () => _ir(0)));
                _saida = p.WaveFormat.SampleRate == taxa ? p : new WdlResamplingSampleProvider(p, taxa);
            }

            public void Ir(double s) { _ir(s); Posicao0 = s; }
            public int Ler(float[] b) => _saida.Read(b);
            public void Dispose() => _dono.Dispose();
        }

        sealed class Vorbis : ISampleProvider
        {
            readonly NVorbis.VorbisReader _v;
            public Vorbis(NVorbis.VorbisReader v) { _v = v; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(v.SampleRate, v.Channels); }
            public WaveFormat WaveFormat { get; }
            public int Read(Span<float> b) => _v.ReadSamples(b);
        }

        sealed class Repete : ISampleProvider
        {
            readonly ISampleProvider _s; readonly Func<bool> _repetir; readonly Action _volta;
            public Repete(ISampleProvider s, Func<bool> repetir, Action volta) { _s = s; _repetir = repetir; _volta = volta; }
            public WaveFormat WaveFormat => _s.WaveFormat;
            public int Read(Span<float> b)
            {
                int feito = 0;
                bool voltou = false;
                while (feito < b.Length)
                {
                    int n = _s.Read(b[feito..]);
                    if (n > 0) { feito += n; voltou = false; continue; }
                    // fim: dois fins seguidos quer dizer arquivo vazio
                    if (voltou || !_repetir()) break;
                    _volta(); voltou = true;
                }
                return feito;
            }
        }

        sealed class Estereo : ISampleProvider
        {
            readonly ISampleProvider _s; readonly int _c; float[] _t = Array.Empty<float>();
            public Estereo(ISampleProvider s) { _s = s; _c = s.WaveFormat.Channels; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(s.WaveFormat.SampleRate, 2); }
            public WaveFormat WaveFormat { get; }
            public int Read(Span<float> b)
            {
                if (_c == 2) return _s.Read(b);
                int q = b.Length / 2;
                if (_t.Length < q * _c) _t = new float[q * _c];
                int n = _s.Read(_t.AsSpan(0, q * _c)) / _c;
                for (int i = 0; i < n; i++)
                {
                    float e = _t[i * _c], d = _c > 1 ? _t[i * _c + 1] : e;
                    if (_c >= 6)
                    {
                        // 5.1: centro (as vozes) e traseiros também entram, senão somem
                        float c = _t[i * _c + 2] * 0.7071f;
                        e = (e + c + _t[i * _c + 4] * 0.7071f) * 0.6f; d = (d + c + _t[i * _c + 5] * 0.7071f) * 0.6f;
                    }
                    b[i * 2] = e; b[i * 2 + 1] = d;
                }
                return n * 2;
            }
        }
    }
}
