using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Docs
{
    enum Ferramenta { Nenhuma, Alinhar, Ocr, Assinar, Texto }

    /// <summary>
    /// O estado da mesa: as páginas, qual está à vista e o que se faz com elas. Não conhece a tela; ela ouve os eventos. Pesa pouco e continua
    /// aqui com a janela fechada, então reabrir volta ao mesmo ponto.
    /// </summary>
    sealed class UtiloDocsViewModel
    {
        readonly List<Pagina> _paginas = new();
        Pagina _atual;
        CancellationTokenSource _le;

        public IReadOnlyList<Pagina> Paginas => _paginas;
        public Pagina Atual => _atual;
        public int Indice => _paginas.IndexOf(_atual);
        static Preferencias P => UtiloDocsSettings.Valor;

        /// <summary>Entraram, saíram ou trocaram de lugar páginas.</summary>
        public event Action FilaMudou;
        /// <summary>Outra página está à vista.</summary>
        public event Action TrocouDePagina;
        /// <summary>A imagem da página precisa ser refeita. Verdadeiro: a pessoa ainda está arrastando.</summary>
        public event Action<bool> ImagemMudou;
        /// <summary>O texto, as assinaturas ou o alinhamento de uma página mudaram (pontinhos da tira, painéis).</summary>
        public event Action<Pagina> Mudou;

        // ---------------- fila ----------------

        /// <summary>Põe no fim da fila e mostra a primeira das novas.</summary>
        public void Juntar(IReadOnlyList<Pagina> novas, bool mostrar)
        {
            if (novas.Count == 0) return;
            foreach (var p in novas) { p.Filtro = p.EhPdf ? Filtro.Original : P.FiltroDasFotos; p.Guardar(); }
            _paginas.AddRange(novas);
            FilaMudou?.Invoke();
            if (mostrar || _atual == null) Ir(novas.FirstOrDefault(p => p.Erro == null) ?? novas[0]);
        }

        public void Ir(Pagina p) { if (p == _atual) return; _atual = p; TrocouDePagina?.Invoke(); }
        public void Andar(int passo) { int i = Indice + passo; if (i >= 0 && i < _paginas.Count) Ir(_paginas[i]); }

        public void Remover(Pagina p)
        {
            int i = _paginas.IndexOf(p); if (i < 0) return;
            _paginas.RemoveAt(i);
            bool era = p == _atual;
            if (era) _atual = _paginas.Count == 0 ? null : _paginas[Math.Min(i, _paginas.Count - 1)];
            FilaMudou?.Invoke();
            if (era) TrocouDePagina?.Invoke();
        }

        /// <summary>Tira de uma vez todas as páginas de um arquivo (nulo: tudo, de volta à tela de abrir).</summary>
        public void RemoverArquivo(string arquivo)
        {
            PararLeitura();
            int i = _paginas.FindIndex(p => Mesmo(p, arquivo)), quantas = _paginas.RemoveAll(p => Mesmo(p, arquivo)); if (quantas == 0) return;
            _atual = _paginas.Contains(_atual) ? _atual : _paginas.Count == 0 ? null : _paginas[Math.Min(i, _paginas.Count - 1)];
            FilaMudou?.Invoke(); TrocouDePagina?.Invoke();
        }
        static bool Mesmo(Pagina p, string arquivo) => arquivo == null || p.Arquivo.Equals(arquivo, StringComparison.OrdinalIgnoreCase);

        /// <summary>As páginas abertas de um arquivo.</summary>
        public List<Pagina> Do(string arquivo) => _paginas.Where(p => Mesmo(p, arquivo)).ToList();

        /// <summary>Desfaz a remoção: a página volta ao lugar dela, como estava.</summary>
        public void Devolver(Pagina p, int onde) { if (_paginas.Contains(p)) return; _paginas.Insert(Math.Min(onde, _paginas.Count), p); FilaMudou?.Invoke(); Ir(p); }

        public void Mover(Pagina p, int lado)
        {
            int i = _paginas.IndexOf(p), j = i + lado;
            if (i < 0 || j < 0 || j >= _paginas.Count) return;
            (_paginas[i], _paginas[j]) = (_paginas[j], _paginas[i]);
            FilaMudou?.Invoke();
        }

        // ---------------- imagem ----------------

        public void Mexeram(Pagina p) => Mudou?.Invoke(p);
        public void Cantos(bool soltou) { ImagemMudou?.Invoke(!soltou); if (soltou) Mudou?.Invoke(_atual); }

        public void Girar(int quartos) { if (_atual is not { Erro: null } p) return; p.Girar(quartos); ImagemMudou?.Invoke(false); Mudou?.Invoke(p); }
        public void Filtrar(Filtro f) { if (_atual == null || _atual.Filtro == f) return; _atual.Filtro = f; ImagemMudou?.Invoke(false); Mudou?.Invoke(_atual); }
        public void Luz(double brilho, double contraste) { if (_atual == null) return; _atual.Brilho = brilho; _atual.Contraste = contraste; ImagemMudou?.Invoke(true); }

        public void Resetar()
        {
            if (_atual is not { } p) return;
            p.Girar(-p.Giro);
            p.Cantos = Pagina.Inteira; p.MudouForma(); p.Brilho = p.Contraste = 0;
            p.Filtro = p.EhPdf ? Filtro.Original : P.FiltroDasFotos;
            // com a opção ligada a página abre com as bordas já achadas: é para lá que ela volta
            p.Procurada = false;
            Mudou?.Invoke(p);
        }

        public void FiltroEmTodas()
        {
            if (_atual is not { } a) return;
            foreach (var p in _paginas) if (p != a) { p.Filtro = a.Filtro; p.Brilho = a.Brilho; p.Contraste = a.Contraste; Mudou?.Invoke(p); }
        }

        // ---------------- texto ----------------

        public bool Lendo => _le != null;
        public event Action LeituraMudou;
        /// <summary>Página em que a leitura está e quantas são.</summary>
        public (int Feitas, int Total) Andamento { get; private set; }

        public void PararLeitura() => _le?.Cancel();

        /// <summary>Lê o texto das páginas pedidas. Devolve o que deu errado (nulo: nada). Texto corrigido à mão nas páginas lidas dá lugar ao novo.</summary>
        public async Task<string> Ler(IReadOnlyList<Pagina> quais, string idioma)
        {
            if (_le != null) return null;
            var c = _le = new CancellationTokenSource(); string erro = null; int falhas = 0;
            Andamento = (0, quais.Count); LeituraMudou?.Invoke();
            try
            {
                for (int i = 0; i < quais.Count; i++)
                {
                    var p = quais[i];
                    if (p.Erro == null)
                        try
                        {
                            Ajuste a; Leitura l;
                            // mudou de forma no meio da leitura (alguém arrastou um canto): lê de novo
                            do { (a, l) = await LerUma(p, idioma, c.Token); } while (!a.Cantos.SequenceEqual(p.Cantos) || a.Giro != p.Giro);
                            p.Leitura = l; p.TextoEditado = null;
                            Mudou?.Invoke(p);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { falhas++; erro = DocumentLoader.Traduzir(ex, p.Arquivo); }
                    Andamento = (i + 1, quais.Count); LeituraMudou?.Invoke();
                }
            }
            catch (OperationCanceledException) { }
            finally { _le = null; c.Dispose(); LeituraMudou?.Invoke(); }
            return falhas > 1 ? $"{falhas} páginas não puderam ser lidas." : erro;
        }

        static async Task<(Ajuste, Leitura)> LerUma(Pagina p, string idioma, CancellationToken fim)
        {
            using var foto = await DocumentLoader.Abrir(p, 0, fim);
            await DocumentPipeline.Procurar(p, foto, fim);
            var a = p.Ajuste;
            using var reta = await Task.Run(() => PerspectiveService.Endireitar(foto, a.Cantos, a.Giro), fim);
            return (a, await Ocr.Ler(reta, idioma, fim));
        }
    }
}
