using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Como os painéis do Utilo são desenhados: pela placa de vídeo sempre que ela existe e está saudável; pelo
    /// processador só quando não há placa (nível 0 / WARP) ou depois de uma falha de verdade da placa (o Utilo avisa).
    ///
    /// Nenhum painel aparece antes de ter um quadro pronto: ele abre escondido (DWM cloak), espera três quadros desenhados
    /// e o conteúdo, ganha o foco e o lugar atrás da barra de tarefas, e só então aparece. Isso acaba com o "cinza por um instante" ao abrir e com o painel "vazio" depois de uma troca de
    /// área de trabalho (bloqueio, pedido de administrador, Tela de Descanso), quando a superfície antiga da placa de vídeo
    /// pode ter sido perdida: nesse caso a superfície é refeita (redimensionamento, nunca troca de modo) ainda escondida.
    ///
    /// O estado é do processo inteiro (todas as extensões), guardado no AppDomain: cada extensão tem a própria cópia
    /// desta classe, mas todas leem o mesmo estado.
    /// </summary>
    public static class RenderKit
    {
        const string ChaveMotivo = "Utilo.Render.Processador";
        const string ChaveGeracao = "Utilo.Render.Geracao";
        const string Marca = "Utilo.DesenhoProprio";

        /// <summary>Por que o Utilo passou a desenhar pelo processador (null: está pela placa de vídeo).</summary>
        public static string MotivoProcessador => AppDomain.CurrentDomain.GetData(ChaveMotivo) as string;

        /// <summary>Muda a cada troca de área de trabalho ou mudança da placa de vídeo (avisado pelo Utilo).</summary>
        public static int Geracao => AppDomain.CurrentDomain.GetData(ChaveGeracao) is int g ? g : 0;

        static bool SemPlaca => (RenderCapability.Tier >> 16) == 0;

        /// <summary>Modo de desenho para uma janela que vai aparecer agora.</summary>
        public static RenderMode Modo => SemPlaca || MotivoProcessador != null ? RenderMode.SoftwareOnly : RenderMode.Default;

        /// <summary>A área de trabalho trocou (ou a placa mudou): as janelas escondidas refazem a superfície ao aparecer.</summary>
        public static void NovaGeracao()
        {
            lock (typeof(AppDomain)) AppDomain.CurrentDomain.SetData(ChaveGeracao, Geracao + 1);
        }

        /// <summary>Falha de verdade da placa de vídeo: daqui em diante os painéis são desenhados pelo processador.</summary>
        public static void UsarProcessador(string motivo)
        {
            lock (typeof(AppDomain))
            {
                if (MotivoProcessador != null) return;
                AppDomain.CurrentDomain.SetData(ChaveMotivo, motivo ?? "falha da placa de vídeo");
            }
            RegistroDisco.Escrever(typeof(RenderKit).Assembly.GetName().Name, "painéis pelo processador: " + motivo);
            NovaGeracao();
        }

        /// <summary>Marca a janela como "cuida do próprio desenho" (o conserto geral do Utilo não mexe nela).</summary>
        public static void Marcar(Window w) => w.Resources[Marca] = true;
        public static bool Marcada(Window w) => w.Resources.Contains(Marca);

        /// <summary>Aplica o modo de desenho atual (na criação da janela).</summary>
        public static void AplicarModo(Window w)
        {
            if (PresentationSource.FromVisual(w) is HwndSource src && src.CompositionTarget != null)
                src.CompositionTarget.RenderMode = Modo;
        }

        /// <summary>
        /// Traz a janela para a frente das outras e dá o foco a ela, juntando-se por um instante à linha de quem está na frente. Nunca passa por
        /// "sempre por cima": ligar e desligar o Topmost punha a janela na frente da barra de tarefas por um momento.
        /// </summary>
        public static void Frente(IntPtr h)
        {
            var fg = GetForegroundWindow();
            uint dele = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0, meu = GetCurrentThreadId();
            bool junto = dele != 0 && dele != meu && AttachThreadInput(meu, dele, true);
            try { BringWindowToTop(h); SetForegroundWindow(h); }
            finally { if (junto) AttachThreadInput(meu, dele, false); }
        }

        public static void Esconder(IntPtr h, bool on)
        {
            if (h == IntPtr.Zero) return;
            int v = on ? 1 : 0;
            try { DwmSetWindowAttribute(h, 13 /*DWMWA_CLOAK*/, ref v, 4); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { Falha.Registrar(ex); }
        }

        /// <summary>O arredondamento que o Windows dá à janela (e, com ele, a sombra): <see cref="Tokens.Cantos"/>.</summary>
        public static void Cantos(IntPtr h, int cantos)
        {
            try { DwmSetWindowAttribute(h, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref cantos, 4); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { Falha.Registrar(ex); }
        }

        /// <summary>
        /// Mostra uma janela que acabou de abrir escondida (cloak) só depois que ela tem um quadro de verdade pronto.
        ///
        /// refazer: a área de trabalho trocou desde a última vez que ela apareceu (ou esta janela falhou ao aparecer):
        /// a superfície da placa é refeita com um redimensionamento de 1 px ida e volta, ainda escondida. NUNCA troca o
        /// modo de desenho (placa ↔ processador) aqui: essa troca era a causa do painel cinza chapado — o quadro pelo
        /// processador não sabe desenhar transparência sobre o acrílico (vira um bloco cinza sem nada) e, a cada troca, a
        /// placa refazia a superfície inteira sem soltar a antiga (a memória do Utilo chegou a 2,5 GB); quando a placa não
        /// conseguia mais criar a superfície nova, o bloco cinza ficava para sempre, em todo painel aberto depois.
        ///
        /// Espera três quadros (o terceiro só começa depois que o primeiro foi entregue). A guarda de 400 ms roda abaixo do
        /// desenho (prioridade Background): depois de um engasgo da interface, os quadros pendentes vêm antes dela. Se
        /// mesmo assim nada chegar, aparece (nunca fica invisível), registra e avisa por <paramref name="pronto"/>(true),
        /// para a janela refazer a própria superfície na próxima vez (isolamento: só ela, nenhuma outra).
        /// Nenhuma exceção sai daqui para o laço de desenho (uma exceção num CompositionTarget.Rendering pararia o
        /// desenho de todas as janelas do processo): é registrada e a janela aparece assim mesmo.
        /// Devolve um cancelamento (a janela fechou antes de aparecer).
        /// </summary>
        /// <param name="espera">O conteúdo que chega de outra linha (a foto, a página, o material) já está na tela? Enquanto não, ela continua
        /// escondida, por no máximo <see cref="EsperaMaxima"/> desde o pedido.</param>
        /// <param name="antes">Roda com tudo desenhado e a janela ainda escondida: é aqui que ela ganha o foco e o lugar na pilha das janelas. Feito
        /// depois de aparecer, ela ficava parada por uns 60 ms na frente da barra de tarefas.</param>
        public static Action Revelar(Window w, IntPtr h, bool refazer, Action<bool> pronto, Func<bool> espera = null, Action antes = null) =>
            Revelar(PresentationSource.FromVisual(w) as HwndSource, h, w, $"{w.GetType().Name} \"{w.Title}\"", refazer, pronto, espera, antes);

        /// <summary>Quanto uma janela espera, escondida, pelo conteúdo dela (ms). O esqueleto desenhado aparece depois disso.</summary>
        const double EsperaMaxima = 450;

        /// <summary>O mesmo para uma janelinha sem Window (lista suspensa opaca). "Conteudo" é o que ela desenha.</summary>
        public static Action Revelar(HwndSource j, UIElement conteudo, string nome, bool refazer, Action<bool> pronto) => Revelar(j, j.Handle, conteudo, nome, refazer, pronto);

        static Action Revelar(HwndSource src, IntPtr h, UIElement w, string nome, bool refazer, Action<bool> pronto, Func<bool> espera = null, Action antes = null)
        {
            var alvo = src?.CompositionTarget;
            // só muda se o Utilo já passou para o processador por uma falha real da placa (uma vez, sem volta)
            if (alvo != null && alvo.RenderMode != Modo) alvo.RenderMode = Modo;
            if (refazer) RefazerSuperficie(h);
            int quadros = 0, voltas = 0, desde = 0;
            bool fim = false;
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            DispatcherTimer guarda = null;
            EventHandler tick = null;
            void Terminar(bool atrasou)
            {
                if (fim) return;
                fim = true;
                CompositionTarget.Rendering -= tick;
                guarda?.Stop();
                if (atrasou) Falha.Registrar(new TimeoutException($"{nome}: o primeiro quadro não chegou em {400 * (voltas + 1)} ms (modo {alvo?.RenderMode}, {quadros} quadro(s))"));
                try { antes?.Invoke(); }
                catch (Exception ex) { Falha.Registrar(ex); }
                Esconder(h, false);
                try { pronto?.Invoke(atrasou); }
                catch (Exception ex) { Falha.Registrar(ex); }
            }
            tick = (_, __) =>
            {
                try
                {
                    if (++quadros < 3) return;
                    if (espera != null && desde == 0)
                    {
                        bool chegou = espera();
                        if (!chegou && relogio.ElapsedMilliseconds < EsperaMaxima) return;
                        desde = chegou ? quadros : -1;
                    }
                    // o que acabou de chegar ainda vai ser desenhado: aparece dois quadros depois
                    if (desde > 0 && quadros < desde + 2) return;
                    Terminar(false);
                }
                catch (Exception ex) { Falha.Registrar(ex); }
            };
            CompositionTarget.Rendering += tick;
            guarda = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            guarda.Tick += (_, __) =>
            {
                // a primeira abertura pode levar mais de 400 ms para desenhar (código ainda sendo compilado): aparecer sem
                // quadro mostraria o material do Windows cru, a faixa cinza que às vezes surgia ao abrir. Espera até 1,2 s
                if (quadros < 2 && ++voltas < 3) { w.InvalidateVisual(); return; }
                // os quadros chegam, e quem falta é o conteúdo: a espera por ele tem o próprio limite
                if (quadros >= 2 && espera != null && relogio.ElapsedMilliseconds < EsperaMaxima + 150) return;
                Terminar(true);
            };
            guarda.Start();
            w.InvalidateVisual();
            return () =>
            {
                if (fim) return;
                fim = true;
                CompositionTarget.Rendering -= tick;
                guarda.Stop();
            };
        }

        /// <summary>
        /// Deixa opaco um Popup que rola, sem sombra e com os cantos recortados neste raio (o da borda que o conteúdo desenha). Com
        /// transparência, o WPF copia a lista inteira da placa de vídeo para a memória a cada quadro, e a rolagem perde quadros. Ele
        /// nasce escondido e só aparece já desenhado. Chamar com o conteúdo posto e o Popup fechado; vale para todas as aberturas.
        /// </summary>
        public static T Opaco<T>(T p, double raio) where T : Popup
        {
            var c = (FrameworkElement)p.Child;
            var dentro = (c as Border)?.Child ?? c;
            Action cancelar = null;
            HwndSource janela = null;
            void Recortar() { if (janela is { IsDisposed: false }) SemSombra.Recortar(janela.Handle, c.ActualWidth, c.ActualHeight, raio, janela.CompositionTarget.TransformToDevice.M11); }
            p.AllowsTransparency = false;
            PresentationSource.AddSourceChangedHandler(c, (_, e) =>
            {
                janela = e.NewSource as HwndSource;
                if (janela == null) return;
                if ((c as Border)?.Background is SolidColorBrush f) janela.CompositionTarget.BackgroundColor = Color.FromRgb(f.Color.R, f.Color.G, f.Color.B);
                SemSombra.Menu(janela.Handle);
                Recortar();
                Esconder(janela.Handle, true);
                dentro.BeginAnimation(UIElement.OpacityProperty, null); dentro.Opacity = 0;
                cancelar = Revelar(janela, dentro, "lista suspensa", false, _ => dentro.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }));
            });
            c.SizeChanged += (_, __) => Recortar();
            p.Closed += (_, __) => cancelar?.Invoke();
            return p;
        }

        /// <summary>
        /// Refaz a superfície de desenho de uma janela (perdida numa troca de área de trabalho) sem trocar o modo:
        /// 1 px a mais e de volta. O WPF recria o alvo de desenho no tamanho novo, como em qualquer redimensionamento.
        /// </summary>
        public static void RefazerSuperficie(IntPtr h)
        {
            if (h == IntPtr.Zero || !GetWindowRect(h, out var r)) return;
            const uint f = 0x0002 /*NOMOVE*/ | 0x0004 /*NOZORDER*/ | 0x0010 /*NOACTIVATE*/ | 0x0200 /*NOOWNERZORDER*/;
            int cw = r.Right - r.Left, ch = r.Bottom - r.Top;
            SetWindowPos(h, IntPtr.Zero, 0, 0, cw, ch + 1, f);
            SetWindowPos(h, IntPtr.Zero, 0, 0, cw, ch, f);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool junta);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
