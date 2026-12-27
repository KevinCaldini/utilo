using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Desfazer e refazer. Cada passo tem dono: uma moldura, ou ninguém (criar, excluir, trocar a ordem, mudar a tela). Com uma moldura
    /// escolhida, só os passos dela voltam e as outras ficam como estão; sem nenhuma, volta o mais novo de todos. Um passo guarda só dois
    /// registros de valores, nunca uma imagem.
    /// </summary>
    sealed class EditHistory
    {
        sealed class Passo { public string Dono, Chave, Junto; public Composicao Antes, Depois; public DateTime Quando; public bool Troca; }
        readonly List<Passo> _feitos = new(), _voltados = new();
        public Composicao Atual { get; private set; } = Composicao.Vazia;
        public int Limite { get; set; } = 50;
        public event Action Mudou;

        public void Recomecar(Composicao c) { _feitos.Clear(); _voltados.Clear(); Atual = c; Mudou?.Invoke(); }

        /// <param name="dono">A moldura mexida; nulo quando a mudança é do projeto.</param>
        /// <param name="chave">Mudanças seguidas com a mesma chave (arrastar um controle) são um passo só.</param>
        /// <param name="junto">Num passo do projeto, a moldura que também mudou nele: ele volta por ela ou sem nenhuma escolhida.</param>
        public void Fazer(Composicao nova, string dono, string chave = null, string junto = null) => Por(nova, dono, chave, false, junto);
        /// <summary>O projeto inteiro virou outro (uma versão, outro tamanho): os passos de antes só voltam depois deste.</summary>
        public void Trocar(Composicao nova) => Por(nova, null, null, true);

        void Por(Composicao nova, string dono, string chave, bool troca, string junto = null)
        {
            if (nova.Equals(Atual)) return; var u = _feitos.Count > 0 ? _feitos[^1] : null; var agora = DateTime.UtcNow;
            if (chave != null && u != null && u.Chave == chave && u.Dono == dono && agora - u.Quando < TimeSpan.FromMilliseconds(1200)) { u.Depois = nova; u.Quando = agora; if (u.Antes.Equals(nova)) _feitos.RemoveAt(_feitos.Count - 1); }
            else { _feitos.Add(new Passo { Dono = dono, Chave = chave, Junto = dono == null ? junto : null, Antes = Atual, Depois = nova, Quando = agora, Troca = troca }); while (_feitos.Count > Math.Max(1, Limite)) _feitos.RemoveAt(0); }
            _voltados.RemoveAll(p => dono == null || p.Dono == null || p.Dono == dono); Atual = nova; Mudou?.Invoke();
        }
        /// <summary>O gesto acabou: o próximo já é outro passo.</summary>
        public void Fechar() { if (_feitos.Count > 0) _feitos[^1].Chave = null; }

        static int Achar(List<Passo> l, string camada)
        {
            for (int i = l.Count - 1; i >= 0; i--) { if (camada == null || l[i].Dono == camada || l[i].Junto == camada) return i; if (l[i].Troca) return -1; }
            return -1;
        }
        public bool PodeDesfazer(string camada) => Achar(_feitos, camada) >= 0;
        public bool PodeRefazer(string camada) => Achar(_voltados, camada) >= 0;
        public void Desfazer(string camada) => Andar(_feitos, _voltados, camada, p => p.Depois, p => p.Antes);
        public void Refazer(string camada) => Andar(_voltados, _feitos, camada, p => p.Antes, p => p.Depois);

        void Andar(List<Passo> tira, List<Passo> poe, string camada, Func<Passo, Composicao> de, Func<Passo, Composicao> para)
        {
            int i = Achar(tira, camada); if (i < 0) return; var p = tira[i]; tira.RemoveAt(i); poe.Add(p); p.Chave = null; Composicao a = de(p), b = para(p), n = Atual;
            if (p.Troca) n = b;
            else if (p.Dono != null) 
            {
                if (b.De(p.Dono) is { } c) n = n.Com(c);
                // o fundo novo andou junto com a foto, e volta junto
                foreach (var f in b.Camadas) if (f.FundoDe == p.Dono && a.De(f.Id) is { } g && g != f && n.De(f.Id) is { } h) n = n.Com(h with { X = f.X, Y = f.Y, W = f.W, H = f.H, Giro = f.Giro, Recorte = f.Recorte, Tipo = f.Tipo, Imagem = f.Imagem, Cor = f.Cor, Nome = f.Nome });
            }
            else
            {
                // a lista de lá, com as camadas como estão agora; o que nasceu depois deste passo continua no lugar
                var l = b.Camadas.Select(c => c.Id == p.Junto ? c : Atual.De(c.Id) ?? c).ToList();
                for (int k = 0; k < Atual.Camadas.Count; k++) { var c = Atual.Camadas[k]; if (b.De(c.Id) == null && a.De(c.Id) == null) l.Insert(Math.Min(k, l.Count), c); }
                n = n with { Camadas = Serie.De(l) };
            }
            // a tela e o nome só voltam se ninguém os mudou desde então
            if (!p.Troca) { if (a.Tela != b.Tela && Atual.Tela == a.Tela) n = n with { Tela = b.Tela }; if (a.Nome != b.Nome && Atual.Nome == a.Nome) n = n with { Nome = b.Nome }; }
            Atual = n; Mudou?.Invoke();
        }

        /// <summary>As imagens que algum passo ainda pode trazer de volta.</summary>
        public IEnumerable<Composicao> Guardados() => _feitos.Concat(_voltados).SelectMany(p => new[] { p.Antes, p.Depois }).Append(Atual);
    }
}
