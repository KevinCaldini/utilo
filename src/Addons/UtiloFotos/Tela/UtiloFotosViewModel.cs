using System;
using System.Collections.Generic;
using System.Linq;

namespace Utilo.Addons.Fotos
{
    /// <summary>O que o mouse faz na tela.</summary>
    enum Mao { Mover, Recortar, Tarja, Desfocar, Pixelar, PincelDaMascara, Apagador }

    /// <summary>O que o cartão do fundo faz com a foto.</summary>
    enum UsoDoFundo { Nenhum, Desfocar, Remover, Trocar }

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
                // a escolhida saiu (excluída, desfeita ou outra versão): a vizinha dela na pilha toma o lugar
                if (some) { CamadaId = Vizinha(a, CamadaId); MascaraId = null; Rascunho = null; Mao = Mao.Mover; _sozinha = true; } else if (CamadaId == null && a.Camadas.Count == 0 && Atual.Camadas.Count > 0) { CamadaId = Atual.Camadas[^1].Id; _sozinha = some = true; } else if (MascaraId != null && Mascara == null) { MascaraId = null; if (Mao == Mao.PincelDaMascara) Mao = Mao.Mover; some = true; }
                Mudou?.Invoke(a); if (some) Escolheu?.Invoke();
            };
        }

        // ------------------------------------------------ escolher ------------------------------------------------

        /// <summary>A escolha não foi da pessoa (a moldura acabou de nascer, ou a vizinha foi excluída): até ela mexer, o desfazer é o do projeto.</summary>
        bool _sozinha; string Escopo => _sozinha ? null : CamadaId;
        void Cair(string camada) { Escolher(camada); _sozinha = true; }
        /// <summary>A moldura à vista mais perto de onde esta estava na pilha, a de baixo primeiro.</summary>
        string Vizinha(Composicao antes, string id)
        {
            int i = antes.Onde(id); if (i < 0) return Atual.Camadas.LastOrDefault()?.Id;
            return antes.Camadas.Select((c, k) => (C: Atual.De(c.Id), K: k)).Where(x => x.C != null).OrderBy(x => x.C.Visivel ? 0 : 1).ThenBy(x => Math.Abs(x.K - i)).ThenBy(x => x.K).FirstOrDefault().C?.Id ?? Atual.Camadas.LastOrDefault()?.Id;
        }

        public void Escolher(string camada)
        {
            _sozinha = false; if (camada == CamadaId) return; CamadaId = camada; MascaraId = null; Rascunho = null; Apagar = Serie<Traco>.Vazia; Historico.Fechar();
            // trocar de foto com uma ferramenta de censura na mão continua com ela
            if (Mao is Mao.Recortar or Mao.PincelDaMascara or Mao.Apagador || Mao != Mao.Mover && Camada is not { EhFoto: true }) Mao = Mao.Mover;
            Escolheu?.Invoke();
        }
        public void EscolherMascara(string id) { if (MascaraId == id) return; MascaraId = id; Mao = Mascara?.Tipo == TipoDeMascara.Pincel ? Mao.PincelDaMascara : Mao.Mover; Escolheu?.Invoke(); }

        public void Pegar(Mao m)
        {
            if (Mao == m) return; if (m != Mao.Mover && m != Mao.PincelDaMascara) { if (Camada is not { EhFoto: true }) CamadaId = FotoPrincipal?.Id; if (Camada == null) return; }
            if (m is not (Mao.PincelDaMascara or Mao.Mover)) MascaraId = null; if (m != Mao.Apagador) Apagar = Serie<Traco>.Vazia;
            Rascunho = m == Mao.Recortar ? Camada.Recorte : null; Proporcao = null; Mao = m; Escolheu?.Invoke();
        }
        /// <summary>A escolhida, se é foto, ou a foto de cima.</summary>
        public Camada FotoPrincipal => Camada is { EhFoto: true } c ? c : Atual.Camadas.LastOrDefault(x => x.EhFoto && x.Visivel);

        // ------------------------------------------------ mudar ------------------------------------------------

        /// <summary>Muda a moldura escolhida. A mesma chave em sequência (um controle sendo arrastado) é um passo só do desfazer.</summary>
        public void Mudar(string chave, Func<Camada, Camada> f) { if (Camada is { } c) Mudar(c, chave, f); }
        public void Mudar(Camada c, string chave, Func<Camada, Camada> f) 
        {
            if (Atual.De(c.Id) is not { } agora) return; var n = f(agora); if (n.Equals(agora)) return; if (c.Id == CamadaId) _sozinha = false;
            // arrastando, vale o lugar de antes do gesto: o fundo novo acompanha desde ele
            Historico.Fazer(Atual.Com(n).Seguir(agora, n), c.Id, chave);
        }
        public void Ajustar(string chave, Func<Ajustes, Ajustes> f) => Mudar(chave, c => c with { Ajustes = f(c.Ajustes) });
        public void MudarMascara(string chave, Func<Mascara, Mascara> f) => Mudar(chave, c => { int i = Onde(c.Mascaras, MascaraId); return i < 0 ? c : c with { Mascaras = c.Mascaras.Em(i, f(c.Mascaras[i])) }; });
        static int Onde(Serie<Mascara> l, string id) { for (int i = 0; i < l.Count; i++) if (l[i].Id == id) return i; return -1; }

        /// <summary>
        /// Troca o lugar ou o recorte de uma moldura. Se ela cobria a tela inteira (a foto de um projeto simples), a tela acompanha: recortar
        /// ou virar a foto recorta e vira o projeto.
        /// </summary>
        public void Reformar(string chave, Func<Camada, Camada> f)
        {
            if (Camada is not { Presa: false } c) return; var n = f(c); _sozinha = false; var a = Atual.Com(n);
            if (n.Giro == 0 && c.Giro == 0 && Caixa(c).Perto(Atual.Tela, 1)) { var t = new Caixa(Math.Round(n.X), Math.Round(n.Y), Math.Max(1, Math.Round(n.W)), Math.Max(1, Math.Round(n.H))); a = Atual.Com(n = n with { X = t.X, Y = t.Y, W = t.W, H = t.H }) with { Tela = t }; }
            Historico.Fazer(a.Seguir(c, n), c.Id, chave);
        }
        public static Caixa Caixa(Camada c) => new(c.X, c.Y, c.W, c.H);
        (double W, double H) Tamanho(Camada c) => Fotos.De(c.Imagem) is { } f ? (f.W, f.H) : (1, 1);

        public void Virar(int para)
        {
            // no meio de um recorte, o que está marcado gira junto com a foto
            if (Rascunho is { } r && Camada is { } a) { var (w, h) = Tamanho(a); Rascunho = Geometria.Virar(a with { Recorte = r }, para, w, h).Recorte; if (Proporcao is var (x, y)) Proporcao = (y, x); }
            Reformar(null, c => { var (w, h) = Tamanho(c); return Geometria.Virar(c, para, w, h); }); if (Rascunho != null) Escolheu?.Invoke();
        }
        public void Espelhar(bool deitado) => Mudar(null, c => c with { Recorte = Geometria.Espelhar(c.Recorte, deitado) });

        // ---- recorte: um rascunho, até Aplicar ----

        public Recorte Rascunho { get; private set; }
        /// <summary>Os dois lados da proporção presa no recorte; nula: livre.</summary>
        public (int A, int B)? Proporcao { get; set; }
        public void Rascunhar(Recorte r) { Rascunho = r; Escolheu?.Invoke(); }
        public void AplicarRecorte()
        {
            if (Rascunho is not { } r || Camada is not { } c) { Pegar(Mao.Mover); return; } var (w, h) = Tamanho(c); Rascunho = null; Mao = Mao.Mover;
            var (vw, vh) = Geometria.Virada(r, w, h); var (x0, y0, lw, lh) = EmPixels(r, vw, vh); r = r with { X = x0 / vw, Y = y0 / vh, W = lw / vw, H = lh / vh };
            if (r != c.Recorte) Reformar(null, x => Geometria.Recortar(x, r, w, h)); Escolheu?.Invoke();
        }
        /// <summary>
        /// O recorte em pixels inteiros da foto: uma beirada no meio de um pixel sairia meio transparente. Com uma proporção presa, os dois lados são
        /// múltiplos exatos dela (4:5 dá 1080 x 1350, nunca 1080 x 1351); nas de números grandes, o lado menor é o mais perto possível.
        /// </summary>
        (double X, double Y, double W, double H) EmPixels(Recorte r, double vw, double vh)
        {
            double w = Math.Max(1, Math.Round((r.X + r.W) * vw) - Math.Round(r.X * vw)), h = Math.Max(1, Math.Round((r.Y + r.H) * vh) - Math.Round(r.Y * vh));
            // a proporção é a da moldura; com a foto esticada nela, a dos pixels é outra e não há múltiplo exato
            if (Proporcao is var (a, b) && Camada is { } c && Math.Abs(c.W / c.H / (c.Recorte.W * vw / (c.Recorte.H * vh)) - 1) < 0.004)
            {
                double n = Math.Floor(Math.Min((r.W * vw + 0.01) / a, (r.H * vh + 0.01) / b)); if (n >= 1 && (Math.Max(a, b) <= 21 && n > 4 || n * a >= r.W * vw - 1)) { w = n * a; h = n * b; } else if (a >= b) h = Math.Max(1, Math.Round(w * b / a)); else w = Math.Max(1, Math.Round(h * a / b)); w = Math.Min(w, vw); h = Math.Min(h, vh);
            }
            double x = Math.Clamp(Math.Round((r.X + r.W / 2) * vw - w / 2), 0, vw - w), y = Math.Clamp(Math.Round((r.Y + r.H / 2) * vh - h / 2), 0, vh - h); return (x, y, w, h);
        }
        /// <summary>"1080 × 1350 px  ·  4:5", já como vai ficar.</summary>
        public string TextoDoRecorte()
        {
            if (Camada is not { EhFoto: true } c) return ""; var r = Rascunho ?? c.Recorte; var (w, h) = Tamanho(c); var (vw, vh) = Geometria.Virada(r, w, h); var (_, _, lw, lh) = EmPixels(r, vw, vh); int a = (int)lw, b = (int)lh; string p;
            if (Proporcao is var (x, y) && Math.Max(x, y) <= 21) p = $"{x}:{y}"; else { int m = (int)System.Numerics.BigInteger.GreatestCommonDivisor(a, b); if (Math.Max(a, b) / m <= 21) p = $"{a / m}:{b / m}"; else { double k = Proporcao is var (i, j) ? (double)i / j : lw / lh; string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")); p = k >= 1 ? N(k) + ":1" : "1:" + N(1 / k); } }
            return $"{a} × {b} px  ·  {p}";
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
            // num projeto sem nenhuma moldura, a primeira foto também manda: o projeto fica exatamente do tamanho dela
            if (!novo && a.Camadas.Count == 0) { a = a with { Tela = new(0, 0, fotos[0].W, fotos[0].H), Nome = a.Nome == Composicao.Vazia.Nome ? fotos[0].Nome : a.Nome }; if (Versoes.FirstOrDefault(v => v.Original) is { } o) o.Estado = o.Estado with { Tela = a.Tela }; }
            if (novo) a = new Composicao { Nome = fotos[0].Nome, Tela = new(0, 0, fotos[0].W, fotos[0].H) };
            string ultima = null;
            foreach (var f in fotos)
            {
                double k = Math.Min(1, Math.Min(a.Tela.W / f.W, a.Tela.H / f.H)), w = f.W * k, h = f.H * k;
                var c = new Camada { Tipo = TipoDeCamada.Foto, Imagem = f.Chave, Nome = f.Nome, W = w, H = h, X = a.Tela.X + Math.Round((a.Tela.W - w) / 2), Y = a.Tela.Y + Math.Round((a.Tela.H - h) / 2) }; a = a with { Camadas = a.Camadas.Mais(c) }; ultima = c.Id;
                // a versão Original é sempre as fotos como chegaram
                if (!novo && Versoes.FirstOrDefault(v => v.Original) is { } v0) v0.Estado = v0.Estado with { Camadas = v0.Estado.Camadas.Mais(c) };
            }
            if (novo) Comecar(a); else Historico.Fazer(a, null); Cair(ultima);
        }
        void Comecar(Composicao a) { Versoes.Clear(); Versoes.Add(new Versao { Nome = "Original", Estado = a, Original = true }); VersaoId = Versoes[0].Id; Historico.Recomecar(a); MudaramVersoes?.Invoke(); }

        public void Por(Camada c)
        {
            if (!Aberto) { var a = new Composicao { Tela = new(0, 0, 1920, 1080) }; Comecar(a); }
            var t = Atual.Tela; if (c.W <= 0) c = c with { X = t.X, Y = t.Y, W = t.W, H = t.H };
            int i = CamadaId == null ? Atual.Camadas.Count : Atual.Onde(CamadaId) + 1; Historico.Fazer(Atual with { Camadas = Atual.Camadas.Por(i, c with { Nome = Livre(c.Nome) }) }, null); Cair(c.Id);
        }
        string Livre(string n) { if (Atual.Camadas.All(c => c.Nome != n)) return n; int i = 2; while (Atual.Camadas.Any(c => c.Nome == $"{n} {i}")) i++; return $"{n} {i}"; }

        public void Duplicar(string id)
        {
            if (Atual.De(id) is not { } c) return; double d = Math.Round(Math.Min(Atual.Tela.W, Atual.Tela.H) * 0.02); var nova = c with { Id = Ids.Novo(), Nome = Livre(c.Nome), Presa = false, FundoDe = null }; if (!Caixa(c).Perto(Atual.Tela, 1)) nova = nova with { X = c.X + d, Y = c.Y + d };
            Historico.Fazer(Atual with { Camadas = Atual.Camadas.Por(Atual.Onde(id) + 1, nova) }, null); Cair(nova.Id);
        }
        public bool Excluir(string id) { int i = Atual.Onde(id); if (i < 0 || Atual.Camadas[i].Presa) return false; Historico.Fazer(Atual with { Camadas = Atual.Camadas.Sem(i) }, null); return true; }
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

        // ------------------------------------------------ o fundo achado pela IA ------------------------------------------------

        /// <summary>Os recortes já feitos: trazer o fundo de volta e tirar de novo não roda a IA outra vez.</summary>
        readonly Dictionary<(string Foto, bool Leve), string> _recortes = new();
        public string Recortada(Camada c, bool leve) => c?.Imagem != null && _recortes.TryGetValue((c.Imagem, leve), out var k) ? k : null;
        public void Recortou(string foto, bool leve, string mapa) => _recortes[(foto, leve)] = mapa;
        public Camada NovoFundo(Camada c) => c == null ? null : Atual.Camadas.FirstOrDefault(x => x.FundoDe == c.Id);
        public UsoDoFundo Uso(Camada c) => c?.SemFundo == null ? UsoDoFundo.Nenhum : c.Fundo == JeitoDoFundo.Desfocar ? UsoDoFundo.Desfocar : NovoFundo(c) != null ? UsoDoFundo.Trocar : UsoDoFundo.Remover;

        /// <summary>
        /// Desfoca, remove ou troca o fundo com o mesmo recorte. Trocar põe uma moldura de cor logo embaixo da foto, no lugar dela: dali em diante
        /// é uma moldura comum, com cor, opacidade e mesclagem, que acompanha a foto.
        /// </summary>
        public void UsarFundo(Camada c, string mapa, UsoDoFundo uso)
        {
            if (Atual.De(c.Id) is not { } agora) return; var n = agora with { SemFundo = uso == UsoDoFundo.Nenhum ? null : mapa ?? agora.SemFundo, Fundo = uso == UsoDoFundo.Desfocar ? JeitoDoFundo.Desfocar : JeitoDoFundo.Remover }; var a = Atual.Com(n); var tem = NovoFundo(agora); _sozinha = false;
            if (uso != UsoDoFundo.Trocar && tem != null) a = a with { Camadas = a.Camadas.Sem(a.Onde(tem.Id)) };
            else if (uso == UsoDoFundo.Trocar && tem == null) a = a with { Camadas = a.Camadas.Por(a.Onde(n.Id), new Camada { Tipo = TipoDeCamada.Cor, Nome = Livre("Fundo novo"), Cor = "#FFFFFF", X = n.X, Y = n.Y, W = n.W, H = n.H, Giro = n.Giro, Raio = n.Raio, FundoDe = n.Id }) };
            Historico.Fazer(a, a.Camadas.Count == Atual.Camadas.Count ? c.Id : null, null, c.Id);
        }
        public void MudarFundoNovo(string chave, Func<Camada, Camada> f) { if (Camada is { } c && NovoFundo(c) is { } n) { _sozinha = false; Historico.Fazer(Atual.Com(f(n)), c.Id, chave); } }
        /// <summary>Uma foto atrás, cobrindo o lugar inteiro sem esticar.</summary>
        public void FotoNoFundo(ImageStore.Ficha f) => MudarFundoNovo(null, n => n with { Tipo = TipoDeCamada.Foto, Imagem = f.Chave, Nome = f.Nome, Recorte = Geometria.Cobrir(f.W, f.H, n.W / n.H) });
        public void CorNoFundo(string cor) => MudarFundoNovo("corDoFundo", n => n with { Tipo = TipoDeCamada.Cor, Cor = cor, Imagem = null, Recorte = Recorte.Inteiro });

        // ------------------------------------------------ desfazer e versões ------------------------------------------------

        public bool PodeDesfazer => Rascunho == null && Historico.PodeDesfazer(Escopo);
        public bool PodeRefazer => Rascunho == null && Historico.PodeRefazer(Escopo);
        public void Desfazer() { if (PodeDesfazer) Historico.Desfazer(Escopo); }
        public void Refazer() { if (PodeRefazer) Historico.Refazer(Escopo); }

        /// <summary>Há alguma edição desde que as fotos chegaram.</summary>
        public bool Sujo => Aberto && (Versoes.Count > 1 || Versoes.FirstOrDefault(v => v.Original)?.Estado is { } o && !o.Equals(Atual));
        public void GuardarVersao() { if (!Aberto) return; int n = Versoes.Count; while (Versoes.Any(x => x.Nome == "Versão " + n)) n++; var v = new Versao { Nome = "Versão " + n, Estado = Atual }; Versoes.Add(v); VersaoId = v.Id; Historico.Fechar(); MudaramVersoes?.Invoke(); }
        public void IrPara(Versao v) { VersaoId = v.Id; if (!v.Estado.Equals(Atual)) { Pegar(Mao.Mover); _sozinha = true; Historico.Trocar(v.Estado); } MudaramVersoes?.Invoke(); }
        public void RenomearVersao(Versao v, string nome) { if (v.Original) return; v.Nome = nome; MudaramVersoes?.Invoke(); }
        public void Batizar(string nome) { if (nome != Atual.Nome) Historico.Fazer(Atual with { Nome = nome }, null); }
        public void ExcluirVersao(Versao v) { if (v.Original) return; Versoes.Remove(v); if (VersaoId == v.Id) VersaoId = null; MudaramVersoes?.Invoke(); }

        // ------------------------------------------------ fechar ------------------------------------------------

        /// <summary>As imagens que nada mais usa saem do disco e da memória.</summary>
        public void Enxugar()
        {
            var uso = new HashSet<string>(); foreach (var c in Historico.Guardados().Concat(Versoes.Select(v => v.Estado)).SelectMany(x => x.Camadas)) { if (c.Imagem != null) uso.Add(c.Imagem); if (c.Original != null) uso.Add(c.Original); if (c.SemFundo != null) uso.Add(c.SemFundo); }
            // um recorte pronto fica enquanto a foto dele ficar
            foreach (var (k, v) in _recortes.ToList()) if (uso.Contains(k.Foto)) uso.Add(v); else _recortes.Remove(k);
            Fotos.Limpar(uso);
        }
        public void Fechar()
        {
            var velha = Fotos; Fotos = new ImageStore(UtiloFotosSettings.NovaSessao()); CamadaId = MascaraId = VersaoId = null; Rascunho = null; Mao = Mao.Mover; Versoes.Clear(); _recortes.Clear(); Apoio.Limpar(); Historico.Recomecar(Composicao.Vazia); velha.Dispose();
            Escolheu?.Invoke(); MudaramVersoes?.Invoke();
        }
    }
}
