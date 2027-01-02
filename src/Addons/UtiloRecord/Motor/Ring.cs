using System.Threading;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Fila circular de tamanho fixo entre duas linhas: uma só põe, a outra só tira. Sem trava: cada lado escreve um índice só. Cheia, recusa, e
    /// quem põe decide o que fazer; assim a captura nunca espera pela codificação.
    /// </summary>
    sealed class Anel<T>
    {
        readonly T[] _itens;
        readonly int _mascara;
        readonly AutoResetEvent _tem = new(false);
        long _poe, _tira;

        public Anel(int potenciaDeDois) { _itens = new T[potenciaDeDois]; _mascara = potenciaDeDois - 1; }

        public int Conta => (int)(Volatile.Read(ref _poe) - Volatile.Read(ref _tira));
        public int Cabe => _itens.Length;
        public WaitHandle Tem => _tem;

        public bool Por(T x)
        {
            long p = _poe;
            if (p - Volatile.Read(ref _tira) >= _itens.Length) return false;
            _itens[p & _mascara] = x;
            Volatile.Write(ref _poe, p + 1);
            _tem.Set();
            return true;
        }

        public bool Tirar(out T x)
        {
            long t = _tira;
            if (t >= Volatile.Read(ref _poe)) { x = default; return false; }
            x = _itens[t & _mascara]; _itens[t & _mascara] = default;
            Volatile.Write(ref _tira, t + 1);
            return true;
        }

        public void Acordar() => _tem.Set();
    }
}
