using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.Sound
{
    /// <summary>O que a tela pede à janela em que está (acoplada na barra ou solta).</summary>
    interface IJanela
    {
        bool Solta { get; }
        PanelWindow Atual { get; }
        void Fixar(bool sim);
        void AlternarSolta();
        void Minimizar();
        void Fechar();
    }

    /// <summary>
    /// A tela do mixer: cabeçalho, Modo Simples (os cartões principais) ou Avançado (barra lateral com Favoritos e as
    /// categorias) e a gaveta do Gravador. É a mesma tela na janela acoplada e na solta.
    /// </summary>
    sealed class SoundView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        public const double LarguraMinima = 1000, AlturaMinima = 660;
        const double LarguraBoa = 1240, AlturaBoa = 780, AlturaCabecalho = 53, Respiro = 12;
        // a página começa rente às abas: dali até o cartão é só a margem dela, a mesma que vai do cartão até a barra de rolagem
        const double Lateral = 52, FimDasAbas = 46, VaoDosBotoes = 2;

        readonly IJanela _j;
        readonly Palco _palco = new();
        readonly StackPanel _lateral = new() { Width = Lateral, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
        readonly List<RadioButton> _abas = new();
        readonly CheckBox _avancado;
        readonly ToggleButton _soltar, _fixar, _gravador, _configurar;
        readonly RecorderDrawer _gaveta;
        readonly GavetaDeConfiguracoes _configuracoes;
        readonly FaixaDoCabo _cabo;
        readonly DispatcherTimer _quadros = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        readonly Stopwatch _relogio = Stopwatch.StartNew();
        double _antes, _segundo;
        Pagina _simples;
        /// <summary>As categorias da barra lateral, de cima para baixo. A aba 0 é a dos Favoritos.</summary>
        internal static readonly TipoCanal[] Categorias = { TipoCanal.Entrada, TipoCanal.Virtual, TipoCanal.Deck, TipoCanal.Saida };
        readonly Pagina[] _paginas = new Pagina[Categorias.Length + 1];
        static int AbaDe(TipoCanal t) => Array.IndexOf(Categorias, t) + 1;
        int _aba;

        public bool Avancado => Store.Mesa.Avancado;

        public SoundView(IJanela j)
        {
            _j = j;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(AlturaCabecalho + Respiro) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            // ---- cabeçalho: modo | ícone e nome | botões, na mesma faixa dos cabeçalhos do Reavo ----
            var cab = new Grid { Background = Brushes.Transparent };
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _avancado = Kit.Estilo(new CheckBox { Content = "Modo avançado", VerticalAlignment = VerticalAlignment.Center }, "ChaveDeModo");
            _avancado.Click += (_, __) => Alternar(_avancado.IsChecked == true);
            var icone = Kit.Glifo(Icone.Som, 18); icone.Name = "HeadIcon"; icone.Width = 18;
            var titulo = Kit.Texto("Utilo Sound", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0);
            titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(icone, titulo); meio.HorizontalAlignment = HorizontalAlignment.Center; meio.IsHitTestVisible = false;
            var ponto = Cores.Pintar(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Margin = new Thickness(2, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, System.Windows.Shapes.Shape.FillProperty, Color.FromRgb(0xE8, 0x48, 0x3F));
            _gravador = Kit.Chave("Chave", Kit.Fila(ponto,
                new TextBlock { Text = "Gravador", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }), null, sim => Abrir(sim ? _gaveta : null));
            ((FrameworkElement)_gravador.Content).Height = 30;    // o texto na mesma altura do de "Modo avançado"
            _gravador.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _gravador.Margin = new Thickness(0, 0, 8, 0);
            // a mesma superfície e a mesma altura do Gravador, num quadrado
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", sim => Abrir(sim ? _configuracoes : null));
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho"); _configurar.Margin = new Thickness(0, 0, 8, 0);
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { Store.Mesa.Fixado = sim; Store.Touch(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var tocar = Icone.TocarNoCirculo(); tocar.Margin = new Thickness(0, 0, 8, 0);
            var ajuda = Kit.Botao("BotaoDoCabecalho", Kit.Fila(tocar, Kit.Meio("Tutorial")), "Assistir ao tutorial em vídeo do Utilo Sound", () => Ajudar(true));
            ((FrameworkElement)ajuda.Content).Height = 30;       // idem ao Gravador: o texto na mesma altura do de "Modo avançado"
            ajuda.Margin = new Thickness(8, 0, 0, 0);
            var esquerda = Kit.Fila(_avancado, ajuda);
            esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(12, 0, 0, 0);
            var direita = Kit.Fila(_gravador, _configurar, _fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()),
                Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, 12, 0);
            // 2 px por fora de cada um: os fundos arredondados do hover e do ligado nunca se encostam
            for (int i = direita.Children.IndexOf(_soltar); i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            cab.Children.Add(meio); cab.Children.Add(esquerda); cab.Children.Add(direita);
            // duas camadas, como lá: o fundo de cartão e, por cima, o véu do cabeçalho com a linha fina embaixo. Os cantos quem
            // arredonda é a janela
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            Children.Add(Cores.Pintar(new Border { Height = AlturaCabecalho, VerticalAlignment = VerticalAlignment.Top, Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- barra lateral e páginas ----
            (string, string)[] abas = Categorias.Select(Pagina.Rotulo).Prepend((Icone.Favoritos, "Favoritos")).ToArray();
            for (int i = 0; i < abas.Length; i++)
            {
                int n = i;
                var b = Kit.Estilo(new RadioButton { Content = Kit.Glifo(abas[i].Item1, 17), ToolTip = abas[i].Item2, GroupName = "Utilo.Sound.Abas", IsChecked = i == 0 }, "Aba");
                ToolTipService.SetPlacement(b, PlacementMode.Right);
                b.Click += (_, __) => Ir(n);
                _abas.Add(b); _lateral.Children.Add(b);
            }
            _lateral.Visibility = Visibility.Collapsed;
            var corpo = new Grid { ClipToBounds = true };
            corpo.Children.Add(_palco); corpo.Children.Add(_lateral);
            _gaveta = new RecorderDrawer(this);
            _configuracoes = new GavetaDeConfiguracoes(this);
            foreach (var g in new Gaveta[] { _gaveta, _configuracoes }) { g.Fechou += () => Abrir(null); corpo.Children.Add(g); }
            _cabo = new FaixaDoCabo();
            Children.Add(Kit.Em(_cabo, 0, 1));
            Children.Add(Kit.Em(corpo, 0, 2));

            Kit.FecharDicas(this);
            // abre no modo em que a pessoa deixou: é ele que diz quais cartões funcionam, também com o painel fechado
            _avancado.IsChecked = Avancado;
            Arrumar();
            _palco.Trocar(Avancado ? PaginaDe(_aba) : Simples(), 0);

            _quadros.Tick += (_, __) => { try { Quadro(); } catch (Exception ex) { Falha.Registrar(ex); } };
            IsVisibleChanged += (_, __) => Visivel(IsVisible);
            Motor.Mudou += Sincronizar0;
            Motor.Terminou += Terminou;
            MidiaDoDeck.Mudou += Sincronizar0;
            Janela();
        }

        public void Soltar()
        {
            Motor.Mudou -= Sincronizar0;
            Motor.Terminou -= Terminou;
            MidiaDoDeck.Mudou -= Sincronizar0;
            _quadros.Stop();
            _gaveta.Soltar();
        }

        // ---------------- janela ----------------

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            bool fixo = Store.Mesa.Fixado;
            _fixar.IsChecked = fixo;
            _fixar.Content = Kit.Glifo(fixo ? Icone.AlfinetePreso : Icone.Alfinete);
            _fixar.ToolTip = fixo ? "Soltar do topo" : "Sempre no topo";
            _soltar.IsChecked = _j.Solta;      // o mesmo ícone, com o fundo azul claro enquanto está solta
            _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>
        /// Ajusta a tela à janela (em DIPs): nas pequenas (resolução baixa ou escala alta) tudo diminui por igual, e em
        /// monitores grandes cresce um pouco, em vez de só espalhar os botões.
        /// </summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima));
            if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
        }

        /// <summary>Uma janela do Windows vai tomar o foco por nossa causa: o painel não desce enquanto isso.</summary>
        public void Segurar(bool sim)
        {
            if (sim) { _segura = _j.Atual; _segura.Hold++; }
            else if (_segura != null) { _segura.Hold--; _segura = null; }
        }
        PanelWindow _segura;

        /// <summary>Ligaram "Utilo Sound" sem o VB-CABLE no Windows.</summary>
        public void ConvidarCabo() => _cabo.Convidar();

        void Visivel(bool sim)
        {
            if (sim == _quadros.IsEnabled) return;
            Motor.Visivel = sim;
            Motor.Aplicar(Store.Mesa);
            if (sim) { _antes = _relogio.Elapsed.TotalSeconds; Sincronizar(null); _quadros.Start(); }
            else { _quadros.Stop(); Suspensa.Fechar(); if (_tutorial is { } t) { _tutorial = null; t.Soltar(); Children.Remove(t); } Store.Touch(); }
        }

        void Quadro()
        {
            double agora = _relogio.Elapsed.TotalSeconds, dt = Math.Min(0.1, agora - _antes);
            _antes = agora;
            foreach (var c in Visiveis()) if (c.IsVisible) c.Quadro(dt);
            _gaveta.Quadro(dt);
            if ((_segundo += dt) < 0.5) return;
            _segundo = 0;
            foreach (var c in Visiveis()) c.Segundo();
        }

        IEnumerable<Cartao> Visiveis() => _palco.Atual is Pagina p ? p.Cartoes : Enumerable.Empty<Cartao>();

        /// <summary>Janela de escolher arquivo: enquanto aberta, o painel não desce.</summary>
        public bool? Dialogo(Microsoft.Win32.CommonDialog d)
        {
            var w = _j.Atual;
            w.Hold++;
            try { return d.ShowDialog(w); }
            finally { w.Hold--; w.Activate(); }
        }

        /// <summary>Uma gaveta por vez: abrir uma fecha a outra (nulo: fecha as duas). Os botões acendem junto.</summary>
        void Abrir(Gaveta qual)
        {
            _gaveta.Mostrar(qual == _gaveta); _configuracoes.Mostrar(qual == _configuracoes);
            _gravador.IsChecked = qual == _gaveta; _configurar.IsChecked = qual == _configuracoes;
        }

        // ---------------- ajuda ----------------

        Tutorial _tutorial;

        /// <summary>O vídeo que explica o mixer: entra pela direita por cima da tela e sai por onde veio.</summary>
        void Ajudar(bool sim)
        {
            if (sim == (_tutorial != null)) return;
            Suspensa.Fechar();
            var t = _tutorial ?? new Tutorial(() => Ajudar(false));
            _tutorial = sim ? t : null;
            t.IsHitTestVisible = sim;
            if (sim) { SetRow(t, 1); SetRowSpan(t, 2); t.Margin = new Thickness(0, -Respiro, 0, 0); Children.Add(t); }
            double w = Math.Max(1, ActualWidth);
            var move = new TranslateTransform(sim ? w : 0, 0); t.RenderTransform = move;
            var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            a.Completed += (_, __) => { if (sim) t.Tocar(); else { t.Soltar(); Children.Remove(t); } };
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        // ---------------- estado ----------------

        /// <summary>Algum valor mudou: leva ao motor na hora e grava depois.</summary>
        public void Mudou() { Motor.Aplicar(Store.Mesa); Store.Touch(); }

        void Sincronizar0() { Sincronizar(null); }

        /// <summary>Acerta os cartões da página com o estado (menos quem já se acertou).</summary>
        public void Sincronizar(Cartao menos)
        {
            foreach (var c in Visiveis().ToList()) if (c != menos) c.Atualizar();
            _gaveta.Atualizar();
            _configuracoes.Atualizar();
            _cabo.Atualizar();
        }

        void Terminou(string id, int vez)
        {
            if (Store.Mesa.Achar(id) is not { } c || !c.Tocando || c.Vez != vez) return;
            // a faixa acabou ou não abriu: a lista continua na próxima
            bool falhou = c.Medidor.Situacao is Situacao.Erro or Situacao.SemFonte;
            if (c.Seguinte(falhou)) { Recomecar(c, true); return; }
            c.Tocando = false;
            Mudou();
            Sincronizar(null);
        }

        /// <summary>A faixa da vez, do começo. Pausado continua pausado, a não ser que "tocar".</summary>
        public void Recomecar(Canal c, bool tocar = false)
        {
            c.Vez++;
            c.Medidor.Posicao = c.Medidor.Duracao = 0;
            c.Medidor.PegarPulo();
            c.Medidor.Mudar(Situacao.Parado);
            Tocar(c, tocar || c.Tocando);
        }

        public void Tocar(Canal c, bool sim)
        {
            c.Tocando = sim;
            if (sim) c.Medidor.Mudar(Situacao.Parado);
            Mudou();
            Sincronizar(null);
        }

        /// <summary>
        /// Leva a faixa a este ponto. Pausada, ela continua dali quando voltar a tocar (o pedido fica guardado: quem acabou de
        /// pausar ainda pode ter o som terminando de parar, e a posição dele passaria por cima).
        /// </summary>
        public void IrPara(Canal c, double segundos) => c.Medidor.IrPara((float)segundos);

        // ---------------- Stream Deck Virtual ----------------

        /// <summary>Toca o botão do começo, no lugar do que estava tocando neste cartão.</summary>
        public void TocarBotao(Canal c, int numero, bool tocar = true)
        {
            if (c.Botao(numero).Audio is not { } audio) return;
            TocarArquivo(c, numero, audio, tocar);
        }

        /// <summary>O som deste botão passa a ser o da vez no player. O teste do editor usa um arquivo que o botão ainda não guardou.</summary>
        public void TocarArquivo(Canal c, int numero, string audio, bool tocar)
        {
            c.BotaoDaVez = numero; c.Arquivo = audio;
            Recomecar(c, tocar);
        }

        /// <summary>Dois botões trocam de lugar.</summary>
        public void TrocarBotoes(Canal c, int a, int b) { c.TrocarBotoes(a, b); Store.Touch(); Sincronizar(null); }

        /// <summary>Guarda um botão editado. Se era o som da vez, o player acompanha.</summary>
        public void PorBotao(Canal c, BotaoDoDeck b)
        {
            var velho = c.Botao(b.Numero);
            int vez = c.Vez;
            c.PorBotao(b);
            // só o som passa pelo motor: arrastar uma cor não mexe nele
            if (c.Vez != vez) Recomecar(c); else { Store.Touch(); Sincronizar(null); }
            foreach (var (antes, agora) in new[] { (velho.Imagem, b.Imagem), (velho.Audio, b.Audio) }) if (antes != agora) MidiaDoDeck.Soltar(antes);
        }

        public string NomeDe(Canal c)
        {
            if (c == null) return "";
            if (c.Tipo == TipoCanal.Deck) return c.Titulo ?? CartaoDeck.SemTitulo;
            if (c.Tipo == TipoCanal.Virtual)
                return c.Fonte switch
                {
                    FonteVirtual.Programa => c.ProgramaNome ?? c.Programa,
                    FonteVirtual.Arquivo when c.Arquivo != null => System.IO.Path.GetFileName(c.Arquivo),
                    FonteVirtual.Cabo => c.AparelhoNome,
                    FonteVirtual.Sistema => CartaoVirtual.TudoNome,
                    _ => "Vazio",
                };
            return Nomes.Curto(Motor.Catalogo.Resolver(c.AparelhoId, c.AparelhoNome, c.Tipo == TipoCanal.Entrada)?.Nome ?? c.AparelhoNome) ?? "Vazio";
        }

        // ---------------- navegação ----------------

        void Alternar(bool avancado)
        {
            if (Avancado == avancado) return;
            var m = Store.Mesa;
            m.Avancado = avancado;
            Suspensa.Fechar(); MenuDeContexto.Fechar();
            // o Stream Deck Virtual só existe no Modo avançado: quem estava na aba dele volta aos Favoritos
            if (!avancado && _aba == AbaDe(TipoCanal.Deck)) { _aba = 0; _abas[0].IsChecked = true; }
            // os cartões que se apagam param de verdade (o motor deixa de recebê-los) e voltam como estavam; só o que tocava não
            // recomeça sozinho: o arquivo fica pausado no ponto em que parou
            if (avancado) m.SoltarRepetidas(); else foreach (var c in m.Canais.Where(c => !m.Ativo(c))) c.Tocando = false;
            Mudou();
            Arrumar();
            if (avancado)
            {
                var t = new TranslateTransform(-Lateral, 0);
                _lateral.RenderTransform = t;
                t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-Lateral, 0, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                _palco.Trocar(PaginaDe(_aba), 1);
            }
            else _palco.Trocar(Simples(), -1);
            Sincronizar(null);
        }

        void Arrumar()
        {
            _palco.Margin = new Thickness(Avancado ? FimDasAbas : 0, 0, 0, 0);
            _lateral.Visibility = Avancado ? Visibility.Visible : Visibility.Collapsed;
        }

        Pagina Simples() => _simples ??= Pagina.Simples(this);

        void Ir(int aba)
        {
            if (aba == _aba) return;
            int dir = aba > _aba ? 1 : -1;
            _aba = aba;
            Suspensa.Fechar();
            _palco.Trocar(PaginaDe(aba), dir);
            Sincronizar(null);
        }

        Pagina PaginaDe(int aba) => _paginas[aba] ??= aba == 0 ? Pagina.Favoritos(this) : Pagina.Categoria(this, Categorias[aba - 1]);

        /// <summary>A lista de favoritos mudou: refeita na próxima vez que aparecer (ou agora, se está na tela).</summary>
        public void FavoritosMudaram()
        {
            if (_paginas[0] == null) return;
            // refaz depois do clique terminar: a estrela clicada pode estar na própria página
            if (Avancado && _aba == 0) Dispatcher.BeginInvoke(() => _paginas[0].Refazer());
            else _paginas[0] = null;
        }

        public void Adicionar(TipoCanal t)
        {
            if (Store.Mesa.Adicionar(t) is not { } c) return;
            // o Windows toca no HI-FI Cable: a saída nova já nasce ouvindo o PC, sem depender de achar a opção em Monitorar
            c.OuvirHiFi = t == TipoCanal.Saida && Motor.Catalogo.AlgoNoHiFi && Motor.Catalogo.HiFi?.Saida != null;
            Mudou();
            _paginas[AbaDe(t)]?.Entrar(c);
            Sincronizar(null);
        }

        public void Apagar(Canal c)
        {
            if (!Store.Mesa.Apagar(c)) return;
            Suspensa.Fechar();
            Mudou();
            foreach (var b in c.Botoes) { MidiaDoDeck.Soltar(b.Imagem); MidiaDoDeck.Soltar(b.Audio); }
            Dispatcher.BeginInvoke(() =>
            {
                _paginas[AbaDe(c.Tipo)]?.Sair(c);
                if (c.Favorito) FavoritosMudaram();
                Sincronizar(null);
            });
        }
    }
}
