using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>Uma pergunta dentro da própria janela: a tela escurece e um cartão sobe no meio. Sem sombra, como tudo no Utilo.</summary>
    class InnerDialog : Grid
    {
        readonly TaskCompletionSource<string> _fim = new();
        readonly Border _cartao;
        protected readonly StackPanel Corpo = new(); protected readonly StackPanel Pe = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        readonly TextBlock _erro;
        bool _saiu; Button _padrao;

        public InnerDialog(string titulo, double largura)
        {
            Children.Add(new Border { Background = Tokens.Pincel(Color.FromArgb(0x80, 0, 0, 0)), CornerRadius = UtiloPdfView.CantosDeBaixo });
            _erro = Kit.Estilo(new TextBlock { Tag = "atencao", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed }, "Aviso");
            var t = new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            _cartao = new Border { Width = largura, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16), Child = new StackPanel { Children = { t, Corpo, _erro, Pe } }, RenderTransform = new TranslateTransform() };
            Cores.Pintar(_cartao, Border.BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(_cartao, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            Children.Add(_cartao);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            ((TranslateTransform)_cartao.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            KeyDown += (_, e) => { if (e.Key == Key.Enter && !(e.OriginalSource is TextBox { AcceptsReturn: true })) { e.Handled = true; Entrar(); } };
        }

        /// <summary>O nome do botão apertado; nulo: Esc ou Cancelar.</summary>
        public Task<string> Resultado => _fim.Task;
        protected virtual void Entrar() { if (_padrao != null) { _padrao.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return; } if (Pe.Children.OfType<Button>().LastOrDefault() is { IsEnabled: true } b) b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        protected void Erro(string t) { _erro.Text = t ?? ""; _erro.Visibility = Peca.Se(t != null); }

        protected Button Botao(string nome, bool principal, Action clique)
        {
            var b = Peca.Botao(principal ? "BotaoPrincipal" : "BotaoLargo", nome, null, clique); b.MinWidth = 92; if (Pe.Children.Count > 0) b.Margin = new Thickness(8, 0, 0, 0);
            Pe.Children.Add(b); return b;
        }
        protected static TextBlock Rotulo(string t) { var x = Peca.Titulo(t); x.Margin = new Thickness(0, 12, 0, 6); return x; }

        public void Sair(string r)
        {
            if (_saiu) return;
            _saiu = true; IsHitTestVisible = false; Suspensa.Fechar();
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            some.Completed += (_, __) => (Parent as Panel)?.Children.Remove(this);
            BeginAnimation(OpacityProperty, some);
            _fim.TrySetResult(r);
        }

        /// <summary>Uma pergunta simples; o último botão é o principal.</summary>
        public static InnerDialog Pergunta(string titulo, string texto, params string[] botoes)
        {
            var d = new InnerDialog(titulo, 420); d.Corpo.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 18 });
            for (int i = 0; i < botoes.Length; i++) { var n = botoes[i]; d.Botao(n, i == botoes.Length - 1, () => d.Sair(n == "Cancelar" ? null : n)); }
            return d;
        }

        /// <summary>Uma pergunta em que o sim perde trabalho: o foco começa no Cancelar, e o Enter é dele. Tab passa de um botão ao outro.</summary>
        public static InnerDialog Cuidado(string titulo, string texto, string acao)
        {
            var d = new InnerDialog(titulo, 400); d.Corpo.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 18 });
            var nao = d._padrao = d.Botao("Cancelar", false, () => d.Sair(null)); var sim = Kit.Botao("BotaoDescartar", Kit.Meio(acao), null, () => d.Sair(acao)); sim.MinWidth = 92; sim.Height = 32; sim.Margin = new Thickness(8, 0, 0, 0); d.Pe.Children.Add(sim);
            foreach (var b in new[] { nao, sim }) { b.Focusable = true; b.SetResourceReference(FocusVisualStyleProperty, "FocoDoBotao"); b.GotKeyboardFocus += (_, __) => d._padrao = b; }
            KeyboardNavigation.SetTabNavigation(d, KeyboardNavigationMode.Cycle); KeyboardNavigation.SetDirectionalNavigation(d, KeyboardNavigationMode.Cycle);
            d.Loaded += (_, __) => nao.Focus();
            return d;
        }
    }

    /// <summary>A senha de um PDF protegido.</summary>
    sealed class PasswordDialog : InnerDialog
    {
        readonly PasswordField _senha;
        public PasswordDialog(string texto, string erro) : base("PDF protegido", 400)
        {
            Corpo.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 10) });
            _senha = new PasswordField("Senha"); Corpo.Children.Add(_senha); Erro(erro);
            Botao("Cancelar", false, () => Sair(null)); var abre = Botao("Abrir", true, () => Sair(_senha.Senha)); abre.IsEnabled = false; _senha.Mudou += () => abre.IsEnabled = _senha.Senha != "";
            Loaded += (_, __) => _senha.Focar();
        }
    }

    /// <summary>Caixa de senha no estilo do Utilo, com o olho que mostra o que foi digitado.</summary>
    sealed class PasswordField : Grid
    {
        readonly PasswordBox _p; readonly TextBox _t; bool _igualando;
        public event Action Mudou;
        public string Senha => _p.Password;
        public void Focar() { if (_t.Visibility == Visibility.Visible) _t.Focus(); else _p.Focus(); }

        public PasswordField(string dica)
        {
            _t = Kit.Estilo(new TextBox { Tag = dica, MaxLength = 120, Padding = new Thickness(10, 5, 36, 6) }, "FieldBox");
            // a PasswordBox entra por cima de uma caixa igual às outras: o fundo, a borda e o nome apagado são os dela
            _p = new PasswordBox { MaxLength = 120, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 36, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            _p.Template = Molde; Cores.Pintar(_p, Control.ForegroundProperty, Tokens.Texto); Cores.Pintar(_p, PasswordBox.CaretBrushProperty, Tokens.Texto);
            _p.PasswordChanged += (_, __) => Igualar(true); _t.TextChanged += (_, __) => Igualar(false); _t.Foreground = Brushes.Transparent; _t.IsHitTestVisible = false; _t.Focusable = false;
            var olho = Kit.Chave("ChaveIcone", Kit.Glifo("\uE7B3", 13), "Mostrar a senha", Mostrar); olho.HorizontalAlignment = HorizontalAlignment.Right; olho.VerticalAlignment = VerticalAlignment.Center; olho.Width = olho.Height = 26; olho.Margin = new Thickness(0, 0, 4, 0);
            Children.Add(_t); Children.Add(_p); Children.Add(olho);
        }
        static readonly ControlTemplate Molde = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='PasswordBox'><Border Background='Transparent'><ScrollViewer x:Name='PART_ContentHost' Focusable='False' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Border></ControlTemplate>");

        void Igualar(bool daSenha)
        {
            if (_igualando) return; _igualando = true;
            if (daSenha) _t.Text = _p.Password; else _p.Password = _t.Text;
            _igualando = false; Mudou?.Invoke();
        }
        void Mostrar(bool sim)
        {
            _p.Visibility = Peca.Se(!sim); _t.IsHitTestVisible = _t.Focusable = sim;
            if (sim) Cores.Pintar(_t, Control.ForegroundProperty, Tokens.Texto); else _t.Foreground = Brushes.Transparent;
            Focar();
        }
    }

    /// <summary>Proteger: senha para abrir, senha de permissões e o que fica proibido. Vale no próximo salvamento.</summary>
    sealed class ProtectDialog : InnerDialog
    {
        public Protecao Escolha { get; private set; }

        public ProtectDialog(Protecao agora) : base("Proteger o PDF", 440)
        {
            var abrir = new PasswordField("Quem abrir precisa digitar"); var dono = new PasswordField("Quem quiser tirar as restrições precisa digitar");
            bool imprimir = agora?.Imprimir ?? true, copiar = agora?.Copiar ?? true;
            Peca.Interruptor("Permitir imprimir", imprimir, v => imprimir = v, out var l1); Peca.Interruptor("Permitir copiar texto e imagens", copiar, v => copiar = v, out var l2); l1.Margin = new Thickness(0, 10, 0, 0);
            var r1 = Rotulo("Senha para abrir"); r1.Margin = new Thickness(0, 0, 0, 6);
            var nota = Peca.Fraco("Cifra " + PdfSecurityService.Cifra + ". As restrições dependem de o programa que abre o PDF respeitá-las; só a senha para abrir protege o conteúdo de verdade. Guarde a senha: não há como recuperá-la."); nota.Margin = new Thickness(0, 12, 0, 0);
            foreach (var x in new UIElement[] { r1, abrir, Rotulo("Senha de permissões (opcional)"), dono, l1, l2, nota }) Corpo.Children.Add(x);
            if (agora != null) Botao("Tirar proteção", false, () => { Escolha = null; Sair("ok"); });
            Botao("Cancelar", false, () => Sair(null));
            Botao("Proteger", true, () =>
            {
                if (abrir.Senha == "" && dono.Senha == "" && imprimir && copiar) { Erro("Digite uma senha ou desligue alguma permissão."); return; }
                if (abrir.Senha != "" && abrir.Senha == dono.Senha) { Erro("As duas senhas precisam ser diferentes: com a mesma, quem abre também manda nas restrições."); return; }
                // só restrições, sem senha nenhuma: uma de permissões é sorteada na hora de gravar
                Escolha = new Protecao(abrir.Senha, dono.Senha == "" && abrir.Senha == "" ? Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)) : dono.Senha, imprimir, copiar);
                Sair("ok");
            });
            Loaded += (_, __) => abrir.Focar();
        }
    }
}
