using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A tela: a barra de cima (engrenagem, Modo avançado e Tutorial, nome, botões da janela), a prévia à esquerda e o painel à direita. É a mesma na janela
    /// acoplada e na solta. Só enquanto ela está à vista há prévia, medidores e relógio.
    /// </summary>
    sealed class UtiloRecordView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        const double LarguraMinima = 1060, AlturaMinima = 660, LarguraBoa = 1360, AlturaBoa = 860, VaoDosBotoes = 2;

        readonly UtiloRecordWindow _j;
        readonly CheckBox _avancado; readonly ToggleButton _configurar, _fixar, _soltar;
        readonly Previa _previa = new(); readonly BarraDaPrevia _barra = new(); readonly CartaoDasCenas _cenas; readonly Palco _palco; readonly PainelDeControle _painel;
        readonly SettingsDrawer _configuracoes; readonly NoticeBar _recado = new(); readonly Grid _corpo = new() { ClipToBounds = true };
        readonly DispatcherTimer _anda = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        Tutorial _tutorial; QuestionDialog _pergunta; bool _minimizada, _vista, _refazendo, _adiantando; int _passo; (int, int, int, bool) _pedida; bool _semPlaca;

        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de parar a prévia.</summary>
        public bool Trocando { get; set; }
        /// <summary>Largura por altura da imagem gravada.</summary>
        public double Proporcao => _previa.Proporcao;
        /// <summary>A camada escolhida na prévia.</summary>
        public string Escolhido => _previa.Escolhido;

        public UtiloRecordView(UtiloRecordWindow j)
        {
            _j = j;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) });
            RowDefinitions.Add(new RowDefinition());

            // ---- barra de cima: engrenagem e Modo avançado | ícone e nome, no meio da janela | Tutorial e os botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", sim => _configuracoes.Mostrar(sim));
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho");
            _avancado = Kit.Estilo(new CheckBox { Content = "Modo avançado", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Tokens.Respiro, 0, 0, 0), IsChecked = Escolhas.A.Avancado }, "ChaveDeModo");
            _avancado.Click += (_, __) => Modo(_avancado.IsChecked == true);
            var esquerda = Kit.Fila(_configurar, _avancado); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var titulo = Kit.Texto("Utilo Record", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(PanelWindow.IconeDaLoja(), titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { Escolhas.A.Fixado = sim; Escolhas.Guardar(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(Tutorial.Botao("Utilo Record", "record-tutorial.mp4", () => Ajudar(true)), _fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Bordas.Divisor);
            Children.Add(Cores.Pintar(new Border { Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- 65 | 35, com 8 px em volta e entre as partes; a gaveta passa por cima ----
            _painel = new PainelDeControle(this);
            _cenas = new CartaoDasCenas(this); _palco = new Palco(_cenas, _previa, _barra);
            var tudo = Kit.Colunas("65*", "8", "35*"); tudo.Margin = new Thickness(Tokens.Respiro); tudo.Children.Add(_palco); tudo.Children.Add(Kit.Em(_painel, 2));
            _configuracoes = new SettingsDrawer(this); _configuracoes.Fechou += () => _configurar.IsChecked = false;
            // o recado fica por cima da tela, longe da barra de baixo
            _recado.Margin = new Thickness(16, 0, 16, 76);
            var recado = Kit.Colunas("65*", "35*"); recado.Children.Add(_recado); recado.Background = null;
            _corpo.Children.Add(tudo); _corpo.Children.Add(recado); _corpo.Children.Add(_configuracoes);
            Children.Add(Kit.Em(_corpo, 0, 1));
            tudo.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };
            // os botões não tomam o foco: um clique fora da caixa de texto é que guarda o que foi escrito nela
            PreviewMouseDown += (_, e) => { Gravador.Parar(); if (Keyboard.FocusedElement is TextBox t && !t.IsMouseOver) Keyboard.ClearFocus(); };

            _previa.Escolheu += id => { if (id is not (null or Previa.Cam or Previa.Tela) && Escolhas.A.Avancado) _painel.Aba(PainelDeControle.AbaDeCenas); Refazer(); };
            _previa.Abrir += _ => EditarCena();
            _previa.Mediu += () => { if (!_palco.Andando) PedirPrevia(); }; _palco.Chegou += PedirPrevia;
            _anda.Tick += (_, __) => Andar(); _previa.SemPlaca += () => { _semPlaca = true; Shell.Log("Utilo Record: a prévia passou a vir pela memória."); PedirPrevia(); };
            Kit.FecharDicas(this);
            Escolhas.Mudou += Refazer; Motor.Mudou += Refazer; Motor.Recado += Avisar;
            _painel.Modo(false); _palco.Modo(Escolhas.A.Avancado, false); Janela(); Atualizar();
        }

        // ---------------- janela ----------------

        /// <summary>Botões que dependem de onde a tela está.</summary>
        public void Janela()
        {
            _fixar.IsChecked = Escolhas.A.Fixado; _fixar.Content = Kit.Glifo(Escolhas.A.Fixado ? Icone.AlfinetePreso : Icone.Alfinete); _fixar.ToolTip = Escolhas.A.Fixado ? "Soltar do topo" : "Fixar no topo";
            _soltar.IsChecked = _j.Solta; _soltar.ToolTip = _j.Solta ? "Voltar para a barra de tarefas" : "Soltar em uma janela";
        }

        /// <summary>Em janelas pequenas (resolução baixa ou escala alta) tudo diminui por igual; em monitores grandes cresce um pouco.</summary>
        public void Ajustar(double w, double h)
        {
            double k = Math.Min(1, Math.Min(w / LarguraMinima, h / AlturaMinima));
            if (k == 1) k = Math.Clamp(Math.Min(w / LarguraBoa, h / AlturaBoa), 1, 1.35);
            LayoutTransform = Math.Abs(k - 1) < 0.01 ? null : new ScaleTransform(k, k);
            _vista = IconeNaTela.Aberto = true; Olhar();
        }

        /// <summary>A janela sumiu: a prévia para, e o motor acaba se nada grava.</summary>
        public void Escondida()
        {
            if (Trocando) return;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); Gravador.Parar(); _pergunta?.Sair(null); if (_configuracoes.Aberta) Gaveta(false);
            if (_tutorial != null) { var t = _tutorial; _tutorial = null; t.Soltar(); _corpo.Children.Remove(t); }
            _vista = IconeNaTela.Aberto = false; Olhar();
        }

        public void Minimizada(bool sim) { _minimizada = sim; Olhar(); }

        /// <summary>Há alguém olhando? Só então existem prévia, medidores e relógio.</summary>
        void Olhar()
        {
            bool sim = AVista;
            if (sim == _anda.IsEnabled) return;
            if (sim) { _semPlaca = false; var (w, h) = _previa.Pixels(); if (w == 0) (w, h) = (960, 540); _pedida = (w, h, _previa.Hz(), PelaPlaca); Pedir(); _anda.Start(); Refazer(); Adiantar(); }
            else { _anda.Stop(); Motor.Tela(false); _previa.Apagar(); }
        }

        void PedirPrevia()
        {
            var p = _previa.Pixels(); var novo = (p.W, p.H, _previa.Hz(), PelaPlaca); if (!_anda.IsEnabled || p.W == 0 || novo == _pedida) return;
            _pedida = novo; Pedir();
        }

        bool PelaPlaca => !_semPlaca && Previa.PorPlaca;
        void Pedir() => Motor.Tela(true, _pedida.Item1, _pedida.Item2, _pedida.Item3, _pedida.Item4);

        public void Soltar()
        {
            _vista = IconeNaTela.Aberto = false; Olhar(); _tutorial?.Soltar(); _configuracoes.Soltar();
            Escolhas.Mudou -= Refazer; Motor.Mudou -= Refazer; Motor.Recado -= Avisar;
        }

        /// <summary>Os medidores a 30 por segundo e os números uma vez por segundo. A imagem da prévia não depende daqui.</summary>
        void Andar()
        {
            try
            {
                _previa.Acompanhar(); _painel.Medir(); _barra.Medir();
                if (++_passo % 30 == 0) { _configuracoes.Medir(_previa.Ritmo); PedirPrevia(); }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>Com a interface parada, monta um pedaço por vez do que ainda não foi aberto. Um clique no meio passa na frente.</summary>
        void Adiantar()
        {
            if (_adiantando) return;
            _adiantando = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                _adiantando = false; if (!AVista) return;
                try { if (_painel.Adiantar()) Adiantar(); } catch (Exception ex) { Falha.Registrar(ex); }
            });
        }

        void Refazer()
        {
            if (_refazendo) return;
            _refazendo = true;
            // depois do clique que mudou algo: o botão que o disparou pode ser um dos que se refazem
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { _refazendo = false; Atualizar(); });
        }

        void Atualizar()
        {
            if (!_vista) return;
            // o modo simples só tem as três prontas: uma cena da pessoa que ficou no vídeo (de antes, ou de uma gravação que acabou agora) dá lugar à parecida
            if (!Escolhas.A.Avancado && Motor.Fase == Fase.Parado && !Escolhas.A.Atual.Pronta) Cenas.Modo(false);
            _painel.Atualizar(); _cenas.Atualizar(); _barra.Atualizar(); _previa.Atualizar(); if (_configuracoes.Aberta) _configuracoes.Atualizar();
        }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }

        /// <summary>O vídeo que explica o Utilo Record: entra pela direita por cima da tela e sai por onde veio.</summary>
        void Ajudar(bool sim)
        {
            if (sim == (_tutorial != null)) return;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); if (sim && _configuracoes.Aberta) Gaveta(false);
            var t = _tutorial ?? new Tutorial(() => Ajudar(false), "Como usar o Utilo Record", "record-tutorial.mp4");
            _tutorial = sim ? t : null; t.IsHitTestVisible = sim; if (sim) _corpo.Children.Add(t);
            double w = Math.Max(1, ActualWidth); var move = new TranslateTransform(sim ? w : 0, 0); t.RenderTransform = move;
            var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            a.Completed += (_, __) => { if (!sim) { t.Soltar(); _corpo.Children.Remove(t); } else if (_tutorial == t) t.Tocar(); };
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k)
        {
            if (_tutorial != null) { if (k != Key.Escape) return false; Ajudar(false); return true; }
            if (_pergunta != null) { if (k == Key.Escape) _pergunta.Sair(null); return k is Key.Escape or Key.Delete; }
            if (k == Key.Escape && _configuracoes.Aberta) { Gaveta(false); return true; }
            return k == Key.Escape && _cenas.Cancelar() || _previa.Tecla(k);
        }

        // ---------------- o que os cartões pedem ----------------

        public void Esconder() => _j.Esconder();
        public void Escolher(string id) => _previa.Escolher(id);

        /// <summary>Liga ou desliga o Modo avançado: a prévia e as cenas trocam de lugar, e o painel desliza para a página do modo.</summary>
        void Modo(bool avancado)
        {
            _avancado.IsChecked = avancado; Suspensa.Fechar(); MenuDeContexto.Fechar(); Cenas.Modo(avancado); _cenas.Atualizar(); _painel.Modo(); _palco.Modo(avancado, true);
        }

        /// <summary>Abre a aba Cenas, ligando o Modo avançado se for preciso.</summary>
        public void EditarCena(Cena c = null)
        {
            if (!Escolhas.A.Avancado) Modo(true);
            if (c != null) Cenas.Ir(c.Id);
            _painel.Aba(PainelDeControle.AbaDeCenas); Refazer();
        }

        /// <summary>Um clique numa cena do cartão: ela vai para o vídeo, e as opções dela aparecem à direita.</summary>
        public void IrParaCena(Cena c) => EditarCena(c);

        /// <summary>Excluir sempre pergunta: o arranjo de uma cena não tem como voltar.</summary>
        public async void ExcluirCena(Cena c)
        {
            if (_pergunta != null) return;
            try
            {
                var p = _pergunta = new QuestionDialog($"Excluir a cena \"{c.Nome}\"?", c.Pronta ? "Ela sai do Modo avançado e continua no modo simples. Para trazer de volta, clique no lápis e em Restaurar prontas." : "O arranjo, os efeitos e o atalho dela serão perdidos.", "Excluir");
                _corpo.Children.Add(p); if (await p.Resultado != null) Cenas.Excluir(c);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _pergunta = null; }
        }

        /// <summary>Guarda o arranjo de agora numa cena nova e abre as opções dela, com o nome pronto para ser escrito.</summary>
        public void NovaCena() { Cenas.Nova(); EditarCena(); Atualizar(); _painel.Nomear(); }

        /// <summary>Os atalhos globais, na aba Saída.</summary>
        public void AbrirAtalhos() => _painel.AbrirAtalhos();

        /// <summary>Arrastar a imagem da webcam dentro da máscara. Se a cena não mostra a webcam, vai para uma que mostra.</summary>
        public void EnquadrarWebcam() { if (!Escolhas.A.Atual.Cam || !Escolhas.A.CamNoAr) Cenas.LigarWebcam(true); _previa.Enquadrar(true); }

        public void Dizer(string texto, bool problema = false, string acao = null, Action faz = null) => _recado.Dizer(texto, problema, acao, faz);

        /// <summary>Alguém está olhando esta tela agora.</summary>
        public bool AVista => _vista && !_minimizada;

        /// <summary>Um recado do motor. Com a janela fora da vista, quem avisa é a Entry.</summary>
        void Avisar(string texto, bool problema, string arquivo)
        {
            if (AVista) Dizer(texto, problema, arquivo == null ? null : "Mostrar na pasta", arquivo == null ? null : () => Mostrar(arquivo));
        }

        public string Arquivo(string titulo, string filtro) => _j.Segurar(() => { var d = new Microsoft.Win32.OpenFileDialog { Title = titulo, Filter = filtro }; return d.ShowDialog(Window.GetWindow(this)) == true ? d.FileName : null; });
        public string Pasta(string titulo, string de) => _j.Segurar(() => { var d = new Microsoft.Win32.OpenFolderDialog { Title = titulo }; if (Directory.Exists(de)) d.InitialDirectory = de; return d.ShowDialog(Window.GetWindow(this)) == true ? d.FolderName : null; });

        /// <summary>Abre a pasta no Explorador, com o arquivo já marcado.</summary>
        public void Mostrar(string caminho, bool pasta = false)
        {
            try
            {
                if (pasta) { Directory.CreateDirectory(caminho); Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true })?.Dispose(); }
                else Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{caminho}\"") { UseShellExecute = false })?.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException or NotSupportedException) { Falha.Registrar(ex); Dizer("Não foi possível abrir a pasta.", true); }
        }

        /// <summary>A pessoa arrasta a área na tela congelada. Esta janela não aparece na imagem congelada, mesmo com "Esconder" desligado.</summary>
        public void EscolherRegiao(Action<System.Drawing.Rectangle> escolheu)
        {
            if (Motor.Fase != Fase.Parado) { Dizer("Pare a gravação para trocar o que é gravado.", true); return; }
            var w = _j.Atual; w.Hold++; Janelas.Esconder(w.Handle, true);
            // um instante para o Windows tirar a janela da imagem antes de congelar a tela
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            t.Tick += (_, __) =>
            {
                t.Stop();
                try
                {
                    new ScreenSelector().StartRegion(r =>
                    {
                        w.Hold--; _j.Esconder(); if (w.IsVisible) w.BringToFront();
                        if (r is not { } q) return;
                        if (q.Width < 64 || q.Height < 64) { Dizer("A região é pequena demais. Escolha uma de pelo menos 64 × 64.", true); return; }
                        // lados pares: é o que os formatos de vídeo aceitam
                        escolheu(new(q.X, q.Y, q.Width & ~1, q.Height & ~1));
                    });
                }
                catch (Exception ex) { w.Hold--; _j.Esconder(); Falha.Registrar(ex); Dizer("Não foi possível abrir a escolha de região.", true); }
            };
            t.Start();
        }
    }
}
