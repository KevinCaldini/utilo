using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Utilo.Addons.Sound
{
    public sealed record AjusteSaida(float Ganho, bool Mono, bool Eq, double Graves, double Medios, double Agudos, ModoSaida Modo, float Teto)
    {
        public static readonly AjusteSaida Neutro = new(1, false, false, 0, 0, 0, ModoSaida.Normal, Limitador.TetoPadrao);
    }

    /// <summary>Quem recebe som: soma as ligações, aplica o ajuste final e o limitador.</summary>
    public abstract class Destino : LinhaDeAudio
    {
        protected const int MaxQuadros = 4096;
        readonly float[] _um = new float[MaxQuadros * 2], _soma = new float[MaxQuadros * 2];
        volatile AjusteSaida _ajuste = AjusteSaida.Neutro;
        volatile Elo[] _elos = Array.Empty<Elo>();
        Eq3 _eq; Limitador _lim; GanhoSuave _ganho;
        int _canais;

        public Medidor Medidor { get; init; }
        public AjusteSaida Ajuste { get => _ajuste; set => _ajuste = value; }
        public Elo[] Elos { get => _elos; set => _elos = value; }

        protected void Preparar(int taxa, int canais)
        {
            _canais = canais;
            _eq = new Eq3(canais, taxa); _lim = new Limitador(canais, taxa);
            Pronta(taxa);
        }

        /// <summary>Monta o próximo bloco em "saida" (intercalado nos canais do aparelho), até <see cref="MaxQuadros"/>.</summary>
        protected void Misturar(float[] saida, int quadros)
        {
            var a = _ajuste;
            int nc = _canais;
            bool composto = a.Modo == ModoSaida.Composite;
            if (composto) Array.Clear(saida, 0, quadros * nc); else Array.Clear(_soma, 0, quadros * 2);
            foreach (var e in _elos)
            {
                if (!e.Ler(_um, quadros)) continue;
                if (composto)
                {
                    // cada fonte sozinha no seu canal, na ordem da lista do Monitorar
                    int c = e.Ordem % nc;
                    for (int i = 0; i < quadros; i++) saida[i * nc + c] += (_um[i * 2] + _um[i * 2 + 1]) * 0.5f;
                }
                else for (int i = 0, n = quadros * 2; i < n; i++) _soma[i] += _um[i];
            }
            if (!composto) Espalhar(_soma, saida, quadros, nc, a.Modo);
            if (a.Mono) Juntar(saida, quadros, nc);
            _eq.Processar(saida, quadros, a.Eq ? a.Graves : 0, a.Eq ? a.Medios : 0, a.Eq ? a.Agudos : 0);
            _ganho.Aplicar(saida, quadros, nc, a.Ganho, Taxa);
            float red = _lim.Processar(saida, quadros, a.Teto);
            if (Medidor != null) { Medidor.Limite(red); Niveis.Medir(saida, quadros, nc, Medidor); }
        }

        /// <summary>Leva o estéreo aos canais do aparelho conforme o modo.</summary>
        internal static void Espalhar(float[] s, float[] d, int quadros, int nc, ModoSaida modo)
        {
            for (int q = 0; q < quadros; q++)
            {
                float e = s[q * 2], r = s[q * 2 + 1];
                int k = q * nc;
                if (nc == 1) { d[k] = (e + r) * 0.5f; continue; }
                switch (modo)
                {
                    case ModoSaida.MixDown: e = r = (e + r) * 0.7071f; break;
                    case ModoSaida.InverterLR: (e, r) = (r, e); break;
                }
                d[k] = e; d[k + 1] = r;
                for (int c = 2; c < nc; c++)
                    d[k + c] = modo switch
                    {
                        ModoSaida.StereoRepeat => c % 2 == 0 ? e : r,
                        // 5.1/7.1 (frente, centro, grave, trás, lados): centro e grave com a soma; os de trás mais baixos
                        ModoSaida.UpMix => nc >= 6 && c == 2 ? (e + r) * 0.5f : nc >= 6 && c == 3 ? (e + r) * 0.35f : (c % 2 == 0 ? e : r) * 0.7071f,
                        _ => 0f,
                    };
            }
        }

        /// <summary>Mono: todos os canais que têm som passam a tocar a mesma média.</summary>
        static void Juntar(float[] b, int quadros, int nc)
        {
            if (nc < 2) return;
            for (int k = 0, n = quadros * nc; k < n; k += nc)
                for (int c = 0; c + 1 < nc; c += 2) b[k + c] = b[k + c + 1] = (b[k + c] + b[k + c + 1]) * 0.5f;
        }
    }

    /// <summary>Um aparelho de saída (fone, caixa ou a entrada do VB-CABLE), no modo compartilhado do Windows.</summary>
    public sealed class DestinoAparelho : Destino
    {
        readonly string _id;
        readonly AutoResetEvent _ev = new(false);
        AudioClient _c; AudioRenderClient _r; WaveFormat _f; Formato.Tipo _tipo;
        int _cheio, _tam;
        float[] _bloco;

        readonly bool _bluetooth;
        public DestinoAparelho(string idAparelho, bool bluetooth = false) { _id = idAparelho; _bluetooth = bluetooth; }
        public string IdAparelho => _id;
        protected override string Quem => Chave;

        /// <summary>É a ponta por onde a voz chega ao microfone virtual, e não um fone ou caixa.</summary>
        public bool Ponte { get; init; }
        SimpleAudioVolume _sessao;

        /// <summary>
        /// O Windows abaixa ou cala "os outros sons" quando uma chamada começa. Com o microfone virtual como padrão de comunicação,
        /// o Discord abrindo o microfone contava como chamada, e o som calado era a própria voz, tocada aqui no cabo. O Utilo pede
        /// para ficar fora disso, em todas as saídas dele. No cabo, o volume do Utilo no misturador do Windows também não vale: é
        /// sempre inteiro.
        /// </summary>
        void PrepararSessao(MMDevice d)
        {
            static bool Recusa(Exception ex) => ex is System.Runtime.InteropServices.COMException or InvalidCastException or NotSupportedException or NotImplementedException;
            try { d.AudioSessionManager.AudioSessionControl.SetDuckingPreference(true); } catch (Exception ex) when (Recusa(ex)) { Falha.Registrar(ex); }
            if (!Ponte) return;
            try { _sessao = _c.SimpleAudioVolume; SoltarSessao(); } catch (Exception ex) when (Recusa(ex)) { Falha.Registrar(ex); }
        }

        /// <summary>Tira o mudo e devolve o volume inteiro do Utilo no cabo.</summary>
        internal void SoltarSessao()
        {
            if (_sessao is not { } s) return;
            try
            {
                if (!s.Mute && s.Volume > 0.99f) return;
                Shell.Log("cabos: o Utilo estava " + Sessao() + " no misturador do Windows para o microfone virtual; voltou para 100%");
                s.Mute = false; s.Volume = 1;
            }
            catch (System.Runtime.InteropServices.COMException ex) { Falha.Registrar(ex); }
        }

        internal string Sessao()
        {
            try { return _sessao is { } s ? $"{(s.Mute ? "mudo" : "sem mudo")}, {s.Volume * 100:0}%" : "não lida"; }
            catch (System.Runtime.InteropServices.COMException ex) { return $"0x{ex.HResult:X8}"; }
        }

        protected override void Abrir()
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDevice(_id);
            _c = Cliente.Abrir(d, _ev, out _f, out int periodo, _bluetooth);
            PrepararSessao(d);
            _tipo = Formato.De(_f);
            _tam = _c.BufferSize;
            _cheio = Math.Min(_tam, Math.Max(periodo * (_bluetooth ? 4 : 2), _f.SampleRate / 100));
            _bloco = new float[MaxQuadros * _f.Channels];
            _r = _c.AudioRenderClient;
            // começa com o buffer em silêncio, para a primeira volta já ter folga
            _r.GetBuffer(_cheio);
            _r.ReleaseBuffer(_cheio, AudioClientBufferFlags.Silent);
            _c.Start();
            Preparar(_f.SampleRate, _f.Channels);
        }

        protected override unsafe void Laco()
        {
            var esperas = new WaitHandle[] { Parar, _ev };
            while (true)
            {
                if (WaitHandle.WaitAny(esperas, 1000) == 0) return;
                int n = Math.Min(MaxQuadros, _cheio - _c.CurrentPadding);
                if (n <= 0) continue;
                Misturar(_bloco, n);
                Formato.ParaAparelho(_bloco, n * _f.Channels, (byte*)_r.GetBuffer(n), _tipo);
                _r.ReleaseBuffer(n, AudioClientBufferFlags.None);
            }
        }

        protected override void Fechar()
        {
            try { _c?.Stop(); } catch (System.Runtime.InteropServices.COMException) { /* o aparelho já saiu */ }
            _sessao?.Dispose();
            _r?.Dispose();
            _c?.Dispose();
            _ev.Dispose();
        }
    }

    /// <summary>
    /// O Gravador: mistura no ritmo do relógio e deixa numa fila; outra linha, comum, grava no disco. A fila aguenta ~5 s de
    /// disco parado.
    /// </summary>
    public sealed class DestinoGravacao : Destino
    {
        public const int TaxaGravacao = 48000;
        // o formato WAV comum guarda no máximo 4 GB: para com folga (~5 h 30) e o arquivo fica inteiro
        const long Maximo = 3_800_000_000;
        readonly string _arquivo;
        readonly Fila _fila = new(19);
        readonly float[] _bloco = new float[MaxQuadros * 2];
        Native.Relogio _relogio;
        Thread _disco;
        WaveFileWriter _w;
        volatile bool _pausado, _fim, _cheio;
        volatile string _erro;
        long _quadros;

        public DestinoGravacao(string arquivo) { _arquivo = arquivo; }
        public string Arquivo => _arquivo;
        public bool Pausado { get => _pausado; set => _pausado = value; }
        public double Segundos => (double)Interlocked.Read(ref _quadros) / TaxaGravacao;
        public string Erro => _erro;
        public bool Lotou => _cheio;

        protected override void Abrir()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_arquivo));
            _w = new WaveFileWriter(_arquivo, new WaveFormat(TaxaGravacao, 16, 2));
            _relogio = new Native.Relogio(10);
            _disco = new Thread(Gravar) { IsBackground = true, Name = "Utilo Sound gravação em disco" };
            _disco.Start();
            Preparar(TaxaGravacao, 2);
        }

        protected override void Laco()
        {
            var esperas = new WaitHandle[] { Parar, _relogio };
            long inicio = Stopwatch.GetTimestamp(), feitos = 0;
            while (_erro == null && !_cheio)
            {
                if (WaitHandle.WaitAny(esperas, 200) == 0) return;
                long devidos = (long)((Stopwatch.GetTimestamp() - inicio) * (double)TaxaGravacao / Stopwatch.Frequency) - feitos;
                if (devidos > TaxaGravacao) { feitos += devidos - 480; devidos = 480; }   // o computador dormiu
                while (devidos > 0)
                {
                    int k = (int)Math.Min(devidos, 960);
                    Misturar(_bloco, k);
                    feitos += k; devidos -= k;
                    if (_pausado) continue;
                    _fila.Escrever(_bloco.AsSpan(0, k * 2));
                    Interlocked.Add(ref _quadros, k);
                }
            }
        }

        void Gravar()
        {
            var b = new float[8192];
            var bytes = new byte[b.Length * 2];
            long marca = Environment.TickCount64;
            try
            {
                while (true)
                {
                    int n = _fila.Ler(b);
                    if (n == 0)
                    {
                        if (_fim) return;
                        Thread.Sleep(20);
                        // atualiza o cabeçalho de tempos em tempos: se o computador desligar, a gravação continua abrindo
                        if (Environment.TickCount64 - marca > 5000) { marca = Environment.TickCount64; _w.Flush(); }
                        continue;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        short v = (short)Math.Clamp(MathF.Round(b[i] * 32767f), -32768, 32767);
                        bytes[i * 2] = (byte)v; bytes[i * 2 + 1] = (byte)(v >> 8);
                    }
                    _w.Write(bytes, 0, n * 2);
                    if (_w.Length > Maximo) { _cheio = true; return; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _erro = ex.Message; Falha.Registrar(ex); }
        }

        protected override void Fechar()
        {
            _fim = true;
            _disco?.Join(6000);
            try { _w?.Dispose(); }
            catch (IOException ex) { _erro ??= ex.Message; Falha.Registrar(ex); }
            _relogio?.Dispose();
        }
    }
}
