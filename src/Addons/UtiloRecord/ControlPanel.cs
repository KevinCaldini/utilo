using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O painel da direita. No modo comum, uma página só; no Modo avançado, cinco abas em forma de botão. Embaixo, sempre no mesmo lugar, o botão de
    /// gravar, que vira Pausar e Parar.
    /// </summary>
    sealed class PainelDeControle : Border
    {
        static readonly (string Glifo, string Nome)[] Nome = { ("\uE7F4", "Captura"), ("\uE714", "Vídeo"), (Icone.Som, "Áudio"), ("\uE81E", "Cenas & Efeitos"), ("\uE74E", "Saída & Atalhos") };
        readonly UtiloRecordView _v; readonly Palco _palco = new(); readonly Grid _abas; readonly RadioButton[] _botoes = new RadioButton[5];
        readonly Pagina[] _avancadas = new Pagina[5]; readonly Pagina _comum; Pagina _atual; int _ordem;
        readonly Button _gravar; readonly Grid _andando; readonly Button _pausar;

        public PainelDeControle(UtiloRecordView v)
        {
            _v = v; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Color.FromArgb(0x07, 0xFF, 0xFF, 0xFF)); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            // 3 em cima e 2 embaixo: todos os nomes inteiros, na largura toda
            _abas = new Grid { Margin = new Thickness(Tokens.Respiro, Tokens.Respiro, Tokens.Respiro, 0) }; _abas.RowDefinitions.Add(new RowDefinition()); _abas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            var a = Kit.Colunas("*", "8", "*", "8", "*"); var b = Kit.Colunas("*", "8", "*"); b.VerticalAlignment = VerticalAlignment.Bottom;
            for (int i = 0; i < 5; i++)
            {
                int qual = i; var g = Kit.Glifo(Nome[i].Glifo, 14); g.FontWeight = FontWeights.Normal; g.Margin = new Thickness(0, 0, 8, 0);
                var r = _botoes[i] = Kit.Estilo(new RadioButton { Content = Kit.Fila(g, Kit.Meio(Nome[i].Nome)), GroupName = "Record.Abas" }, "PilulaDeAba"); r.Click += (_, __) => Aba(qual);
                (i < 3 ? a : b).Children.Add(Kit.Em(r, (i < 3 ? i : i - 3) * 2));
            }
            _abas.Children.Add(a); _abas.Children.Add(Kit.Em(b, 0, 1));

            _comum = new Pagina(new BlocoDaFonte(v), new BlocoDoSom(v, true, false), new BlocoDoSom(v, false, false), new BlocoDaQualidade(), new BlocoDaWebcam(v, false), new BlocoDosEfeitos());

            _gravar = Kit.Botao("BotaoPrincipal", Peca.ComIcone(Icone.Gravar, "Iniciar gravação", 15), null, Motor.Gravar); _gravar.Height = 40; _gravar.FontSize = 13.5;
            _pausar = Kit.Botao("BotaoLargo", null, null, Motor.Pausar); _pausar.Height = 40; _pausar.FontSize = 13;
            var parar = Kit.Botao("BotaoParar", Peca.ComIcone(Icone.Parar, "Parar", 14), "Para e salva a gravação", Motor.Parar); parar.Height = 40; parar.FontSize = 13;
            _andando = Kit.Colunas("*", "8", "*"); _andando.Children.Add(_pausar); _andando.Children.Add(Kit.Em(parar, 2)); _andando.Visibility = Visibility.Collapsed;
            var pe = new Grid { Margin = new Thickness(Tokens.Respiro), Children = { _gravar, _andando } };

            var tudo = new Grid(); foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) tudo.RowDefinitions.Add(new RowDefinition { Height = h });
            _palco.Margin = new Thickness(0, Tokens.Respiro, 0, 0);
            tudo.Children.Add(_abas); tudo.Children.Add(Kit.Em(_palco, 0, 1)); tudo.Children.Add(Kit.Em(pe, 0, 2)); Child = tudo;
            Modo(false);
        }

        Pagina Avancada(int i) => _avancadas[i] ??= i switch
        {
            0 => new Pagina(new BlocoDaFonte(_v), new BlocoDaImagem(_v), new BlocoDosEfeitos()),
            1 => new Pagina(new BlocoDaQualidade(), new BlocoDoCodificador(), new BlocoDoArquivo()),
            2 => new Pagina(new BlocoDoSom(_v, true, true), new BlocoDoSom(_v, false, true), new BlocoDasTrilhas()),
            3 => new Pagina(new BlocoDasCenas(_v), new BlocoDaWebcam(_v, true), new BlocoDaTransicao(_v), new BlocoDasCamadas(_v), new BlocoDoZoom()),
            _ => new Pagina(new BlocoDaPasta(_v), new BlocoDoReplay(), new BlocoDosAtalhos()),
        };

        /// <summary>O Modo avançado foi ligado ou desligado.</summary>
        public void Modo(bool desliza = true)
        {
            bool av = Escolhas.A.Avancado; _abas.Visibility = Peca.Se(av);
            Ir(av ? Avancada(Escolhas.A.Aba) : _comum, av ? 1 + Escolhas.A.Aba : 0, desliza);
            for (int i = 0; i < 5; i++) _botoes[i].IsChecked = i == Escolhas.A.Aba;
        }

        public void Aba(int i) { if (!Escolhas.A.Avancado) return; Escolhas.A.Aba = i; Escolhas.Guardar(); Modo(); }

        void Ir(Pagina p, int ordem, bool desliza)
        {
            if (p == _atual) return;
            Suspensa.Fechar(); p.Atualizar(); _palco.Trocar(p.Tela, desliza ? Math.Sign(ordem - _ordem) : 0); _atual = p; _ordem = ordem;
        }

        public void Atualizar()
        {
            _atual.Atualizar(); bool anda = Motor.Fase != Fase.Parado;
            _gravar.IsEnabled = !Motor.Comecando; ((TextBlock)((StackPanel)_gravar.Content).Children[1]).Text = Motor.Comecando ? "Começando…" : "Iniciar gravação";
            _pausar.Content = Motor.Fase == Fase.Pausado ? Peca.ComIcone(Icone.Tocar, "Continuar") : Peca.ComIcone(Icone.Pausar, "Pausar");
            if (anda == (_andando.Visibility == Visibility.Visible)) return;
            // um vira o outro: o que sai some e o que entra cresce do meio, no tempo das outras trocas
            var entra = anda ? (FrameworkElement)_andando : _gravar; var sai = anda ? (FrameworkElement)_gravar : _andando;
            sai.Visibility = Visibility.Collapsed; entra.Visibility = Visibility.Visible; entra.RenderTransformOrigin = new Point(0.5, 0.5); var k = new ScaleTransform(0.96, 1); entra.RenderTransform = k;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var t = TimeSpan.FromMilliseconds(Tokens.TrocaDePagina);
            entra.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, t) { EasingFunction = ease }); k.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, t) { EasingFunction = ease });
        }

        public void Medir() => _atual.Medir();
    }
}
