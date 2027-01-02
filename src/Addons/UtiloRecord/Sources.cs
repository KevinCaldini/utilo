using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Record
{
    /// <summary>Uma janela que pode ser gravada.</summary>
    sealed record JanelaAberta(long Id, string Titulo, string Programa, string Exe);

    /// <summary>As janelas abertas e os monitores, para o seletor de fonte.</summary>
    static class Janelas
    {
        static readonly ConcurrentDictionary<string, BitmapSource> _icones = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>As janelas que a pessoa vê na barra de tarefas, a da frente primeiro. As do próprio Utilo ficam de fora.</summary>
        public static List<JanelaAberta> Listar()
        {
            var r = new List<JanelaAberta>(); uint eu = (uint)Environment.ProcessId;
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || GetWindowTextLength(h) is var n && n == 0) return true;
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                // ferramenta sem botão na barra, ou janela de outra (perguntas e avisos)
                if ((ex & 0x80) != 0 || GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true;
                if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int oculta, 4) == 0 && oculta != 0) return true;
                GetWindowThreadProcessId(h, out uint pid); if (pid == eu) return true;
                var classe = new StringBuilder(64); GetClassName(h, classe, 64); if (classe.ToString() is "Progman" or "WorkerW") return true;
                var t = new StringBuilder(n + 1); GetWindowText(h, t, t.Capacity);
                var exe = Exe(pid);
                r.Add(new(h.ToInt64(), t.ToString(), exe == null ? "" : Path.GetFileNameWithoutExtension(exe), exe));
                return true;
            }, IntPtr.Zero);
            return r;
        }

        /// <summary>A última lista: o seletor abre com ela na hora, e a nova chega por <see cref="Reler"/>.</summary>
        public static List<JanelaAberta> Ultimas { get; private set; }
        /// <summary>Lê as janelas e os ícones fora da linha da interface. Verdadeiro: mudou algo desde a última vez.</summary>
        public static async Task<bool> Reler()
        {
            var novas = await Task.Run(() => { var l = Listar(); LerIcones(l); return l; }); bool mudou = Ultimas == null || !novas.SequenceEqual(Ultimas);
            Ultimas = novas; return mudou;
        }

        /// <summary>
        /// As janelas das cenas ainda existem? Se o programa foi fechado e aberto de novo, vale a dele com o mesmo título ou, sem ela, a primeira dele. A que não
        /// está aberta fica sem número: a cena diz isso, e volta sozinha quando o programa abrir.
        /// </summary>
        public static void Garantir(Ajustes a)
        {
            List<JanelaAberta> todas = null; bool mudou = false;
            foreach (var o in a.Cenas.Select(c => c.Fonte).Where(o => o.Tipo == "janela"))
            {
                if (o.Janela != 0 && IsWindow((IntPtr)o.Janela)) continue;
                long era = o.Janela; o.Janela = 0;
                if (!string.IsNullOrEmpty(o.Programa))
                {
                    var dele = (todas ??= Listar()).Where(j => j.Programa.Equals(o.Programa, StringComparison.OrdinalIgnoreCase)).ToList();
                    if ((dele.FirstOrDefault(x => x.Titulo == o.Titulo) ?? dele.FirstOrDefault()) is { } j) (o.Janela, o.Titulo) = (j.Id, j.Titulo);
                }
                mudou |= era != o.Janela;
            }
            if (mudou) Escolhas.Guardar();
        }

        /// <summary>O ícone já lido do programa, ou nulo. A leitura é feita por <see cref="LerIcones"/>, fora da linha da interface.</summary>
        public static BitmapSource Icone(string exe) => exe != null && _icones.TryGetValue(exe, out var b) ? b : null;

        public static void LerIcones(IEnumerable<JanelaAberta> js)
        {
            foreach (var exe in js.Select(j => j.Exe).Where(x => x != null).Distinct())
                if (!_icones.ContainsKey(exe))
                    try
                    {
                        using var i = System.Drawing.Icon.ExtractAssociatedIcon(exe); if (i == null) continue;
                        var b = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32)); b.Freeze(); _icones[exe] = b;
                    }
                    catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or ExternalException) { Falha.Registrar(ex); }
        }

        static string Exe(uint pid)
        {
            var h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid); if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; }
            finally { CloseHandle(h); }
        }

        /// <summary>A janela fica visível para a pessoa e some da gravação (Windows 10 2004 em diante).</summary>
        public static void Esconder(IntPtr h, bool sim) { if (h != IntPtr.Zero && !SetWindowDisplayAffinity(h, sim ? 0x11u : 0u)) Shell.Log("o Windows não escondeu a janela da gravação: " + Marshal.GetLastWin32Error()); }

        delegate bool Cada(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Cada f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint q);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acesso, bool herda, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
    }

    /// <summary>Os nomes do que a pessoa escolhe, iguais em todas as telas.</summary>
    static class Nomes
    {
        /// <summary>"Tela 1 (principal) · 1920 × 1080".</summary>
        public static string Monitor(System.Windows.Forms.Screen s, int i) => $"Tela {i + 1}{(s.Primary ? " (principal)" : "")} · {s.Bounds.Width} × {s.Bounds.Height}";

        public static string DaTela(Origem a)
        {
            var t = System.Windows.Forms.Screen.AllScreens; int i = Array.FindIndex(t, s => s.DeviceName == a.Monitor);
            if (i < 0) i = Math.Max(0, Array.FindIndex(t, s => s.Primary));
            return Monitor(t[i], i);
        }

        /// <summary>De onde uma cena tira a imagem, em poucas palavras.</summary>
        public static string DaFonte(Origem o) => o.Tipo switch { "janela" => o.Programa == null ? "Janela a escolher" : string.IsNullOrWhiteSpace(o.Titulo) ? o.Programa : o.Titulo, "regiao" => $"Região de {o.W} × {o.H}", _ => DaTela(o).Split(" · ")[0] };
        /// <summary>O que uma cena mostra, para a dica dela.</summary>
        public static string DaCena(Cena c) => (c.Tela ? DaFonte(c.Fonte) + (c.Cam ? " com a webcam" : "") : "Só a webcam") + "\nEntra com: " + DaTransicao(c.Transicao) + (Atalhos.De(Atalhos.DaCena(c)) is { } t ? "\nAtalho: " + Atalhos.Texto(t) : "");

        public static string DaQualidade(string q) => q switch { "leve" => "Leve (PC fraco)", "equilibrado" => "Equilibrado", "alta" => "Alta Qualidade (1080p/4K 60fps)", "manual" => "Personalizada", _ => "Automático (recomendado)" };
        public static string DaTransicao(string t) => t switch { "deslizar" => "Deslizar", "vidro" => "Vidro", "zoom" => "Zoom", "corte" => "Corte seco", "arquivo" => "Do arquivo", _ => "Suave" };

        /// <summary>O tamanho da imagem de agora, antes de aumentar ou diminuir.</summary>
        public static Size Medida(Ajustes a)
        {
            var f = Quadros.Fonte; if (f.Width >= 16) return f;
            var t = System.Windows.Forms.Screen.PrimaryScreen.Bounds; return a.Fonte is { Tipo: "regiao", W: > 0 } o && !a.QuadroLivre ? new Size(o.W, o.H) : new Size(t.Width, t.Height);
        }

        /// <summary>O que vai ser gravado com as escolhas de agora, no tamanho da fonte de agora.</summary>
        public static Plano Plano(Ajustes a)
        {
            var f = Medida(a); return Record.Plano.Fazer(a, Motor.Maquina ?? new Maquina { Nucleos = Environment.ProcessorCount, RamGB = 8 }, (int)f.Width, (int)f.Height);
        }
    }
}
