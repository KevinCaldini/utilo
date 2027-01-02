using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// A tela: a barra de cima, o controle desenhado à esquerda e o cartão de ajustes, sempre aberto, à direita. É a mesma na janela acoplada e na
    /// solta.
    /// </summary>
    sealed class UtiloGamepadView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        const double LarguraMinima = 1040, AlturaMinima = 696, LarguraBoa = 1240, AlturaBoa = 760, VaoDosBotoes = 2;

        readonly UtiloGamepadWindow _j;
        readonly SettingsDrawer _configuracoes;
        readonly ToggleButton _configurar, _fixar, _soltar;
        readonly Button _perfil;
        readonly TextBlock _nomeDoPerfil;
        readonly Grid _corpo = new() { ClipToBounds = true };
        readonly StagePanel _palco;
        readonly ConfigCard _cartao;
        readonly NoticeBar _recado = new() { Inteiro = true };
        QuestionDialog _pergunta;
        Guide _guia;
        bool _minimizada, _lendo;

        static Preferencias P => GamepadProfileStore.Valor;
        public GamepadViewModel Modelo { get; }
        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de parar a leitura.</summary>
        public bool Trocando { get; set; }

        public UtiloGamepadView(UtiloGamepadWindow j, GamepadViewModel m)
        {
            _j = j; Modelo = m;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) }); RowDefinitions.Add(new RowDefinition());

            // ---- barra de cima: engrenagem, Tutorial e perfil | ícone e nome, no meio da janela | botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", Gaveta);
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho");
            var tocar = Icone.TocarNoCirculo(); tocar.Margin = new Thickness(0, 0, 8, 0);
            var ajuda = Kit.Botao("BotaoDoCabecalho", Kit.Fila(tocar, Kit.Meio("Tutorial")), "Como usar o Utilo Gamepad", () => Guiar(true)); ajuda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            _nomeDoPerfil = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _perfil = Kit.Botao("Caixa", _nomeDoPerfil, "Trocar de perfil", AbrirPerfis); _perfil.Width = 184; _perfil.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); _perfil.VerticalAlignment = VerticalAlignment.Center;
            _perfil.SetResourceReference(HeightProperty, "AlturaDoCabecalho");
            var esquerda = Kit.Fila(_configurar, ajuda, _perfil); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var titulo = Kit.Texto("Utilo Gamepad", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(PanelWindow.IconeDaLoja(), titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; GamepadProfileStore.Touch(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(_fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Bordas.Divisor);
            Children.Add(Cores.Pintar(new Border { Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- o controle e os ajustes, com 8 px em volta e entre eles; a gaveta passa por cima ----
            _palco = new StagePanel(m); _palco.Escolheu += Escolher;
            _cartao = new ConfigCard(this) { Margin = new Thickness(Tokens.Respiro, 0, 0, 0) };
            var tudo = Kit.Colunas("*", "Auto"); tudo.Margin = new Thickness(Tokens.Respiro);
            tudo.Children.Add(_palco); tudo.Children.Add(Kit.Em(_cartao, 1));
            _configuracoes = new SettingsDrawer(m); _configuracoes.Fechou += () => _configurar.IsChecked = false;
            _corpo.Children.Add(tudo); _corpo.Children.Add(_recado); _corpo.Children.Add(_configuracoes);
            Children.Add(Kit.Em(_corpo, 0, 1));
            tudo.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };
            // os botões não tomam o foco: um clique fora da caixa de texto é que guarda o que foi escrito nela
            PreviewMouseDown += (_, _) => { if (Keyboard.FocusedElement is TextBox t && !t.IsMouseOver) Keyboard.ClearFocus(); };

            Kit.FecharDicas(this);
            m.Mudou += Atualizar; m.Editou += Atualizar; m.Selecionou += Selecionou; m.Conectou += Conectou;
            Cores.Mudou += Atualizar;
            Janela(); Atualizar();
        }

        // ---------------- janela ----------------

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            _fixar.IsChecked = P.Fixado;
            _fixar.Content = Kit.Glifo(P.Fixado ? Icone.AlfinetePreso : Icone.Alfinete);
            _fixar.ToolTip = P.Fixado ? "Soltar do topo" : "Fixar no topo";
            _soltar.IsChecked = _j.Solta;
            _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>A janela vai aparecer, neste tamanho. Em janelas pequenas tudo diminui por igual; em monitores grandes cresce um pouco.</summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima));
            if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
            _minimizada = false; Modelo.Visivel = true; Ler(true); Atualizar();
        }

        public void Minimizada(bool sim) { _minimizada = sim; Modelo.Visivel = !sim; Ler(!sim); }

        /// <summary>A janela sumiu: sem perfil que remapeie, nada mais lê o controle.</summary>
        public void Escondida()
        {
            if (Trocando) return;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); _cartao.Parar(); _pergunta?.Sair(null);
            if (_configuracoes.Aberta) Gaveta(false);
            if (_guia != null) { _corpo.Children.Remove(_guia); _guia = null; }
            Ler(false); Modelo.Visivel = false;
        }

        public void Soltar()
        {
            Ler(false); Cores.Mudou -= Atualizar;
            Modelo.Mudou -= Atualizar; Modelo.Editou -= Atualizar; Modelo.Selecionou -= Selecionou; Modelo.Conectou -= Conectou;
        }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k)
        {
            if (k != Key.Escape || _cartao.Gravando) return false;
            if (_pergunta != null) { _pergunta.Sair(null); return true; }
            if (_guia != null) { Guiar(false); return true; }
            if (_configuracoes.Aberta) { Gaveta(false); return true; }
            return false;
        }

        /// <summary>O passo a passo entra pela direita por cima da tela e sai por onde veio.</summary>
        void Guiar(bool sim)
        {
            if (sim == (_guia != null)) return;
            Suspensa.Fechar(); _cartao.Parar(); if (sim && _configuracoes.Aberta) Gaveta(false);
            var g = _guia ?? new Guide(() => Guiar(false)); _guia = sim ? g : null; g.IsHitTestVisible = sim;
            if (sim) _corpo.Children.Add(g);
            double w = Math.Max(1, ActualWidth); var move = new TranslateTransform(sim ? w : 0, 0); g.RenderTransform = move;
            var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (!sim) a.Completed += (_, _) => _corpo.Children.Remove(g);
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        // ---------------- leitura ao vivo ----------------

        void Ler(bool sim)
        {
            if (sim == _lendo) return;
            _lendo = sim;
            if (sim) CompositionTarget.Rendering += Quadro; else CompositionTarget.Rendering -= Quadro;
        }

        void Quadro(object s, EventArgs e)
        {
            try
            {
                if (_minimizada || _guia != null) return;
                bool vivo = Modelo.Ler(out var l, out var b);
                _palco.Viver(l, b, vivo); _cartao.Viver(l, vivo);
            }
            catch (Exception ex) { Falha.Registrar(ex); }      // sair daqui com erro pararia o desenho do Utilo inteiro
        }

        // ---------------- o que mudou ----------------

        void Atualizar()
        {
            _nomeDoPerfil.Text = Modelo.Perfil.Nome;
            _palco.Atualizar(); _cartao.Atualizar(); _configuracoes.Atualizar();
        }

        void Selecionou() { _palco.Atualizar(); _cartao.Atualizar(); }

        void Conectou(Identidade c, Perfil p) => Dizer($"{c.Nome} conectado. Perfil: {p.Nome}.");

        /// <summary>O clique no desenho: escolhe o botão e abre os ajustes dele. Quem já está em Analógicos ou Gatilhos e clica em um continua lá.</summary>
        void Escolher(Botao b)
        {
            if (_configuracoes.Aberta) Gaveta(false);
            _cartao.Parar(); Modelo.Selecionar(b);
            bool fica = b is Botao.L3 or Botao.R3 && _cartao.Atual == Aba.Analogicos || b is Botao.LT or Botao.RT && _cartao.Atual == Aba.Gatilhos;
            if (!fica) _cartao.Ir(Aba.Mapa);
        }

        public void Abrir(Aba a) => _cartao.Ir(a);
        public void Dizer(string texto, bool problema = false) => _recado.Dizer(texto, problema, null, null);

        void AbrirPerfis() => Suspensa.Abrir(_perfil, 240, s =>
        {
            foreach (var p in P.Perfis) s.Item(p.Nome, p == Modelo.Perfil, () => Modelo.UsarPerfil(p), p.ModeloNome ?? Nomes.Da(p.Familia));
            s.Titulo("Outros");
            s.Item("Criar perfil", false, () => { _cartao.Ir(Aba.Perfis); if (Modelo.Criar("Perfil", false) == null) Dizer($"O limite é de {Preferencias.MaximoDePerfis} perfis. Exclua um para criar outro.", true); }, null, Kit.Glifo(Icone.Mais, 12));
        });

        public async void Excluir(Perfil p)
        {
            if (_pergunta != null) return;
            try
            {
                _pergunta = new QuestionDialog("Excluir perfil", $"O perfil \"{p.Nome}\" e os botões mudados nele serão apagados.", "Excluir");
                _corpo.Children.Add(_pergunta);
                var r = await _pergunta.Resultado;
                if (r != null) Modelo.Excluir(p);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _pergunta = null; }
        }

        public void Vibrar()
        {
            if (Modelo.Demo) _palco.Tremer(Modelo.Perfil.Vibracao / 100.0, GamepadViewModel.DuracaoDoTeste); else Modelo.Vibrar();
        }
    }
}
