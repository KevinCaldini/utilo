using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>Uma lista de pastas ou de roteiros, sempre um cartão de uma linha para cada um.</summary>
    sealed class PaginaDeLista : Pagina
    {
        const int DeUmaVez = 60;        // o resto entra no "Mostrar mais"
        readonly TeletextoView _v; readonly Lugar _l;
        readonly StackPanel _itens = new();
        int _limite = DeUmaVez;
        string _renomeando;             // o roteiro ou a pasta com a caixa do nome aberta

        public PaginaDeLista(TeletextoView v, Lugar l)
        {
            _v = v; _l = l;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition());
            if (l.Tela != Tela.Favoritos)
            {
                bool pastas = l.Tela == Tela.Pastas, dois = l.Tela == Tela.Inicio;
                var acoes = Peca.Colunas(dois ? new[] { "*", "8", "*" } : new[] { "*" }); acoes.Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro);
                if (!pastas) acoes.Children.Add(Botao("Novo roteiro", "\uE710", "AccentPill", () => _v.Novo(l.Id)));
                if (pastas || dois) acoes.Children.Add(Peca.Na(Botao("Nova pasta", "\uE8F4", pastas ? "AccentPill" : "Pill", NovaPasta), dois ? 2 : 0));
                Children.Add(acoes);
            }
            var s = Pecas.Rolagem(_itens); SetRow(s, 1); Children.Add(s);
            Refazer();
        }

        static Button Botao(string texto, string glifo, string estilo, Action a) { var b = PecasDoPainel.Botao(texto, glifo, a, estilo); b.Height = 34; return b; }

        void NovaPasta()
        {
            _renomeando = TeletextoStore.CriarPasta().Id;
            if (_l.Tela == Tela.Inicio) _v.DepoisDoClique(Refazer);
        }

        public override bool Escapar() { if (_renomeando == null) return false; _renomeando = null; Refazer(); return true; }
        public override void Sair() { if (_renomeando != null && Keyboard.FocusedElement is TextBox) Keyboard.ClearFocus(); }

        public override void Refazer()
        {
            // a caixa com o foco guarda o que foi digitado antes de sair de cena
            _itens.Children.Clear();
            int resta = _limite;
            void Roteiros(IEnumerable<Roteiro> quais) { foreach (var r in quais) { if (resta-- <= 0) return; _itens.Children.Add(Cartao(r)); } }
            switch (_l.Tela)
            {
                case Tela.Inicio:
                    // as pastas por uso: a do roteiro mexido por último primeiro. As vazias ficam embaixo, para não sumirem daqui
                    foreach (var (p, dela) in TeletextoStore.Pastas.Select(p => (p, TeletextoStore.De(p.Id).ToList())).OrderByDescending(x => x.p.Id == _renomeando).ThenByDescending(x => x.Item2.Count == 0 ? DateTime.MinValue : x.Item2[0].Editado))
                    {
                        if (resta <= 0) break;
                        _itens.Children.Add(Cartao(p)); if (p.Id == _renomeando) _itens.Children.Add(Ficha(p));
                        foreach (var r in dela) { if (resta-- <= 0) break; var c = Cartao(r); c.Margin = new Thickness(20, 0, 0, Tokens.Respiro); _itens.Children.Add(c); }
                    }
                    var avulsos = TeletextoStore.De(null).ToList();
                    if (avulsos.Count > 0 && resta > 0) { if (TeletextoStore.Pastas.Count > 0) _itens.Children.Add(Titulo("Fora de pasta")); Roteiros(avulsos); }
                    break;
                case Tela.Pastas:
                    foreach (var p in TeletextoStore.Pastas.OrderByDescending(p => p.Id == _renomeando).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)) { _itens.Children.Add(Cartao(p)); if (p.Id == _renomeando) _itens.Children.Add(Ficha(p)); }
                    break;
                case Tela.Roteiros: Roteiros(TeletextoStore.De(null)); break;
                case Tela.Pasta: Roteiros(TeletextoStore.De(_l.Id)); break;
                case Tela.Favoritos: Roteiros(TeletextoStore.Roteiros.Where(r => r.Favorito).OrderByDescending(r => r.Editado)); break;
            }
            if (_itens.Children.Count == 0) _itens.Children.Add(Vazio());
            else if (resta < 0 || resta == 0 && Total() > _limite) { var mais = Botao("Mostrar mais", null, "Pill", () => { _limite += DeUmaVez; _v.DepoisDoClique(Refazer); }); _itens.Children.Add(mais); }
            // 8 px entre os cartões, e nenhum a mais embaixo do último
            if (_itens.Children[^1] is FrameworkElement ultimo) ultimo.Margin = new Thickness(ultimo.Margin.Left, ultimo.Margin.Top, ultimo.Margin.Right, 0);
        }

        int Total() => _l.Tela switch { Tela.Inicio => TeletextoStore.Roteiros.Count, Tela.Roteiros => TeletextoStore.De(null).Count(), Tela.Pasta => TeletextoStore.De(_l.Id).Count(), Tela.Favoritos => TeletextoStore.Roteiros.Count(r => r.Favorito), _ => 0 };

        static TextBlock Titulo(string t) { var s = PecasDoPainel.Secao(t); s.Margin = new Thickness(6, 4, 0, Tokens.Respiro); return s; }

        FrameworkElement Vazio()
        {
            var (glifo, texto) = _l.Tela switch { Tela.Pastas => ("\uE8B7", "Nenhuma pasta"), Tela.Favoritos => ("\uE734", "Nenhum favorito"), Tela.Roteiros => ("\uE8A5", "Nenhum roteiro fora de pasta"), _ => ("\uE8A5", "Nenhum roteiro") };
            var s = new StackPanel { Margin = new Thickness(0, 120, 0, 0) };
            s.Children.Add(PecasDoPainel.Glifo(glifo, 34, Peca.Cor("#8A8A8A")));
            var t = Peca.Texto(texto, 13, "#A8A8A8"); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 12, 0, 0); s.Children.Add(t);
            return s;
        }

        // ---------------- cartões ----------------

        FrameworkElement Cartao(Pasta p)
        {
            var g = Peca.Colunas("28", "*", "Auto", "Auto");
            g.Children.Add(Pecas.Icone("\uE8D5", 17, Peca.Fixa(Paleta.De(p.Cor)), p.Id));
            var nome = Peca.Texto(p.Nome); nome.FontWeight = FontWeights.SemiBold; nome.Margin = new Thickness(0, 0, 8, 1); g.Children.Add(Peca.Na(nome, 1));
            int n = TeletextoStore.De(p.Id).Count();
            g.Children.Add(Peca.Na(Peca.Texto(n == 1 ? "1 roteiro" : n + " roteiros", 12, "#A8A8A8"), 2));
            Border c = null;
            IEnumerable<MenuDeContexto.Item> Menu() => new MenuDeContexto.Item[]
            {
                new("\uE710", "Novo roteiro aqui", () => _v.Novo(p.Id)),
                new("\uE70F", "Nome e cor", () => { _renomeando = p.Id; Refazer(); }),
                new("\uE74D", "Excluir pasta", () => _v.Excluir(p), true, true),
            };
            var mais = Pecas.Discreto("\uE712", "Mais opções", () => MenuDeContexto.Abrir(c, Menu())); mais.Margin = new Thickness(6, 0, 0, 0); g.Children.Add(Peca.Na(mais, 3));
            c = Pecas.Cartao(g, () => _v.Ir(new Lugar(Tela.Pasta, p.Id)), Menu, mais);
            System.Windows.Automation.AutomationProperties.SetName(c, "Pasta " + p.Nome);
            return c;
        }

        /// <summary>O nome e a cor da pasta, abertos embaixo dela na própria lista. Cada mudança já vale.</summary>
        FrameworkElement Ficha(Pasta p)
        {
            var s = new StackPanel();
            var caixa = Pecas.Nome(p.Nome, t => TeletextoStore.Renomear(p, t, false), () => { _renomeando = null; _v.DepoisDoClique(Refazer); });
            s.Children.Add(Peca.ComNome("Nome", caixa));
            var cores = new CoresDoPerfil(Paleta.De(p.Cor), c =>
            {
                TeletextoStore.Pintar(p, c, false);
                foreach (var i in Pecas.Icones(_itens, p.Id)) i.Foreground = Peca.Fixa(c);
            });
            var cor = Peca.ComNome("Cor", cores); cor.Margin = new Thickness(0, 12, 0, 0); s.Children.Add(cor);
            var pronto = Botao("Pronto", null, "AccentPill", () => { TeletextoStore.Renomear(p, caixa.Text, false); _renomeando = null; _v.DepoisDoClique(Refazer); }); pronto.Margin = new Thickness(0, 12, 0, 0); pronto.HorizontalAlignment = HorizontalAlignment.Right; pronto.MinWidth = 96;
            s.Children.Add(pronto);
            return new Border { Child = s, Padding = Tokens.CartaoPadding, Margin = new Thickness(0, 0, 0, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao, Background = Peca.Cor("#0FFFFFFF") };
        }

        FrameworkElement Cartao(Roteiro r)
        {
            var pasta = TeletextoStore.Pasta(r.Pasta);
            var g = Peca.Colunas("28", "*", "Auto", "Auto", "Auto", "Auto");
            g.Children.Add(Pecas.Icone("\uE8A5", 15, pasta == null ? Peca.Cor("#A8A8A8") : Peca.Fixa(Paleta.De(pasta.Cor)), r.Pasta));
            if (_renomeando == r.Id) { var caixa = Pecas.Nome(r.Nome, t => TeletextoStore.Renomear(r, t), () => { if (_renomeando != r.Id) return; _renomeando = null; _v.DepoisDoClique(Refazer); }, true); caixa.Height = 28; caixa.Padding = new Thickness(8, 2, 8, 3); caixa.Margin = new Thickness(-8, 0, 8, 0); g.Children.Add(Peca.Na(caixa, 1)); }
            else { var nome = Peca.Texto(r.Nome); nome.Margin = new Thickness(0, 0, 8, 1); nome.ToolTip = r.Nome.Length > 30 ? r.Nome : null; g.Children.Add(Peca.Na(nome, 1)); }
            var data = Peca.Texto(Pecas.Quando(r.Editado), 11.5, "#A8A8A8"); data.Margin = new Thickness(0, 0, 6, 1); g.Children.Add(Peca.Na(data, 2));
            Border c = null;
            IEnumerable<MenuDeContexto.Item> Menu() => new MenuDeContexto.Item[]
            {
                new(r.Favorito ? "\uE8D9" : "\uE734", r.Favorito ? "Tirar dos Favoritos" : "Favoritar", () => TeletextoStore.Favoritar(r)),
                new(r.Fixado ? "\uE77A" : "\uE718", r.Fixado ? "Tirar dos Fixados" : "Fixar", () => TeletextoStore.Fixar(r)),
                new("\uE70F", "Renomear", () => { _renomeando = r.Id; Refazer(); }),
                new("\uE8DE", "Mover para a pasta", () => _v.Ir(new Lugar(Tela.Mover, r.Id))),
                new("\uE74D", "Excluir roteiro", () => _v.Excluir(r), true, true),
            };
            var estrela = Pecas.Discreto(r.Favorito ? "\uE735" : "\uE734", r.Favorito ? "Tirar dos Favoritos" : "Favoritar", () => TeletextoStore.Favoritar(r), r.Favorito);
            var alfinete = Pecas.Discreto(r.Fixado ? "\uE840" : "\uE718", r.Fixado ? "Tirar dos Fixados" : "Fixar", () => TeletextoStore.Fixar(r), r.Fixado);
            var mais = Pecas.Discreto("\uE712", "Mais opções", () => MenuDeContexto.Abrir(c, Menu()));
            int i = 3; foreach (var b in new[] { estrela, alfinete, mais }) { b.Margin = new Thickness(i == 3 ? 0 : 2, 0, 0, 0); g.Children.Add(Peca.Na(b, i++)); }
            c = Pecas.Cartao(g, () => { if (_renomeando != r.Id) _v.Ir(new Lugar(Tela.Editor, r.Id)); }, Menu, r.Favorito ? null : estrela, r.Fixado ? null : alfinete, mais);
            System.Windows.Automation.AutomationProperties.SetName(c, "Roteiro " + r.Nome);
            return c;
        }
    }

    /// <summary>Para qual pasta vai o roteiro.</summary>
    sealed class PaginaDeMover : Pagina
    {
        public PaginaDeMover(TeletextoView v, Roteiro r)
        {
            var itens = new StackPanel();
            void Uma(string id, string nome, Brush cor)
            {
                bool aqui = r.Pasta == id;
                var g = Peca.Colunas("28", "*", "Auto");
                g.Children.Add(Pecas.Icone(id == null ? "\uE8A5" : "\uE8D5", id == null ? 15 : 17, cor, null));
                var t = Peca.Texto(nome); t.Margin = new Thickness(0, 0, 8, 1); g.Children.Add(Peca.Na(t, 1));
                if (aqui) g.Children.Add(Peca.Na(PecasDoPainel.Glifo("\uE73E", 13, Peca.Cor("#4CC2FF")), 2));
                itens.Children.Add(Pecas.Cartao(g, () => { if (!aqui) TeletextoStore.Mover(r, id); v.Voltar(); }, null));
            }
            Uma(null, "Fora de pasta", Peca.Cor("#A8A8A8"));
            foreach (var p in TeletextoStore.Pastas.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)) Uma(p.Id, p.Nome, Peca.Fixa(Paleta.De(p.Cor)));
            var nova = PecasDoPainel.Botao("Nova pasta", "\uE8F4", () => { TeletextoStore.Mover(r, TeletextoStore.CriarPasta().Id); v.Voltar(); }); nova.Height = 34; itens.Children.Add(nova);
            Children.Add(Pecas.Rolagem(itens));
        }
    }

    /// <summary>As peças das listas daqui.</summary>
    static class Pecas
    {
        /// <summary>A página que rola, com 8 px dos quatro lados (CLAUDE.md, "Regra dos 8 px").</summary>
        public static ScrollViewer Rolagem(FrameworkElement pagina, double emCima = 0)
        {
            pagina.Margin = new Thickness(Tokens.Respiro, emCima, Tokens.Respiro, Tokens.Respiro); RecorteArredondado.SetEmCima(pagina, true);
            var s = new ScrollViewer { Content = pagina, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            s.SetResourceReference(FrameworkElement.StyleProperty, "OverlayScroll8");
            return s;
        }

        /// <summary>O cartão de uma linha. Os botões discretos aparecem com o mouse em cima.</summary>
        public static Border Cartao(UIElement dentro, Action abrir, Func<IEnumerable<MenuDeContexto.Item>> menu, params Button[] discretos)
        {
            var b = new Border { Child = dentro, Height = 40, Padding = new Thickness(12, 0, 6, 0), Margin = new Thickness(0, 0, 0, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao };
            Peca.Clicavel(b, () => "#0FFFFFFF", "#1AFFFFFF", abrir);
            if (menu != null) b.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, menu()); };
            var some = discretos.Where(d => d != null).ToArray();
            void Ver(double o) { foreach (var d in some) d.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(o, Hover.Duracao)); }
            foreach (var d in some) d.Opacity = 0;
            b.MouseEnter += (_, __) => Ver(1); b.MouseLeave += (_, __) => Ver(0);
            return b;
        }

        public static Button Discreto(string glifo, string dica, Action a, bool aceso = false)
        {
            var b = Peca.BotaoDeIcone(glifo, 13, dica, a);
            System.Windows.Automation.AutomationProperties.SetName(b, dica);
            if (aceso) ((TextBlock)b.Content).Foreground = Peca.Cor("#4CC2FF");
            return b;
        }

        /// <summary>O ícone com a cor da pasta. O dono diz de que pasta é a cor, para trocá-la sem refazer a lista.</summary>
        public static TextBlock Icone(string glifo, double tamanho, Brush cor, string dono)
        {
            var t = PecasDoPainel.Glifo(glifo, tamanho, cor); t.HorizontalAlignment = HorizontalAlignment.Left; t.Uid = dono ?? "";
            return t;
        }

        public static IEnumerable<TextBlock> Icones(Panel lista, string dono) =>
            lista.Children.OfType<Border>().Select(b => b.Child).OfType<Grid>().SelectMany(g => g.Children.OfType<TextBlock>()).Where(t => t.Uid == dono);

        /// <summary>A caixa de um nome, já com ele escolhido. Enter ou sair dela guarda.</summary>
        public static TextBox Nome(string nome, Action<string> guardar, Action fim, bool terminaAoSair = false)
        {
            var c = new TextBox { Text = nome, MaxLength = 120, Height = 36 };
            c.SetResourceReference(FrameworkElement.StyleProperty, "FieldBox");
            System.Windows.Automation.AutomationProperties.SetName(c, "Nome");
            c.Loaded += (_, __) => { c.Focus(); c.SelectAll(); };
            c.LostKeyboardFocus += (_, __) => { guardar(c.Text); if (terminaAoSair) fim(); };
            c.PreviewKeyDown += (_, e) => { if (e.Key != Key.Enter) return; e.Handled = true; guardar(c.Text); fim(); };
            return c;
        }

        public static string Quando(DateTime d)
        {
            var dias = (DateTime.Today - d.Date).Days;
            return dias <= 0 ? d.ToString("HH:mm", Ritmo.Cultura) : dias == 1 ? "Ontem" : d.ToString(d.Year == DateTime.Today.Year ? "d 'de' MMM" : "dd/MM/yyyy", Ritmo.Cultura).TrimEnd('.');
        }
    }
}
