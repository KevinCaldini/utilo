using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Utilo.Addons.Pdf
{
    /// <summary>O documento aberto, o que está escolhido e o histórico. A tela só pergunta e obedece: nada aqui conhece um controle.</summary>
    sealed class UtiloPdfViewModel
    {
        readonly EditHistory _historico = new();
        readonly Dictionary<Tipo, Estilo> _estilos = new(); readonly Dictionary<Tipo, Campo> _campos = new();
        Estado _salvo, _original;
        Protecao _senha, _senhaSalva; Nivel _nivel, _nivelSalvo;

        public PdfDocumentSession Sessao { get; private set; } = new();
        public Estado Atual { get; private set; } = new();
        public bool Aberto => Atual.Folhas.Length > 0;
        public bool Sujo => Aberto && (!ReferenceEquals(Atual, _salvo) || _senha != _senhaSalva || _nivel != _nivelSalvo);
        public List<Rascunho> Rascunhos { get; } = new();

        /// <summary>A página que se está vendo (o olho na lista).</summary>
        public string FolhaId { get; private set; }
        /// <summary>A página que a pessoa escolheu com um clique (a barra azul na lista). Nula: nenhuma.</summary>
        public string Marcada { get; private set; }
        public Folha Folha => Atual.De(FolhaId);
        public int Indice => Atual.Onde(FolhaId);
        public string ItemId { get; private set; }
        public Item Escolhido => ItemId == null ? null : Folha?.Itens.FirstOrDefault(i => i.Id == ItemId);
        /// <summary>A ferramenta na mão; nula: escolher e mover.</summary>
        public Tipo? Ferramenta { get; private set; }
        public bool Capturando { get; private set; }
        /// <summary>De quem são as opções à mostra: do que está escolhido ou da ferramenta na mão.</summary>
        public Tipo? Alvo => Escolhido?.Tipo ?? Ferramenta;

        /// <summary>O documento mudou (de "antes" para o atual).</summary>
        public event Action<Estado> Mudou;
        /// <summary>Outra página, outro objeto ou outra ferramenta.</summary>
        public event Action Escolheu;
        /// <summary>Só a aparência com que a ferramenta vai nascer.</summary>
        public event Action EstiloMudou;

        // ---------------- abrir e fechar ----------------

        public void Juntar(string nome, IReadOnlyList<Folha> folhas)
        {
            if (folhas.Count == 0) return;
            bool novo = !Aberto; var antes = Atual;
            if (novo)
            {
                Atual = new Estado { Nome = nome, Folhas = folhas.ToImmutableArray() };
                _salvo = _original = Atual; _nivel = _nivelSalvo = UtiloPdfSettings.Valor.Compressao; _senha = _senhaSalva = null; _historico.Limpar();
                FolhaId = folhas[0].Id; ItemId = Marcada = null;
                Mudou?.Invoke(antes); Escolheu?.Invoke();
            }
            else Fazer(Atual with { Folhas = Atual.Folhas.AddRange(folhas) });
        }

        /// <summary>Um rascunho de um documento que estava fechado: abre já com alterações por salvar.</summary>
        public void Recuperar(Estado e) { var antes = Atual; Atual = e = Arrumar(e); _salvo = _original = null; _historico.Limpar(); FolhaId = e.Folhas[0].Id; ItemId = Marcada = null; Mudou?.Invoke(antes); Escolheu?.Invoke(); }

        public void Fechar()
        {
            var antes = Atual;
            Atual = new Estado(); _salvo = _original = null; _historico.Limpar(); Rascunhos.Clear(); FolhaId = ItemId = Marcada = null; Ferramenta = null; Capturando = false; _senha = _senhaSalva = null; _nivel = _nivelSalvo = Nivel.Nenhum;
            var s = Sessao; Sessao = new PdfDocumentSession(); s.Dispose(); Midia.Esvaziar();
            Mudou?.Invoke(antes); Escolheu?.Invoke();
        }

        public void Salvou(Estado qual, Protecao senha, Nivel nivel) { _salvo = qual; _senhaSalva = senha; _nivelSalvo = nivel; Mudou?.Invoke(Atual); }

        public Protecao Senha { get => _senha; set { _senha = value; Mudou?.Invoke(Atual); } }
        public Nivel Nivel { get => _nivel; set { _nivel = value; Mudou?.Invoke(Atual); } }

        // ---------------- histórico ----------------

        /// <summary>De quem é o Desfazer agora: do objeto escolhido, da página marcada ou (nada escolhido) do documento todo.</summary>
        (string Folha, string Item) Escopo => ItemId != null ? (FolhaId, ItemId) : (Marcada, null);
        public bool PodeDesfazer => _historico.Pode(Escopo);
        public bool PodeRefazer => _historico.PodeRefazer;

        /// <param name="chave">Mudanças seguidas com a mesma chave (arrastar uma barra) contam como uma só no desfazer.</param>
        /// <param name="dono">O objeto ou a página em que a pessoa mexeu.</param>
        public void Fazer(Estado novo, string chave = null, string dono = null)
        {
            if (ReferenceEquals(novo, Atual)) return;
            // mexeu em outra coisa: o que estava escolhido é solto, senão o Desfazer seguinte não alcançaria esta mudança
            bool solta = !_historico.Anotar(Atual, novo, chave, dono, UtiloPdfSettings.Valor.MaxDesfazer, Escopo); if (solta) ItemId = Marcada = null;
            Trocar(novo, solta);
        }

        public void Desfazer() => Desfazer(Escopo);
        /// <summary>A última mudança do documento, de quem quer que seja.</summary>
        public void DesfazerUltima() => Desfazer(default);
        void Desfazer((string, string) escopo) { if (_historico.Desfazer(Atual, escopo) is { } e) Trocar(EditHistory.Iguais(e, _salvo) ? _salvo : e); }
        public void Refazer() { if (_historico.Refazer() is { } e) Trocar(e); }
        /// <summary>De volta ao último salvo (ou a como abriu). Também dá para desfazer.</summary>
        public void Descartar() { _senha = _senhaSalva; _nivel = _nivelSalvo; if ((_salvo ?? _original) is { } e && !ReferenceEquals(e, Atual)) Fazer(e); else Mudou?.Invoke(Atual); }
        public bool TemOriginal => (_salvo ?? _original) != null;

        void Trocar(Estado novo, bool escolha = false)
        {
            var antes = Atual; int onde = Indice; Atual = novo;
            if (Marcada != null && novo.De(Marcada) == null) { Marcada = null; escolha = true; }
            if (novo.De(FolhaId) == null) { FolhaId = novo.Folhas.Length == 0 ? null : novo.Folhas[Math.Clamp(onde, 0, novo.Folhas.Length - 1)].Id; escolha = true; }
            if (ItemId != null && Escolhido == null) { ItemId = null; escolha = true; }
            Mudou?.Invoke(antes);
            if (escolha) Escolheu?.Invoke();
        }

        // ---------------- escolher ----------------

        public void Ir(string folha) { if (folha == FolhaId || Atual.De(folha) == null) return; FolhaId = folha; ItemId = null; Escolheu?.Invoke(); }
        /// <summary>O clique numa página da lista: escolhe e vai até ela; de novo na mesma, solta.</summary>
        public void Marcar(string folha) { if (folha != null && Atual.De(folha) == null) return; Marcada = Marcada == folha ? null : folha; if (folha != null) FolhaId = folha; ItemId = null; Escolheu?.Invoke(); }
        public void Escolher(string folha, string item) { if (folha == FolhaId && item == ItemId) return; FolhaId = folha; ItemId = item; if (Marcada != folha) Marcada = null; if (item != null && Ferramenta != null) Ferramenta = null; Escolheu?.Invoke(); }
        public void Pegar(Tipo? t) { Capturando = false; Ferramenta = t; if (t != null) ItemId = null; Escolheu?.Invoke(); }
        public void Capturar(bool sim) { Capturando = sim; Ferramenta = null; ItemId = null; Escolheu?.Invoke(); }

        // ---------------- aparência ----------------

        public Estilo EstiloDe(Tipo t) => _estilos.TryGetValue(t, out var e) ? e : t == Tipo.Arredondado ? Estilo.De(t) with { Raio = UtiloPdfSettings.Valor.Raio } : Estilo.De(t);
        public Campo CampoDe(Tipo t) => _campos.GetValueOrDefault(t) ?? new Campo();
        public Estilo Estilo => Escolhido?.E ?? (Ferramenta is { } t ? EstiloDe(t) : null);

        /// <summary>Muda o que está escolhido e também com que cara o próximo nasce.</summary>
        public void MudarEstilo(string chave, Func<Estilo, Estilo> f)
        {
            if (Alvo is not { } t) return;
            if (Escolhido is { } i) { var novo = f(i.E); _estilos[t] = novo; MudarItem(i, i with { E = novo }, chave); }
            else { _estilos[t] = f(EstiloDe(t)); EstiloMudou?.Invoke(); }
        }

        public void MudarCampo(string chave, Func<Campo, Campo> f)
        {
            if (Alvo is not { } t) return;
            if (Escolhido is { } i) MudarItem(i, i with { C = f(i.C ?? new Campo()) }, chave);
            else { _campos[t] = f(CampoDe(t)); EstiloMudou?.Invoke(); }
        }

        public void Aplicar(Padrao p)
        {
            if (Alvo is not { } t) return;
            _estilos[t] = p.Estilo;
            if (p.Campo != null) _campos[t] = p.Campo;
            // o nome do campo é dele, não do padrão: dois campos com o mesmo nome dividiriam o valor
            if (Escolhido is { } i) MudarItem(i, i with { E = p.Estilo, C = i.C == null || p.Campo == null ? i.C : p.Campo with { Nome = i.C.Nome, Grupo = i.C.Grupo }, Texto = t == Tipo.CampoBotao && p.Texto != null ? p.Texto : i.Texto });
            else EstiloMudou?.Invoke();
        }

        // ---------------- objetos ----------------

        public void MudarItem(Item velho, Item novo, string chave = null)
        {
            if (Folha is not { } f || velho == novo) return;
            if (novo != null) novo = Forma.Medir(novo, f);
            Fazer(Atual.Com(f.Trocar(velho, novo)), chave == null ? null : chave + velho.Id, velho.Id);
        }

        public Item Por(string folha, Item i, bool escolher = true)
        {
            if (Atual.De(folha) is not { } f) return null;
            if (i.EhCampo) i = i with { C = Batizar(i.Tipo, i.C ?? CampoDe(i.Tipo)) };
            i = Forma.Medir(i, f);
            Fazer(Atual.Com(f.Com(i)), dono: i.Id);
            if (escolher) Escolher(folha, i.Id);
            return i;
        }

        /// <summary>Todo campo nasce com um nome que ainda não existe no documento.</summary>
        Campo Batizar(Tipo t, Campo c)
        {
            var ha = Atual.Folhas.SelectMany(f => f.Itens).Where(i => i.C != null).Select(i => i.C.Nome).ToHashSet();
            var raiz = t switch { Tipo.CampoTexto => "Texto", Tipo.CampoLista => "Lista", Tipo.CampoMarcar => "Caixa", Tipo.CampoOpcao => "Opção", Tipo.CampoArea => "Área", Tipo.CampoMultipla => "Múltipla", Tipo.CampoData => "Data", _ => "Botão" };
            int n = 1; while (ha.Contains(raiz + " " + n)) n++;
            return c with { Nome = raiz + " " + n, Grupo = t == Tipo.CampoOpcao && c.Grupo == "" ? "Grupo 1" : c.Grupo, Marcado = t != Tipo.CampoOpcao && c.Marcado };
        }

        public void Tirar() { if (Escolhido is { Preso: false } i) MudarItem(i, null); }
        public void Ordem(bool frente) { if (Folha is { } f && Escolhido is { } i) Empilhar(i, frente ? f.Itens.Length : 0); }
        /// <summary>O objeto passa para o lugar "para" da pilha da página, contado de baixo para cima e sem ele.</summary>
        public void Empilhar(Item i, int para) { if (Folha is { } f && f.Empilhar(i, para) is var g && !g.Itens.SequenceEqual(f.Itens)) Fazer(Atual.Com(g), dono: i.Id); }
        /// <summary>Fecha ou abre o cadeado: travado, o objeto não se arrasta, não se estica e não sai com Delete.</summary>
        public void Travar() { if (Escolhido is { } i) Travar(i.Id); }
        public void Travar(string item) { if (Folha?.Itens.FirstOrDefault(i => i.Id == item) is { } i) { Escolher(FolhaId, item); MudarItem(i, i with { Preso = !i.Preso }); } }
        public void Duplicar(Item i, double passo = 0.02)
        {
            if (Folha == null || i == null) return;
            Por(FolhaId, i with { Preso = false, Id = Guid.NewGuid().ToString("N")[..10], X = Math.Clamp(i.X + passo, 0, Math.Max(0, 1 - i.W)), Y = Math.Clamp(i.Y + passo, 0, Math.Max(0, 1 - i.H)) });
        }

        // ---------------- páginas ----------------

        public void TrocarLugar(int a, int b) { if (b >= 0 && b < Atual.Folhas.Length && a != b) Fazer(Atual.TrocarLugar(a, b), dono: Atual.Folhas[a].Id); }
        public void Mover(int de, int para) { if (de != para) Fazer(Atual.Mover(de, para), dono: Atual.Folhas[de].Id); }
        public void Renomear(string folha, string nome) { if (Atual.De(folha) is { } f && (f.Nome ?? "") != (nome = nome?.Trim() ?? "")) Fazer(Atual.Com(f with { Nome = nome == "" ? null : nome })); }
        /// <summary>A última página não sai: um PDF sem página nenhuma não existe.</summary>
        public bool Excluir(string folha) { int i = Atual.Onde(folha); if (i < 0 || Atual.Folhas.Length == 1) return false; Fazer(Atual with { Folhas = Atual.Folhas.RemoveAt(i) }); return true; }
        public void PorFundo(Fundo u, bool todas) => Fazer(Atual with { Folhas = Atual.Folhas.Select(f => todas || f.Id == FolhaId ? u == null ? f.EmA4(false) with { Fundo = null } : PdfWatermarkService.Por(f, u) : f).ToImmutableArray() });

        // ---------------- rascunhos ----------------

        public Rascunho GuardarRascunho() { var r = new Rascunho { Nome = "Rascunho " + (_contagem = Rascunhos.Count == 0 ? 1 : _contagem + 1), Estado = Atual }; Rascunhos.Insert(0, r); return r; }
        int _contagem;
        public void Voltar(Rascunho r) => Fazer(Arrumar(r.Estado));
        static Estado Arrumar(Estado e) => e.Folhas.All(f => f.Itens.SequenceEqual(f.NaOrdem().Itens)) ? e : e with { Folhas = e.Folhas.Select(f => f.NaOrdem()).ToImmutableArray() };
    }
}
