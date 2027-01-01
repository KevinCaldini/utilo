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
    enum Tela { Inicio, Pastas, Roteiros, Favoritos, Pasta, Editor, Mover, Ajustes }

    /// <summary>Uma tela e de quem ela é (a pasta ou o roteiro).</summary>
    readonly record struct Lugar(Tela Tela, string Id = null);

    /// <summary>Uma das telas de dentro, embaixo das abas.</summary>
    abstract class Pagina : Grid
    {
        /// <summary>As pastas ou os roteiros mudaram.</summary>
        public virtual void Refazer() { }
        /// <summary>O Esc. Falso: não havia nada aberto aqui dentro para fechar.</summary>
        public virtual bool Escapar() => false;
        /// <summary>Saiu de cena ou a janela se escondeu: nada continua andando, e o que mudou está guardado.</summary>
        public virtual void Sair() { }
    }

    /// <summary>A tela do painel: o cabeçalho, a faixa de abas e fixados (sempre à vista) e, embaixo, uma página por vez, com deslize.</summary>
    sealed class TeletextoView : UserControl
    {
        readonly TeletextoWindow _j;
        readonly Grid _raiz = new(), _paginas = new() { ClipToBounds = true };
        readonly Button _voltar, _fixar, _soltar;
        readonly FrameworkElement _icone;
        readonly TextBlock _titulo;
        readonly Dictionary<Tela, (Border B, TextBlock T)> _abas = new();
        readonly Fixados _fixados;
        readonly Stack<Lugar> _atras = new();
        Lugar _aqui; Tela _aba; Pagina _pagina; Pergunta _pergunta; TeletextoOverlayWindow _teleprompter;
        bool _refazer;

        static readonly (Tela Tela, string Nome, string Dica)[] Abas = { (Tela.Inicio, "Início", "Tudo, por pasta"), (Tela.Pastas, "Pastas", null), (Tela.Roteiros, "Roteiros", "Roteiros fora de pasta"), (Tela.Favoritos, "Favoritos", null) };

        public TeletextoView(TeletextoWindow j)
        {
            _j = j; Focusable = true; FocusVisualStyle = null; UseLayoutRounding = true; SnapsToDevicePixels = true;
            Resources.MergedDictionaries.Add(Tema());
            foreach (var h in new[] { new GridLength(Tokens.BarraDoTopo), GridLength.Auto, new GridLength(1, GridUnitType.Star) }) _raiz.RowDefinitions.Add(new RowDefinition { Height = h });

            // ---- cabeçalho: ícone e nome | engrenagem | botões da janela ----
            var cab = Peca.Colunas("Auto", "*", "Auto"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } };
            _icone = PanelWindow.IconeDaLoja(); _icone.Margin = new Thickness(16, 0, 0, 0); cab.Children.Add(_icone);
            _voltar = Peca.BotaoDeIcone("\uE72B", 12, "Voltar", Voltar); _voltar.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); cab.Children.Add(_voltar);
            _titulo = new TextBlock { Text = "Teletexto", Margin = new Thickness(10, 0, 8, 1), VerticalAlignment = VerticalAlignment.Center }; _titulo.SetResourceReference(StyleProperty, "PageTitle"); cab.Children.Add(Peca.Na(_titulo, 1));
            var botoes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, Tokens.Respiro, 0) };
            Button B(string glifo, double t, string dica, Action a) { var b = Peca.BotaoDeIcone(glifo, t, dica, a); b.Width = b.Height = 32; b.Margin = new Thickness(botoes.Children.Count == 0 ? 0 : 2, 0, 0, 0); botoes.Children.Add(b); return b; }
            B("\uE713", 14, "Configurações", () => { if (_aqui.Tela != Tela.Ajustes) Ir(new Lugar(Tela.Ajustes)); });
            _fixar = B("\uE718", 13, null, _j.AlternarFixar); _soltar = B("\uE8A7", 13, null, _j.AlternarSolta);
            B("\uE921", 10, "Minimizar", _j.Minimizar); B("\uE8BB", 10, "Fechar", _j.Fechar);
            cab.Children.Add(Peca.Na(botoes, 2)); _raiz.Children.Add(cab);

            // ---- abas | fixados ----
            var faixa = Peca.Colunas("Auto", "Auto", "*");
            var abas = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (tela, nome, dica) in Abas)
            {
                var t = Peca.Texto(nome, 12.5); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 1);
                var b = new Border { Child = t, Padding = new Thickness(9, 0, 9, 0), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = Peca.Cor(Peca.Nada), ToolTip = dica };
                b.MouseEnter += (_, __) => { if (tela != _aba) Hover.Fundo(b, Peca.Cor("#14FFFFFF")); }; b.MouseLeave += (_, __) => PintarAbas();
                b.MouseLeftButtonUp += (_, __) => IrParaAba(tela);
                _abas[tela] = (b, t); abas.Children.Add(b);
            }
            faixa.Children.Add(abas);
            faixa.Children.Add(Peca.Na(new Border { Width = 1, Margin = new Thickness(8, 6, 8, 6), Risco = Bordas.Divisor }, 1));
            _fixados = new Fixados(this); faixa.Children.Add(Peca.Na(_fixados, 2));
            var caixa = new Border { Child = faixa, Height = 36, Padding = new Thickness(3), Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao, Background = Peca.Cor("#0FFFFFFF") };
            SetRow(caixa, 1); _raiz.Children.Add(caixa);

            SetRow(_paginas, 2); _raiz.Children.Add(_paginas);
            Content = _raiz;
            PreviewKeyDown += (_, e) => { if (e.Key != Key.Escape || MenuDeContexto.Aberto || Aparencia.Aberta) return; e.Handled = true; Escapar(); };
            // clicar fora de uma caixa termina a digitação: o nome se guarda e a roda volta a ser da página
            PreviewMouseDown += (_, e) => { if (Keyboard.FocusedElement is TextBox && !Dentro<TextBox>(e.OriginalSource as DependencyObject)) Focus(); };
            TeletextoStore.Mudou += Mudou;
            IrParaAba(Tela.Inicio);
        }

        static void SetRow(UIElement e, int r) => Grid.SetRow(e, r);
        public static ResourceDictionary Tema() => new() { Source = new Uri("pack://application:,,,/Utilo.Teletexto;component/TeletextoTheme.xaml") };

        public static bool Dentro<T>(DependencyObject d) where T : DependencyObject
        {
            for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) if (d is T) return true;
            return false;
        }

        // ---------------- navegação ----------------

        public string RoteiroAberto => _aqui.Tela == Tela.Editor ? _aqui.Id : null;

        void IrParaAba(Tela aba)
        {
            bool mesma = aba == _aba && _atras.Count == 0 && _pagina != null;
            if (mesma) return;
            // dentro de uma pasta ou do editor, clicar na aba de onde se veio é voltar
            int lado = _pagina == null ? 0 : _atras.Count > 0 ? -1 : aba > _aba ? 1 : -1;
            _atras.Clear(); _aba = aba;
            Mostrar(new Lugar(aba), lado);
        }

        /// <summary>Abre uma tela de dentro. A seta e o Esc voltam para esta.</summary>
        public void Ir(Lugar l)
        {
            if (l == _aqui) return;
            // um roteiro fixado aberto em cima de outro: a volta é para a lista, não de um em um
            if (!(l.Tela == Tela.Editor && _aqui.Tela == Tela.Editor)) _atras.Push(_aqui);
            Mostrar(l, 1);
        }

        public void Voltar()
        {
            if (_atras.Count == 0) { if (!_j.Solta) _j.Fechar(); return; }
            Mostrar(_atras.Pop(), -1);
        }

        void Escapar()
        {
            if (_pergunta != null) _pergunta.Fechar();
            else if (_pagina?.Escapar() != true) Voltar();
        }

        void Mostrar(Lugar l, int lado)
        {
            _pergunta?.Fechar(); MenuDeContexto.Fechar();
            _pagina?.Sair();
            // a pasta ou o roteiro pode ter sido excluído enquanto outra tela estava aberta
            if (l.Tela == Tela.Pasta && TeletextoStore.Pasta(l.Id) == null || l.Tela is Tela.Editor or Tela.Mover && TeletextoStore.Roteiro(l.Id) == null) l = new Lugar(_aba);
            _aqui = l;
            _pagina = l.Tela switch
            {
                Tela.Editor => new TeletextoEditorView(this, TeletextoStore.Roteiro(l.Id)),
                Tela.Ajustes => new PaginaDeAjustes(),
                Tela.Mover => new PaginaDeMover(this, TeletextoStore.Roteiro(l.Id)),
                _ => new PaginaDeLista(this, l),
            };
            Peca.Trocar(_paginas, _pagina, lado);
            bool dentro = _atras.Count > 0;
            _voltar.Visibility = dentro ? Visibility.Visible : Visibility.Collapsed; _icone.Visibility = dentro ? Visibility.Collapsed : Visibility.Visible;
            _titulo.Text = l.Tela switch { Tela.Ajustes => "Configurações", Tela.Pasta => TeletextoStore.Pasta(l.Id).Nome, Tela.Mover => "Mover para a pasta", _ => "Teletexto" };
            PintarAbas(); _fixados.Montar();
            if (lado != 0 && l.Tela != Tela.Editor) Focus();
        }

        void PintarAbas()
        {
            foreach (var (tela, (b, t)) in _abas)
            {
                bool sim = tela == _aba && _aqui.Tela != Tela.Ajustes;
                Hover.Fundo(b, Peca.Cor(sim ? "#4CC2FF" : Peca.Nada)); Hover.Texto(t, Peca.Cor(sim ? "#000000" : "#C8C8C8"));
            }
        }

        // quem mudou costuma ser um botão da própria lista: ela só se refaz depois do clique dele
        void Mudou()
        {
            if (_refazer) return;
            _refazer = true;
            DepoisDoClique(() =>
            {
                _refazer = false;
                if (_aqui.Tela == Tela.Pasta && TeletextoStore.Pasta(_aqui.Id) is { } p) _titulo.Text = p.Nome;
                _fixados.Montar(); _pagina?.Refazer();
            });
        }

        /// <summary>Com o botão do mouse apertado, espera soltar: refazer a lista entre o apertar e o soltar perderia o clique.</summary>
        public void DepoisDoClique(Action fazer)
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed) { Dispatcher.BeginInvoke(fazer); return; }
            var t = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(15) };
            t.Tick += (_, __) => { if (Mouse.LeftButton == MouseButtonState.Pressed) return; t.Stop(); fazer(); };
            t.Start();
        }

        // ---------------- ações ----------------

        public void Novo(string pasta) => Ir(new Lugar(Tela.Editor, TeletextoStore.CriarRoteiro(pasta).Id));

        public void Excluir(Roteiro r) => Perguntar($"Excluir o roteiro “{r.Nome}”? O texto e as imagens dele são apagados.", "Excluir", () =>
        {
            bool aberto = RoteiroAberto == r.Id;
            TeletextoStore.Excluir(r);
            if (aberto) Voltar();
        });

        public void Excluir(Pasta p)
        {
            int n = TeletextoStore.De(p.Id).Count();
            Perguntar($"Excluir a pasta “{p.Nome}”?" + (n == 0 ? "" : n == 1 ? " O roteiro dela não é apagado: passa a ficar fora de pasta." : $" Os {n} roteiros dela não são apagados: passam a ficar fora de pasta."), "Excluir", () => { bool aberta = _aqui == new Lugar(Tela.Pasta, p.Id); TeletextoStore.Excluir(p); if (aberta) Voltar(); });
        }

        /// <summary>Uma pergunta por cima do painel. O foco começa no Cancelar, e clicar fora também cancela.</summary>
        public void Perguntar(string texto, string sim, Action fazer)
        {
            _pergunta?.Fechar();
            var p = _pergunta = new Pergunta(texto, sim, fazer);
            p.Fechou += () => { _raiz.Children.Remove(p); if (_pergunta == p) _pergunta = null; };
            Grid.SetRowSpan(p, 3); _raiz.Children.Add(p);
        }

        /// <summary>Abre o teleprompter com este roteiro. Se o Windows não deixar escondê-lo das gravações, pergunta antes: ele nunca aparece por surpresa.</summary>
        public void Iniciar(Roteiro r, Conteudo c, bool mesmoVisivel = false)
        {
            _teleprompter?.Close();
            var t = new TeletextoOverlayWindow(r, c);
            if (!t.Preparar() && !mesmoVisivel)
            {
                t.Close();
                Perguntar("O Windows deste PC não deixou esconder o teleprompter: ele apareceria em gravações e no compartilhamento de tela. Abrir assim mesmo?", "Abrir", () => Iniciar(r, c, true));
                return;
            }
            _teleprompter = t;
            t.Closed += (_, __) => { if (_teleprompter == t) _teleprompter = null; };
            // o painel não é escondido das gravações: sai da frente, a não ser que a pessoa o tenha fixado ou soltado
            if (!_j.Solta && !TeletextoStore.Ajustes.Fixado) _j.Fechar();
            t.Mostrar(_j.Atual);
        }

        // ---------------- janela ----------------

        /// <summary>A janela mudou (fixada, solta): os botões do cabeçalho dizem o que o próximo clique faz.</summary>
        public void Janela()
        {
            bool fixo = TeletextoStore.Ajustes.Fixado;
            ((TextBlock)_fixar.Content).Text = fixo ? "\uE840" : "\uE718";
            _fixar.ToolTip = fixo ? "Deixar de fixar" : "Fixar"; _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar";
            System.Windows.Automation.AutomationProperties.SetName(_fixar, (string)_fixar.ToolTip); System.Windows.Automation.AutomationProperties.SetName(_soltar, (string)_soltar.ToolTip);
            if (fixo) Hover.Texto((TextBlock)_fixar.Content, Peca.Cor("#4CC2FF")); else ((TextBlock)_fixar.Content).ClearValue(TextBlock.ForegroundProperty);
        }

        public void Escondida() { _pergunta?.Fechar(); MenuDeContexto.Fechar(); _pagina?.Sair(); TeletextoStore.Descarregar(); }

        /// <summary>A extensão vai parar.</summary>
        public void Soltar() { TeletextoStore.Mudou -= Mudou; _teleprompter?.Close(); _pagina?.Sair(); }
    }
}
