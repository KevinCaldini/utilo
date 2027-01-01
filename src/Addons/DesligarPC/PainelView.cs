using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>Uma das telas do painel.</summary>
    interface IPagina
    {
        string Titulo { get; }
        /// <summary>A seta e o Esc. Falso: a tela segura (há mudanças, por exemplo) e cuida do resto.</summary>
        bool PodeVoltar();
        /// <summary>Saiu de cena ou o painel fechou: nada continua andando.</summary>
        void Sair();
    }

    /// <summary>O painel: o cabeçalho fixo e, embaixo, uma tela por vez, sempre com deslize.</summary>
    sealed class PainelView : UserControl
    {
        readonly PanelWindow _painel;
        readonly Grid _raiz = new(), _paginas = new() { ClipToBounds = true };
        readonly FrameworkElement _icone;
        readonly Button _voltar, _engrenagem;
        readonly TextBlock _titulo;
        Pergunta _pergunta;
        Action _deVolta;            // aberto pelo card do Utilo: a seta da primeira tela volta para lá
        IPagina _atual;
        PaginaDoPerfil _rascunho;   // a edição em andamento: continua aqui se o painel fechar no meio dela

        public PainelView(PanelWindow painel)
        {
            _painel = painel; Focusable = true; FocusVisualStyle = null;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.DesligarPC;component/Theme.xaml") });
            _raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); _raiz.RowDefinitions.Add(new RowDefinition());
            var topo = Peca.Colunas("Auto", "*", "Auto"); topo.Margin = new Thickness(18, 14, 14, 6); topo.MinHeight = 28;
            _icone = PanelWindow.IconeDaLoja(); topo.Children.Add(_icone);
            _voltar = Peca.BotaoDeIcone("\uE72B", 12, "Voltar", Voltar); _voltar.Margin = new Thickness(-6, -4, -4, -4); topo.Children.Add(_voltar);
            _titulo = new TextBlock { Margin = new Thickness(12, 0, 8, 1) }; _titulo.SetResourceReference(StyleProperty, "PageTitle"); topo.Children.Add(Peca.Na(_titulo, 1));
            _engrenagem = Peca.BotaoDeIcone("\uE713", 14, "Configurações", () => { if (_atual is PaginaPrincipal) Mostrar(new PaginaGeral(), 1); });
            _engrenagem.Margin = new Thickness(0, -4, -4, -4); topo.Children.Add(Peca.Na(_engrenagem, 2));
            _raiz.Children.Add(topo); Grid.SetRow(_paginas, 1); _raiz.Children.Add(_paginas);
            Content = _raiz;
            PreviewKeyDown += (_, e) => { if (e.Key != Key.Escape || MenuDeContexto.Aberto) return; e.Handled = true; if (_pergunta != null) _pergunta.Fechar(); else Voltar(); };
            // clicar fora de uma caixa termina a digitação: o número se acerta e a roda volta a ser da página
            PreviewMouseDown += (_, e) => { if (Keyboard.FocusedElement is TextBox && !DentroDeCaixa(e.OriginalSource as DependencyObject)) Focus(); };
            painel.Hidden += () => { _pergunta?.Fechar(); _atual?.Sair(); };
        }

        static bool DentroDeCaixa(DependencyObject d)
        {
            for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) if (d is TextBox) return true;
            return false;
        }

        /// <summary>Vai aparecer: começa na tela principal, ou na edição que ficou com mudanças por salvar.</summary>
        public void Preparar(Action deVolta)
        {
            _deVolta = deVolta;
            if (_rascunho is { Mudou: true }) Mostrar(_rascunho, 0); else { _rascunho = null; Mostrar(new PaginaPrincipal(this), 0); }
            Focus();
        }

        public void Sair() { _pergunta?.Fechar(); _atual?.Sair(); _atual = null; }

        // ---------------- navegação ----------------

        public void Editar(Perfil p) { _rascunho = new PaginaDoPerfil(this, p); Mostrar(_rascunho, 1); }
        public void EscolherIcone(PaginaDoPerfil de) => Mostrar(new PaginaDeIcones(de.Rascunho, id => { de.PorIcone(id); Mostrar(de, -1); }), 1);

        /// <summary>De volta aos perfis: o que estava sendo editado já foi salvo ou descartado.</summary>
        public void Principal() { _rascunho = null; Mostrar(new PaginaPrincipal(this), -1); }

        void Voltar()
        {
            if (_atual == null || !_atual.PodeVoltar()) return;
            if (_atual is PaginaDeIcones && _rascunho != null) Mostrar(_rascunho, -1);
            else if (_atual is not PaginaPrincipal) Principal();
            else if (_deVolta == null) _painel.HidePanel();
            else { _deVolta(); _painel.HideNow(); }
        }

        void Mostrar(IPagina nova, int lado)
        {
            _pergunta?.Fechar(); MenuDeContexto.Fechar();
            if (_atual != nova) _atual?.Sair();
            _atual = nova;
            Peca.Trocar(_paginas, (FrameworkElement)nova, lado);
            bool dentro = nova is not PaginaPrincipal, seta = dentro || _deVolta != null;
            _titulo.Text = nova.Titulo;
            _voltar.Visibility = seta ? Visibility.Visible : Visibility.Collapsed; _icone.Visibility = seta ? Visibility.Collapsed : Visibility.Visible;
            _engrenagem.Visibility = dentro ? Visibility.Collapsed : Visibility.Visible;
            if (lado != 0) Focus();
        }

        // ---------------- pergunta ----------------

        /// <summary>Uma pergunta por cima do painel. O foco começa no Cancelar, e clicar fora também cancela.</summary>
        public void Perguntar(string texto, string sim, Action fazer)
        {
            _pergunta?.Fechar();
            var p = _pergunta = new Pergunta(texto, sim, fazer);
            p.Fechou += () => { _raiz.Children.Remove(p); if (_pergunta == p) _pergunta = null; };
            Grid.SetRowSpan(p, 2); _raiz.Children.Add(p);
        }
    }

    sealed class Pergunta : Grid
    {
        public event Action Fechou;

        public Pergunta(string texto, string sim, Action fazer)
        {
            // o véu acompanha a curva da janela
            var veu = new Border { CornerRadius = new CornerRadius(7), Background = Peca.Cor("#99000000") };
            veu.MouseLeftButtonUp += (_, e) => { e.Handled = true; Fechar(); };
            Children.Add(veu);
            var pilha = new StackPanel();
            var t = Peca.Texto(texto, 13.5); t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 20; pilha.Children.Add(t);
            var botoes = Peca.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 18, 0, 0);
            Button B(string nome, string estilo, Action a)
            {
                var b = PecasDoPainel.Botao(nome, null, () => { Fechar(); a?.Invoke(); }, estilo);
                b.Height = 34; b.Focusable = true; b.FocusVisualStyle = null;
                return b;
            }
            var nao = B("Cancelar", "Pill", null);
            botoes.Children.Add(nao); botoes.Children.Add(Peca.Na(B(sim, "AccentPill", fazer), 2)); pilha.Children.Add(botoes);
            Children.Add(new Border
            {
                Child = pilha, Width = 340, Padding = new Thickness(20, 18, 20, 18), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Janela, Background = Peca.Cor("#2C2C2C"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
            Loaded += (_, __) => nao.Focus();
        }

        public void Fechar() => Fechou?.Invoke();
    }

    /// <summary>As configurações da extensão: o tema e o que fazer com um programa que segura o desligamento.</summary>
    sealed class PaginaGeral : Grid, IPagina
    {
        public string Titulo => "Configurações";
        public bool PodeVoltar() => true;
        public void Sair() { }

        public PaginaGeral()
        {
            var p = new StackPanel();
            p.Children.Add(Aparencia.Secao());
            p.Children.Add(PecasDoPainel.Secao("Desligamento"));
            var forcar = PecasDoPainel.Linha("\uE7E8", "Fechar programas que impedirem", "Desligada, o Windows espera quando um programa tem algo não salvo, e o PC pode continuar ligado. Ligada, esse programa é fechado e o que não foi salvo se perde.", out var lugar);
            lugar.Child = PecasDoPainel.Chave(Vigia.Atual.Forcar, sim => { Vigia.Atual.Forcar = sim; Vigia.Gravar(); });
            p.Children.Add(PecasDoPainel.Cartao(forcar));
            Children.Add(Peca.Rolagem(p));
        }
    }
}
