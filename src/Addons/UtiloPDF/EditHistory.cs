using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// O desfazer. Cada passo sabe o que mudou em pedaços (este objeto, a posição dele na pilha, esta página, a ordem das páginas, o nome), e por
    /// isso dá para desfazer só o que é de um objeto ou só o que é de uma página, deixando no lugar o que veio depois nos outros.
    /// </summary>
    sealed class EditHistory
    {
        enum Parte { Nome, Ordem, Folha, Item, Lugar }
        readonly record struct Pedaco(Parte P, string Folha = null, string Item = null);

        sealed class Passo { public Estado Antes, Depois; public string Dono; public List<Pedaco> Mudou; public readonly HashSet<Pedaco> Fora = new(); }

        readonly List<Passo> _passos = new(); readonly Stack<(Passo P, List<Pedaco> O, Estado Antes)> _refazer = new();
        string _chave; long _quando;

        public void Limpar() { _passos.Clear(); _refazer.Clear(); _chave = null; }
        public bool PodeRefazer => _refazer.Count > 0;

        /// <param name="chave">Mudanças seguidas com a mesma chave (arrastar uma barra) contam como uma só.</param>
        /// <param name="dono">O objeto ou a página que a pessoa mexeu, quando a mudança empurra os vizinhos.</param>
        /// <param name="escopo">O objeto ou a página escolhidos agora.</param>
        /// <returns>Falso: a mudança não tem nada a ver com o que está escolhido.</returns>
        public bool Anotar(Estado antes, Estado depois, string chave, string dono, int max, (string Folha, string Item) escopo)
        {
            long agora = Environment.TickCount64; _refazer.Clear(); _passos.RemoveAll(p => p.Mudou.All(p.Fora.Contains));
            var u = _passos.Count > 0 ? _passos[^1] : null;
            if (chave != null && chave == _chave && agora - _quando <= 1200 && u != null && u.Fora.Count == 0 && ReferenceEquals(u.Depois, antes)) { u.Depois = depois; u.Mudou = Diferenca(u.Antes, depois, u.Dono); }
            else { _passos.Add(u = new Passo { Antes = antes, Depois = depois, Dono = dono, Mudou = Diferenca(antes, depois, dono) }); if (_passos.Count > max) _passos.RemoveRange(0, _passos.Count - max); }
            _chave = chave; _quando = agora;
            return escopo == default || Do(u, escopo).Count > 0;
        }

        /// <summary>O que falta desfazer de um passo, dentro do que está escolhido (nada escolhido: tudo).</summary>
        static List<Pedaco> Do(Passo p, (string Folha, string Item) e) => p.Mudou.Where(x => !p.Fora.Contains(x) && (e.Item != null ? x.Item == e.Item : e.Folha == null || x.Folha == e.Folha || x.P == Parte.Ordem && p.Dono == e.Folha)).ToList();

        public bool Pode((string Folha, string Item) escopo) => _passos.Any(p => Do(p, escopo).Count > 0);

        /// <summary>Desfaz o último passo do que está escolhido. Nulo: não há.</summary>
        public Estado Desfazer(Estado atual, (string Folha, string Item) escopo)
        {
            for (int n = _passos.Count - 1; n >= 0; n--)
            {
                var p = _passos[n]; var o = Do(p, escopo); if (o.Count == 0) continue;
                var novo = atual;
                if (o.Count == p.Mudou.Count && ReferenceEquals(atual, p.Depois)) novo = p.Antes;
                // a ordem das páginas primeiro: uma que volta traz junto o que tinha
                else foreach (var x in o.OrderBy(x => x.P)) novo = Repor(novo, x, p, _passos.Skip(n + 1).Any(q => q.Mudou.Any(y => y.P == Parte.Ordem && !q.Fora.Contains(y))));
                foreach (var x in o) p.Fora.Add(x);
                _refazer.Push((p, o, atual)); _chave = null; return novo;
            }
            return null;
        }

        public Estado Refazer() { if (_refazer.Count == 0) return null; var (p, o, antes) = _refazer.Pop(); p.Fora.ExceptWith(o); _chave = null; return antes; }

        public static bool Iguais(Estado a, Estado b) => ReferenceEquals(a, b) || a != null && b != null && Diferenca(a, b, null).Count == 0;

        // ---------------- o que mudou ----------------

        static List<Pedaco> Diferenca(Estado a, Estado b, string dono)
        {
            var r = new List<Pedaco>();
            if (a.Nome != b.Nome) r.Add(new(Parte.Nome));
            if (!a.Folhas.Select(f => f.Id).SequenceEqual(b.Folhas.Select(f => f.Id))) r.Add(new(Parte.Ordem));
            foreach (var g in b.Folhas)
            {
                if (a.De(g.Id) is not { } f || ReferenceEquals(f, g)) continue;
                if (f.Nome != g.Nome || f.Fundo != g.Fundo || f.A4 != g.A4) r.Add(new(Parte.Folha, g.Id));
                f = f.EmA4(g.A4);       // trocar o papel leva os objetos junto: isso é da página, não deles
                foreach (var i in g.Itens) if (f.Itens.FirstOrDefault(x => x.Id == i.Id) is not { } velho || velho != i) r.Add(new(Parte.Item, g.Id, i.Id));
                foreach (var i in f.Itens) if (g.Itens.All(x => x.Id != i.Id)) r.Add(new(Parte.Item, g.Id, i.Id));
                foreach (var id in Andaram(f, g, dono)) r.Add(new(Parte.Lugar, g.Id, id));
            }
            return r;
        }

        /// <summary>Quem trocou de lugar na pilha. Um só que anda desloca os outros, mas só ele conta.</summary>
        static IEnumerable<string> Andaram(Folha f, Folha g, string dono)
        {
            var a = f.Itens.Select(i => i.Id).Where(id => g.Itens.Any(x => x.Id == id)).ToList(); var b = g.Itens.Select(i => i.Id).Where(id => f.Itens.Any(x => x.Id == id)).ToList();
            if (a.SequenceEqual(b)) return Array.Empty<string>();
            foreach (var id in new[] { dono }.Concat(a)) if (id != null && a.Contains(id) && a.Where(x => x != id).SequenceEqual(b.Where(x => x != id))) return new[] { id };
            return a.Where((id, n) => b[n] != id).ToList();
        }

        // ---------------- voltar um pedaço ----------------

        static Estado Repor(Estado agora, Pedaco x, Passo p, bool ordemMudouDepois)
        {
            var de = p.Antes;
            if (x.P == Parte.Nome) return agora with { Nome = de.Nome };
            if (x.P == Parte.Ordem)
            {
                // outras páginas mudaram de lugar depois: só a que a pessoa moveu volta para a casa dela
                if (ordemMudouDepois && p.Dono != null && agora.Onde(p.Dono) is >= 0 and var i && de.Onde(p.Dono) is >= 0 and var j) return agora.Mover(i, Math.Min(j, agora.Folhas.Length - 1));
                var novas = agora.Folhas.Where(f => de.Onde(f.Id) < 0 && p.Depois.Onde(f.Id) < 0);      // chegaram depois deste passo: ficam
                var antigas = de.Folhas.Where(f => agora.Onde(f.Id) >= 0 || p.Depois.Onde(f.Id) < 0).Select(f => agora.De(f.Id) ?? f);
                var l = antigas.Concat(novas).ToImmutableArray(); return l.Length == 0 ? agora : agora with { Folhas = l };
            }
            if (agora.De(x.Folha) is not { } g || de.De(x.Folha) is not { } f0) return agora;
            if (x.P == Parte.Folha) return agora.Com(g.EmA4(f0.A4) with { Nome = f0.Nome, Fundo = f0.Fundo });
            var velha = f0.EmA4(g.A4); var velho = velha.Itens.FirstOrDefault(i => i.Id == x.Item); var item = g.Itens.FirstOrDefault(i => i.Id == x.Item);
            if (velho == null) return item == null ? agora : agora.Com(g.Trocar(item, null));
            if (x.P == Parte.Item && item != null) return agora.Com(g.Trocar(item, velho));
            // no lugar de antes: logo acima do vizinho de baixo que ainda existe
            var sem = item == null ? g : g.Trocar(item, null); int para = 0;
            for (int n = velha.Itens.IndexOf(velho) - 1; n >= 0; n--) { int k = 0; while (k < sem.Itens.Length && sem.Itens[k].Id != velha.Itens[n].Id) k++; if (k < sem.Itens.Length) { para = k + 1; break; } }
            return agora.Com(sem.Empilhar(item ?? velho, para));
        }
    }
}
