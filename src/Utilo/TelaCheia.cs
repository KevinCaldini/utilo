using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Utilo
{
    /// <summary>
    /// Há um jogo, um vídeo, uma apresentação ou um F11 na frente? Quem avisa por conta própria pergunta aqui antes de aparecer. A área de trabalho e as
    /// janelas comuns, maximizadas também, não contam.
    /// </summary>
    static class TelaCheia
    {
        /// <summary>Ninguém é incomodado se um aviso aparecer agora na tela principal.</summary>
        public static bool Livre()
        {
            // 1 bloqueado ou protetor de tela, 2 tela cheia, 3 jogo em Direct3D, 4 apresentação, 5 livre, 6 primeira hora do Windows novo, 7 app da Loja em tela cheia
            if (SHQueryUserNotificationState(out int q) == 0 && q is not (5 or 6)) return false;
            return !Coberta();
        }

        /// <summary>O Windows nem sempre percebe um jogo em janela sem borda ou um F11 sem o foco: confere as janelas da tela principal.</summary>
        static bool Coberta()
        {
            var m = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            bool achou = false;
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out var r)) return true;
                if (r.L > m.Left || r.T > m.Top || r.R < m.Right || r.B < m.Bottom) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == (uint)Environment.ProcessId) return true;
                if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int oculta, 4) == 0 && oculta != 0) return true;      // outra área de trabalho virtual
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                if ((ex & (0x80 | 0x20)) != 0) return true;     // ferramenta, ou transparente para o mouse (camadas de outros programas)
                // maximizada comum com a barra de tarefas escondida também cobre tudo
                if (IsZoomed(h) && (GetWindowLongPtr(h, -16).ToInt64() & 0xC00000) == 0xC00000) return true;
                var classe = new StringBuilder(64); GetClassName(h, classe, 64);
                if (classe.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return true;
                achou = true;
                return false;
            }, IntPtr.Zero);
            return achou;
        }

        delegate bool Cada(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int estado);
        [DllImport("user32.dll")] static extern bool EnumWindows(Cada f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    }
}
