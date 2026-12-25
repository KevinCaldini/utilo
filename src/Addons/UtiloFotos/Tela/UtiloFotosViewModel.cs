using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Fotos
{
    /// <summary>O que o mouse faz na tela.</summary>
    enum Mao { Mover, Recortar, Tarja, Desfocar, Pixelar, PincelDaMascara, Apagador }

    /// <summary>
    /// O projeto aberto e o que está escolhido nele. Toda mudança passa por aqui: é o que mantém o desfazer de cada moldura separado, a tela do
    /// projeto acompanhando a foto de baixo e as versões em dia.
    /// </summary>
    sealed class UtiloFotosViewModel
    {
        public EditHistory Historico { get; } = new();
        public ImageStore Fotos { get; private set; } = new(UtiloFotosSettings.NovaSessao());
        public Apoio Apoio { get; private set; }
        public List<Versao> Versoes { get; } = new();
        public string VersaoId { get; private set; }

        public Composicao Atual => Historico.Atual;
        public bool Aberto => Atual.Tela.W > 0;
        public string CamadaId { get; private set; }
        public Camada Camada => CamadaId == null ? null : Atual.De(CamadaId);
        public string MascaraId { get; private set; }
        public Mascara Mascara => MascaraId == null ? null : Camada?.Mascaras.FirstOrDefault(m => m.Id == MascaraId);
        public Mao Mao { get; private set; }

        /// <summary>O projeto mudou (recebe o de antes).</summary>
        public event Action<Composicao> Mudou;
        /// <summary>Outra moldura, outra máscara ou outra ferramenta.</summary>
        public event Action Escolheu;
        public event Action MudaramVersoes;
        Composicao _antes = Composicao.Vazia;

        public UtiloFotosViewModel()
        {
            Apoio = new Apoio(k => Fotos.Pegar(k), k => Fotos.PegarMapa(k)); Historico.Limite = UtiloFotosSettings.Valor.MaxDesfazer;
            Historico.Mudou += () =>
            {
                var a = _antes; _antes = Atual; bool some = CamadaId != null && Camada == null;
                if (some) { CamadaId = MascaraId = null; Mao = Mao.Mover; } else if (MascaraId != null && Mascara == null) { MascaraId = null; if (Mao == Mao.PincelDaMascara) Mao = Mao.Mover; some = true; }
                Mudou?.Invoke(a); if (some) Escolheu?.Invoke();
            };
        }

        // ------------------------------------------------ escolher ------------------------------------------------

        public void Escolher(string camada)
        {
            if (camada == CamadaId) return; CamadaId = camada; MascaraId = null; Rascunho = null; Apagar = Serie<Traco>.Vazia; Historico.Fechar();
            // trocar de foto com uma ferramenta de censura na mão continua com ela
            if (Mao is Mao.Recortar or Mao.PincelDaMascara or Mao.Apagador || Mao != Mao.Mover && Camada is not { EhFoto: true }) Mao = Mao.Mover;
            Escolheu?.Invoke();
        }
        public void EscolherMascara(string id) { if (MascaraId == id) return; MascaraId = id; Mao = Mascara?.Tipo == TipoDeMascara.Pincel ? Mao.PincelDaMascara : Mao.Mover; Escolheu?.Invoke(); }

        public void Pegar(Mao m)
        {
            if (Mao == m) return; if (m != Mao.Mover && m != Mao.PincelDaMascara) { if (Camada is not { EhFoto: true }) CamadaId = FotoPrincipal?.Id; if (Camada == null) return; }
            if (m is not (Mao.PincelDaMascara or Mao.Mover)) MascaraId = null; if (m != Mao.Apagador) Apagar = Serie<Traco>.Vazia;
            Rascunho = m == Mao.Recortar ? Camada.Recorte : null; Mao = m; Escolheu?.Invoke();
        }
        /// <summary>A escolhida, se é foto, ou a foto de cima.</summary>
        public Camada FotoPrincipal => Camada is { EhFoto: true } c ? c : Atual.Camadas.LastOrDefault(x => x.EhFoto && x.Visivel);

        // ------------------------------------------------ mudar ------------------------------------------------

        /// <summary>Muda a moldura escolhida. A mesma chave em sequência (um controle sendo arrastado) é um passo só do desfazer.</summary>
        public void Mudar(string chave, Func<Camada, Camada> f) { if (Camada is { } c) Mudar(c, chave, f); }
        public void Mudar(Camada c, string chave, Func<Camada, Camada> f) { if (Atual.De(c.Id) is { } agora) Historico.Fazer(Atual.Com(f(agora)), c.Id, chave); }
        public void Ajustar(string chave, Func<Ajustes, Ajustes> f) => Mudar(chave, c => c with { Ajustes = f(c.Ajustes) });
        public void MudarMascara(string chave, Func<Mascara, Mascara> f) => Mudar(chave, c => { int i = Onde(c.Mascaras, MascaraId); return i < 0 ? c : c with { Mascaras = c.Mascaras.Em(i, f(c.Mascaras[i])) }; });
        static int Onde(Serie<Mascara> l, string id) { for (int i = 0; i < l.Count; i++) if (l[i].Id == id) return i; return -1; }

        /// <summary>
        /// Troca o lugar ou o recorte de uma moldura. Se ela cobria a tela inteira (a foto de um projeto simples), a tela acompanha: recortar
        /// ou virar a foto recorta e vira o projeto.
        /// </summary>
        public void Reformar(string chave, Func<Camada, Camada> f)
        {
            if (Camada is not { Presa: false } c) return; var n = f(c); var a = Atual.Com(n);
            if (n.Giro == 0 && c.Giro == 0 && Caixa(c).Perto(Atual.Tela, 1)) { var t = new Caixa(Math.Round(n.X), Math.Round(n.Y), Math.Max(1, Math.Round(n.W)), Math.Max(1, Math.Round(n.H))); a = Atual.Com(n = n with { X = t.X, Y = t.Y, W = t.W, H = t.H }) with { Tela = t }; }
            Historico.Fazer(a, c.Id, chave);
        }
        public static Caixa Caixa(Camada c) => new(c.X, c.Y, c.W, c.H);
        (double W, double H) Tamanho(Camada c) => Fotos.De(c.Imagem) is { } f ? (f.W, f.H) : (1, 1);

        public void Virar(int para) => Reformar(null, c => { var (w, h) = Tamanho(c); return Geometria.Virar(c, para, w, h); });
        public void Espelhar(bool deitado) => Mudar(null, c => c with { Recorte = Geometria.Espelhar(c.Recorte, deitado) });

        // ---- recorte: um rascunho, até Aplicar ----

        public Recorte Rascunho { get; private set; }
        /// <summary>Largura sobre altura presa no recorte; nula: livre.</summary>
        public double? Proporcao { get; set; }
        public void Rascunhar(Recorte r) { Rascunho = r; Escolheu?.Invoke(); }
        public void AplicarRecorte()
        {
            if (Rascunho is not { } r || Camada is not { } c) { Pegar(Mao.Mover); return; } var (w, h) = Tamanho(c); Rascunho = null; Mao = Mao.Mover;
            // em pixels inteiros da foto: uma beirada no meio de um pixel sairia meio transparente
            var (vw, vh) = Geometria.Virada(r, w, h); double x0 = Math.Round(r.X * vw), y0 = Math.Round(r.Y * vh); r = r with { X = x0 / vw, Y = y0 / vh, W = Math.Max(1, Math.Round((r.X + r.W) * vw) - x0) / vw, H = Math.Max(1, Math.Round((r.Y + r.H) * vh) - y0) / vh };
            if (r != c.Recorte) Reformar(null, x => Geometria.Recortar(x, r, w, h)); Escolheu?.Invoke();
        }
        /// <summary>A foto inteira, no lugar em que o recorte a deixa: o que se vê enquanto se recorta.</summary>
        public Camada SemRecorte()
        {
            if (Camada is not { } c || Rascunho is not { } r) return null; var (w, h) = Tamanho(c);
            // o endireitar e os espelhos do rascunho valem já; o retângulo é desenhado por cima
            var agora = c with { Recorte = c.Recorte with { Angulo = r.Angulo, EspelhoH = r.EspelhoH, EspelhoV = r.EspelhoV } }; return Geometria.Recortar(agora, agora.Recorte with { X = 0, Y = 0, W = 1, H = 1 }, w, h) with { Opacidade = 1, Mistura = Mistura.Normal, Visivel = true };
        }

        /// <summary>Por onde o apagador mágico já passou, até Apagar.</summary>
        public Serie<Traco> Apagar { get; private set; } = Serie<Traco>.Vazia;
        public void MarcarApagar(Serie<Traco> t) { Apagar = t; Escolheu?.Invoke(); }

        // ------------------------------------------------ molduras ------------------------------------------------

        public void Entrar(IReadOnlyList<ImageStore.Ficha> fotos)
        {
            if (fotos.Count == 0) return; var a = Atual; bool novo = !Aberto;
            if (novo) a = new Composicao { Nome = fotos[0].Nome, Tela = new(0, 0, fotos[0].W, fotos[0].H) };
            string ultima = null;
            foreach (var f in fotos)
            {
                double k = Math.Min(1, Math.Min(a.Tela.W / f.W, a.Tela.H / f.H)), w = f.W * k, h = f.H * k;
                var c = new Camada { Tipo = TipoDeCamada.Foto, Imagem = f.Chave, Nome = f.Nome, W = w, H = h, X = a.Tela.X + Math.Round((a.Tela.W - w) / 2), Y = a.Tela.Y + Math.Round((a.Tela.H - h) / 2) }; a = a with { Camadas = a.Camadas.Mais(c) }; ultima = c.Id;
                // a versão Original é sempre as fotos como chegaram
                if (!novo && Versoes.FirstOrDefault(v => v.Original) is { } o) o.Estado = o.Estado with { Camadas = o.Estado.Camadas.Mais(c) };
            }
            if (novo) { Comecar(a); Escolher(ultima); } else { Historico.Fazer(a, null); Escolher(ultima); }
        }
        void Comecar(Composicao a) { Versoes.Clear(); Versoes.Add(new Versao { Nome = "Original", Estado = a, Original = true }); VersaoId = Versoes[0].Id; Historico.Recomecar(a); MudaramVersoes?.Invoke(); }

        public void Por(Camada c)
        {
            if (!Aberto) { var a = new Composicao { Tela = new(0, 0, 1920, 1080) }; Comecar(a); }
            var t = Atual.Tela; if (c.W <= 0) c = c with { X = t.X, Y = t.Y, W = t.W, H = t.H };
            int i = CamadaId == null ? Atual.Camadas.Count : Atual.Onde(CamadaId) + 1; Historico.Fazer(Atual with { Camadas = Atual.Camadas.Por(i, c with { Nome = Livre(c.Nome) }) }, null); Escolher(c.Id);
        }
        string Livre(string n) { if (Atual.Camadas.All(c => c.Nome != n)) return n; int i = 2; while (Atual.Camadas.Any(c => c.Nome == $"{n} {i}")) i++; return $"{n} {i}"; }

        public void Duplicar(string id)
        {
            if (Atual.De(id) is not { } c) return; double d = Math.Round(Math.Min(Atual.Tela.W, Atual.Tela.H) * 0.02); var nova = c with { Id = Ids.Novo(), Nome = Livre(c.Nome), Presa = false }; if (!Caixa(c).Perto(Atual.Tela, 1)) nova = nova with { X = c.X + d, Y = c.Y + d };
            Historico.Fazer(Atual with { Camadas = Atual.Camadas.Por(Atual.Onde(id) + 1, nova) }, null); Escolher(nova.Id);
        }
        public bool Excluir(string id) { int i = Atual.Onde(id); if (i < 0 || Atual.Camadas[i].Presa) return false; if (id == CamadaId) Escolher(null); Historico.Fazer(Atual with { Camadas = Atual.Camadas.Sem(i) }, null); return true; }
        /// <summary>Um degrau na pilha: 1 sobe, -1 desce.</summary>
        public void Empilhar(string id, int passo) => PorEm(id, Atual.Onde(id) + passo);
        public void PorEm(string id, int onde) { int i = Atual.Onde(id); onde = Math.Clamp(onde, 0, Atual.Camadas.Count - 1); if (i < 0 || i == onde) return; var c = Atual.Camadas[i]; Historico.Fazer(Atual with { Camadas = Atual.Camadas.Sem(i).Por(onde, c) }, null); }
        public void Renomear(string id, string nome) { if (nome != "" && Atual.De(id) is { } c) Mudar(c, null, x => x with { Nome = nome }); }
        public void Mostrar(string id, bool sim) { if (Atual.De(id) is { } c) Mudar(c, null, x => x with { Visivel = sim }); }
        public void Travar(string id) { if (Atual.De(id) is { } c) Mudar(c, null, x => x with { Presa = !x.Presa }); }

        /// <summary>Muda a letra (ou a largura) do texto escolhido; a altura da caixa acompanha as linhas.</summary>
        public void Escrever(string chave, Func<Letra, Letra> f, double? largura = null) => Mudar(chave, c => Acertar(c with { Letra = f(c.Letra), W = largura ?? c.W }));
        static Camada Acertar(Camada c) { double h = TextLayout.Altura(c.Letra, c.W); return c.Giro == 0 ? c with { H = h } : c with { H = h, Y = c.Y + (c.H - h) / 2 }; }
        public void Aplicar(Padrao p) => Mudar(null, c => { var n = p.Em(c); return n.Letra == null ? n : Acertar(n); });

        public void MudarTela(double w, double h, bool tudo)
        {
            if (!Aberto) return; w = Math.Clamp(Math.Round(w), 1, 30000); h = Math.Clamp(Math.Round(h), 1, 30000); var t = Atual.Tela; if (w == t.W && h == t.H) return;
            if (tudo) Historico.Trocar(Atual.Escalar(w != t.W ? w / t.W : h / t.H)); else Historico.Fazer(Atual with { Tela = new(t.X + Math.Round((t.W - w) / 2), t.Y + Math.Round((t.H - h) / 2), w, h) }, null);
        }

        // ------------------------------------------------ desfazer e versões ------------------------------------------------

        public bool PodeDesfazer => Rascunho == null && Historico.PodeDesfazer(CamadaId);
        public bool PodeRefazer => Rascunho == null && Historico.PodeRefazer(CamadaId);
        public void Desfazer() { if (PodeDesfazer) Historico.Desfazer(CamadaId); }
        public void Refazer() { if (PodeRefazer) Historico.Refazer(CamadaId); }

        /// <summary>Há alguma edição desde que as fotos chegaram.</summary>
        public bool Sujo => Aberto && (Versoes.Count > 1 || Versoes.FirstOrDefault(v => v.Original)?.Estado is { } o && !o.Equals(Atual));
        public void GuardarVersao() { if (!Aberto) return; int n = Versoes.Count; while (Versoes.Any(x => x.Nome == "Versão " + n)) n++; var v = new Versao { Nome = "Versão " + n, Estado = Atual }; Versoes.Add(v); VersaoId = v.Id; Historico.Fechar(); MudaramVersoes?.Invoke(); }
        public void IrPara(Versao v) { VersaoId = v.Id; if (!v.Estado.Equals(Atual)) { Escolher(null); Historico.Trocar(v.Estado); } MudaramVersoes?.Invoke(); }
        public void RenomearVersao(Versao v, string nome) { if (v.Original) return; v.Nome = nome; MudaramVersoes?.Invoke(); }
        public void Batizar(string nome) { if (nome != Atual.Nome) Historico.Fazer(Atual with { Nome = nome }, null); }
        public void ExcluirVersao(Versao v) { if (v.Original) return; Versoes.Remove(v); if (VersaoId == v.Id) VersaoId = null; MudaramVersoes?.Invoke(); }

        // ------------------------------------------------ fechar ------------------------------------------------

        /// <summary>As imagens que nada mais usa saem do disco e da memória.</summary>
        public void Enxugar()
        {
            var uso = new HashSet<string>(); foreach (var c in Historico.Guardados().Concat(Versoes.Select(v => v.Estado)).SelectMany(x => x.Camadas)) { if (c.Imagem != null) uso.Add(c.Imagem); if (c.SemFundo != null) uso.Add(c.SemFundo); }
            Fotos.Limpar(uso);
        }
        public void Fechar()
        {
            var velha = Fotos; Fotos = new ImageStore(UtiloFotosSettings.NovaSessao()); CamadaId = MascaraId = VersaoId = null; Rascunho = null; Mao = Mao.Mover; Versoes.Clear(); Apoio.Limpar(); Historico.Recomecar(Composicao.Vazia); velha.Dispose();
            Escolheu?.Invoke(); MudaramVersoes?.Invoke();
        }
    }
}
