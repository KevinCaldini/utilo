using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>Animações de entrada e saída. Cada uma recebe o conteúdo da tela e anima de 0 a 1 (ou de volta).</summary>
    static class Animacoes
    {
        public sealed class Preset
        {
            public string Nome;
            public TimeSpan Entrada, Saida;
            /// <summary>Prepara o conteúdo (transformações) antes de animar.</summary>
            public Action<FrameworkElement> Preparar;
            /// <summary>Anima o conteúdo até "mostrar" (true) ou "esconder" (false); chama done no fim.</summary>
            public Action<Window, FrameworkElement, bool, Action> Animar;
        }

        public static readonly Dictionary<string, Preset> Presets = new()
        {
            ["fade"] = new Preset
            {
                Nome = "Fade suave", Entrada = TimeSpan.FromMilliseconds(400), Saida = TimeSpan.FromMilliseconds(320),
                Preparar = _ => { },
                Animar = (w, c, show, done) => Fade(w, show, show ? 400 : 320, done),
            },
            ["aproximar"] = new Preset
            {
                Nome = "Aproximar", Entrada = TimeSpan.FromMilliseconds(420), Saida = TimeSpan.FromMilliseconds(320),
                Preparar = c => { c.RenderTransformOrigin = new Point(0.5, 0.5); c.RenderTransform = new ScaleTransform(1.06, 1.06); },
                Animar = (w, c, show, done) =>
                {
                    var st = (ScaleTransform)c.RenderTransform;
                    var e = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn };
                    var d = TimeSpan.FromMilliseconds(show ? 420 : 320);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(show ? 1 : 1.06, d) { EasingFunction = e });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(show ? 1 : 1.06, d) { EasingFunction = e });
                    Fade(w, show, show ? 420 : 320, done);
                },
            },
        };

        static void Fade(Window w, bool show, double ms, Action done) => Alfa.Animar(w, show, ms, done);
    }

    /// <summary>
    /// Opacidade da janela inteira feita pelo DWM (camada com opacidade fixa, trocada a cada quadro da tela): a
    /// placa de vídeo só mistura a imagem pronta, sem o WPF redesenhar nem copiar a tela cheia a cada quadro.
    /// </summary>
    static class Alfa
    {
        static readonly Dictionary<Window, double> _atual = new();
        static readonly Dictionary<Window, EventHandler> _rodando = new();

        public static void Definir(Window w, double a)
        {
            a = Math.Clamp(a, 0, 1);
            _atual[w] = a;
            var h = new WindowInteropHelper(w).Handle;
            if (h != IntPtr.Zero) NativeM.SetLayeredWindowAttributes(h, 0, (byte)Math.Round(a * 255), 2 /*LWA_ALPHA*/);
        }

        public static void Esquecer(Window w)
        {
            if (_rodando.Remove(w, out var t)) CompositionTarget.Rendering -= t;
            _atual.Remove(w);
        }

        public static void Animar(Window w, bool show, double ms, Action done)
        {
            if (_rodando.Remove(w, out var old)) CompositionTarget.Rendering -= old;
            double from = _atual.TryGetValue(w, out var a) ? a : (show ? 0 : 1), to = show ? 1 : 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EventHandler tick = null;
            tick = (_, __) =>
            {
                double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / ms);
                double e = show ? 1 - Math.Pow(1 - t, 3) : t * t * t;
                Definir(w, from + (to - from) * e);
                if (t < 1) return;
                CompositionTarget.Rendering -= tick;
                _rodando.Remove(w);
                done?.Invoke();
            };
            _rodando[w] = tick;
            CompositionTarget.Rendering += tick;
        }
    }

    /// <summary>
    /// A Tela de Descanso: uma janela por monitor cobrindo tudo, com o fundo escolhido (a tela de agora, o papel de parede
    /// atual, uma imagem ou um GIF), o vidro fosco quase transparente por cima e os widgets no monitor principal.
    /// Some com qualquer tecla, clique ou movimento de mouse de verdade. Ao sumir, solta tudo (janelas, imagens, GIF).
    /// </summary>
    static class Mesa
    {
        sealed class Tela
        {
            public Window Win;
            public FrameworkElement Content;
            public GifPlayer Gif;
        }

        static readonly List<Tela> _telas = new();
        static readonly List<IMesaWidget> _ativos = new();
        /// <summary>Os quadros do GIF de fundo, um conjunto só para todos os monitores; existem só com a tela aberta.</summary>
        static GifQuadros _gif;
        static bool _closing, _preview;
        static Point _mouse0;
        static DateTime _shownAt;
        /// <summary>Windows bloqueado com a Tela de Descanso aberta: ela fica, só não sai por nada até voltar.</summary>
        static bool _travada;
        /// <summary>Logo depois do desbloqueio: o Enter da senha, cliques e o pulo do mouse não contam como saída.</summary>
        static DateTime _guardaAte;
        /// <summary>Refazendo a superfície de desenho (1 px ida e volta): o gancho deixa o tamanho mudar.</summary>
        static bool _refazendo;
        const int GuardaMs = 700;
        /// <summary>Sessão do Windows bloqueada: GIF e widgets parados.</summary>
        static bool _pausada;

        public static void Pausar(bool pausar)
        {
            if (_pausada == pausar) return;
            _pausada = pausar;
            AplicarPausa();
        }

        static void AplicarPausa()
        {
            foreach (var w in _ativos.OfType<IMesaPausavel>()) { try { w.Pausar(_pausada); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            foreach (var t in _telas) t.Gif?.Pausar(_pausada);
        }
        public static bool Visivel => _telas.Count > 0;
        /// <summary>Aberta como prévia (das configurações): nunca bloqueia o Windows.</summary>
        public static bool Previa => _preview;
        public static event Action Fechou;

        /// <summary>Mostra (ou esconde, se já estiver na tela). idleSince: para o Timer.</summary>
        public static void Alternar(DateTime? idleSince = null, bool preview = false)
        {
            if (Visivel) { Esconder(); return; }
            Mostrar(idleSince ?? DateTime.Now, preview);
        }

        static bool _abrindo, _desistir;

        /// <summary>A extensão está sendo desligada: para de montar o GIF e não abre mais o que estava sendo preparado.</summary>
        public static void Cancelar()
        {
            _desistir = _abrindo;
            if (!Visivel) SoltarGif();
        }

        static void SoltarGif() { _gif?.Dispose(); _gif = null; }

        /// <summary>Começa a montar o GIF fora da tela e espera só o primeiro quadro (até 3 s, para um arquivo lento não prender a abertura).</summary>
        static async System.Threading.Tasks.Task PrepararGif(Config c)
        {
            SoltarGif();
            int maior = System.Windows.Forms.Screen.AllScreens.Max(s => s.Bounds.Width);
            var gif = _gif = new GifQuadros(c.Gif, Math.Min(1920, maior));
            await System.Threading.Tasks.Task.WhenAny(gif.Primeiro, System.Threading.Tasks.Task.Delay(3000));
        }

        /// <summary>
        /// Prepara o fundo numa linha separada (foto, arquivo, desfoque) e só então cria as janelas, invisíveis;
        /// quando a placa de vídeo já desenhou o primeiro quadro, a entrada começa: sem tranco no início.
        /// </summary>
        public static async void Mostrar(DateTime idleSince, bool preview)
        {
            if (Visivel || _abrindo) return;
            _abrindo = true; _desistir = false;
            try
            {
                _closing = false; _preview = preview;
                var c = Settings.Current;
                var preset = Animacoes.Presets.TryGetValue(c.Animacao, out var p) ? p : Animacoes.Presets["fade"];
                Fundos.Pronto fundos;
                try { fundos = await Fundos.Preparar(c); }
                catch (Exception ex) { Shell.Log("fundo: " + ex.Message); fundos = new Fundos.Pronto(); }
                if (Visivel || _desistir) return;
                if (c.Fundo == "gif" && fundos.PorTela.Count == 0)
                {
                    await PrepararGif(c);
                    if (Visivel || _desistir) return;
                }

                foreach (var s in System.Windows.Forms.Screen.AllScreens)
                {
                    try
                    {
                        fundos.PorTela.TryGetValue(Fundos.Id(s), out var img);
                        _telas.Add(Montar(s, img, c, preset, idleSince));
                    }
                    catch (Exception ex) { Shell.Log("mesa (monitor): " + ex.Message); }
                }
                if (_telas.Count == 0) return;
                if (_pausada) AplicarPausa(); // bloqueou enquanto o fundo era preparado
                NativeM.GetCursorPos(out var cp);
                _mouse0 = new Point(cp.X, cp.Y);
                int faltam = _telas.Count;
                bool comecou = false;
                void Comecar()
                {
                    if (comecou || _closing) return;
                    comecou = true;
                    _shownAt = DateTime.UtcNow;
                    foreach (var t in _telas) preset.Animar(t.Win, t.Content, true, null);
                }
                foreach (var t in _telas)
                {
                    preset.Preparar(t.Content);
                    t.Win.ContentRendered += (_, __) => { if (--faltam == 0) t.Win.Dispatcher.BeginInvoke(new Action(Comecar), DispatcherPriority.Render); };
                    t.Win.Show();
                }
                _shownAt = DateTime.UtcNow;
                // garantia: se algum monitor demorar a desenhar, começa assim mesmo
                var guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                guard.Tick += (_, __) => { guard.Stop(); Comecar(); };
                guard.Start();
                // a principal recebe o teclado (para sair pelo teclado)
                var main = _telas.FirstOrDefault(t => t.Win.Tag is true) ?? _telas[0];
                main.Win.Activate();
                Shell.Log(preview ? "prévia" : "mostrando");
            }
            finally { _abrindo = false; if (!Visivel) SoltarGif(); }
        }

        public static void Esconder()
        {
            if (!Visivel || _closing) return;
            _closing = true;
            var preset = Animacoes.Presets.TryGetValue(Settings.Current.Animacao, out var p) ? p : Animacoes.Presets["fade"];
            int left = _telas.Count;
            foreach (var t in _telas.ToList())
                preset.Animar(t.Win, t.Content, false, () => { if (--left == 0) Soltar(); });
            // garantia: se alguma animação não terminar, solta mesmo assim
            var guard = new DispatcherTimer { Interval = preset.Saida + TimeSpan.FromMilliseconds(400) };
            guard.Tick += (_, __) => { guard.Stop(); Soltar(); };
            guard.Start();
        }

        /// <summary>Some na hora, sem animação (o Windows vai bloquear): nada fica para trás.</summary>
        public static void FecharJa()
        {
            if (!Visivel) return;
            _closing = true;
            Soltar();
        }

        static void Soltar()
        {
            if (_telas.Count == 0) return;
            foreach (var w in _ativos) { try { w.Parar(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
            _ativos.Clear();
            foreach (var t in _telas)
            {
                try { t.Gif?.Stop(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                try { Alfa.Esquecer(t.Win); t.Win.Content = null; t.Win.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            _telas.Clear();
            SoltarGif();
            _closing = false;
            _travada = false;
            Fechou?.Invoke();
            // a Moldura de Tela (se ligada) volta para a frente
            try { (AppDomain.CurrentDomain.GetData("Utilo.Moldura.Reafirmar") as Action)?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // as imagens grandes do fundo foram soltas: a memória volta ao Windows
            var aliviar = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            aliviar.Tick += (_, __) => { aliviar.Stop(); try { (AppDomain.CurrentDomain.GetData("Utilo.Aliviar") as Action)?.Invoke(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
            aliviar.Start();
        }

        static Tela Montar(System.Windows.Forms.Screen s, BitmapSource pronto, Config c, Animacoes.Preset preset, DateTime idleSince)
        {
            var b = s.Bounds;
            var win = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = false, Background = Brushes.Black, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = true, Title = "Tela de Descanso", WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000, Top = -32000, Width = 100, Height = 100, Cursor = Cursors.None, Tag = s.Primary,
            };
            var root = new Grid { ClipToBounds = true };
            var bg = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.HighQuality);
            GifPlayer gif = null;
            if (pronto != null) bg.Source = pronto;
            else if (_gif != null) gif = GifPlayer.Play(_gif, bg);
            // vidro: desfoque forte e um véu branco quase transparente (as cores do fundo continuam aparecendo)
            if (c.Vidro && gif != null) bg.Effect = new BlurEffect { Radius = 48, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            if (c.Vidro) { bg.Margin = new Thickness(-60); RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.Linear); }
            root.Children.Add(bg);
            if (c.Vidro)
            {
                // vidro: um véu branco bem leve (menos lavado que antes)
                root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)) });
            }
            // calma: um escurecido leve no todo e uma vinheta suave nas bordas (o texto lê melhor em papéis claros)
            root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x1A, 0, 0, 0)) });
            var vin = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.45), Center = new Point(0.5, 0.45), RadiusX = 0.75, RadiusY = 0.8 };
            vin.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.45));
            vin.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 0.8));
            vin.GradientStops.Add(new GradientStop(Color.FromArgb(0x5A, 0, 0, 0), 1));
            vin.Freeze();
            root.Children.Add(new Border { Background = vin });
            if (s.Primary) root.Children.Add(Widgets(c, idleSince));

            win.Content = root;
            win.SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(win).Handle;
                // começa invisível (opacidade 0 pelo DWM); o WPF tiraria a camada, então a mensagem é interceptada
                HwndSource.FromHwnd(h)?.AddHook((IntPtr hh, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x007C /*WM_STYLECHANGING*/ && w.ToInt32() == -20)
                    {
                        var ss = Marshal.PtrToStructure<NativeM.STYLESTRUCT>(l);
                        ss.New |= 0x80000 | 0x80; // LAYERED | TOOLWINDOW
                        Marshal.StructureToPtr(ss, l, false);
                        handled = true;
                    }
                    else if (msg == 0x0046 /*WM_WINDOWPOSCHANGING*/ && !_refazendo)
                    {
                        var wp = Marshal.PtrToStructure<NativeM.WINDOWPOS>(l);
                        wp.x = b.Left; wp.y = b.Top; wp.cx = b.Width; wp.cy = b.Height; wp.flags &= ~0x3u;
                        Marshal.StructureToPtr(wp, l, false);
                    }
                    return IntPtr.Zero;
                });
                long ex = NativeM.GetWindowLongPtr(h, -20).ToInt64();
                NativeM.SetWindowLongPtr(h, -20, new IntPtr(ex | 0x80 /*TOOLWINDOW*/ | 0x80000 /*LAYERED*/));
                Alfa.Definir(win, 0);
                int v = 1; NativeM.DwmSetWindowAttribute(h, 3 /*TRANSITIONS_FORCEDISABLED*/, ref v, 4);
                NativeM.SetWindowPos(h, new IntPtr(-1), b.Left, b.Top, b.Width, b.Height, 0x0040);
            };
            // sair: Esc e o atalho sempre; "Teclado ou clique na tela": qualquer tecla ou clique (o mouse andando não
            // sai); "Mover o mouse": o mouse andando além de 12 px, qualquer tecla ou clique. A tecla do atalho que
            // abriu (Alt + L ainda apertado, repetindo) nunca conta como saída.
            win.PreviewKeyDown += (_, e) =>
            {
                e.Handled = true;
                var k = e.Key == Key.System ? e.SystemKey : e.Key;
                if (k == Key.Escape) { Sair(); return; }
                if (e.IsRepeat) return;
                // a tecla Windows nunca sai: é o começo do Win + L (bloquear com a Tela de Descanso aberta, que continua)
                if (k is Key.LWin or Key.RWin) return;
                bool modificador = k is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift;
                if (modificador && (DateTime.UtcNow - _shownAt).TotalMilliseconds < 1200) return;
                Sair();
            };
            win.PreviewMouseDown += (_, e) => { e.Handled = true; Sair(); };
            win.MouseMove += (_, __) =>
            {
                if (c.Saida != "mouse") return;
                NativeM.GetCursorPos(out var p);
                if (Math.Abs(p.X - _mouse0.X) > 12 || Math.Abs(p.Y - _mouse0.Y) > 12) Sair();
            };
            // perdeu o foco para outro programa: sai. Perder o foco porque o Windows bloqueou (a tela de senha toma a
            // entrada antes do aviso de bloqueio chegar) não conta: confere um instante depois se a área de trabalho
            // de entrada ainda é a normal
            win.Deactivated += (_, __) =>
            {
                if (win.Tag is not true || _closing || _travada || DateTime.UtcNow < _guardaAte || (DateTime.UtcNow - _shownAt).TotalMilliseconds <= 600) return;
                var confere = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                confere.Tick += (_, __) =>
                {
                    confere.Stop();
                    if (_closing || _travada || DateTime.UtcNow < _guardaAte || _telas.Any(t => t.Win.IsActive)) return;
                    if (EntradaForaDaAreaNormal()) { SessaoBloqueada(); return; }
                    Sair();
                };
                confere.Start();
            };
            return new Tela { Win = win, Content = root, Gif = gif };
        }

        /// <summary>Entrada e saída rápidas: ignora o que vem nos primeiros instantes (a própria tecla do atalho).</summary>
        static void Sair()
        {
            if ((DateTime.UtcNow - _shownAt).TotalMilliseconds < 450) return;
            if (_travada)
            {
                // o aviso de desbloqueio não chegou mas a entrada já voltou à área normal: considera desbloqueado
                if (!EntradaForaDaAreaNormal()) SessaoDesbloqueada();
                return;
            }
            if (DateTime.UtcNow < _guardaAte) return;
            Esconder();
        }

        /// <summary>
        /// O Windows bloqueou (pelo tempo de bloquear, pelo próprio Windows ou Win + L): a Tela de Descanso continua
        /// aberta por trás da tela de senha, com o Timer contando; nada fecha nem recomeça.
        /// </summary>
        /// <summary>A entrada está numa área de trabalho que não é a normal (tela de senha, UAC)?</summary>
        static bool EntradaForaDaAreaNormal()
        {
            var d = NativeM.OpenInputDesktop(0, false, 0x0001 /*DESKTOP_READOBJECTS*/);
            if (d == IntPtr.Zero) return true;   // a área segura do Windows não deixa abrir
            try
            {
                var nome = new StringBuilder(64);
                return NativeM.GetUserObjectInformation(d, 2 /*UOI_NAME*/, nome, nome.Capacity * 2, out _)
                       && !string.Equals(nome.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { NativeM.CloseDesktop(d); }
        }

        public static void SessaoBloqueada()
        {
            if (!Visivel) return;
            _travada = true;
            Shell.Log("bloqueado com a Tela de Descanso aberta: ela continua");
        }

        /// <summary>
        /// Desbloqueou: a Tela de Descanso continua na tela até a pessoa sair do jeito escolhido. A superfície de desenho
        /// é refeita (a troca de área de trabalho pode tê-la perdido), a janela volta para cima de tudo sem roubar o foco
        /// e, passada a guarda, ganha o teclado e a posição do mouse é lida de novo.
        /// </summary>
        public static void SessaoDesbloqueada()
        {
            Pausar(false);
            if (!Visivel) { _travada = false; return; }
            _travada = false;
            _guardaAte = DateTime.UtcNow.AddMilliseconds(GuardaMs);
            foreach (var t in _telas)
            {
                var h = new WindowInteropHelper(t.Win).Handle;
                if (h == IntPtr.Zero) continue;
                _refazendo = true;
                try { RenderKit.RefazerSuperficie(h); }
                finally { _refazendo = false; }
                var b = System.Windows.Forms.Screen.FromHandle(h).Bounds;
                // de volta por cima de tudo, visível, sem ativar (SWP_NOACTIVATE | SWP_SHOWWINDOW)
                NativeM.SetWindowPos(h, new IntPtr(-1), b.Left, b.Top, b.Width, b.Height, 0x0010 | 0x0040);
            }
            var guarda = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(GuardaMs + 20) };
            guarda.Tick += (_, __) =>
            {
                guarda.Stop();
                if (!Visivel || _closing) return;
                NativeM.GetCursorPos(out var cp);
                _mouse0 = new Point(cp.X, cp.Y);   // o mouse de onde a senha foi digitada não conta como "mexeu"
                var main = _telas.FirstOrDefault(t => t.Win.Tag is true) ?? _telas[0];
                main.Win.Activate();                // o teclado volta para ela (sair pelo teclado)
            };
            guarda.Start();
            Shell.Log("desbloqueado: a Tela de Descanso continua até sair");
        }

        /// <summary>Margem fixa da tela, nos 4 lados (px lógicos).</summary>
        const double MargemTela = 32;

        /// <summary>
        /// Os widgets ligados, cada um na sua célula da grade 3x3 (dentro da margem fixa de 32 px). Células diferentes
        /// são independentes; vários na mesma célula ficam um embaixo do outro, na ordem da lista, alinhados como a
        /// célula (esquerda, centro ou direita; topo, meio ou base). O espaçamento escolhido (0 a 32 px) vai embaixo de
        /// cada widget da pilha, menos do último: na borda, quem manda é a margem da tela (nunca 32 + 32).
        /// </summary>
        static FrameworkElement Widgets(Config c, DateTime idleSince)
        {
            var g = new Grid { Margin = new Thickness(MargemTela) };
            var pilhas = new Dictionary<string, StackPanel>();
            StackPanel Pilha(string cel)
            {
                if (pilhas.TryGetValue(cel, out var sp)) return sp;
                sp = new StackPanel
                {
                    VerticalAlignment = cel[0] switch { 't' => VerticalAlignment.Top, 'm' => VerticalAlignment.Center, _ => VerticalAlignment.Bottom },
                    HorizontalAlignment = Horizontal(cel),
                };
                pilhas[cel] = sp;
                g.Children.Add(sp);
                return sp;
            }
            foreach (var cfg in c.Widgets.Where(w => w.Ligado).OrderBy(w => w.Ordem))
            {
                var w = WidgetRegistry.Find(cfg.Id);
                if (w == null) continue;
                try
                {
                    var el = w.Criar(idleSince, _preview);
                    if (el == null) continue;
                    var cel = Array.IndexOf(WidgetCfg.Celulas, cfg.Celula) >= 0 ? cfg.Celula : "bl";
                    el.HorizontalAlignment = Horizontal(cel);
                    Pilha(cel).Children.Add(el);
                    _ativos.Add(w);
                }
                catch (Exception ex) { Shell.Log("widget " + cfg.Id + ": " + ex.Message); }
            }
            double esp = Math.Clamp(c.Espacamento, 0, 32);
            foreach (var sp in pilhas.Values)
            {
                void Espacar()
                {
                    // só entre os que estão aparecendo (Downloads e Mídia somem sozinhos quando não têm nada)
                    var vis = sp.Children.OfType<FrameworkElement>().Where(x => x.Visibility == Visibility.Visible).ToList();
                    foreach (FrameworkElement x in sp.Children) x.Margin = new Thickness(0, 0, 0, x == vis.LastOrDefault() || !vis.Contains(x) ? 0 : esp);
                }
                foreach (FrameworkElement x in sp.Children) x.IsVisibleChanged += (_, __) => Espacar();
                Espacar();
            }
            return g;
        }

        static HorizontalAlignment Horizontal(string cel) => cel[1] switch { 'r' => HorizontalAlignment.Right, 'c' => HorizontalAlignment.Center, _ => HorizontalAlignment.Left };

        /// <summary>O papel de parede do Windows agora (null se for cor sólida ou não existir).</summary>
        public static string Papel() => Fundos.PapelDoWindows();
    }

    static class NativeM
    {
        [DllImport("wtsapi32.dll")] public static extern bool WTSRegisterSessionNotification(IntPtr h, int flags);
        [DllImport("wtsapi32.dll")] public static extern bool WTSUnRegisterSessionNotification(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [StructLayout(LayoutKind.Sequential)] public struct STYLESTRUCT { public int Old, New; }
        [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int Left, Right, Top, Bottom; }
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO li);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, int param, StringBuilder sb, uint ini);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetUserObjectInformation(IntPtr h, int index, StringBuilder info, int length, out int needed);
    }
}
