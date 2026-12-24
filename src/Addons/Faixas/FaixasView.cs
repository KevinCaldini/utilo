using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// A tela: cabeçalho, ferramentas, faixas e a gaveta de Configurações. É a mesma na janela acoplada e na solta. Aqui ficam a janela, o
    /// ponto da música e os comandos; abrir, separar e exportar estão em FaixasView.Files.cs.
    /// </summary>
    sealed partial class FaixasView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        const double LarguraMinima = 1000, AlturaMinima = 668, LarguraBoa = 1360, AlturaBoa = 790;
        const double AlturaCabecalho = 53, Respiro = 12, VaoDosBotoes = 2;

        readonly UtiloFaixasWindow _j;
        readonly ToolsCard _ferramentas = new();
        readonly TracksCard _faixas = new();
        readonly SettingsDrawer _configuracoes;
        readonly NoticeBar _recado = new();
        readonly ToggleButton _configurar, _fixar, _soltar;
        readonly MotorDeFaixas _motor = new();
        Musica _m;
        string _pasta;
        bool _arrasta, _quadros, _segue = true;

        static Preferencias P => FaixasSettings.Valor;

        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de parar o som.</summary>
        public bool Trocando { get; set; }
        /// <summary>Nada aberto nem separando: o painel espera um arquivo.</summary>
        public bool EsperandoArquivo => _m == null && _obra == null;

        public FaixasView(UtiloFaixasWindow j)
        {
            _j = j;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(AlturaCabecalho) });
            RowDefinitions.Add(new RowDefinition());

            // ---- cabeçalho: engrenagem | ícone e nome | botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", sim => _configuracoes.Mostrar(sim));
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho");
            _configurar.HorizontalAlignment = HorizontalAlignment.Left; _configurar.Margin = new Thickness(12, 0, 0, 0);
            var icone = Kit.Glifo("\uE8D6", 18); icone.Name = "HeadIcon"; icone.Width = 18;
            var titulo = Kit.Texto("Utilo Faixas", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(icone, titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; FaixasSettings.Touch(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(_fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, 12, 0);
            cab.Children.Add(_configurar); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            Children.Add(Cores.Pintar(new Border { Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- os dois cartões, com 12 px dos quatro lados e entre eles; a gaveta passa por cima ----
            var cartoes = new Grid { Margin = new Thickness(Respiro) };
            cartoes.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26, GridUnitType.Star), MinHeight = 158 });
            cartoes.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Respiro) });
            cartoes.RowDefinitions.Add(new RowDefinition { Height = new GridLength(74, GridUnitType.Star) });
            cartoes.Children.Add(_ferramentas); cartoes.Children.Add(Kit.Em(_faixas, 0, 2)); cartoes.Children.Add(Kit.Em(_recado, 0, 2));
            _configuracoes = new SettingsDrawer(this);
            _configuracoes.Fechou += () => _configurar.IsChecked = false;
            var corpo = new Grid { ClipToBounds = true };
            corpo.Children.Add(cartoes); corpo.Children.Add(_configuracoes);
            Children.Add(Kit.Em(corpo, 0, 1));
            // um clique fora fecha a gaveta
            cartoes.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };

            Ligar();
            Kit.FecharDicas(this);
            IsVisibleChanged += (_, __) => Correr();
            Cores.Mudou += Repintar;
            Janela();
        }

        void Ligar()
        {
            _ferramentas.PedirArquivo += EscolherArquivo; _faixas.PedirArquivo += EscolherArquivo;
            _ferramentas.Remover += Remover;
            _ferramentas.Modo += TrocarModo;
            _ferramentas.Inicio += () => Ir(0);
            _ferramentas.Tocar += Tocar;
            _ferramentas.Passo += Passo;
            _ferramentas.Repetir += Repetir;
            _ferramentas.Ir += s => Ir((long)Math.Round(s * 1000) * Som.QuadrosPorMs);
            // sem música, o teclado ainda chega às duas caixas
            _ferramentas.Tom += d => { if (_m == null) return; _m.Tom = d == 0 ? 0 : Math.Clamp(_m.Tom + d, -6, 6); Valores(); };
            _ferramentas.Velocidade += d => { if (_m == null) return; _m.Velocidade = d == 0 ? 1 : Math.Clamp(Math.Round(_m.Velocidade + d * 0.05, 2), 0.5, 1.5); Valores(); };
            _ferramentas.Redefinir += Redefinir;
            _ferramentas.Exportar += Exportar;

            _faixas.Cancelar += Cancelar;
            _faixas.Baixar += BaixarFaixa;
            _faixas.Mudou += Planejar;
            _faixas.Editou += fim => { if (fim) Planejar(); else _ferramentas.Andar(_motor.Posicao, _m.Total); };
            _faixas.Rolou += () => _segue = _faixas.Vista.Ve(_motor.Posicao);
            _faixas.Regua.Ir += q => Ir(q, false);
            _faixas.Regua.Arrastando += sim => { _arrasta = sim; if (!sim) _segue = true; Correr(); };
            _motor.Parou += erro => Dispatcher.BeginInvoke(() =>
            {
                if (_m == null || !_motor.Tocando) return;
                _motor.Acabou(erro == null);
                if (erro != null) _recado.Dizer(erro, true);
                Estado();
            });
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

        /// <summary>Em janelas pequenas (resolução baixa ou escala alta) tudo diminui por igual; em monitores grandes cresce um pouco.</summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima));
            if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
        }

        /// <summary>A janela sumiu (fechada, ou desceu para a barra): o som para e nada fica rodando. Uma separação em andamento continua.</summary>
        public void Escondida()
        {
            if (Trocando) return;
            Suspensa.Fechar();
            _faixas.Desistir();
            if (_motor.Tocando) { _motor.Pausar(); Estado(); }
            if (_configuracoes.Aberta) Gaveta(false);
        }

        public void Soltar()
        {
            Cores.Mudou -= Repintar;
            CompositionTarget.Rendering -= Quadro; _quadros = false;
            _obra?.Cancel(); _exporta?.Cancel();
            _configuracoes.Soltar();
            Fechar();
        }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }
        void Repintar() { _faixas.Repintar(); }

        /// <summary>Janela de escolher arquivo: enquanto aberta, o painel não desce.</summary>
        bool Dialogo(Microsoft.Win32.CommonDialog d)
        {
            var w = _j.Atual;
            w.Hold++;
            try { return d.ShowDialog(w) == true; }
            finally { w.Hold--; w.Activate(); }
        }

        // ---------------- o ponto da música ----------------

        /// <summary>Os quadros da tela só chegam aqui tocando ou arrastando o ponteiro, e com a janela à vista.</summary>
        void Correr()
        {
            bool quer = IsVisible && (_motor.Tocando || _arrasta);
            if (quer == _quadros) return;
            _quadros = quer;
            if (quer) CompositionTarget.Rendering += Quadro; else CompositionTarget.Rendering -= Quadro;
        }

        void Quadro(object s, EventArgs e)
        {
            // uma exceção daqui pararia o desenho do Utilo inteiro
            try { _faixas.Regua.Quadro(); Andar(); } catch (Exception ex) { Falha.Registrar(ex); }
        }

        void Andar()
        {
            if (_m == null) return;
            long q = _motor.Posicao;
            if (_motor.Tocando && !_arrasta)
            {
                if (!_segue) _segue = _faixas.Vista.Ve(q);
                else _faixas.Vista.Mostrar(q, true);
            }
            _faixas.Apontar(q); _ferramentas.Andar(q, _m.Total);
        }

        void Estado() { _ferramentas.Tocando(_motor.Tocando); Correr(); Andar(); }

        void Ir(long quadro, bool mostrar = true)
        {
            if (_m == null) return;
            _motor.Ir(quadro);
            _segue = true;
            if (mostrar) _faixas.Vista.Mostrar(_motor.Posicao, false);
            Andar();
        }

        void Tocar()
        {
            if (_m == null) return;
            if (_motor.Tocando) _motor.Pausar();
            else
            {
                // repetindo, e o ponto está fora do trecho: começa pelo A
                if (_m.A >= 0 && _m.B > _m.A && (_motor.Posicao < _m.A || _motor.Posicao >= _m.B)) _motor.Ir(_m.A);
                _segue = true;
                _motor.Tocar();
            }
            Estado();
        }

        /// <summary>Exatamente o passo escolhido: em 48000 Hz, 1 ms são 48 quadros.</summary>
        void Passo(int lado) { if (_m != null) Ir(_motor.Posicao + (long)lado * P.PassoMs * Som.QuadrosPorMs); }

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k, bool repetida)
        {
            switch (k)
            {
                case Key.Space: if (!repetida) Tocar(); return true;
                case Key.Left: Passo(-1); return true;
                case Key.Right: Passo(1); return true;
                case Key.Escape:
                    if (_faixas.Desistir()) return true;
                    if (_configuracoes.Aberta) { Gaveta(false); return true; }
                    return false;
                default: return false;
            }
        }

        void Repetir()
        {
            if (_m == null) return;
            long q = _motor.Posicao;
            if (_m.A < 0) _m.A = Math.Min(q, Math.Max(0, _m.Total - Som.Taxa / 20));
            else if (_m.B < 0)
            {
                // marcado de trás para a frente também vale; o menor trecho é de 50 ms
                (_m.A, _m.B) = q < _m.A ? (q, _m.A) : (_m.A, q);
                if (_m.B - _m.A < Som.Taxa / 20) _m.B = Math.Min(_m.Total, _m.A + Som.Taxa / 20);
            }
            else _m.A = _m.B = -1;
            _faixas.Trecho(_m.A, _m.B); _ferramentas.Trecho(_m.A >= 0, _m.B >= 0);
            Planejar();
            if (_m.B >= 0) Ir(_m.A);
        }

        // ---------------- mudanças ----------------

        /// <summary>Leva o que está na tela para o som.</summary>
        void Planejar()
        {
            // as faixas encurtaram para antes do trecho que repete: ele deixa de existir
            if (_m.B > _m.Total || _m.A >= _m.Total) { _m.A = _m.B = -1; _faixas.Trecho(-1, -1); _ferramentas.Trecho(false, false); }
            _motor.Plano = _m.Plano();
            Andar();
        }

        void Valores() { _ferramentas.Valores(_m.Tom, _m.Velocidade); Planejar(); }

        void Redefinir(FrameworkElement botao)
        {
            void Tom() { _m.Tom = 0; _m.Velocidade = 1; Valores(); }
            if (!_m.Editada) { Tom(); return; }
            Suspensa.Abrir(botao, 250, s =>
            {
                s.Titulo("O que voltar ao original?");
                s.Item("Só o tom e a velocidade", false, Tom);
                s.Item("Tudo", false, () =>
                {
                    foreach (var t in _m.Trilhas) t.Inicio = t.CorteIni = t.CorteFim = 0;
                    _faixas.Atualizar(); Tom();
                }, "Também os cortes e as posições das faixas");
            }, direita: true);
        }

        /// <summary>Configurações mudou o passo.</summary>
        public void MudouPasso() => _ferramentas.Passos();
        /// <summary>A pasta da música aberta: a limpeza do cache não mexe nela.</summary>
        public string PastaAberta => _pasta;
        public bool Separando => _obra != null;
    }
}
