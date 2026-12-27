using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A mesa na barra de tarefas como um programa próprio: ícone, nome, grupo separado do Utilo e, fixado, um atalho que abre direto
    /// a janela. O ícone é o do catálogo (tools/icones/extensao.js) e vem dentro da DLL. Quem ela é (Id, Argumento, Nome e Icone) cada
    /// extensão diz no seu lado da classe: SoundIdentity.cs aqui, FaixasIdentity.cs no Utilo Faixas.
    /// </summary>
    sealed partial class NaBarraDeTarefas : IDisposable
    {
        /// <summary>
        /// O atalho fixado é do Explorador, que só lê ícone de um arquivo de verdade, também com o Utilo fechado: fica fora da pasta
        /// da extensão, que troca a cada atualização.
        /// </summary>
        public static readonly string Arquivo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "assets", Icone);

        static readonly Lazy<byte[]> _ico = new(() =>
        {
            using var s = typeof(NaBarraDeTarefas).Assembly.GetManifestResourceStream(Icone);
            var b = new byte[s.Length];
            s.ReadExactly(b);
            return b;
        });

        /// <summary>Deixa o arquivo do ícone no lugar, fora da linha da interface. Só grava se faltar ou for outro.</summary>
        public static void Guardar() => Task.Run(() =>
        {
            try
            {
                if (File.Exists(Arquivo) && File.ReadAllBytes(Arquivo).AsSpan().SequenceEqual(_ico.Value)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(Arquivo));
                var novo = Arquivo + ".novo";
                File.WriteAllBytes(novo, _ico.Value);
                bool outro = File.Exists(Arquivo);
                File.Move(novo, Arquivo, true);
                // desenho novo no mesmo caminho: sem o aviso, o atalho fixado continuaria com o ícone antigo que o Explorador guardou
                if (outro) SHChangeNotify(0x08000000 /*SHCNE_ASSOCCHANGED*/, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        });

        readonly Window _w;
        IntPtr _h, _pequeno, _grande;

        public NaBarraDeTarefas(Window w)
        {
            _w = w;
            using (var s = new MemoryStream(_ico.Value)) w.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            // antes de a janela aparecer: a barra já cria o botão no grupo certo
            w.SourceInitialized += (_, __) =>
            {
                _h = new WindowInteropHelper(w).Handle;
                HwndSource.FromHwnd(_h)?.AddHook(Mensagem);
                Identificar(true);
                Icones();
            };
        }

        // ---------------- identidade ----------------

        void Identificar(bool sim)
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(_h, ref iid, out var loja) != 0 || loja == null) return;
            try
            {
                // o comando e o nome só valem juntos; o Id vem por último, com o resto já no lugar
                Gravar(loja, 2 /*RelaunchCommand*/, sim ? $"\"{Environment.ProcessPath}\" {Argumento}" : null);
                Gravar(loja, 4 /*RelaunchDisplayNameResource*/, sim ? Nome : null);
                Gravar(loja, 3 /*RelaunchIconResource*/, sim ? Arquivo + ",0" : null);
                Gravar(loja, 5 /*ID*/, sim ? Id : null);
                loja.Commit();
            }
            catch (COMException ex) { Falha.Registrar(ex); }
            finally { Marshal.ReleaseComObject(loja); }
        }

        /// <summary>Texto nulo: tira a propriedade (VT_EMPTY). O Windows pede isso antes de a janela ser destruída.</summary>
        static void Gravar(IPropertyStore loja, uint pid, string texto)
        {
            var k = new PROPERTYKEY { Conjunto = Identidade, Pid = pid };
            var v = new PROPVARIANT { Tipo = (ushort)(texto == null ? 0 : 31 /*VT_LPWSTR*/), P = Marshal.StringToCoTaskMemUni(texto) };
            try { Marshal.ThrowExceptionForHR(loja.SetValue(ref k, ref v)); }
            finally { Marshal.FreeCoTaskMem(v.P); }
        }

        /// <summary>O identificador que uma janela de qualquer programa deu a si mesma na barra de tarefas (nulo: nenhum).</summary>
        public static string IdDe(IntPtr h)
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out var loja) != 0 || loja == null) return null;
            try
            {
                var k = new PROPERTYKEY { Conjunto = Identidade, Pid = 5 };
                if (loja.GetValue(ref k, out var v) != 0) return null;
                try { return v.Tipo == 31 /*VT_LPWSTR*/ ? Marshal.PtrToStringUni(v.P) : null; }
                finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(loja); }
        }

        static readonly Guid Identidade = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

        // ---------------- ícones ----------------

        IntPtr Mensagem(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            // foi para um monitor de outra escala: ícones no tamanho dele
            if (msg == 0x02E0 /*WM_DPICHANGED*/) _w.Dispatcher.BeginInvoke(Icones, DispatcherPriority.Background);
            return IntPtr.Zero;
        }

        /// <summary>O do canto (16) e o da barra e do Alt+Tab (32), no tamanho exato da escala do monitor.</summary>
        void Icones()
        {
            // acoplada, a janela não tem botão na barra: basta o Window.Icon. E mandar WM_SETICON a uma janela WS_POPUP estoura uma conta
            // do WindowChrome do WPF
            if (_h == IntPtr.Zero || !_w.ShowInTaskbar) return;
            uint dpi = GetDpiForWindow(_h);
            if (dpi == 0) dpi = 96;
            IntPtr p = Criar(GetSystemMetricsForDpi(49 /*SM_CXSMICON*/, dpi)), g = Criar(GetSystemMetricsForDpi(11 /*SM_CXICON*/, dpi));
            // sem um deles, fica o que o WPF já pôs a partir de Window.Icon
            if (p != IntPtr.Zero) { SendMessage(_h, 0x0080 /*WM_SETICON*/, 0, p); Trocar(ref _pequeno, p); }
            if (g != IntPtr.Zero) { SendMessage(_h, 0x0080, 1, g); Trocar(ref _grande, g); }
        }

        static void Trocar(ref IntPtr velho, IntPtr novo)
        {
            if (velho != IntPtr.Zero) DestroyIcon(velho);
            velho = novo;
        }

        /// <summary>O menor desenho do .ico que cobre o tamanho pedido, direto da memória (nada de disco na linha da interface).</summary>
        static IntPtr Criar(int lado)
        {
            if (lado <= 0) return IntPtr.Zero;
            var b = _ico.Value;
            int n = BitConverter.ToUInt16(b, 4), melhor = 6 + 16 * (n - 1);     // em ordem de tamanho; o último é o maior
            for (int i = 0; i < n; i++)
                if ((b[6 + 16 * i] is 0 ? 256 : b[6 + 16 * i]) >= lado) { melhor = 6 + 16 * i; break; }
            var foto = b.AsSpan(BitConverter.ToInt32(b, melhor + 12), BitConverter.ToInt32(b, melhor + 8)).ToArray();
            return CreateIconFromResourceEx(foto, foto.Length, true, 0x00030000, lado, lado, 0);
        }

        /// <summary>Com a janela ainda viva, logo antes de ela ser destruída.</summary>
        public void Dispose()
        {
            if (_h == IntPtr.Zero) return;
            Identificar(false);
            _h = IntPtr.Zero;
            // só depois de a janela sair: até lá ela ainda usa os dois
            IntPtr p = _pequeno, g = _grande;
            _pequeno = _grande = IntPtr.Zero;
            _w.Closed += (_, __) => { if (p != IntPtr.Zero) DestroyIcon(p); if (g != IntPtr.Zero) DestroyIcon(g); };
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid Conjunto; public uint Pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort Tipo, R1, R2, R3; public IntPtr P, P2; }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int evento, uint tipo, IntPtr a, IntPtr b);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore loja);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int i, uint dpi);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr CreateIconFromResourceEx(byte[] b, int n, bool icone, int versao, int cx, int cy, uint opcoes);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }
}
