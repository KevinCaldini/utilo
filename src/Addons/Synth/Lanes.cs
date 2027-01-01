using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Trabalhos um depois do outro, fora da linha da interface. Sem nada para fazer não há linha nenhuma. O teclado e o som têm cada um a
    /// sua: um driver MIDI preso não segura o som, e vice-versa.
    /// </summary>
    sealed class Serie
    {
        readonly object _trava = new();
        Task _ultimo = Task.CompletedTask;

        public Task Por(Action a)
        {
            lock (_trava)
                return _ultimo = _ultimo.ContinueWith(_ => { try { a(); } catch (Exception ex) { Falha.Registrar(ex); } }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    /// <summary>
    /// As mensagens MIDI a caminho da linha do áudio. Quem escreve pode ser o driver do teclado ou o mouse no teclado da tela; quem lê é uma
    /// linha só, que nunca espera. Nada é criado depois de pronta.
    /// </summary>
    sealed class FilaMidi
    {
        const int Tamanho = 1024;       // potência de 2
        readonly uint[] _f = new uint[Tamanho];
        readonly long[] _quando = new long[Tamanho];
        readonly object _escrita = new();
        uint _w, _r;

        public void Por(uint msg)
        {
            lock (_escrita)
            {
                uint w = _w;
                if (w - Volatile.Read(ref _r) >= Tamanho) return;
                _f[w & Tamanho - 1] = msg; _quando[w & Tamanho - 1] = Stopwatch.GetTimestamp();
                Volatile.Write(ref _w, w + 1);
            }
        }

        public bool Tirar(out uint msg) => Tirar(out msg, out _);

        /// <param name="quando">O instante em que ela chegou, no relógio do <see cref="Stopwatch"/>.</param>
        public bool Tirar(out uint msg, out long quando)
        {
            uint r = _r;
            if (r == Volatile.Read(ref _w)) { msg = 0; quando = 0; return false; }
            msg = _f[r & Tamanho - 1]; quando = _quando[r & Tamanho - 1];
            Volatile.Write(ref _r, r + 1);
            return true;
        }

        /// <summary>Joga fora o que ficou de antes (chamado com a linha do áudio parada).</summary>
        public void Limpar() { while (Tirar(out _)) { } }
    }

    /// <summary>Números entre duas linhas, sem trava: uma escreve, a outra lê. Cheia, o que não cabe é contado e deixado de fora.</summary>
    sealed class Anel<T> where T : struct
    {
        readonly T[] _f;
        readonly int _mascara;
        long _w, _r;

        /// <param name="bits">O tamanho é 2 elevado a isto.</param>
        public Anel(int bits) { _f = new T[1 << bits]; _mascara = _f.Length - 1; }
        public int Tem => (int)(Volatile.Read(ref _w) - Volatile.Read(ref _r));
        public int Cabe => _f.Length - Tem;

        /// <summary>Tudo ou nada: um pedaço que não cabe inteiro não entra.</summary>
        public bool Escrever(ReadOnlySpan<T> d)
        {
            long w = _w;
            if (d.Length > _f.Length - (int)(w - Volatile.Read(ref _r))) return false;
            int onde = (int)w & _mascara, ate = Math.Min(d.Length, _f.Length - onde);
            d[..ate].CopyTo(_f.AsSpan(onde)); d[ate..].CopyTo(_f);
            Volatile.Write(ref _w, w + d.Length);
            return true;
        }

        public int Ler(Span<T> d)
        {
            long r = _r; int n = Math.Min(d.Length, (int)(Volatile.Read(ref _w) - r));
            int onde = (int)r & _mascara, ate = Math.Min(n, _f.Length - onde);
            _f.AsSpan(onde, ate).CopyTo(d); _f.AsSpan(0, n - ate).CopyTo(d[ate..]);
            Volatile.Write(ref _r, r + n);
            return n;
        }
    }

    /// <summary>Mensagens MIDI de três bytes, na ordem do Windows: o primeiro no byte de baixo.</summary>
    static class Mensagem
    {
        public const uint Silencio = 0x00007BB0;
        /// <summary>O pedal de sustentação (Control Change 64).</summary>
        public const int Sustentar = 64;
        public static uint Nota(int nota, int forca) => (uint)(0x90 | nota << 8 | forca << 16);
        public static uint Controle(int qual, int valor) => (uint)(0xB0 | qual << 8 | valor << 16);
        public static int Tipo(uint m) => (int)(m & 0xF0);
        public static int Um(uint m) => (int)(m >> 8 & 0x7F);
        public static int Dois(uint m) => (int)(m >> 16 & 0x7F);
        public static bool EhPedal(uint m) => Tipo(m) == 0xB0 && Um(m) == Sustentar;
        /// <summary>Nota apertada (força zero é nota solta).</summary>
        public static bool Aperta(uint m) => Tipo(m) == 0x90 && Dois(m) > 0;
        public static bool Solta(uint m) => Tipo(m) == 0x80 || Tipo(m) == 0x90 && Dois(m) == 0;
        /// <summary>Marca no soltar de uma nota que a pessoa encurtou no editor: ela acaba ali também com o pedal apertado. Só existe dentro do Utilo.</summary>
        public const uint DeVez = 1u << 24;
        /// <summary>Os três bytes sem o canal, e a marca.</summary>
        public const uint SemCanal = 0x01FFFFF0;
    }
}
