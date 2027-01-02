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
    /// <summary>
    /// Uma lista de pastas ou de roteiros, em linhas ou em cartões quadrados, quatro por linha (Ajustes.Grade). Arrastar um roteiro até uma pasta o leva para lá (Arraste).
    /// </summary>
    sealed class PaginaDeLista : Pagina
    {
        const int DeUmaVez = 60;        // o resto entra no "Mostrar mais"
        readonly TeletextoView _v; readonly Lugar _l;
        readonly StackPanel _itens = new(); readonly Arraste _arraste;
        readonly List<TextBlock> _icones = new();       // com a cor da pasta, para trocá-la sem refazer a lista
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
                if (!pastas) acoes.Children.Add(Botao("Novo roteiro", Simbolo.Mais, "AccentPill", () => _v.Novo(l.Id)));
                if (pastas || dois) acoes.Children.Add(Peca.Na(Botao("Nova pasta", "\uE8F4", pastas ? "AccentPill" : "Pill", NovaPasta), dois ? 2 : 0));
                Children.Add(acoes);
            }
            var s = Pecas.Rolagem(_itens); SetRow(s, 1); Children.Add(s);
            _arraste = new Arraste(this, s);
            Refazer();
        }

        static Button Botao(string texto, string glifo, string estilo, Action a) { var b = PecasDoPainel.Botao(texto, glifo, a, estilo); b.Height = 34; return b; }

        void NovaPasta()
        {
            _renomeando = TeletextoStore.CriarPasta().Id;
            if (_l.Tela == Tela.Inicio) _v.DepoisDoClique(Refazer);
        }

        public override bool Escapar() { if (_arraste.Parar()) return true; if (_renomeando == null) return false; _renomeando = null; Refazer(); return true; }
        public override void Sair() { _arraste.Parar(); if (_renomeando != null && Keyboard.FocusedElement is TextBox) Keyboard.ClearFocus(); }

        public override void Refazer()
        {
            // a caixa com o foco guarda o que foi digitado antes de sair de cena
            _arraste.Parar(); _arraste.Alvos.Clear(); _icones.Clear(); _itens.Children.Clear();
            int resta = _limite; bool grade = TeletextoStore.Ajustes.Grade;
            var pastas = TeletextoStore.Pastas.OrderByDescending(p => p.Id == _renomeando);
            void Pastas(IEnumerable<Pasta> quais)
            {
                // na grade, a ficha da pasta abre embaixo da linha de cartões dela
                foreach (var linha in quais.Chunk(grade ? Pecas.PorLinha : 1))
                {
                    Por(linha.Select(Cartao).ToArray());
                    if (linha.FirstOrDefault(p => p.Id == _renomeando) is { } aberta) _itens.Children.Add(Ficha(aberta));
                }
            }
            void Roteiros(IEnumerable<Roteiro> quais)
            {
                var cabem = quais.Take(Math.Max(0, resta)).ToList(); resta -= cabem.Count;
                foreach (var linha in cabem.Chunk(grade ? Pecas.PorLinha : 1)) Por(linha.Select(Cartao).ToArray());
            }
            void Por(Border[] linha)
            {
                if (!grade) { _itens.Children.Add(linha[0]); return; }
                var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = Pecas.PorLinha, Margin = new Thickness(-Tokens.Respiro / 2, 0, -Tokens.Respiro / 2, Tokens.Respiro) };
                foreach (var c in linha) { c.Margin = new Thickness(Tokens.Respiro / 2, 0, Tokens.Respiro / 2, 0); g.Children.Add(c); }
                _itens.Children.Add(g);
            }
            switch (_l.Tela)
            {
                case Tela.Inicio:
                    // as pastas por uso: a do roteiro mexido por último primeiro. As vazias ficam embaixo, para não sumirem daqui
                    var usadas = pastas.ThenByDescending(p => TeletextoStore.De(p.Id).FirstOrDefault()?.Editado ?? DateTime.MinValue).ToList();
                    if (grade) Pastas(usadas);
                    else foreach (var p in usadas)
                    {
                        if (resta <= 0) break;
                        Pastas(new[] { p }); int de = _itens.Children.Count;
                        Roteiros(TeletextoStore.De(p.Id));
                        foreach (Border c in _itens.Children.Cast<UIElement>().Skip(de)) c.Margin = new Thickness(20, 0, 0, Tokens.Respiro);
                    }
                    var avulsos = TeletextoStore.De(null).ToList();
                    if (avulsos.Count > 0 && resta > 0) { if (TeletextoStore.Pastas.Count > 0) _itens.Children.Add(Titulo("Sem pasta")); Roteiros(avulsos); }
                    break;
                case Tela.Pastas: Pastas(pastas.ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)); break;
                case Tela.Roteiros: Roteiros(TeletextoStore.De(null)); break;
                case Tela.Pasta: Roteiros(TeletextoStore.De(_l.Id)); break;
                case Tela.Favoritos: Roteiros(TeletextoStore.Roteiros.Where(r => r.Favorito).OrderByDescending(r => r.Editado)); break;
            }
            if (_itens.Children.Count == 0) _itens.Children.Add(Vazio());
            else if (resta == 0 && Total() > _limite) { var mais = Botao("Mostrar mais", null, "Pill", () => { _limite += DeUmaVez; _v.DepoisDoClique(Refazer); }); _itens.Children.Add(mais); }
            // 8 px entre os cartões, e nenhum a mais embaixo do último
            if (_itens.Children[^1] is FrameworkElement ultimo) ultimo.Margin = new Thickness(ultimo.Margin.Left, ultimo.Margin.Top, ultimo.Margin.Right, 0);
        }

        int Total() => _l.Tela switch { Tela.Inicio => TeletextoStore.Ajustes.Grade ? TeletextoStore.De(null).Count() : TeletextoStore.Roteiros.Count, Tela.Roteiros => TeletextoStore.De(null).Count(), Tela.Pasta => TeletextoStore.De(_l.Id).Count(), Tela.Favoritos => TeletextoStore.Roteiros.Count(r => r.Favorito), _ => 0 };

        static TextBlock Titulo(string t) { var s = PecasDoPainel.Secao(t); s.Margin = new Thickness(6, 4, 0, Tokens.Respiro); return s; }

        FrameworkElement Vazio()
        {
            var (glifo, texto) = _l.Tela switch { Tela.Pastas => ("\uE8B7", "Nenhuma pasta"), Tela.Favoritos => ("\uE734", "Nenhum favorito"), Tela.Roteiros => ("\uE8A5", "Nenhum roteiro sem pasta"), _ => ("\uE8A5", "Nenhum roteiro") };
            var s = new StackPanel { Margin = new Thickness(0, 120, 0, 0) };
            s.Children.Add(PecasDoPainel.Glifo(glifo, 34, Peca.Cor("#8A8A8A")));
            var t = Peca.Texto(texto, 13, "#A8A8A8"); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 12, 0, 0); s.Children.Add(t);
            return s;
        }

        // ---------------- cartões ----------------

        /// <summary>O ícone com a cor da pasta do dono.</summary>
        TextBlock Icone(string glifo, double tamanho, Pasta p)
        {
            var t = PecasDoPainel.Glifo(glifo, tamanho, p == null ? Peca.Cor("#A8A8A8") : Peca.Fixa(Paleta.De(p.Cor))); t.HorizontalAlignment = HorizontalAlignment.Left; t.Uid = p?.Id ?? "";
            _icones.Add(t);
            return t;
        }

        Border Cartao(Pasta p)
        {
            Border c = null;
            IEnumerable<MenuDeContexto.Item> Menu() => new MenuDeContexto.Item[]
            {
                new(Simbolo.Mais, "Novo roteiro aqui", () => _v.Novo(p.Id)),
                new(Simbolo.Lapis, "Nome e cor", () => { _renomeando = p.Id; Refazer(); }),
                new(Simbolo.Lixeira, "Excluir pasta", () => _v.Excluir(p), true, true),
            };
            bool grade = TeletextoStore.Ajustes.Grade;
            int n = TeletextoStore.De(p.Id).Count();
            var nome = Peca.Texto(p.Nome); nome.FontWeight = FontWeights.SemiBold;
            var conta = Peca.Texto(n == 1 ? "1 roteiro" : n + " roteiros", grade ? 11 : 12, "#A8A8A8");
            var mais = Pecas.Discreto(Simbolo.MaisOpcoes, "Mais opções", () => MenuDeContexto.Abrir(c, Menu()));
            var g = grade ? Pecas.Quadrado(Icone("\uE8D5", 22, p), nome, conta, null, mais) : Peca.Colunas("28", "*", Pecas.LugarDaPonta);
            if (!grade)
            {
                g.Children.Add(Icone("\uE8D5", 17, p)); nome.Margin = new Thickness(0, 0, 8, 1); g.Children.Add(Peca.Na(nome, 1));
                conta.HorizontalAlignment = HorizontalAlignment.Right; conta.Margin = new Thickness(0, 0, 6, 1); mais.HorizontalAlignment = HorizontalAlignment.Right;
                g.Children.Add(Peca.Na(conta, 2)); g.Children.Add(Peca.Na(mais, 2));
            }
            c = Pecas.Cartao(g, () => _v.Ir(new Lugar(Tela.Pasta, p.Id)), Menu, grade ? null : conta, mais);
            System.Windows.Automation.AutomationProperties.SetName(c, "Pasta " + p.Nome);
            _arraste.Alvos.Add((c, p, c));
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
                foreach (var i in _icones.Where(i => i.Uid == p.Id)) i.Foreground = Peca.Fixa(c);
            });
            var cor = Peca.ComNome("Cor", cores); cor.Margin = new Thickness(0, 12, 0, 0); s.Children.Add(cor);
            var pronto = Botao("Pronto", null, "AccentPill", () => { TeletextoStore.Renomear(p, caixa.Text, false); _renomeando = null; _v.DepoisDoClique(Refazer); }); pronto.Margin = new Thickness(0, 12, 0, 0); pronto.HorizontalAlignment = HorizontalAlignment.Right; pronto.MinWidth = 96;
            s.Children.Add(pronto);
            return new Border { Child = s, Padding = Tokens.CartaoPadding, Margin = new Thickness(0, 0, 0, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao, Background = Peca.Cor("#0FFFFFFF") };
        }

        Border Cartao(Roteiro r)
        {
            bool grade = TeletextoStore.Ajustes.Grade;
            Border c = null;
            IEnumerable<MenuDeContexto.Item> Menu() => new MenuDeContexto.Item[]
            {
                new("\uE768", "Iniciar", Tocar),
                new(r.Favorito ? "\uE8D9" : "\uE734", r.Favorito ? "Tirar dos Favoritos" : "Favoritar", () => TeletextoStore.Favoritar(r)),
                new(Simbolo.Lapis, "Renomear", () => { _renomeando = r.Id; Refazer(); }),
                new("\uE8DE", "Mover para a pasta", () => _v.Ir(new Lugar(Tela.Mover, r.Id))),
                new(Simbolo.Lixeira, "Excluir roteiro", () => _v.Excluir(r), true, true),
            };
            void Tocar() => _v.Iniciar(r, TeletextoStore.Ler(r.Id));
            FrameworkElement nome;
            if (_renomeando == r.Id) { var caixa = Pecas.Nome(r.Nome, t => TeletextoStore.Renomear(r, t), () => { if (_renomeando != r.Id) return; _renomeando = null; _v.DepoisDoClique(Refazer); }, true); caixa.Height = 28; caixa.Padding = new Thickness(grade ? 4 : 8, 2, grade ? 4 : 8, 3); caixa.Margin = grade ? default : new Thickness(-8, 0, 8, 0); nome = caixa; }
            else { var t = Peca.Texto(r.Nome); t.ToolTip = r.Nome.Length > (grade ? 22 : 30) ? r.Nome : null; if (!grade) t.Margin = new Thickness(0, 0, 8, 1); nome = t; }
            var icone = Icone("\uE8A5", grade ? 20 : 15, TeletextoStore.Pasta(r.Pasta));
            var data = Peca.Texto(r.Criado.ToString("dd/MM/yyyy", Ritmo.Cultura), grade ? 10.5 : 11.5, "#A8A8A8");
            var tocar = Pecas.Discreto("\uE768", "Iniciar o teleprompter", Tocar);
            var estrela = Pecas.Discreto(r.Favorito ? "\uE735" : "\uE734", r.Favorito ? "Tirar dos Favoritos" : "Favoritar", () => TeletextoStore.Favoritar(r), r.Favorito);
            var mais = Pecas.Discreto(Simbolo.MaisOpcoes, "Mais opções", () => MenuDeContexto.Abrir(c, Menu()));
            Grid g;
            if (grade)
            {
                g = Pecas.Quadrado(icone, nome, data, tocar, mais, estrela);
                // a estrela acesa fica à vista, no canto; apagada, só com o mouse em cima
                c = Pecas.Cartao(g, Abrir, Menu, null, r.Favorito ? null : estrela, mais);
            }
            else
            {
                // parado: a data, na ponta direita. Com o mouse em cima, os botões no mesmo lugar
                g = Peca.Colunas("28", "*", "Auto", Pecas.LugarDaPonta); g.Children.Add(icone); g.Children.Add(Peca.Na(nome, 1)); g.Children.Add(Peca.Na(tocar, 2));
                var parado = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, IsHitTestVisible = false, Margin = new Thickness(0, 0, 6, 0) };
                if (r.Favorito) { var s = PecasDoPainel.Glifo("\uE735", 10, Peca.Cor("#4CC2FF")); s.Margin = new Thickness(0, 0, 6, 0); parado.Children.Add(s); }
                data.Margin = new Thickness(0, 0, 0, 1); parado.Children.Add(data); g.Children.Add(Peca.Na(parado, 3));
                mais.Margin = new Thickness(Pecas.VaoDosBotoes, 0, 0, 0);
                var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { estrela, mais } }; g.Children.Add(Peca.Na(botoes, 3));
                c = Pecas.Cartao(g, Abrir, Menu, parado, estrela, mais);
            }
            void Abrir() { if (_renomeando != r.Id) _v.Ir(new Lugar(Tela.Editor, r.Id)); }
            System.Windows.Automation.AutomationProperties.SetName(c, "Roteiro " + r.Nome);
            // na lista, qualquer roteiro de uma pasta vale como a pasta; quem acende é ela
            var dona = grade ? null : _arraste.Alvos.Find(a => a.Pasta != null && a.Pasta.Id == r.Pasta).Acende;
            _arraste.Alvos.Add((c, dona == null ? null : TeletextoStore.Pasta(r.Pasta), dona));
            if (_renomeando != r.Id) _arraste.Ligar(c, r);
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
                var i = PecasDoPainel.Glifo(id == null ? "\uE8A5" : "\uE8D5", id == null ? 15 : 17, cor); i.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(i);
                var t = Peca.Texto(nome); t.Margin = new Thickness(0, 0, 8, 1); g.Children.Add(Peca.Na(t, 1));
                if (aqui) g.Children.Add(Peca.Na(PecasDoPainel.Glifo("\uE73E", 13, Peca.Cor("#4CC2FF")), 2));
                itens.Children.Add(Pecas.Cartao(g, () => { if (!aqui) TeletextoStore.Mover(r, id); v.Voltar(); }, null));
            }
            Uma(null, "Sem pasta", Peca.Cor("#A8A8A8"));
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

        public const int PorLinha = 4;
        public const double VaoDosBotoes = 4;
        /// <summary>A ponta direita de um cartão em linha: cabe a data ou dois botões, para nada andar quando um troca pelo outro.</summary>
        public const string LugarDaPonta = "92";

        /// <summary>O cartão. Com o mouse em cima, os botões discretos aparecem e o que está no lugar deles some.</summary>
        public static Border Cartao(Grid dentro, Action abrir, Func<IEnumerable<MenuDeContexto.Item>> menu, UIElement parado = null, params Button[] discretos)
        {
            bool quadrado = dentro.RowDefinitions.Count > 0;
            var b = new Border { Child = dentro, Height = quadrado ? 105 : 40, Padding = quadrado ? new Thickness(Tokens.Respiro - 1) : new Thickness(12, 0, 6, 0), Margin = new Thickness(0, 0, 0, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao };
            Peca.Clicavel(b, () => Parado, "#1AFFFFFF", abrir);
            if (menu != null) b.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, menu()); };
            var some = discretos.Where(d => d != null).ToArray();
            void Ver(double o)
            {
                foreach (var d in some) d.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(o, Hover.Duracao));
                parado?.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1 - o, Hover.Duracao));
            }
            foreach (var d in some) d.Opacity = 0;
            b.MouseEnter += (_, __) => Ver(1); b.MouseLeave += (_, __) => Ver(0);
            return b;
        }

        public const string Parado = "#0FFFFFFF";

        /// <summary>O cartão quadrado por dentro: ícone e botões em cima, o nome em até duas linhas no meio e, embaixo, a informação e o botão de iniciar.</summary>
        public static Grid Quadrado(TextBlock icone, FrameworkElement nome, TextBlock info, Button acao, params Button[] emCima)
        {
            var g = new Grid();
            foreach (var h in new[] { new GridLength(26), new GridLength(1, GridUnitType.Star), new GridLength(26) }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            icone.Margin = new Thickness(1, 0, 0, 0); g.Children.Add(icone);
            var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var b in emCima) { b.Width = b.Height = 26; b.Margin = new Thickness(botoes.Children.Count == 0 ? 0 : VaoDosBotoes, 0, 0, 0); botoes.Children.Add(b); }
            g.Children.Add(botoes);
            if (nome is TextBlock t) { t.FontSize = 12; t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 16; t.MaxHeight = 32; t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(1, 3, 1, 0); }
            Grid.SetRow(nome, 1); g.Children.Add(nome);
            info.Margin = new Thickness(1, 0, 0, 0); Grid.SetRow(info, 2); g.Children.Add(info);
            if (acao != null) { acao.Width = acao.Height = 26; acao.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetRow(acao, 2); g.Children.Add(acao); }
            return g;
        }

        public static Button Discreto(string glifo, string dica, Action a, bool aceso = false)
        {
            var b = Peca.BotaoDeIcone(glifo, Tokens.Icone, dica, a);
            System.Windows.Automation.AutomationProperties.SetName(b, dica);
            if (aceso) ((TextBlock)b.Content).Foreground = Peca.Cor("#4CC2FF");
            return b;
        }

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
    }
}
