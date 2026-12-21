using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons
{
    /// <summary>
    /// Como os painéis do Utilo são desenhados: pela placa de vídeo sempre que ela existe e está saudável; pelo
    /// processador só quando não há placa (nível 0 / WARP) ou depois de uma falha de verdade da placa (o Utilo avisa).
    ///
    /// Nenhum painel aparece antes de ter um quadro pronto: ele abre escondido (DWM cloak), espera dois quadros desenhados
    /// e só então aparece. Isso acaba com o "cinza por um instante" ao abrir e com o painel "vazio" depois de uma troca de
    /// área de trabalho (bloqueio, pedido de administrador, Tela de Descanso), quando a superfície antiga da placa de vídeo
    /// pode ter sido perdida: nesse caso a superfície é refeita (troca de modo) ainda escondida, antes do primeiro quadro.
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

        public static void Esconder(IntPtr h, bool on)
        {
            if (h == IntPtr.Zero) return;
            int v = on ? 1 : 0;
            try { DwmSetWindowAttribute(h, 13 /*DWMWA_CLOAK*/, ref v, 4); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { Falha.Registrar(ex); }
        }

        /// <summary>
        /// Mostra uma janela que acabou de abrir escondida (cloak) só depois que ela tem um quadro de verdade pronto.
        /// refazer: a área de trabalho trocou desde a última vez que ela apareceu, então a superfície da placa é refeita
        /// antes (ainda escondida). Devolve um cancelamento (a janela fechou antes de aparecer).
        /// Se em 400 ms nenhum quadro chegar, aparece assim mesmo (nunca fica presa invisível) e registra.
        /// </summary>
        public static Action Revelar(Window w, IntPtr h, bool refazer, Action pronto)
        {
            var src = PresentationSource.FromVisual(w) as HwndSource;
            var alvo = src?.CompositionTarget;
            var modo = Modo;
            bool trocou = true;
            if (alvo != null)
            {
                if (refazer && modo == RenderMode.Default) { alvo.RenderMode = RenderMode.SoftwareOnly; trocou = false; }
                else alvo.RenderMode = modo;
            }
            int quadros = 0;
            bool fim = false;
            DispatcherTimer guarda = null;
            EventHandler tick = null;
            void Terminar(bool atrasou)
            {
                if (fim) return;
                fim = true;
                CompositionTarget.Rendering -= tick;
                guarda?.Stop();
                if (alvo != null && !trocou) alvo.RenderMode = modo;
                if (atrasou) Falha.Registrar(new TimeoutException($"{w.GetType().Name}: o primeiro quadro não chegou em 400 ms (modo {alvo?.RenderMode})"));
                Esconder(h, false);
                pronto?.Invoke();
            }
            tick = (_, __) =>
            {
                quadros++;
                // primeiro um quadro pelo processador (a superfície é refeita), depois de volta para a placa
                if (!trocou && quadros >= 1) { alvo.RenderMode = modo; trocou = true; quadros = 0; w.InvalidateVisual(); return; }
                if (quadros >= 2) Terminar(false);
            };
            CompositionTarget.Rendering += tick;
            guarda = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(400) };
            guarda.Tick += (_, __) => Terminar(true);
            guarda.Start();
            w.InvalidateVisual();
            return () =>
            {
                if (fim) return;
                fim = true;
                CompositionTarget.Rendering -= tick;
                guarda.Stop();
                if (alvo != null && !trocou) alvo.RenderMode = modo;
            };
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
