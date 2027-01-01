using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Toca uma gravação por cima do teclado, na taxa do aparelho. Uma linha comum lê o arquivo aos poucos; a do áudio só tira do anel. As
    /// teclas gravadas andam junto, para acender no teclado da tela.
    /// </summary>
    sealed class Reprodutor : IDisposable
    {
        readonly Anel<float> _anel = new(17);
        readonly float[] _junto = new float[2048];
        readonly byte[] _acesas = new byte[128];
        readonly AutoResetEvent _acorda = new(false);
        readonly Thread _leitura;
        readonly int _taxa;
        List<Tecla> _teclas = new();
        volatile bool _sair, _tocando = true, _acabouDeLer, _pronto; int _pulou;
        long _quadro, _pedido = -1; int _proxima;

        public Gravacao Gravacao { get; }
        public bool Tocando { get => _tocando; set { if (value && Acabou) Ir(0); _tocando = value; if (!value) Array.Clear(_acesas); } }
        public double Posicao => Volatile.Read(ref _pedido) is >= 0 and var p ? (double)p / _taxa : (double)Volatile.Read(ref _quadro) / _taxa;
        /// <summary>Chegou ao fim.</summary>
        public bool Acabou => _acabouDeLer && _anel.Tem == 0 && Volatile.Read(ref _pedido) < 0;
        /// <summary>As notas que soam agora (força, ou zero).</summary>
        public byte Acesa(int nota) => _acesas[nota];

        public Reprodutor(Gravacao g, int taxa)
        {
            Gravacao = g; _taxa = taxa;
            _leitura = new Thread(Ler) { IsBackground = true, Name = "Utilo Synth reprodução" };
            _leitura.Start();
        }

        public void Ir(double segundos) { Volatile.Write(ref _pedido, (long)(Math.Clamp(segundos, 0, Gravacao.Segundos) * _taxa)); _acorda.Set(); }

        public void Dispose() { _sair = true; _acorda.Set(); }

        void Ler()
        {
            try
            {
                if (Gravacao.TemMid) _teclas = MidiFile.Ler(Gravacao.Mid, _taxa);
                using var w = new WaveFileReader(Gravacao.Wav);
                ISampleProvider s = w.ToSampleProvider();
                bool outra = w.WaveFormat.SampleRate != _taxa;
                if (outra) s = new WdlResamplingSampleProvider(s, _taxa);
                var b = new float[4096];
                _pronto = true;
                while (!_sair)
                {
                    if (Volatile.Read(ref _pedido) is >= 0 and var p)
                    {
                        // a linha do áudio esvazia o anel antes de o som novo entrar
                        Volatile.Write(ref _pulou, 1); for (int i = 0; i < 50 && Volatile.Read(ref _pulou) == 1; i++) Thread.Sleep(2);
                        while (_anel.Ler(b) > 0) { }
                        w.Position = Math.Min(w.Length, (long)(p * (double)w.WaveFormat.SampleRate / _taxa) * w.WaveFormat.BlockAlign);
                        if (outra) s = new WdlResamplingSampleProvider(w.ToSampleProvider(), _taxa);
                        Array.Clear(_acesas); _proxima = Achar(p);
                        Volatile.Write(ref _quadro, p); _acabouDeLer = false;
                        Interlocked.CompareExchange(ref _pedido, -1, p); Volatile.Write(ref _pulou, 0);
                    }
                    if (_acabouDeLer || _anel.Cabe < b.Length) { _acorda.WaitOne(40); continue; }
                    int n = s.Read(b);
                    if (n <= 0) { _acabouDeLer = true; continue; }
                    _anel.Escrever(b.AsSpan(0, n));
                }
            }
            catch (Exception ex) when (ex is IOException or FormatException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { Falha.Registrar(ex); }
            _acabouDeLer = true;
        }

        int Achar(long quadro) { int i = 0; while (i < _teclas.Count && _teclas[i].Quadro < quadro) i++; return i; }

        /// <summary>Os próximos quadros, na linha do áudio. Falso: nada para somar.</summary>
        public bool Ler(float[] e, float[] d, int n)
        {
            if (Volatile.Read(ref _pulou) != 0) { Interlocked.CompareExchange(ref _pulou, 2, 1); return false; }
            if (!_tocando || !_pronto) return false;
            int k = _anel.Ler(_junto.AsSpan(0, n * 2)) / 2;
            if (k == 0) return false;
            for (int i = 0; i < k; i++) { e[i] = _junto[i * 2]; d[i] = _junto[i * 2 + 1]; }
            Array.Clear(e, k, n - k); Array.Clear(d, k, n - k);
            long q = _quadro + k; Volatile.Write(ref _quadro, q);
            var t = _teclas;
            for (; _proxima < t.Count && t[_proxima].Quadro <= q; _proxima++)
            {
                uint m = t[_proxima].Msg;
                if (Mensagem.Aperta(m)) _acesas[Mensagem.Um(m)] = (byte)Mensagem.Dois(m); else if (Mensagem.Solta(m)) _acesas[Mensagem.Um(m)] = 0;
            }
            return true;
        }
    }
}
