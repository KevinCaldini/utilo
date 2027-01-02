using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Utilo.Addons.Ditado
{
    /// <summary>
    /// Há uma caixa em que dá para escrever com o foco? E qual era a janela da pessoa antes do clique no menu rápido. O foco de dentro da janela não
    /// precisa ser guardado: o Windows e o programa o devolvem quando ela volta para a frente, e só então se olha.
    /// </summary>
    sealed class DitadoFocusDetector : IDisposable
    {
        // do Explorador, só estas são lugares em que a pessoa está: pastas, a caixa Executar e a área de trabalho. O resto (a barra de tarefas, a janelinha
        // dos ícones ocultos, o Alt + Tab) é passagem, e os nomes mudam a cada versão do Windows
        static readonly string[] DoExplorador = { "CabinetWClass", "ExploreWClass", "#32770", "Progman", "WorkerW" };

        readonly WinEventProc _proc;
        IntPtr _gancho;
        /// <summary>A última janela da pessoa na frente, sem contar o menu rápido e a barra de tarefas.</summary>
        public IntPtr Ultima { get; private set; }
        /// <summary>A pessoa foi para outra janela.</summary>
        public event Action<IntPtr> Trocou;

        /// <summary>Na linha da interface: os avisos do Windows chegam nela.</summary>
        public DitadoFocusDetector()
        {
            Anotar(GetForegroundWindow());
            _proc = (_, __, h, objeto, ___, ____, _____) => { if (objeto == 0) Anotar(h); };
            _gancho = SetWinEventHook(3 /*EVENT_SYSTEM_FOREGROUND*/, 3, IntPtr.Zero, _proc, 0, 0, 0 /*OUTOFCONTEXT*/);
        }

        void Anotar(IntPtr h)
        {
            if (h == IntPtr.Zero || h == Menu || !IsWindowVisible(h) || DePassagem(h)) return;
            Ultima = h;
            Trocou?.Invoke(h);
        }

        static bool DePassagem(IntPtr h)
        {
            GetWindowThreadProcessId(h, out uint dela);
            GetWindowThreadProcessId(FindWindow("Shell_TrayWnd", null), out uint explorador);
            return dela == explorador && Array.IndexOf(DoExplorador, Classe(h)) < 0;
        }

        public void Dispose() { if (_gancho != IntPtr.Zero) UnhookWinEvent(_gancho); _gancho = IntPtr.Zero; }

        static IntPtr Menu => AppDomain.CurrentDomain.GetData("Utilo.MenuRapido") as IntPtr? ?? IntPtr.Zero;

        /// <summary>Espera o menu rápido terminar de fechar (170 ms), no máximo meio segundo.</summary>
        public static async Task SemMenu() { for (int i = 0; i < 25 && IsWindowVisible(Menu); i++) await Task.Delay(20); }

        public static IntPtr NaFrente => GetForegroundWindow();

        /// <summary>Traz a janela da pessoa de volta depois do clique no menu rápido. Falso: ela fechou, está minimizada ou não veio.</summary>
        public static async Task<bool> Voltar(IntPtr h)
        {
            if (!IsWindow(h) || !IsWindowVisible(h) || IsIconic(h)) return false;
            SetForegroundWindow(h);
            for (int i = 0; i < 25; i++) { if (GetForegroundWindow() == h) return true; await Task.Delay(20); }
            return false;
        }

        /// <summary>Pergunta fora da linha da interface e desiste em 2 s: um programa travado não responde nunca. "deNovo": já respondeu antes, então vale uma pergunta só.</summary>
        public static async Task<bool> TemCaixa(IntPtr janela, bool deNovo = false)
        {
            if (janela == IntPtr.Zero) return false;
            var pergunta = new Task<bool>(() => Procurar(janela, deNovo));
            Perguntas.Value.Add(pergunta);
            return await Task.WhenAny(pergunta, Task.Delay(2000)) == pergunta && await pergunta;
        }

        /// <summary>
        /// Uma linha só para todas as perguntas, que nasce na primeira e não acaba mais (parada, não custa nada). A Automação deixa coisas presas à linha em que
        /// foi usada: nas linhas emprestadas do .NET, que são desfeitas quando sobram, isso derrubava o Utilo meio minuto depois.
        /// </summary>
        static readonly Lazy<BlockingCollection<Task<bool>>> Perguntas = new(() =>
        {
            var fila = new BlockingCollection<Task<bool>>();
            new Thread(() => { foreach (var p in fila.GetConsumingEnumerable()) p.RunSynchronously(); }) { IsBackground = true, Name = "Ditado: caixa de texto" }.Start();
            return fila;
        });

        static bool Procurar(IntPtr janela, bool deNovo)
        {
            // navegadores e programas feitos com eles só montam a descrição da página depois da primeira pergunta
            bool demora = Classe(janela) is var c && (c.StartsWith("Chrome_WidgetWin") || c.StartsWith("Mozilla"));
            for (int i = deNovo ? 1 : demora ? 10 : 2; ; Thread.Sleep(120))
            {
                if (PeloWin32(janela) || PelaAutomacao(janela)) return true;
                if (--i == 0 || GetForegroundWindow() != janela) return false;
            }
        }

        /// <summary>A caixa clássica do Windows (Edit ou RichEdit, como a do Bloco de Notas) com o foco e aberta à escrita, sem perguntar nada ao programa. Zero: é de outro tipo.</summary>
        public static IntPtr CaixaClassica(IntPtr janela)
        {
            var (foco, c) = Foco(janela);
            if (!c.Equals("Edit", StringComparison.OrdinalIgnoreCase) && !c.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
            return IsWindowEnabled(foco) && (GetWindowLong(foco, -16) & 0x800 /*ES_READONLY*/) == 0 ? foco : IntPtr.Zero;
        }

        static bool PeloWin32(IntPtr janela) => Foco(janela).Classe is "ConsoleWindowClass" or "Scintilla" || CaixaClassica(janela) != IntPtr.Zero;

        static (IntPtr Janela, string Classe) Foco(IntPtr janela)
        {
            var g = new GUITHREADINFO { Tamanho = Marshal.SizeOf<GUITHREADINFO>() };
            return GetGUIThreadInfo(GetWindowThreadProcessId(janela, out _), ref g) && g.Foco != IntPtr.Zero ? (g.Foco, Classe(g.Foco)) : (IntPtr.Zero, "");
        }

        static bool PelaAutomacao(IntPtr janela)
        {
            try
            {
                var e = AutomationElement.FocusedElement;
                if (e == null || !e.Current.IsEnabled) return false;
                var tipo = e.Current.ControlType;
                bool? soLeitura = e.TryGetCurrentPattern(ValuePattern.Pattern, out var v) ? ((ValuePattern)v).Current.IsReadOnly : null;
                if (soLeitura == true) return false;
                if (tipo == ControlType.Edit) return true;
                // Word, caixas ricas de sites e a busca com sugestões: outro tipo, mas com texto que aceita edição
                if (!e.TryGetCurrentPattern(TextPattern.Pattern, out var t)) return false;
                if (tipo == ControlType.ComboBox) return true;
                var texto = (TextPattern)t;
                var onde = texto.GetSelection() is { Length: > 0 } s ? s[0] : texto.DocumentRange;
                return onde.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool fixo ? !fixo : soLeitura == false || TemCursor(janela);
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or COMException or TimeoutException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return false;       // o elemento sumiu no meio da pergunta, ou o programa não responde
            }
        }

        /// <summary>O cursor de texto piscando, para o programa que não diz se o texto aceita edição.</summary>
        static bool TemCursor(IntPtr janela)
        {
            var g = new GUITHREADINFO { Tamanho = Marshal.SizeOf<GUITHREADINFO>() };
            return GetGUIThreadInfo(GetWindowThreadProcessId(janela, out _), ref g) && g.Cursor != IntPtr.Zero;
        }

        static string Classe(IntPtr h) { var sb = new StringBuilder(128); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }

        [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int Tamanho, Marcas; public IntPtr Ativa, Foco, Captura, Menu, Move, Cursor; public int X1, Y1, X2, Y2; }
        delegate void WinEventProc(IntPtr gancho, uint evento, IntPtr h, int objeto, int filho, uint linha, uint hora);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint marcas);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr g);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string classe, string titulo);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO g);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    }
}
