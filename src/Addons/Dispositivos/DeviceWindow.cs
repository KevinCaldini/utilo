using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Janela sem nada por baixo onde fica só a página do aparelho (o WebView2). Fica por cima da moldura (é dona dela)
    /// e recortada no formato da tela: cantos arredondados, ilha, furo da câmera, entalhe.
    /// </summary>
    sealed class WebHost : Window
    {
        public IntPtr Handle { get; private set; }
        public event Action Dpi;

        public WebHost()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            AllowsTransparency = false;
            Background = Brushes.Black;
            Width = 40; Height = 40; Left = -32000; Top = -32000;
            Title = "Prévia de Dispositivos";
            SourceInitialized += (_, __) =>
            {
                Handle = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(Handle, Native.WS_EX_TOOLWINDOW);
                Native.Dwm(Handle, 33, 1);                        // sem os cantos arredondados do Windows (o recorte é nosso)
                Native.Dwm(Handle, 34, unchecked((int)0xFFFFFFFE)); // sem a borda fina do Windows 11
            };
            DpiChanged += (_, __) => Dpi?.Invoke();
        }

        public IntPtr Ensure() => Handle != IntPtr.Zero ? Handle : (Handle = new WindowInteropHelper(this).EnsureHandle());
    }

    /// <summary>
    /// Um aparelho flutuante: moldura desenhada (janela transparente, o vazio em volta deixa o clique passar),
    /// 4 alças curvas nos cantos (aumentam e diminuem por igual, a partir do centro), 3 botões redondos embaixo
    /// e a página de verdade por cima, na resolução CSS exata do aparelho.
    /// </summary>
    sealed class DeviceWindow : Window
    {
        public readonly Salvo M;
        public Layout L { get; private set; }
        public CoreWebView2 Core { get; private set; }
        public DateTime LastInput = DateTime.MinValue;
        public bool Carregando => _loading;

        readonly Canvas _root = new();
        readonly WebHost _web = new();
        IntPtr _h;
        CoreWebView2Controller _ctl;
        bool _dead, _loading, _erro;
        ulong _navId;
        string _uaPadrao, _rgnKey;
        double _cx, _cy;
        Flyout _fly;
        Border _readout;
        DispatcherTimer _readHide;

        // arrastar: mover ou redimensionar pelos cantos, sempre a partir do retrato tirado no começo
        enum Drag { None, Move, Resize }
        Drag _drag;
        int _corner = -1, _hotCorner = -1;
        PT _m0;
        double _cx0, _cy0, _s0, _proj0, _ux, _uy, _maxFit;

        public event Action<DeviceWindow, string> UrlMudou;
        public event Action<DeviceWindow, double> Rolou;
        public event Action<DeviceWindow> Mudou;

        public DeviceWindow(Salvo m)
        {
            M = m;
            Title = "Prévia de Dispositivos";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize; // clicar no botão da barra minimiza e traz de volta
            // na barra de tarefas como um app: um botão só para todos os aparelhos, com a prévia de cada um
            ShowInTaskbar = true;
            Icon = Barra.Icone;
            Title = string.IsNullOrWhiteSpace(m.Titulo) ? "Prévia de Dispositivos" : m.Titulo;
            ShowActivated = false;
            Topmost = m.Fixo && m.PorCima;
            UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Content = _root;
            _root.MouseMove += OnDragMove;
            _root.MouseLeftButtonUp += (_, e) => EndDrag();
            _root.LostMouseCapture += (_, __) => { if (_drag != Drag.None) EndDrag(); };
            SourceInitialized += (_, __) =>
            {
                _h = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(_h, 0x00040000); // WS_EX_APPWINDOW: aparece na barra de tarefas
                Barra.Agrupar(_h);
                Barra.PreviaPropria(_h);
                HwndSource.FromHwnd(_h)?.AddHook(Hook);
            };
            DpiChanged += (_, __) => Dispatcher.BeginInvoke(new Action(() => { if (!_dead) { Recalc(); Build(); Place(true); } }), DispatcherPriority.Render);
            _web.Dpi += () => Dispatcher.BeginInvoke(new Action(() => { if (!_dead) Place(true); }), DispatcherPriority.Render);
            PreviewMouseDown += (_, __) => Raise();
            StateChanged += (_, __) =>
            {
                if (_dead) return;
                if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; return; }
                if (WindowState == WindowState.Normal) { Place(true); try { if (_ctl != null) _ctl.IsVisible = true; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                else { FecharFlyout(); try { if (_ctl != null) _ctl.IsVisible = false; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
                Mudou?.Invoke(this);
            };
            Deactivated += (_, __) => FotografarDepois(200);
            // "Fechar janela" pela barra de tarefas fecha o aparelho do jeito certo (página, opções e contador)
            Closing += (_, e) => { if (_dead) return; e.Cancel = true; Dispatcher.BeginInvoke(new Action(() => Gerente.Fechar(M))); };
        }

        public IntPtr Handle => _h;
        public IntPtr WebHandle => _web.Handle;

        // ---------------- abrir e fechar ----------------

        public void Abrir(int ordem)
        {
            var mon = Native.MonitorAt(Native.Cursor().X, Native.Cursor().Y);
            if (!double.IsNaN(M.X) && !double.IsNaN(M.Y) && Native.OnAnyMonitor(M.X, M.Y)) { _cx = M.X; _cy = M.Y; }
            else
            {
                _cx = (mon.Work.L + mon.Work.R) / 2.0 + ordem * 36 * mon.Scale;
                _cy = (mon.Work.T + mon.Work.B) / 2.0 + ordem * 24 * mon.Scale;
            }
            Recalc();
            ClampInside();
            Build();
            Width = L.WinW; Height = L.WinH; Left = -32000; Top = -32000;
            Show();
            new WindowInteropHelper(_web).Owner = _h;
            _web.Topmost = Topmost;
            _web.Show();
            _web.Ensure();
            Place(true);
            M.X = _cx; M.Y = _cy;
            _ = CriarWeb();
        }

        public void Fechar()
        {
            if (_dead) return;
            _dead = true;
            try { _fly?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _fly = null;
            try { _ctl?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _ctl = null; Core = null;
            try { _web.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        // ---------------- WebView2 e emulação ----------------

        const string Script = @"(()=>{if(window.top!==window||window.__utilo)return;window.__utilo=1;
let mute=0,raf=0,li=0;const post=m=>{try{chrome.webview.postMessage(m)}catch(e){}};
const se=()=>document.scrollingElement||document.documentElement;
addEventListener('scroll',()=>{if(Date.now()<mute||raf)return;raf=requestAnimationFrame(()=>{raf=0;const max=Math.max(1,se().scrollHeight-innerHeight);post('{""t"":""s"",""y"":'+(scrollY/max).toFixed(5)+'}')})},{passive:true});
const hit=()=>{const n=Date.now();if(n-li>300){li=n;post('{""t"":""i""}')}};
['pointerdown','keydown','wheel','touchstart'].forEach(e=>addEventListener(e,hit,{capture:true,passive:true}));
window.__utiloScroll=r=>{mute=Date.now()+300;scrollTo(0,r*Math.max(0,se().scrollHeight-innerHeight))};})();";

        async Task CriarWeb()
        {
            try
            {
                var env = await Web.Env();
                if (_dead) return;
                var ctl = await env.CreateCoreWebView2ControllerAsync(_web.Ensure());
                if (_dead) { try { ctl.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } return; }
                _ctl = ctl;
                // a escala visual é só nossa: o WebView2 não deve trocar sozinho ao mudar de monitor
                _ctl.ShouldDetectMonitorScaleChanges = false;
                _ctl.DefaultBackgroundColor = System.Drawing.Color.White;
                Core = _ctl.CoreWebView2;
                _uaPadrao = Core.Settings.UserAgent;
                Core.Settings.IsStatusBarEnabled = false;
                Core.Settings.IsZoomControlEnabled = false;
                Core.NavigationStarting += (_, e) => { _navId = e.NavigationId; _loading = true; SpinRefresh(); };
                Core.NavigationCompleted += OnNavDone;
                Core.SourceChanged += (_, __) => OnSource();
                Core.NewWindowRequested += (_, e) => { e.Handled = true; try { Core?.Navigate(e.Uri); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } };
                Core.WebMessageReceived += OnMessage;
                Core.ProcessFailed += (_, e) =>
                {
                    Shell.Log($"página parou ({e.ProcessFailedKind})");
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                        Dispatcher.BeginInvoke(new Action(() => MostrarErro("A página parou de responder.")));
                };
                Core.ServerCertificateErrorDetected += (_, e) =>
                {
                    // certificado de teste em localhost e na rede: deixa abrir; na internet, o WebView2 bloqueia como sempre
                    try { if (Navegador.LocalUrl(e.RequestUri)) e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                };
                await Core.AddScriptToExecuteOnDocumentCreatedAsync(Script);
                if (_dead) return;
                await Web.AoCriar(Core);
                await Emular();
                if (_dead) return;
                _rgnKey = null;
                Place(true);
                _ctl.IsVisible = true;
                Navegar(M.Url, false);
            }
            catch (Exception ex)
            {
                Shell.Log("abrir aparelho: " + ex.Message);
                if (!_dead) Gerente.Aviso = "Não deu para abrir a página: o WebView2 não respondeu.";
                Gerente.Notify();
            }
        }

        /// <summary>Resolução CSS, DPR, celular ou não, toque e navegador do aparelho. Só muda ao trocar de aparelho, girar ou dobrar.</summary>
        async Task Emular()
        {
            var core = Core;
            if (core == null || _dead) return;
            var a = L.A;
            try
            {
                // navegador do aparelho por inteiro: o texto do navegador e as dicas (Sec-CH-UA) batem entre si,
                // senão sites como o Google desconfiam e pedem "não sou um robô"
                core.Settings.UserAgent = _uaPadrao;
                if (!string.IsNullOrEmpty(a.Ua))
                {
                    object meta = null;
                    if (a.Ua.Contains("Chrome/"))
                    {
                        bool android = a.Ua.Contains("Android");
                        string ver = System.Text.RegularExpressions.Regex.Match(a.Ua, @"Chrome/(\d+)").Groups[1].Value;
                        string model = android ? System.Text.RegularExpressions.Regex.Match(a.Ua, @"Android [\d.]+; ([^;)]+)").Groups[1].Value.Trim() : "";
                        meta = new
                        {
                            brands = new[] { new { brand = "Chromium", version = ver }, new { brand = "Google Chrome", version = ver }, new { brand = "Not_A Brand", version = "24" } },
                            fullVersion = ver + ".0.0.0",
                            platform = android ? "Android" : "macOS",
                            platformVersion = android ? System.Text.RegularExpressions.Regex.Match(a.Ua, @"Android ([\d.]+)").Groups[1].Value : "10.15.7",
                            architecture = android ? "" : "arm",
                            model,
                            mobile = a.Mobile
                        };
                    }
                    string plat = a.Ua.Contains("iPhone") ? "iPhone" : a.Ua.Contains("iPad") ? "iPad" : a.Ua.Contains("Android") ? "Linux armv8l" : a.Ua.Contains("Mac") ? "MacIntel" : "Win32";
                    var ua = meta != null
                        ? JsonSerializer.Serialize(new { userAgent = a.Ua, platform = plat, userAgentMetadata = meta })
                        : JsonSerializer.Serialize(new { userAgent = a.Ua, platform = plat });
                    await core.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", ua);
                }
                else await core.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", JsonSerializer.Serialize(new { userAgent = _uaPadrao }));
                if (_dead) return;
                string orient = L.Paisagem || (a.Notebook) ? "landscapePrimary" : "portraitPrimary";
                int angle = L.Paisagem ? 90 : 0;
                var metrics = JsonSerializer.Serialize(new
                {
                    width = L.CssW, height = L.CssH, deviceScaleFactor = L.Dpr, mobile = a.Mobile,
                    screenWidth = L.CssW, screenHeight = L.CssH,
                    screenOrientation = new { type = orient, angle }
                });
                await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", metrics);
                if (_dead) return;
                await core.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled",
                    JsonSerializer.Serialize(new { enabled = a.Toque, maxTouchPoints = a.Toque ? 5 : 1 }));
                if (_dead) return;
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmitTouchEventsForMouse",
                    JsonSerializer.Serialize(new { enabled = a.Toque, configuration = "mobile" }));
            }
            catch (Exception ex) { if (!_dead) Shell.Log("emular: " + ex.Message); }
        }

        public void Navegar(string url, bool doUsuario)
        {
            var u = Navegador.Normalizar(url);
            M.Url = u == "about:blank" ? "" : u;
            Settings.Touch();
            if (doUsuario) LastInput = DateTime.Now;
            if (Core == null) return;
            _erro = false;
            try { Core.Navigate(u); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); MostrarErro("Endereço inválido."); }
        }

        /// <summary>Veio da sincronização: abre o endereço sem mandar de volta para os outros.</summary>
        public void SyncNavegar(string url)
        {
            if (Core == null || _dead) return;
            try { if (string.Equals(Core.Source, url, StringComparison.Ordinal)) return; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            LastInput = DateTime.MinValue;
            M.Url = url;
            _erro = false;
            try { Core.Navigate(url); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        public void SyncRolar(double ratio)
        {
            if (Core == null || _dead || _erro) return;
            try { _ = Core.ExecuteScriptAsync($"window.__utiloScroll&&__utiloScroll({ratio.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture)})"); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        public void Recarregar()
        {
            if (Core == null) return;
            if (_erro || string.IsNullOrEmpty(Core.Source) || Core.Source.StartsWith("data:")) { Navegar(M.Url, false); return; }
            try { Core.Reload(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        public void DevTools() { try { Core?.OpenDevToolsWindow(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }

        void OnNavDone(object s, CoreWebView2NavigationCompletedEventArgs e)
        {
            _loading = false;
            SpinRefresh();
            if (_dead) return;
            FotografarDepois(900);
            if (e.IsSuccess || _erro) return;
            Shell.Log($"página não abriu: {e.WebErrorStatus}, HTTP {e.HttpStatusCode}");
            // só a navegação mais recente conta (uma pesquisa que troca de página no meio não é erro)
            if (e.NavigationId != _navId) return;
            // o site respondeu (ex.: a verificação "não sou um robô" do Google, 404, 429): mostra a página dele, não a nossa
            if (e.HttpStatusCode != 0) return;
            if (e.WebErrorStatus is CoreWebView2WebErrorStatus.OperationCanceled or CoreWebView2WebErrorStatus.Unknown or CoreWebView2WebErrorStatus.ValidAuthenticationCredentialsRequired or CoreWebView2WebErrorStatus.ValidProxyAuthenticationRequired) return;
            {
                string why = e.WebErrorStatus switch
                {
                    CoreWebView2WebErrorStatus.HostNameNotResolved => "Endereço não encontrado.",
                    CoreWebView2WebErrorStatus.Disconnected or CoreWebView2WebErrorStatus.ConnectionAborted or CoreWebView2WebErrorStatus.ConnectionReset => "Sem conexão com a internet.",
                    CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.ServerUnreachable => "O servidor não respondeu.",
                    CoreWebView2WebErrorStatus.Timeout => "A página demorou demais para responder.",
                    CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect or CoreWebView2WebErrorStatus.CertificateExpired or
                    CoreWebView2WebErrorStatus.ClientCertificateContainsErrors or CoreWebView2WebErrorStatus.CertificateRevoked or
                    CoreWebView2WebErrorStatus.CertificateIsInvalid => "O certificado de segurança do site não é válido.",
                    _ => "Não foi possível abrir esta página."
                };
                MostrarErro(why);
            }
        }

        void OnSource()
        {
            if (_dead || Core == null || _erro) return;
            string url;
            try { url = Core.Source; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return; }
            if (string.IsNullOrEmpty(url) || url.StartsWith("data:")) return;
            M.Url = url == "about:blank" ? "" : url;
            Settings.Touch();
            UrlMudou?.Invoke(this, url);
            Mudou?.Invoke(this);
        }

        void OnMessage(object s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg;
            try { msg = e.TryGetWebMessageAsString(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return; }
            if (string.IsNullOrEmpty(msg)) return;
            try
            {
                using var doc = JsonDocument.Parse(msg);
                var t = doc.RootElement.GetProperty("t").GetString();
                if (t == "i") LastInput = DateTime.Now;
                else if (t == "s" && doc.RootElement.TryGetProperty("y", out var y)) Rolou?.Invoke(this, y.GetDouble());
                else if (t == "retry") Navegar(M.Url, false);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        /// <summary>Tela de erro no tema da extensão, dentro do aparelho, com "Tentar de novo".</summary>
        void MostrarErro(string why)
        {
            if (_dead || Core == null) return;
            _erro = true;
            _loading = false;
            SpinRefresh();
            bool light = Tema.Light;
            string bg = light ? "#F3F3F3" : "#1C1C1C", fg = light ? "#1B1B1B" : "#F2F2F2", mu = light ? "#5F5F5F" : "#A8A8A8", ac = light ? "#005FB8" : "#4CC2FF", at = light ? "#FFFFFF" : "#000000";
            var url = System.Net.WebUtility.HtmlEncode(string.IsNullOrEmpty(M.Url) ? "" : M.Url);
            var html = $@"<!doctype html><html lang=""pt-BR""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<style>html,body{{height:100%;margin:0}}body{{background:{bg};color:{fg};font:15px 'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif;display:flex;align-items:center;justify-content:center;text-align:center}}
.b{{padding:24px;max-width:340px}}.i{{font:40px 'Segoe Fluent Icons','Segoe MDL2 Assets';color:{mu};margin-bottom:14px}}h1{{font-size:17px;font-weight:600;margin:0 0 8px}}p{{color:{mu};margin:0 0 20px;word-break:break-all;font-size:13px}}
button{{font:inherit;font-size:14px;border:0;border-radius:6px;padding:8px 18px;background:{ac};color:{at};cursor:pointer}}button:hover{{filter:brightness(1.08)}}</style></head>
<body><div class=""b""><div class=""i"">&#xE774;</div><h1>{System.Net.WebUtility.HtmlEncode(why)}</h1><p>{url}</p>
<button onclick=""chrome.webview.postMessage('{{&quot;t&quot;:&quot;retry&quot;}}')"">Tentar de novo</button></div></body></html>";
            try { Core.NavigateToString(html); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        // ---------------- medidas e posição ----------------

        Monitor Mon => Native.MonitorAt(_cx, _cy);

        static Size WorkDip(Monitor m) => new(m.Work.W / m.Scale, m.Work.H / m.Scale);

        /// <summary>Escala que vale agora (automática ou a escolhida).</summary>
        void Recalc()
        {
            var m = Mon;
            double s = M.EscalaAuto ? Layout.Auto(M.Ficha, M.Paisagem, M.Desdobrado, WorkDip(m)) : M.Escala;
            L = Layout.Of(M, s);
        }

        public double EscalaAtual => L?.S ?? 1;

        double WinScale()
        {
            try { return VisualTreeHelper.GetDpi(this).DpiScaleX; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return Mon.Scale; }
        }

        /// <summary>Mantém o aparelho inteiro (com alças e botões) dentro de um monitor ligado.</summary>
        void ClampInside()
        {
            if (!Native.OnAnyMonitor(_cx, _cy))
            {
                var c = Native.Cursor();
                var mm = Native.MonitorAt(c.X, c.Y);
                _cx = (mm.Work.L + mm.Work.R) / 2.0; _cy = (mm.Work.T + mm.Work.B) / 2.0;
            }
            var m = Mon;
            double k = m.Scale;
            double hw = L.WinW / 2 * k, up = (Layout.PadTop + L.Dh / 2) * k, down = (L.Dh / 2 + Layout.PadBottom) * k;
            var w = m.Work;
            _cx = hw * 2 >= w.W ? (w.L + w.R) / 2.0 : Math.Clamp(_cx, w.L + hw, w.R - hw);
            _cy = up + down >= w.H ? w.T + up : Math.Clamp(_cy, w.T + up, w.B - down);
        }

        static int R(double v) => (int)Math.Round(v);

        void Place(bool size)
        {
            if (_h == IntPtr.Zero || L == null || WindowState == WindowState.Minimized) return;
            double k = WinScale();
            int x = R(_cx - L.WinW / 2 * k), y = R(_cy - (Layout.PadTop + L.Dh / 2) * k);
            int w = R(L.WinW * k), h = R(L.WinH * k);
            var sr = L.ScreenInWin;
            int wx = x + R(sr.X * k), wy = y + R(sr.Y * k), ww = Math.Max(1, R(sr.Width * k)), wh = Math.Max(1, R(sr.Height * k));
            if (size) { Width = L.WinW; Height = L.WinH; }
            Native.MoveTogether(_h, x, y, w, h, _web.Ensure(), wx, wy, ww, wh, size);
            if (size) WebBounds(ww, wh, k);
            try { _ctl?.NotifyParentWindowPositionChanged(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            // o painel de opções só acompanha quando o aparelho é arrastado; ao mudar a escala ele fica parado
            // (senão a barra de escala sai debaixo do mouse no meio do arraste e tudo pisca)
            if (_drag == Drag.Move) _fly?.Seguir();
        }

        void WebBounds(int ww, int wh, double k)
        {
            if (_ctl != null)
            {
                try
                {
                    _ctl.Bounds = new System.Drawing.Rectangle(0, 0, ww, wh);
                    // a página continua com a largura CSS do aparelho: largura em pixels / escala de desenho = CssW
                    _ctl.RasterizationScale = ww / (double)L.CssW;
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            var key = $"{ww}x{wh}|{L.A.Id}|{L.Paisagem}|{L.T.W}|{R(L.ScreenR * k)}";
            if (key == _rgnKey) return;
            _rgnKey = key;
            Native.SetWindowRgn(_web.Ensure(), Recorte(ww, wh, k), true);
        }

        // formato da tela em pixels: cantos arredondados e os recortes do aparelho
        IntPtr Recorte(int ww, int wh, double k)
        {
            int d = Math.Max(0, R(L.ScreenR * k * 2));
            IntPtr rgn;
            if (d < 2) rgn = Native.CreateRectRgn(0, 0, ww, wh);
            else if (L.A.Notebook)
            {
                rgn = Native.CreateRoundRectRgn(0, 0, ww + 1, wh + 1 + d, d, d);
                var clip = Native.CreateRectRgn(0, 0, ww, wh);
                Native.CombineRgn(rgn, rgn, clip, Native.RGN_AND);
                Native.DeleteObject(clip);
            }
            else rgn = Native.CreateRoundRectRgn(0, 0, ww + 1, wh + 1, d, d);
            foreach (var c in L.Cortes)
            {
                int x0 = R(c.R.X * k), y0 = R(c.R.Y * k), x1 = R(c.R.Right * k), y1 = R(c.R.Bottom * k);
                int rr = Math.Max(2, R(c.Raio * 2 * k));
                IntPtr cut;
                switch (c.Forma)
                {
                    case "circle": cut = Native.CreateEllipticRgn(x0, y0, x1 + 1, y1 + 1); break;
                    case "pill": cut = Native.CreateRoundRectRgn(x0, y0, x1 + 1, y1 + 1, rr, rr); break;
                    case "notchTop":
                        cut = Native.CreateRoundRectRgn(x0, y0 - rr, x1 + 1, y1 + 1, rr, rr); break;
                    case "notchLeft":
                        cut = Native.CreateRoundRectRgn(x0 - rr, y0, x1 + 1, y1 + 1, rr, rr); break;
                    default: cut = Native.CreateRectRgn(x0, y0, Math.Max(x1, x0 + 1), Math.Max(y1, y0 + 1)); break;
                }
                Native.CombineRgn(rgn, rgn, cut, Native.RGN_DIFF);
                Native.DeleteObject(cut);
            }
            return rgn;
        }

        /// <summary>Retângulo do aparelho na tela (pixels), para o painel de opções se posicionar.</summary>
        public Rect DeviceRectPx()
        {
            double k = WinScale();
            return new Rect(_cx - L.Dw / 2 * k, _cy - L.Dh / 2 * k, L.Dw * k, L.Dh * k);
        }

        public Point GearPx()
        {
            double k = WinScale();
            return new Point(_cx + 44 * k, _cy + (L.Dh / 2 + 12 + 17) * k);
        }

        public void PosicionarEm(double cx, double cy)
        {
            _cx = cx; _cy = cy;
            ClampInside();
            M.X = _cx; M.Y = _cy;
            Place(false);
            Settings.Touch();
        }

        public double LarguraPx(double k) => L.WinW * k;
        public double AlturaPx(double k) => L.WinH * k;
        public double CentroYOffsetPx(double k) => (Layout.PadBottom - Layout.PadTop) / 2 * k;

        // ---------------- mudanças vindas do painel ou das opções ----------------

        /// <summary>Trocou de aparelho, girou ou dobrou: nova moldura, nova resolução CSS e recarrega.</summary>
        public async void AplicarAparelho()
        {
            if (_dead) return;
            var m = Mon;
            if (!M.EscalaAuto)
            {
                double fit = Layout.Fit(M.Ficha, M.Paisagem, M.Desdobrado, WorkDip(m), 1.0);
                if (M.Escala > fit) M.Escala = fit;
            }
            Recalc(); ClampInside(); Build(); Place(true);
            M.X = _cx; M.Y = _cy;
            Mostrar(true);
            await Emular();
            if (!_dead && Core != null) Recarregar();
            Mudou?.Invoke(this);
        }

        public void AplicarEscala()
        {
            if (_dead) return;
            Recalc(); ClampInside(); Build(); Place(true);
            M.X = _cx; M.Y = _cy;
            Mostrar(true);
            Mudou?.Invoke(this);
        }

        public void AplicarFixo() { if (_dead) return; Build(); AplicarPorCima(); }

        public void AplicarPorCima()
        {
            if (_dead) return;
            // "Sempre por cima" só vale com o aparelho fixo na tela
            bool top = M.Fixo && M.PorCima;
            Topmost = top;
            _web.Topmost = top;
            var after = top ? new IntPtr(-1) : new IntPtr(-2); // HWND_TOPMOST / HWND_NOTOPMOST
            const uint f = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            if (_h != IntPtr.Zero) Native.SetWindowPos(_h, after, 0, 0, 0, 0, f);
            if (_web.Handle != IntPtr.Zero) Native.SetWindowPos(_web.Handle, after, 0, 0, 0, 0, f);
            if (!top) Raise();
        }

        // ---------------- mostrar e esconder (bandeja) sem fechar a página ----------------

        /// <summary>Na tela (não minimizado na barra de tarefas).</summary>
        public bool Visivel => !_dead && WindowState != WindowState.Minimized;

        public void Esconder() { if (Visivel) WindowState = WindowState.Minimized; }

        public void Reexibir()
        {
            if (_dead) return;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Raise();
        }

        // ---------------- prévia na barra de tarefas ----------------

        BitmapSource _snap;
        bool _fresh, _snapping;
        DispatcherTimer _snapTimer;

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == Barra.WM_DWMSENDICONICTHUMBNAIL)
            {
                long l = lp.ToInt64();
                int maxW = (int)((l >> 16) & 0xFFFF), maxH = (int)(l & 0xFFFF);
                if (_snap != null) Barra.Miniatura(hwnd, Recorte(_snap), maxW, maxH);
                if (!_fresh) Fotografar();
                _fresh = false;
                handled = true;
            }
            else if (msg == Barra.WM_DWMSENDICONICLIVEPREVIEWBITMAP)
            {
                if (_snap != null) Barra.Ao_Vivo(hwnd, _snap);
                handled = true;
            }
            return IntPtr.Zero;
        }

        // só o aparelho, sem o espaço transparente em volta
        BitmapSource Recorte(BitmapSource full)
        {
            try
            {
                double k = full.PixelWidth / Math.Max(1, _snapW);
                int x = Math.Max(0, R((Layout.PadX - 6) * k)), y = Math.Max(0, R((Layout.PadTop - 6) * k));
                int w = Math.Min(full.PixelWidth - x, R((_snapDw + 12) * k)), h = Math.Min(full.PixelHeight - y, R((_snapDh + 12) * k));
                if (w < 4 || h < 4) return full;
                var c = new CroppedBitmap(full, new Int32Rect(x, y, w, h)); c.Freeze();
                return c;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return full; }
        }

        double _snapW, _snapDw, _snapDh;

        void FotografarDepois(int ms)
        {
            _snapTimer ??= new DispatcherTimer();
            _snapTimer.Stop();
            _snapTimer.Interval = TimeSpan.FromMilliseconds(ms);
            _snapTimer.Tick -= SnapTick; _snapTimer.Tick += SnapTick;
            _snapTimer.Start();
        }

        void SnapTick(object s, EventArgs e) { _snapTimer.Stop(); Fotografar(); }

        /// <summary>Foto do aparelho (moldura desenhada + a página de verdade) para a prévia da barra de tarefas.</summary>
        async void Fotografar()
        {
            if (_snapping || _dead || L == null || WindowState == WindowState.Minimized || !IsVisible) return;
            _snapping = true;
            try
            {
                double k = WinScale();
                var lay = L;
                int w = Math.Max(1, R(lay.WinW * k)), h = Math.Max(1, R(lay.WinH * k));
                var frame = new RenderTargetBitmap(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32);
                frame.Render(_root);
                BitmapSource web = null;
                if (Core != null && !_erro)
                {
                    using var ms = new System.IO.MemoryStream();
                    await Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
                    if (_dead) return;
                    ms.Position = 0;
                    var bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                    web = bi;
                }
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawImage(frame, new Rect(0, 0, lay.WinW, lay.WinH));
                    if (web != null)
                    {
                        var sr = lay.ScreenInWin;
                        Geometry clip = lay.A.Notebook ? RoundRect(sr, lay.ScreenR, lay.ScreenR, 0, 0) : new RectangleGeometry(sr, lay.ScreenR, lay.ScreenR);
                        dc.PushClip(clip);
                        dc.DrawImage(web, sr);
                        dc.Pop();
                        foreach (var c in lay.Cortes)
                        {
                            var r = new Rect(sr.X + c.R.X, sr.Y + c.R.Y, c.R.Width, c.R.Height);
                            if (c.Forma == "circle") dc.DrawEllipse(Brushes.Black, null, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2, r.Height / 2);
                            else if (c.Forma == "pill") dc.DrawRoundedRectangle(Brushes.Black, null, r, c.Raio, c.Raio);
                            else if (c.Forma == "notchTop") dc.DrawGeometry(Brushes.Black, null, RoundRect(r, 0, 0, c.Raio, c.Raio));
                            else if (c.Forma == "notchLeft") dc.DrawGeometry(Brushes.Black, null, RoundRect(r, 0, c.Raio, c.Raio, 0));
                        }
                    }
                }
                var full = new RenderTargetBitmap(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32);
                full.Render(dv);
                full.Freeze();
                _snap = full; _snapW = lay.WinW; _snapDw = lay.Dw; _snapDh = lay.Dh;
                _fresh = true;
                Barra.Invalidar(_h);
            }
            catch (Exception ex) { if (!_dead) Shell.Log("prévia da barra: " + ex.Message); }
            finally { _snapping = false; }
        }

        public void AplicarTema()
        {
            if (_dead) return;
            Build();
            _fly?.Reconstruir();
            if (_erro) MostrarErro("Não foi possível abrir esta página.");
        }

        public void Telas()
        {
            if (_dead) return;
            Recalc(); ClampInside(); Build(); Place(true);
        }

        void Raise()
        {
            if (_h == IntPtr.Zero) return;
            Native.SetWindowPos(_h, Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // ---------------- desenho ----------------

        static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        TextBlock _refreshGlyph;

        void Build()
        {
            if (L == null) return;
            var p = new Pal(Tema.Light);
            _root.Children.Clear();
            _root.Width = L.WinW; _root.Height = L.WinH;
            var dev = new Canvas { Width = L.Dw, Height = L.Dh };
            Canvas.SetLeft(dev, Layout.PadX); Canvas.SetTop(dev, Layout.PadTop);
            _root.Children.Add(dev);

            var bezelFill = new LinearGradientBrush(p.Bezel, p.Bezel2, 90); bezelFill.Freeze();
            var edge = new SolidColorBrush(p.Edge); edge.Freeze();
            var shadow = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = Tema.Light ? 0.16 : 0.32 };

            if (L.A.Notebook)
            {
                var lid = new Path { Data = RoundRect(L.Lid, L.OuterR, L.OuterR, 3, 3), Fill = bezelFill, Stroke = edge, StrokeThickness = 1, Effect = shadow };
                dev.Children.Add(lid);
                var bh = L.BaseR.Height;
                dev.Children.Add(new Path { Data = RoundRect(L.BaseR, 1, 1, bh * 0.55, bh * 0.55), Fill = p.Base, Stroke = edge, StrokeThickness = 1 });
                var gw = L.Lid.Width * 0.14;
                dev.Children.Add(new Path { Data = RoundRect(new Rect(L.BaseR.X + (L.BaseR.Width - gw) / 2, L.BaseR.Y, gw, bh * 0.36), 0, 0, bh * 0.3, bh * 0.3), Fill = p.Groove });
            }
            else
            {
                Side(dev, p);
                dev.Children.Add(new Path { Data = new RectangleGeometry(new Rect(0, 0, L.Dw, L.Dh), L.OuterR, L.OuterR), Fill = bezelFill, Stroke = edge, StrokeThickness = 1, Effect = shadow });
            }
            // a tela (fica atrás da página; aparece só nos recortes e antes de carregar)
            var sr = L.Screen;
            var scr = L.A.Notebook ? RoundRect(sr, L.ScreenR, L.ScreenR, 0, 0) : new RectangleGeometry(sr, L.ScreenR, L.ScreenR);
            dev.Children.Add(new Path { Data = scr, Fill = Brushes.Black });
            foreach (var c in L.Cortes)
            {
                var r = new Rect(sr.X + c.R.X, sr.Y + c.R.Y, c.R.Width, c.R.Height);
                if (c.Forma == "circle")
                {
                    var e = new Ellipse { Width = r.Width, Height = r.Height, Fill = Brushes.Black };
                    Canvas.SetLeft(e, r.X); Canvas.SetTop(e, r.Y); dev.Children.Add(e);
                    var lens = new Ellipse { Width = r.Width * 0.42, Height = r.Height * 0.42, Fill = new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x2A)) };
                    Canvas.SetLeft(lens, r.X + r.Width * 0.29); Canvas.SetTop(lens, r.Y + r.Height * 0.29); dev.Children.Add(lens);
                }
                else if (c.Forma == "pill")
                    dev.Children.Add(new Path { Data = new RectangleGeometry(r, c.Raio, c.Raio), Fill = Brushes.Black });
                else if (c.Forma == "notchTop")
                    dev.Children.Add(new Path { Data = RoundRect(r, 0, 0, c.Raio, c.Raio), Fill = Brushes.Black });
                else if (c.Forma == "notchLeft")
                    dev.Children.Add(new Path { Data = RoundRect(r, 0, c.Raio, c.Raio, 0), Fill = Brushes.Black });
                else
                    dev.Children.Add(new Rectangle { Width = r.Width, Height = r.Height, Fill = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x34)), Margin = new Thickness(r.X, r.Y, 0, 0) });
            }

            Handles(p);
            Buttons(p);

            _readout = new Border
            {
                CornerRadius = new CornerRadius(12), Background = p.PillBg, BorderBrush = p.BtnLine, BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 3, 10, 4), Opacity = _drag == Drag.Resize ? 1 : 0, IsHitTestVisible = false,
                Child = new TextBlock { Text = L.Leitura, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11.5, Foreground = p.PillFg }
            };
            _readout.Loaded += (_, __) => { if (_readout != null) Canvas.SetLeft(_readout, (L.WinW - _readout.ActualWidth) / 2); };
            Canvas.SetTop(_readout, 8);
            Canvas.SetLeft(_readout, L.WinW / 2 - 70);
            _root.Children.Add(_readout);
        }

        // botões laterais do celular (volume e liga/desliga)
        void Side(Canvas dev, Pal p)
        {
            if (L.A.Tipo is not ("celular" or "dobravel")) return;
            var fill = new SolidColorBrush(p.Side);
            void Bar(double x, double y, double w, double h)
            {
                var r = new Rectangle { Width = w, Height = h, RadiusX = 1.2, RadiusY = 1.2, Fill = fill };
                Canvas.SetLeft(r, x); Canvas.SetTop(r, y); dev.Children.Add(r);
            }
            double t = 2.6;
            if (!L.Paisagem)
            {
                Bar(-t + 0.6, L.Dh * 0.2, t, L.Dh * 0.06);
                Bar(-t + 0.6, L.Dh * 0.28, t, L.Dh * 0.06);
                Bar(L.Dw - 0.6, L.Dh * 0.24, t, L.Dh * 0.09);
            }
            else
            {
                Bar(L.Dw * 0.2, L.Dh - 0.6, L.Dw * 0.06, t);
                Bar(L.Dw * 0.28, L.Dh - 0.6, L.Dw * 0.06, t);
                Bar(L.Dw * 0.24, -t + 0.6, L.Dw * 0.09, t);
            }
        }

        static Geometry RoundRect(Rect r, double tl, double tr, double br, double bl)
        {
            tl = Math.Min(tl, Math.Min(r.Width, r.Height) / 2); tr = Math.Min(tr, Math.Min(r.Width, r.Height) / 2);
            br = Math.Min(br, Math.Min(r.Width, r.Height) / 2); bl = Math.Min(bl, Math.Min(r.Width, r.Height) / 2);
            var f = new PathFigure { StartPoint = new Point(r.Left + tl, r.Top), IsClosed = true };
            f.Segments.Add(new LineSegment(new Point(r.Right - tr, r.Top), true));
            if (tr > 0) f.Segments.Add(new ArcSegment(new Point(r.Right, r.Top + tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, true));
            f.Segments.Add(new LineSegment(new Point(r.Right, r.Bottom - br), true));
            if (br > 0) f.Segments.Add(new ArcSegment(new Point(r.Right - br, r.Bottom), new Size(br, br), 0, false, SweepDirection.Clockwise, true));
            f.Segments.Add(new LineSegment(new Point(r.Left + bl, r.Bottom), true));
            if (bl > 0) f.Segments.Add(new ArcSegment(new Point(r.Left, r.Bottom - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, true));
            f.Segments.Add(new LineSegment(new Point(r.Left, r.Top + tl), true));
            if (tl > 0) f.Segments.Add(new ArcSegment(new Point(r.Left + tl, r.Top), new Size(tl, tl), 0, false, SweepDirection.Clockwise, true));
            var g = new PathGeometry(); g.Figures.Add(f); g.Freeze();
            return g;
        }

        // alças curvas por fora dos 4 cantos, seguindo a curva do aparelho
        void Handles(Pal p)
        {
            if (M.Fixo) return;
            const double g = 9;
            double x0 = Layout.PadX - g, y0 = Layout.PadTop - g, x1 = Layout.PadX + L.Dw + g, y1 = Layout.PadTop + L.Dh + g;
            double lim = Math.Min(L.Dw, L.Dh) / 2;
            double rt = Math.Min(L.OuterR + g, lim), rb = L.A.Notebook ? Math.Min(L.BaseR.Height * 0.55 + g, lim) : rt;
            double ext = 12;
            Geometry Corner(int i)
            {
                double r = i < 2 ? rt : rb;
                var f = new PathFigure();
                switch (i)
                {
                    case 0:
                        f.StartPoint = new Point(x0 + r + ext, y0);
                        f.Segments.Add(new LineSegment(new Point(x0 + r, y0), true));
                        f.Segments.Add(new ArcSegment(new Point(x0, y0 + r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true));
                        f.Segments.Add(new LineSegment(new Point(x0, y0 + r + ext), true));
                        break;
                    case 1:
                        f.StartPoint = new Point(x1 - r - ext, y0);
                        f.Segments.Add(new LineSegment(new Point(x1 - r, y0), true));
                        f.Segments.Add(new ArcSegment(new Point(x1, y0 + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
                        f.Segments.Add(new LineSegment(new Point(x1, y0 + r + ext), true));
                        break;
                    case 2:
                        f.StartPoint = new Point(x1, y1 - r - ext);
                        f.Segments.Add(new LineSegment(new Point(x1, y1 - r), true));
                        f.Segments.Add(new ArcSegment(new Point(x1 - r, y1), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
                        f.Segments.Add(new LineSegment(new Point(x1 - r - ext, y1), true));
                        break;
                    default:
                        f.StartPoint = new Point(x0, y1 - r - ext);
                        f.Segments.Add(new LineSegment(new Point(x0, y1 - r), true));
                        f.Segments.Add(new ArcSegment(new Point(x0 + r, y1), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true));
                        f.Segments.Add(new LineSegment(new Point(x0 + r + ext, y1), true));
                        break;
                }
                var geo = new PathGeometry(); geo.Figures.Add(f); geo.Freeze();
                return geo;
            }
            var hitBrush = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)); hitBrush.Freeze();
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var geo = Corner(i);
                bool hot = _corner == i || _hotCorner == i;
                var line = new Path { Data = geo, Stroke = hot ? p.Hot : p.Handle, StrokeThickness = 3.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
                // faixa invisível mais larga por baixo: fácil de pegar com o mouse (alfa 1, então não deixa o clique passar só ali)
                var hit = new Path { Data = geo, Stroke = hitBrush, StrokeThickness = 18, Cursor = i % 2 == 0 ? Cursors.SizeNWSE : Cursors.SizeNESW };
                hit.MouseEnter += (_, __) => { _hotCorner = idx; line.Stroke = p.Hot; };
                hit.MouseLeave += (_, __) => { _hotCorner = -1; if (_corner != idx) line.Stroke = p.Handle; };
                hit.MouseLeftButtonDown += (_, e) => { e.Handled = true; StartResize(idx); };
                _root.Children.Add(hit);
                _root.Children.Add(line);
            }
        }

        void Buttons(Pal p)
        {
            double cy = Layout.PadTop + L.Dh + 12 + 17;
            double cx = L.WinW / 2;
            double k = Math.Min(42, (L.WinW - 36) / 3);
            Round(p, cx - k * 1.5, cy, "\uE72C", "Recarregar", null, () => Recarregar(), out _refreshGlyph);
            SpinRefresh();
            if (M.Fixo) Round(p, cx - k / 2, cy, "\uE72E", "Fixo na tela", null, null, out _, muted: true);
            else Round(p, cx - k / 2, cy, "\uE7C2", "Mover", StartMove, null, out _, cursor: Cursors.SizeAll);
            Round(p, cx + k / 2, cy, "\uE921", "Minimizar", null, Esconder, out _);
            Round(p, cx + k * 1.5, cy, "\uE713", "Configurações", null, ToggleFlyout, out _);
        }

        void Round(Pal p, double cx, double cy, string glyph, string tip, Action press, Action click, out TextBlock glyphBlock, bool muted = false, Cursor cursor = null)
        {
            var t = new TextBlock
            {
                Text = glyph, FontFamily = Icons, FontSize = 14, Foreground = p.BtnFg, Opacity = muted ? 0.45 : 1,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var b = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = p.BtnBg, BorderBrush = p.BtnLine, BorderThickness = new Thickness(1),
                Child = t, ToolTip = tip, Cursor = cursor ?? (muted ? Cursors.Arrow : Cursors.Hand),
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Opacity = Tema.Light ? 0.10 : 0.25 }
            };
            Canvas.SetLeft(b, cx - 17); Canvas.SetTop(b, cy - 17);
            if (!muted)
            {
                b.MouseEnter += (_, __) => { b.BorderBrush = p.Hot; t.Foreground = p.Hot; };
                b.MouseLeave += (_, __) => { if (_drag != Drag.Move || press == null) { b.BorderBrush = p.BtnLine; t.Foreground = p.BtnFg; } };
                bool down = false;
                b.MouseLeftButtonDown += (_, e) => { e.Handled = true; down = true; press?.Invoke(); };
                b.MouseLeftButtonUp += (_, e) => { if (down && click != null) { e.Handled = true; click(); } down = false; };
            }
            _root.Children.Add(b);
            glyphBlock = t;
        }

        void SpinRefresh()
        {
            var g = _refreshGlyph;
            if (g == null) return;
            if (_loading)
            {
                if (g.RenderTransform is RotateTransform rt0 && rt0.HasAnimatedProperties) return;
                var rt = new RotateTransform();
                g.RenderTransform = rt;
                rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) { RepeatBehavior = RepeatBehavior.Forever });
            }
            else if (g.RenderTransform is RotateTransform rt)
            {
                var a = rt.Angle;
                rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(360, TimeSpan.FromMilliseconds(250)) { From = a % 360, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        /// <summary>Mostra a leitura "393x852px | 100%" em cima do aparelho por um instante.</summary>
        void Mostrar(bool brief)
        {
            if (_readout == null) return;
            _readout.BeginAnimation(OpacityProperty, null);
            _readout.Opacity = 1;
            if (!brief) return;
            _readHide ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            _readHide.Stop();
            _readHide.Tick -= HideReadout; _readHide.Tick += HideReadout;
            _readHide.Start();
        }

        void HideReadout(object s, EventArgs e)
        {
            _readHide.Stop();
            if (_drag == Drag.Resize) return;
            _readout?.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
        }

        // ---------------- mover e redimensionar ----------------

        void StartMove()
        {
            if (M.Fixo) return;
            _m0 = Native.Cursor(); _cx0 = _cx; _cy0 = _cy;
            _drag = Drag.Move;
            _root.CaptureMouse();
        }

        void StartResize(int corner)
        {
            if (M.Fixo) return;
            _m0 = Native.Cursor();
            _cx0 = _cx; _cy0 = _cy; _s0 = L.S;
            double dx = _m0.X - _cx, dy = _m0.Y - _cy, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 4) return;
            _ux = dx / len; _uy = dy / len; _proj0 = len;
            _maxFit = Math.Min(Layout.Max, Layout.Fit(M.Ficha, M.Paisagem, M.Desdobrado, WorkDip(Mon), 1.0));
            _corner = corner;
            _drag = Drag.Resize;
            _root.CaptureMouse();
            Mostrar(false);
        }

        double _lastS = -1;

        void OnDragMove(object s, MouseEventArgs e)
        {
            if (_drag == Drag.None) return;
            var c = Native.Cursor();
            if (_drag == Drag.Move)
            {
                _cx = _cx0 + (c.X - _m0.X); _cy = _cy0 + (c.Y - _m0.Y);
                Place(false);
                return;
            }
            // escala pela distância ao centro, medida na direção do canto pego: sem acumular, sem tremer
            double proj = (c.X - _cx0) * _ux + (c.Y - _cy0) * _uy;
            double ns = Math.Clamp(_s0 * proj / _proj0, Layout.Min, Math.Max(Layout.Min, _maxFit));
            ns = Math.Round(ns, 3);
            if (Math.Abs(ns - _lastS) < 0.002) return;
            _lastS = ns;
            M.EscalaAuto = false;
            M.Escala = ns;
            L = Layout.Of(M, ns);
            _cx = _cx0; _cy = _cy0;
            Build();
            Place(true);
            Mostrar(false);
        }

        void EndDrag()
        {
            if (_drag == Drag.None) return;
            var was = _drag;
            _drag = Drag.None;
            _corner = -1;
            _lastS = -1;
            if (_root.IsMouseCaptured) _root.ReleaseMouseCapture();
            ClampInside();
            Place(was == Drag.Resize);
            M.X = _cx; M.Y = _cy;
            Settings.Touch();
            if (was == Drag.Resize) { Build(); Mostrar(true); }
            Mudou?.Invoke(this);
        }

        // ---------------- opções do aparelho (engrenagem) ----------------

        void ToggleFlyout()
        {
            if (_fly != null && _fly.IsVisible) { _fly.Esconder(); return; }
            _fly ??= new Flyout(this);
            _fly.Abrir();
        }

        public void AtualizarFlyout()
        {
            var t = string.IsNullOrWhiteSpace(M.Titulo) ? "Prévia de Dispositivos" : M.Titulo;
            if (Title != t) Title = t;
            try { _fly?.Atualizar(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        public void FecharFlyout() { try { _fly?.Esconder(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } }
    }
}
