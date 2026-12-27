using System;
using System.Collections.Generic;
using System.Threading;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// A fila de um monitor: uma coisa de cada vez, numa linha só dele. O pedido novo com a mesma chave toma o lugar do que ainda espera, então arrastar
    /// a régua manda sempre o último valor, um a cada <see cref="Respiro"/> ms, e o final nunca se perde. A linha nasce no primeiro pedido e acaba
    /// sozinha uns segundos depois do último; o identificador do monitor, aberto por ela, é solto ali mesmo.
    /// </summary>
    sealed class Fila
    {
        /// <summary>O descanso que o DDC/CI pede entre uma escrita e a próxima.</summary>
        const int Respiro = 50;
        const int Parada = 8000;

        readonly object _trava = new();
        readonly LinkedList<(int Chave, Action<IDdc> Acao, bool Escrita)> _pedidos = new();
        readonly Func<IDdc> _abrir;
        readonly string _nome;
        Thread _linha;
        bool _fechada;

        public Fila(string nome, Func<IDdc> abrir) { _nome = nome; _abrir = abrir; }

        /// <param name="chave">Pedidos com a mesma chave: vale só o último. Negativa: nunca se junta a outro.</param>
        /// <param name="acao">Recebe a conversa com o monitor, ou null se ele não responde por DDC/CI.</param>
        public void Pedir(int chave, Action<IDdc> acao, bool escrita)
        {
            lock (_trava)
            {
                if (_fechada) return;
                var no = _pedidos.First;
                while (chave >= 0 && no != null && no.Value.Chave != chave) no = no.Next;
                if (chave >= 0 && no != null) { no.Value = (chave, acao, escrita); return; }
                // o que a pessoa pede agora passa na frente das leituras que ainda esperam
                if (escrita)
                {
                    no = _pedidos.First;
                    while (no != null && no.Value.Escrita) no = no.Next;
                    if (no != null) _pedidos.AddBefore(no, (chave, acao, true)); else _pedidos.AddLast((chave, acao, true));
                }
                else _pedidos.AddLast((chave, acao, false));
                if (_linha == null) { _linha = new Thread(Rodar) { IsBackground = true, Name = "Utilo.Brilho " + _nome }; _linha.Start(); }
                else Monitor.Pulse(_trava);
            }
        }

        /// <summary>A tela saiu ou a extensão parou: larga as leituras, termina o que a pessoa pediu e solta o monitor.</summary>
        public Thread Fechar()
        {
            lock (_trava)
            {
                _fechada = true;
                for (var no = _pedidos.First; no != null;) { var a = no.Next; if (!no.Value.Escrita) _pedidos.Remove(no); no = a; }
                Monitor.Pulse(_trava);
                return _linha;
            }
        }

        void Rodar()
        {
            IDdc ddc = null; bool aberto = false;
            try
            {
                while (true)
                {
                    (int Chave, Action<IDdc> Acao, bool Escrita) p;
                    lock (_trava)
                    {
                        while (_pedidos.Count == 0)
                            if (_fechada || !Monitor.Wait(_trava, Parada) && _pedidos.Count == 0) { _linha = null; return; }
                        p = _pedidos.First.Value; _pedidos.RemoveFirst();
                    }
                    try
                    {
                        if (!aberto) { aberto = true; ddc = _abrir(); }
                        p.Acao(ddc);
                    }
                    catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    if (p.Escrita) Thread.Sleep(Respiro);
                }
            }
            finally { try { ddc?.Dispose(); } catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
        }
    }
}
