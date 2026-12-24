using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.Sound
{
    /// <summary>As páginas do mixer: a do Modo Simples, a dos Favoritos e a de cada categoria.</summary>
    abstract class Pagina : Grid
    {
        protected readonly SoundView V;
        protected Pagina(SoundView v) { V = v; }

        /// <summary>Cartões que estão à mostra nesta página.</summary>
        public abstract IEnumerable<Cartao> Cartoes { get; }
        public virtual void Refazer() { }
        public virtual void Entrar(Canal c) { }
        public virtual void Sair(Canal c) { }

        public static Pagina Simples(SoundView v) => new PaginaSimples(v);
        public static Pagina Favoritos(SoundView v) => new PaginaFavoritos(v);
        public static Pagina Categoria(SoundView v, TipoCanal t) => new PaginaCategoria(v, t);

        /// <summary>Altura dos cartões nas páginas que rolam (no Modo Simples eles dividem a altura da janela).</summary>
        const double AlturaDaEntrada = 304, AlturaDaSaida = 272, AlturaDoDeck = 324;

        protected Cartao Novo(Canal c, bool solto = false)
        {
            Cartao n = c.Tipo switch
            {
                TipoCanal.Entrada => new CartaoEntrada(V, c),
                TipoCanal.Virtual => new CartaoVirtual(V, c),
                TipoCanal.Deck => new CartaoDeck(V, c),
                _ => new CartaoSaida(V, c),
            };
            if (!solto) n.Height = Altura(c.Tipo);
            return n;
        }

        /// <summary>O cartão "Adicionar novo", do tamanho dos outros da categoria. Só nas páginas de categoria.</summary>
        CartaoNovo Mais(TipoCanal t) => new(t, () => V.Adicionar(t)) { Height = Altura(t) };
        static double Altura(TipoCanal t) => t switch { TipoCanal.Saida => AlturaDaSaida, TipoCanal.Deck => AlturaDoDeck, _ => AlturaDaEntrada };
        /// <summary>Quantos cartões cabem lado a lado: a saída e o deck ocupam as duas colunas.</summary>
        static int Lado(TipoCanal t) => t is TipoCanal.Saida or TipoCanal.Deck ? 1 : 2;
        static bool Cabe(TipoCanal t) => Store.Mesa.De(t).Count() < Mesa.Limite;

        internal static (string Icone, string Nome) Rotulo(TipoCanal t) => t switch
        {
            TipoCanal.Entrada => (Icone.Microfone, "Dispositivo de Entrada"),
            TipoCanal.Virtual => (Icone.Virtual, "Entrada Virtual"),
            TipoCanal.Deck => (Icone.Deck, "Entrada de Stream Deck Virtual"),
            _ => (Icone.Saida, "Dispositivo de Saída"),
        };

        protected static Grid Cabecalho(TipoCanal t, params UIElement[] botoes)
        {
            var (ic, nome) = Rotulo(t);
            var g = Kit.Colunas("*", "Auto");
            g.Height = 28; g.Margin = new Thickness(2, 0, 2, 8);
            var i = Kit.Glifo(ic, 14); i.Margin = new Thickness(0, 0, 9, 0);
            g.Children.Add(Kit.Fila(i, new TextBlock { Text = nome, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }));
            g.Children.Add(Kit.Em(Kit.Fila(botoes), 1));
            return g;
        }

        protected static ScrollViewer Rolagem(StackPanel conteudo)
        {
            conteudo.Margin = new Thickness(12, 0, 12, 0);
            // os medidores se mexem o tempo todo: a página não vira imagem durante a rolagem
            SmoothWheel.SetNoCache(conteudo, true);
            return Kit.Estilo(new ScrollViewer { Content = conteudo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }, "OverlayScroll");
        }

        // ---------------- Modo Simples ----------------

        /// <summary>
        /// E1, EV1 e S1 dividem a altura da janela, sem rolar. O EDV1, que também funciona neste modo, vem logo abaixo deles.
        /// </summary>
        sealed class PaginaSimples : Pagina
        {
            const double Vao = 6, Embaixo = 12;     // o respiro que o recorte da rolagem já reserva
            readonly Cartao[] _c;
            public PaginaSimples(SoundView v) : base(v)
            {
                _c = new[] { "E1", "EV1", "S1" }.Select(id => Novo(Store.Mesa.Achar(id), true)).Append(Novo(Store.Mesa.Achar("EDV1"))).ToArray();
                var g = new Grid();
                foreach (var h in new[] { new GridLength(0.92, GridUnitType.Star), new GridLength(Vao), new GridLength(1, GridUnitType.Star) }) g.RowDefinitions.Add(new RowDefinition { Height = h });
                g.RowDefinitions[0].MinHeight = AlturaDaEntrada;     // o mini-player precisa caber
                foreach (var w in new[] { new GridLength(1, GridUnitType.Star), new GridLength(Vao), new GridLength(1, GridUnitType.Star) }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
                g.Children.Add(_c[0]); g.Children.Add(Kit.Em(_c[1], 2)); g.Children.Add(Kit.Em(_c[2], 0, 2));
                SetColumnSpan(_c[2], 3);
                _c[3].Margin = new Thickness(0, Vao, 0, 0);
                var tudo = new StackPanel(); tudo.Children.Add(g); tudo.Children.Add(_c[3]);
                var rola = Rolagem(tudo);
                rola.SizeChanged += (_, e) => { if (e.HeightChanged) g.Height = Math.Max(AlturaDaEntrada + Vao + AlturaDaSaida, e.NewSize.Height - Embaixo); };
                Children.Add(rola);
            }
            public override IEnumerable<Cartao> Cartoes => _c;
        }

        // ---------------- uma categoria: todos os cartões, com "+" ----------------

        sealed class PaginaCategoria : Pagina
        {
            readonly DuasColunas _grade;
            readonly ScrollViewer _rola;
            readonly TipoCanal _t;
            readonly CartaoNovo _mais;

            public PaginaCategoria(SoundView v, TipoCanal t) : base(v)
            {
                _t = t;
                _grade = new DuasColunas { Colunas = Lado(t) };
                foreach (var c in Store.Mesa.De(t)) _grade.Children.Add(Novo(c));
                _mais = Mais(t);
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition());
                var cab = Cabecalho(t); cab.Margin = new Thickness(14, 0, 14, 8);
                Children.Add(cab);
                var s = new StackPanel(); s.Children.Add(_grade);
                _rola = Rolagem(s);
                Children.Add(Kit.Em(_rola, 0, 1));
                Limite();
            }

            /// <summary>"Adicionar novo" vem depois do último cartão; no limite, sai.</summary>
            void Limite()
            {
                bool esta = _grade.Children.Contains(_mais), cabe = Cabe(_t);
                if (cabe && !esta) _grade.Children.Add(_mais); else if (!cabe && esta) _grade.Children.Remove(_mais);
            }

            public override IEnumerable<Cartao> Cartoes => _grade.Children.OfType<Cartao>();

            public override void Entrar(Canal c)
            {
                // o número livre pode estar no meio (E2 apagado e criado de novo)
                int i = Cartoes.Count(x => x.C.Numero < c.Numero);
                var n = Novo(c);
                _mais.Deslizar(() => { _grade.Children.Insert(i, n); Limite(); });
                n.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
                // criado no fim: mostra ele e o "Adicionar novo", que ainda está deslizando para o lugar
                bool ultimo = i == Cartoes.Count() - 1;
                Dispatcher.BeginInvoke(() => { if (ultimo) _rola.ScrollToEnd(); else n.BringIntoView(); }, System.Windows.Threading.DispatcherPriority.Loaded);
            }

            public override void Sair(Canal c)
            {
                if (Cartoes.FirstOrDefault(x => x.C == c) is not { } alvo) return;
                _mais.Deslizar(() => { _grade.Children.Remove(alvo); Limite(); });
            }
        }

        // ---------------- favoritos: até duas linhas por categoria, com setas para o lado ----------------

        sealed class PaginaFavoritos : Pagina
        {
            readonly StackPanel _tudo = new();
            readonly List<Secao> _secoes = new();

            public PaginaFavoritos(SoundView v) : base(v) { Children.Add(Rolagem(_tudo)); Refazer(); }

            public override void Refazer()
            {
                var antes = _secoes.ToDictionary(s => s.Tipo, s => s.Pagina);
                _secoes.Clear(); _tudo.Children.Clear();
                foreach (var t in SoundView.Categorias)
                {
                    var c = Store.Mesa.De(t).Where(x => x.Favorito).ToList();
                    if (c.Count == 0) continue;
                    var s = new Secao(this, t, c, antes.TryGetValue(t, out int p) ? p : 0) { Margin = new Thickness(0, _secoes.Count == 0 ? 0 : 10, 0, 0) };
                    _secoes.Add(s); _tudo.Children.Add(s);
                }
                if (_secoes.Count == 0)
                    _tudo.Children.Add(Kit.Texto("Nenhum favorito", "Hint"));
            }

            public override IEnumerable<Cartao> Cartoes => _secoes.SelectMany(s => s.Cartoes);

            sealed class Secao : StackPanel
            {
                readonly PaginaFavoritos _p;
                readonly List<Canal> _canais;
                readonly Palco _palco = new();
                readonly DuasColunas[] _paginas;
                readonly Button _antes, _depois;
                readonly int _porPagina;
                public TipoCanal Tipo { get; }
                public int Pagina { get; private set; }

                public Secao(PaginaFavoritos p, TipoCanal t, List<Canal> canais, int pagina)
                {
                    _p = p; Tipo = t; _canais = canais;
                    _porPagina = 2 * Lado(t);
                    _paginas = new DuasColunas[(canais.Count + _porPagina - 1) / _porPagina];
                    _antes = Kit.Botao("BotaoSeta", Kit.Glifo(Icone.Antes, 11), "Anteriores", () => Virar(-1));
                    _depois = Kit.Botao("BotaoSeta", Kit.Glifo(Icone.Depois, 11), "Próximos", () => Virar(1));
                    var cab = Cabecalho(t, _antes, _depois);
                    if (_paginas.Length == 1) _antes.Visibility = _depois.Visibility = Visibility.Collapsed;
                    Children.Add(cab); Children.Add(_palco);
                    Pagina = Math.Min(pagina, _paginas.Length - 1);
                    Mostrar(0);
                }

                DuasColunas Fazer(int i)
                {
                    var g = new DuasColunas { Colunas = Lado(Tipo), VerticalAlignment = VerticalAlignment.Top };
                    foreach (var c in _canais.Skip(i * _porPagina).Take(_porPagina)) g.Children.Add(_p.Novo(c));
                    return g;
                }

                void Virar(int d) { Pagina = Math.Clamp(Pagina + d, 0, _paginas.Length - 1); Suspensa.Fechar(); Mostrar(d); foreach (var c in Cartoes) c.Atualizar(); }

                void Mostrar(int dir)
                {
                    _antes.IsEnabled = Pagina > 0; _depois.IsEnabled = Pagina < _paginas.Length - 1;
                    // a altura fica a da primeira página: a última, com menos cartões, não puxa o resto para cima
                    if (_paginas.Length > 1 && _palco.ActualHeight > 0) _palco.MinHeight = Math.Max(_palco.MinHeight, _palco.ActualHeight);
                    _palco.Trocar(_paginas[Pagina] ??= Fazer(Pagina), dir);
                }

                public IEnumerable<Cartao> Cartoes => _paginas[Pagina].Children.OfType<Cartao>();
            }
        }
    }
}
