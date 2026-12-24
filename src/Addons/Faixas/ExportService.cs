using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// Grava a mixagem (pelo mesmo caminho do som que toca) ou as faixas separadas, em MP3 ou WAV. O arquivo só aparece com o nome final
    /// depois de inteiro.
    /// </summary>
    static class ExportService
    {
        public sealed class SemMp3 : Exception { public SemMp3(Exception e) : base("O Windows não tem o conversor de MP3 neste PC. Escolha WAV em Configurações.", e) { } }

        public static Task Mixagem(Plano p, string destino, Action<double> diz, CancellationToken fim) => Task.Run(() => Gravar(p, destino, diz, fim), fim);

        /// <summary>A faixa sozinha e inteira, no volume dela e pelo mesmo limitador: sem cortes, atrasos, tom nem velocidade.</summary>
        public static Task Faixa(Trilha t, string destino, Action<double> diz, CancellationToken fim) => Task.Run(() => Gravar(Pura(t), destino, diz, fim), fim);

        public static Task Todas(Musica m, string pasta, string formato, Action<double> diz, CancellationToken fim) => Task.Run(() =>
        {
            int n = m.Trilhas.Count;
            for (int i = 0; i < n; i++) { int k = i; Gravar(Pura(m.Trilhas[i]), Livre(Path.Combine(pasta, NomeDe(m, m.Trilhas[i]) + "." + formato)), p => diz((k + p) / n), fim); }
        }, fim);

        // com o volume no zero sai no original: ninguém baixa uma faixa para ouvir silêncio
        static Plano Pura(Trilha t) => new(new[] { new Parte(t.Som, 0, 0, t.Quadros, t.Volume > 0 ? (float)t.Volume : 1, false, false) }, t.Quadros, 0, 1, -1, -1);

        public static string NomeDe(Musica m, Trilha t) => m.Nome + " - " + Nomes.De(t.Qual).Replace("/", " e ");

        /// <summary>Não grava por cima de nada: "nome (2).mp3".</summary>
        public static string Livre(string caminho)
        {
            if (!File.Exists(caminho)) return caminho;
            string b = Path.Combine(Path.GetDirectoryName(caminho), Path.GetFileNameWithoutExtension(caminho)), e = Path.GetExtension(caminho);
            for (int i = 2; ; i++) if (!File.Exists($"{b} ({i}){e}")) return $"{b} ({i}){e}";
        }

        internal static void Gravar(Plano p, string destino, Action<double> diz, CancellationToken fim)
        {
            // exportar não repete o trecho A-B: sai a música do começo ao fim
            p = p with { A = -1, B = -1 };
            var fonte = new Fonte(p, diz, fim);
            var obra = Path.Combine(Path.GetDirectoryName(destino), ".utilo-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(destino));
            try
            {
                if (Path.GetExtension(destino).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
                    try { MediaFoundationEncoder.EncodeToMp3(fonte, obra, 320000); }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException && !fim.IsCancellationRequested) { throw new SemMp3(ex); }
                else
                    using (var w = new WaveFileWriter(obra, fonte.WaveFormat))
                    {
                        var b = new byte[1 << 16]; int n;
                        while ((n = fonte.Read(b)) > 0) w.Write(b, 0, n);
                    }
                fim.ThrowIfCancellationRequested();
                File.Move(obra, destino, true);
            }
            finally { if (File.Exists(obra)) Pastas.Apagar(obra); }
        }

        /// <summary>A mistura em 16 bits, com dither.</summary>
        sealed class Fonte : IWaveProvider
        {
            readonly Mistura _m; readonly long _total; long _feito; readonly Action<double> _diz; readonly CancellationToken _fim;
            readonly float[] _b = new float[4096 * 2]; uint _acaso = 0x2545F491;
            public Fonte(Plano p, Action<double> diz, CancellationToken fim) { _m = new Mistura(p, 0); _total = (long)Math.Round(p.Total / p.Velocidade); _diz = diz; _fim = fim; }
            public WaveFormat WaveFormat { get; } = new(Som.Taxa, 16, 2);

            public int Read(Span<byte> d)
            {
                _fim.ThrowIfCancellationRequested();
                int quer = (int)Math.Min(Math.Min(d.Length / 4, 4096), _total - _feito);
                if (quer <= 0) return 0;
                int n = _m.Gerar(_b, 0, quer);
                // o SoundTouch pode terminar alguns ms antes: completa com silêncio para o tamanho sair exato
                Array.Clear(_b, n * 2, (quer - n) * 2);
                var s = MemoryMarshal.Cast<byte, short>(d);
                for (int i = 0; i < quer * 2; i++)
                {
                    _acaso ^= _acaso << 13; _acaso ^= _acaso >> 17; _acaso ^= _acaso << 5;
                    float v = _b[i] * 32767f; if (v != 0) v += ((_acaso & 0xFFFF) - (float)(_acaso >> 16)) / 65536f;
                    s[i] = (short)Math.Clamp(MathF.Round(v), -32768, 32767);
                }
                _feito += quer;
                _diz?.Invoke((double)_feito / _total);
                return quer * 4;
            }
        }
    }

    static class Nomes
    {
        public static string De(Instrumento i) => i switch { Instrumento.Voz => "Voz", Instrumento.Instrumental => "Instrumental", Instrumento.Bateria => "Bateria", Instrumento.Baixo => "Baixo", Instrumento.Guitarra => "Guitarra/Violão", Instrumento.Piano => "Piano", _ => "Outros" };
    }
}
