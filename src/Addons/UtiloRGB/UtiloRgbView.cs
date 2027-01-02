using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Faixas;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// A tela: uma barra só em cima (engrenagem, nome e botões da janela), a barra de ícones na esquerda e a página ao lado. É a mesma na janela
    /// acoplada e na solta. Aqui ficam a janela, a troca de páginas, os perfis e o "aplicar"; cada página cuida do que mostra.
    /// </summary>
    sealed class UtiloRgbView : Grid
    {
        /// <summary>O menor tamanho em que tudo cabe sem apertar; em janelas menores a tela inteira diminui por igual.</summary>
        const double LarguraMinima = 1060, AlturaMinima = 690, LarguraBoa = 1360, AlturaBoa = 790, VaoDosBotoes = 2;
        public const string Inicio = "inicio", Personalizado = "personalizado";

        readonly UtiloRgbWindow _j;
        readonly RgbSidebarControl _barra = new();
        readonly Palco _palco = new();
        readonly SettingsDrawer _configuracoes;
        readonly NoticeBar _recado = new();
        readonly ToggleButton _configurar, _fixar, _soltar;
        readonly Grid _corpo = new() { ClipToBounds = true };
        readonly HomePage _inicio;
        readonly Dictionary<string, WorkspacePage> _mesas = [];
        readonly CancellationTokenSource _sair = new();
        QuestionDialog _pergunta;
        FloatingCard _flutua;
        string _pagina;

        static Preferencias P => RgbProfileStorage.Valor;

        /// <summary>A mesma tela está passando de uma janela para a outra: não é hora de soltar a conexão.</summary>
        public bool Trocando { get; set; }
        public Estado Estado { get; private set; } = RgbEffectEngine.Atual;
        /// <summary>O programa OpenRGB neste PC. Nulo: ainda não foi procurado.</summary>
        public OpenRgbApp.Situacao Programa { get; private set; }

        public UtiloRgbView(UtiloRgbWindow j)
        {
            _j = j;
            Cores.Vestir(this);
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.BarraDoTopo) });
            RowDefinitions.Add(new RowDefinition());

            // ---- barra de cima: engrenagem e Tutorial | ícone e nome, no meio da janela | botões da janela ----
            var cab = Kit.Colunas("*", "Auto", "*"); cab.Background = Brushes.Transparent;
            cab.MouseLeftButtonDown += (_, e) => { if (_j.Solta && e.ButtonState == MouseButtonState.Pressed) { try { _j.Atual.DragMove(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); } } };
            _configurar = Kit.Chave("Chave", Kit.Glifo(Icone.Ajustes, 14), "Configurações", sim => _configuracoes.Mostrar(sim));
            _configurar.SetResourceReference(HeightProperty, "AlturaDoCabecalho"); _configurar.SetResourceReference(WidthProperty, "AlturaDoCabecalho");
            var titulo = Kit.Texto("Utilo RGB", "PageTitle"); titulo.Margin = new Thickness(10, 0, 0, 0); titulo.FontSize = 15; titulo.FontWeight = FontWeights.SemiBold;
            var meio = Kit.Fila(PanelWindow.IconeDaLoja(), titulo); meio.IsHitTestVisible = false;
            _fixar = Kit.Chave("ChaveIcone", null, null, sim => { P.Fixado = sim; RgbProfileStorage.Touch(); _j.Fixar(sim); Janela(); });
            _soltar = Kit.Chave("ChaveJanela", Kit.Glifo(Icone.Soltar), null, _ => _j.AlternarSolta());
            var direita = Kit.Fila(_fixar, _soltar, Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Minimizar, 10), "Minimizar", () => _j.Minimizar()), Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Fechar, 10), "Fechar", () => _j.Fechar()));
            for (int i = 1; i < direita.Children.Count; i++) ((FrameworkElement)direita.Children[i]).Margin = new Thickness(VaoDosBotoes, 0, 0, 0);
            direita.HorizontalAlignment = HorizontalAlignment.Right; direita.Margin = new Thickness(0, 0, Tokens.Respiro, 0);
            var ajuda = Tutorial.Botao("Utilo RGB", "rgb-tutorial.mp4", () => Ajudar(true)); ajuda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var esquerda = Kit.Fila(_configurar, ajuda); esquerda.HorizontalAlignment = HorizontalAlignment.Left; esquerda.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            cab.Children.Add(esquerda); cab.Children.Add(Kit.Em(meio, 1)); cab.Children.Add(Kit.Em(direita, 2));
            var faixa = new Border { Child = cab, BorderThickness = new Thickness(0, 0, 0, 1) };
            Cores.Pintar(faixa, Border.BackgroundProperty, Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)); Cores.Pintar(faixa, Border.BorderBrushProperty, Bordas.Divisor);
            Children.Add(Cores.Pintar(new Border { Child = faixa }, Border.BackgroundProperty, Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));

            // ---- a barra de ícones e a página, com 8 px em volta e entre elas; a gaveta passa por cima ----
            var tudo = Kit.Colunas("Auto", "*"); tudo.Margin = new Thickness(Tokens.Respiro);
            _palco.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            tudo.Children.Add(_barra); tudo.Children.Add(Kit.Em(_palco, 1));
            _configuracoes = new SettingsDrawer(this);
            _configuracoes.Fechou += () => _configurar.IsChecked = false;
            _corpo.Children.Add(tudo); _corpo.Children.Add(_recado); _corpo.Children.Add(_configuracoes);
            Children.Add(Kit.Em(_corpo, 0, 1));
            // um clique fora fecha a gaveta
            tudo.PreviewMouseLeftButtonDown += (_, e) => { if (_configuracoes.Aberta) { Gaveta(false); e.Handled = true; } };

            // os botões não tomam o foco: um clique fora da caixa de texto é que guarda o que foi escrito nela
            PreviewMouseDown += (_, e) => { if (Keyboard.FocusedElement is TextBox t && !t.IsMouseOver) Keyboard.ClearFocus(); };

            _inicio = new HomePage(this);
            _barra.Abrir += p => Ir(p);
            _barra.Novo += NovoPerfil;
            _barra.Menu += MenuDoPerfil;
            _barra.Montar(P.Perfis, EmUso());
            Ir(Inicio);
            Kit.FecharDicas(this);
            Cores.Mudou += Repintar;
            RgbEffectEngine.Mudou += MotorMudou;
            Janela();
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
            RgbEffectEngine.Tela(true);
            AbrirSozinho();
        }

        bool _abriu;

        /// <summary>Com a permissão já dada, abrir a janela basta: o OpenRGB fechado, ou aberto sem alcançar as memórias, volta como administrador.</summary>
        async void AbrirSozinho()
        {
            try
            {
                Programa = await Task.Run(OpenRgbApp.Ver); Atualizar();
                if (_abriu || Programa is not { Autorizado: true }) return;
                _abriu = true;
                await Task.Run(OpenRgbApp.AbrirQuieto);
                Conferir();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>A janela sumiu: a conexão fica só se há um efeito andando nas luzes.</summary>
        public void Escondida()
        {
            if (Trocando) return;
            _abriu = false;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); LedCountHelp.Fechar(); _pergunta?.Sair(null); _flutua?.Sair();
            if (_configuracoes.Aberta) Gaveta(false);
            if (_tutorial != null) { var t = _tutorial; _tutorial = null; t.Soltar(); _corpo.Children.Remove(t); AcertarCenas(); }
            RgbEffectEngine.Tela(false);
        }

        public void Soltar()
        {
            _tutorial?.Soltar();
            Cores.Mudou -= Repintar; RgbEffectEngine.Mudou -= MotorMudou; _sair.Cancel();
            RgbEffectEngine.Tela(false);
        }

        Tutorial _tutorial;

        /// <summary>O vídeo que explica o Utilo RGB: entra pela direita por cima da tela e sai por onde veio.</summary>
        void Ajudar(bool sim)
        {
            if (sim == (_tutorial != null)) return;
            Suspensa.Fechar(); MenuDeContexto.Fechar(); LedCountHelp.Fechar(); _flutua?.Sair(); if (sim && _configuracoes.Aberta) Gaveta(false);
            var t = _tutorial ?? new Tutorial(() => Ajudar(false), "Como usar o Utilo RGB", "rgb-tutorial.mp4");
            _tutorial = sim ? t : null; t.IsHitTestVisible = sim; AcertarCenas();
            if (sim) _corpo.Children.Add(t);
            double w = Math.Max(1, ActualWidth); var move = new TranslateTransform(sim ? w : 0, 0); t.RenderTransform = move;
            var a = new DoubleAnimation(sim ? w : 0, sim ? 0 : w, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            // fechado antes de a entrada terminar: o vídeo nem começa
            a.Completed += (_, __) => { if (!sim) { t.Soltar(); _corpo.Children.Remove(t); } else if (_tutorial == t) t.Tocar(); };
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }

        /// <summary>As cenas do Início só andam com a janela à vista e nada por cima dela.</summary>
        void AcertarCenas() => RelogioDasCenas.Parado = _minimizada || _tutorial != null;
        bool _minimizada;
        public void Minimizada(bool sim) { _minimizada = sim; AcertarCenas(); }

        void Gaveta(bool sim) { _configuracoes.Mostrar(sim); _configurar.IsChecked = sim; }
        void Repintar() { foreach (var m in _mesas.Values) m.Repintar(); _barra.Montar(P.Perfis, EmUso()); _barra.Marcar(_pagina); }

        /// <summary>Uma tecla com a janela em foco. Verdadeiro: era nossa.</summary>
        public bool Tecla(Key k)
        {
            if (k != Key.Escape) return false;
            if (_pergunta != null) { _pergunta.Sair(null); return true; }
            if (_flutua != null) { _flutua.Sair(); return true; }
            if (_tutorial != null) { Ajudar(false); return true; }
            // com o foco na caixa, o Esc é dela: devolve o número de antes e fecha a explicação junto
            if (Keyboard.FocusedElement is not TextBox && LedCountHelp.Fechar()) return true;
            if (_configuracoes.Aberta) { Gaveta(false); return true; }
            return false;
        }

        // ---------------- a conexão ----------------

        void MotorMudou(Estado e) => Dispatcher.BeginInvoke(() =>
        {
            bool eraPronto = Estado.Pronto;
            // parado é só a janela que se escondeu: a tela continua com as últimas peças vistas
            if (e.Situacao == Situacao.Parado) return;
            Estado = e;
            Atualizar();
            if (eraPronto != e.Pronto) Conferir();
        });

        /// <summary>Procura o programa OpenRGB e os rivais dele, fora da linha da interface.</summary>
        public async void Conferir()
        {
            try { Programa = await Task.Run(OpenRgbApp.Ver); Atualizar(); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        public void Atualizar()
        {
            _inicio.Atualizar();
            foreach (var m in _mesas.Values) m.Atualizar();
            _configuracoes.Atualizar();
        }

        /// <summary>Um cartão por cima da janela inteira. Um de cada vez.</summary>
        public void Flutuar(FloatingCard c)
        {
            if (_flutua != null || _pergunta != null) return;
            Suspensa.Fechar(); LedCountHelp.Fechar();
            _flutua = c; c.Fechou += () => { if (_flutua == c) _flutua = null; };
            SetRowSpan(c, 2); Children.Add(c);
        }

        public void TentarDeNovo() { RgbEffectEngine.TentarDeNovo(); Conferir(); }

        /// <summary>Abre o OpenRGB instalado (o Windows pede a permissão) ou, sem ele, instala.</summary>
        public void AbrirOpenRgb()
        {
            try
            {
                if (Programa?.Exe == null) { if (OpenRgbInstaller.Serve) InstalarOpenRgb(); else OpenRgbApp.AbrirSite(); return; }
                if (OpenRgbApp.PodeAutorizar) { AtivarRam(); return; }
                if (OpenRgbApp.Abrir(Programa.Exe)) RgbEffectEngine.TentarDeNovo();
            }
            catch (Exception ex) { Falha.Registrar(ex); Dizer("Não deu para abrir o OpenRGB.", true); }
        }

        bool _autorizando;

        /// <summary>
        /// "Ativar memória RAM": o Windows pede a permissão uma vez, e o OpenRGB passa a abrir como administrador sozinho, junto com o Utilo. Já
        /// autorizado, só abre.
        /// </summary>
        public async void AtivarRam()
        {
            if (_autorizando) return;
            _autorizando = true;
            try
            {
                var p = Programa ?? await Task.Run(OpenRgbApp.Ver);
                if (p.Exe == null) return;
                var r = OpenRgbApp.Permissao.Pronta;
                if (p.Autorizado) await Task.Run(OpenRgbApp.AbrirQuieto);
                else r = await Task.Run(() => OpenRgbApp.Autorizar(p.Exe));
                switch (r)
                {
                    case OpenRgbApp.Permissao.Pronta:
                        P.AbrirOpenRgb = true; RgbProfileStorage.Touch();
                        RgbEffectEngine.TentarDeNovo();
                        Dizer(p.Autorizado ? "Abrindo o OpenRGB. As luzes aparecem em alguns segundos." : "Pronto. O Windows não vai mais perguntar: a memória RAM é detectada automaticamente.");
                        break;
                    case OpenRgbApp.Permissao.LugarInseguro:
                        // uma pasta que qualquer programa altera não pode abrir como administrador sem perguntar: só desta vez, com a pergunta
                        if (OpenRgbApp.Abrir(p.Exe)) { RgbEffectEngine.TentarDeNovo(); Dizer("O OpenRGB abriu só desta vez. Para não pedir de novo, instale-o em Arquivos de Programas.", true); }
                        break;
                    case OpenRgbApp.Permissao.OutraConta: Dizer("Esta conta do Windows não é de administrador, e a memória RAM só responde a uma que seja.", true); break;
                    case OpenRgbApp.Permissao.Recusada: Dizer("Sem a permissão, a memória RAM fica de fora. As outras luzes continuam funcionando.", true); break;
                    default: Dizer("Não deu para ativar a memória RAM. Tente de novo.", true); break;
                }
                Programa = await Task.Run(OpenRgbApp.Ver);
            }
            catch (Exception ex) { Falha.Registrar(ex); Dizer("Não deu para ativar a memória RAM. Tente de novo.", true); }
            finally { _autorizando = false; Atualizar(); }
        }

        /// <summary>O interruptor da gaveta: ligar é o mesmo botão dos avisos; desligar tira a permissão.</summary>
        public async void DetectarRam(bool sim)
        {
            if (sim) { AtivarRam(); return; }
            try
            {
                bool foi = await Task.Run(OpenRgbApp.Desautorizar);
                Dizer(foi ? "Permissão retirada. A partir da próxima vez, o OpenRGB abre sem alcançar a memória RAM." : "Não deu para retirar a permissão. Tente de novo.", !foi);
                Programa = await Task.Run(OpenRgbApp.Ver);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            Atualizar();
        }

        /// <summary>O andamento da instalação do OpenRGB. Nulo: não está instalando.</summary>
        public string Instalando { get; private set; }

        /// <summary>Instala o OpenRGB e o que falta para ele. Com ele já instalado, só o PawnIO.</summary>
        public async void InstalarOpenRgb()
        {
            if (Instalando != null) return;
            try
            {
                Instalando = "Começando…"; Atualizar();
                bool tem = Programa?.Exe != null;
                var r = await Task.Run(() => OpenRgbInstaller.Instalar(tem, t => Dispatcher.BeginInvoke(() => { if (Instalando == null) return; Instalando = t; Atualizar(); }), _sair.Token));
                Programa = await Task.Run(OpenRgbApp.Ver);
                bool foi = r is OpenRgbInstaller.Resultado.Instalado or OpenRgbInstaller.Resultado.SemMemorias;
                Dizer(r switch
                {
                    OpenRgbInstaller.Resultado.Instalado => tem ? "PawnIO instalado. Se as memórias não aparecerem, reinicie o PC." : "OpenRGB instalado. As luzes aparecem em alguns segundos.",
                    OpenRgbInstaller.Resultado.SemMemorias => "OpenRGB instalado, sem o PawnIO: as memórias ficam de fora até ele entrar.",
                    OpenRgbInstaller.Resultado.Reiniciar => "Instalado. Reinicie o PC para terminar.",
                    OpenRgbInstaller.Resultado.Cancelado => "A instalação foi cancelada.",
                    OpenRgbInstaller.Resultado.SemInternet => "Não deu para baixar. Confira a internet e tente de novo.",
                    OpenRgbInstaller.Resultado.Recusado => "O arquivo baixado não é o oficial. Nada foi instalado.",
                    _ => "A instalação não terminou. Tente de novo.",
                }, !foi && r != OpenRgbInstaller.Resultado.Reiniciar);
                if (foi) RgbEffectEngine.TentarDeNovo();
            }
            catch (Exception ex) { Falha.Registrar(ex); Dizer("A instalação não terminou. Tente de novo.", true); }
            finally { Instalando = null; Atualizar(); }
        }

        public void Dizer(string texto, bool problema = false, string acao = null, Action faz = null) => _recado.Dizer(texto, problema, acao, faz);

        // ---------------- páginas ----------------

        int Ordem(string pagina) => pagina == Inicio ? 0 : pagina == Personalizado ? 1 : 2 + P.Perfis.FindIndex(p => p.Id == pagina);

        public void Ir(string pagina, bool renomear = false)
        {
            Suspensa.Fechar();
            UIElement nova = pagina == Inicio ? _inicio : Mesa(pagina);
            int lado = _pagina == null ? 0 : Math.Sign(Ordem(pagina) - Ordem(_pagina));
            _pagina = pagina;
            _barra.Marcar(pagina);
            if (nova is WorkspacePage m) { m.Abrir(); if (renomear) m.Renomear(); }
            _palco.Trocar(nova, lado);
        }

        WorkspacePage Mesa(string pagina)
        {
            if (_mesas.TryGetValue(pagina, out var m)) return m;
            return _mesas[pagina] = new WorkspacePage(this, pagina == Personalizado ? null : P.Perfis.First(p => p.Id == pagina));
        }

        // ---------------- aplicar ----------------

        /// <summary>A página de onde veio a luz em uso.</summary>
        static string EmUso() => P.Origem is not { } o ? null : o.StartsWith("inicio:", StringComparison.Ordinal) ? Inicio : o.StartsWith("perfil:", StringComparison.Ordinal) ? o[7..] : o == Personalizado ? Personalizado : null;

        /// <summary>Manda uma cena às luzes e a guarda como a que volta sozinha quando o Utilo abre.</summary>
        public void Aplicar(Cena cena, string origem)
        {
            P.EmUso = cena.Copia(); P.Origem = origem; P.NaMemoria = false; RgbProfileStorage.Touch();
            RgbEffectEngine.Aplicar(P.EmUso, true);
            _barra.Usar(EmUso()); Atualizar();
            if (!Estado.Pronto) Dizer(Estado.Situacao == Situacao.Conectando ? "As luzes mudam assim que o OpenRGB responder." : "Escolhido. As luzes mudam quando o OpenRGB estiver aberto.");
        }

        /// <summary>
        /// "Editar módulo": o efeito inteiro (movimento, cores, ritmo e brilho) vai para o Personalizado, e a página dele abre. Não cria perfil nem mexe
        /// nas luzes. Se havia um trabalho lá, o recado traz o botão que o devolve.
        /// </summary>
        public void Editar(Efeito e)
        {
            var antes = P.Personalizado; var nova = new Cena(); nova.Luzes[Cena.Tudo] = Luz.De(e);
            bool havia = !antes.Igual(nova) && antes.Luzes.Values.Any(l => JsonDe(l) != JsonDe(new Luz()));
            Trazer(nova);
            if (havia) Dizer($"\u201C{e.Nome}\u201D entrou no lugar do que estava no Personalizado.", false, "Desfazer", () => Trazer(antes));
            else Dizer($"\u201C{e.Nome}\u201D está no Personalizado. Mude o que quiser.");
        }
        void Trazer(Cena c) { P.Personalizado = c; RgbProfileStorage.Touch(); Ir(Personalizado); }
        static string JsonDe(Luz l) => System.Text.Json.JsonSerializer.Serialize(l);

        public void Apagar()
        {
            var c = new Cena(); c.Luzes[Cena.Tudo] = new Luz { Tipo = TipoDeLuz.DaPeca, Modo = "Static", Cores = ["#000000"] };
            Aplicar(c, "apagado");
        }

        // ---------------- perfis ----------------

        void NovoPerfil()
        {
            var p = RgbProfileStorage.Criar(new Cena());
            if (p == null) return;
            _barra.Montar(P.Perfis, EmUso());
            Ir(p.Id, renomear: true);
        }

        /// <summary>Pede o nome; só depois de confirmar o Personalizado vira um perfil e a página dele volta ao começo.</summary>
        public void GuardarPersonalizado()
        {
            if (P.Perfis.Count >= Preferencias.MaximoDePerfis) { Dizer($"Já são {Preferencias.MaximoDePerfis} perfis. Exclua um para salvar outro.", true); return; }
            Flutuar(new SaveProfileDialog(RgbProfileStorage.NomeLivre(), GuardarCom));
        }

        void GuardarCom(string nome)
        {
            var p = RgbProfileStorage.GuardarPersonalizado(nome);
            if (p == null) return;
            _mesas.Remove(Personalizado);
            _barra.Montar(P.Perfis, EmUso());
            Ir(p.Id);
            Dizer($"\u201C{p.Nome}\u201D foi salvo. O Personalizado voltou ao começo.");
        }

        /// <summary>As cores do perfil mudaram: o botão dele acompanha na hora.</summary>
        public void PintarPerfil(Perfil p) => _barra.Pintar(p);
        public void MudouPerfil() { _barra.Montar(P.Perfis, EmUso()); _barra.Marcar(_pagina); }

        void MenuDoPerfil(UIElement onde, Perfil p) => MenuDeContexto.Abrir(onde,
        [
            new("\uE73E", "Aplicar", () => Aplicar(p.Atual, "perfil:" + p.Id)),
            new(Simbolo.Lapis, "Renomear", () => Ir(p.Id, renomear: true)),
            new(Simbolo.Lixeira, "Excluir", () => Excluir(p), Perigo: true),
        ]);

        public async void Excluir(Perfil p)
        {
            try
            {
                if (_pergunta != null || _flutua != null) return;
                _pergunta = new QuestionDialog("Excluir o perfil?", $"\u201C{p.Nome}\u201D sai da lista e não dá para recuperar. As luzes continuam como estão.", "Excluir");
                SetRowSpan(_pergunta, 2); Children.Add(_pergunta);
                var r = await _pergunta.Resultado; _pergunta = null;
                if (r == null) return;
                int i = P.Perfis.IndexOf(p); if (i < 0) return;
                if (_pagina == p.Id) Ir(Personalizado);
                P.Perfis.RemoveAt(i); _mesas.Remove(p.Id); RgbProfileStorage.Touch();
                MudouPerfil();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }
    }
}
