using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// "Integrar com o bloqueio do Windows" pelo protetor de tela do próprio Windows: a Tela de Descanso vira o protetor
    /// (TelaDeDescanso.scr), com o tempo de bloquear e "Ao reiniciar, exibir tela de logon". No tempo de bloquear o
    /// Windows abre o .scr, que pede ao Utilo a Tela de Descanso e espera ela fechar; aí o Windows pede a senha.
    /// Assim a tela que fica até você voltar é a nossa, e a senha é a tela de bloqueio de verdade do Windows.
    /// Ao desligar, o protetor de tela de antes volta.
    /// </summary>
    static class Protetor
    {
        const string Arquivo = "TelaDeDescanso.scr";
        const string Desktop = @"Control Panel\Desktop";
        const uint SPI_GETSCREENSAVETIMEOUT = 0x0E, SPI_SETSCREENSAVETIMEOUT = 0x0F, SPI_GETSCREENSAVEACTIVE = 0x10,
                   SPI_SETSCREENSAVEACTIVE = 0x11, SPI_GETSCREENSAVESECURE = 0x76, SPI_SETSCREENSAVESECURE = 0x77, SPIF = 0x3;

        static EventWaitHandle _mostrar, _ok, _fechou;
        static Mutex _vivo;
        static RegisteredWaitHandle _espera;
        static bool _pedido;
        /// <summary>O Windows abriu o protetor e ele está segurando a Tela de Descanso (o bloqueio vem ao fechar).</summary>
        public static bool Pedido => _pedido;
        static Dispatcher _ui;

        /// <summary>O protetor de tela do Windows é o nosso (o Windows cuida do tempo de bloquear).</summary>
        public static bool Instalado { get; private set; }

        public static void Iniciar()
        {
            if (_mostrar != null) return;
            _ui = Dispatcher.CurrentDispatcher;
            try
            {
                _mostrar = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Utilo.Descanso.Mostrar");
                _ok = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Utilo.Descanso.Ok");
                _fechou = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Utilo.Descanso.Fechou");
                _vivo = new Mutex(true, @"Local\Utilo.Descanso.Vivo");
                _espera = ThreadPool.RegisterWaitForSingleObject(_mostrar, (_, __) => _ui.BeginInvoke(new Action(AoPedir)), null, -1, false);
                Mesa.Fechou += () => { if (!_pedido) return; _pedido = false; _fechou.Set(); };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
            {
                global::Utilo.Addons.Falha.Registrar(ex);
            }
        }

        /// <summary>O Windows abriu o protetor de tela: mostra a Tela de Descanso (se ainda não estiver) e avisa o .scr.</summary>
        static void AoPedir()
        {
            _pedido = true;
            Shell.Log("protetor de tela do Windows: tempo de bloquear");
            if (!Mesa.Visivel) Mesa.Mostrar(DateTime.Now - TimeSpan.FromMilliseconds(Parado()), false);
            int tentativas = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            t.Tick += (_, __) =>
            {
                if (Mesa.Visivel) { t.Stop(); _ok.Set(); return; }
                // não apareceu: o .scr termina sozinho em 6 s e o Windows bloqueia
                if (++tentativas > 30) { t.Stop(); _pedido = false; Shell.Log("protetor de tela: a Tela de Descanso não apareceu"); }
            };
            t.Start();
        }

        public static void Encerrar()
        {
            try
            {
                _espera?.Unregister(null);
                if (_pedido) { _pedido = false; _fechou?.Set(); }
                _vivo?.ReleaseMutex();
            }
            catch (ApplicationException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            _vivo?.Dispose(); _mostrar?.Dispose(); _ok?.Dispose(); _fechou?.Dispose();
            _vivo = null; _mostrar = _ok = _fechou = null; _espera = null;
        }

        /// <summary>Liga ou desliga conforme as opções (e acerta o tempo do protetor com o tempo de bloquear).</summary>
        public static void Aplicar(Config c)
        {
            try
            {
                if (c.Bloqueio) Instalar(c); else Remover(c);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                global::Utilo.Addons.Falha.Registrar(ex);
                Instalado = false;
            }
        }

        static string Caminho => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", Arquivo);

        static bool Nosso(string valor) => !string.IsNullOrEmpty(valor) && valor.Trim('"').EndsWith(Arquivo, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(valor) && string.Equals(Longo(valor.Trim('"')), Caminho, StringComparison.OrdinalIgnoreCase);

        static void Instalar(Config c)
        {
            Gravar();
            using var k = Registry.CurrentUser.CreateSubKey(Desktop, true);
            string atual = k.GetValue("SCRNSAVE.EXE") as string;
            if (c.Anterior == null && !Nosso(atual))
            {
                SystemParametersInfo(SPI_GETSCREENSAVETIMEOUT, 0, out int seg, 0);
                SystemParametersInfo(SPI_GETSCREENSAVEACTIVE, 0, out int ativo, 0);
                SystemParametersInfo(SPI_GETSCREENSAVESECURE, 0, out int seguro, 0);
                c.Anterior = new ProtetorAnterior { Arquivo = atual ?? "", Segundos = seg, Ativo = ativo != 0, Seguro = seguro != 0 };
                Settings.Touch();
            }
            string curto = Curto(Caminho);
            if (!string.Equals(atual, curto, StringComparison.OrdinalIgnoreCase)) k.SetValue("SCRNSAVE.EXE", curto);
            // só avisa o Windows do que mudou, e numa linha própria: o aviso (SENDCHANGE) espera todas as janelas do
            // sistema responderem e chegou a parar o Utilo por 3 s ao abrir
            SystemParametersInfo(SPI_GETSCREENSAVETIMEOUT, 0, out int seg0, 0);
            SystemParametersInfo(SPI_GETSCREENSAVEACTIVE, 0, out int ativo0, 0);
            SystemParametersInfo(SPI_GETSCREENSAVESECURE, 0, out int seguro0, 0);
            uint alvoSeg = (uint)c.BloqueioSegundos;
            if (seg0 != alvoSeg || ativo0 == 0 || seguro0 == 0)
                System.Threading.Tasks.Task.Run(() =>
                {
                    if (seg0 != alvoSeg) SystemParametersInfo(SPI_SETSCREENSAVETIMEOUT, alvoSeg, IntPtr.Zero, SPIF);
                    if (seguro0 == 0) SystemParametersInfo(SPI_SETSCREENSAVESECURE, 1, IntPtr.Zero, SPIF);
                    if (ativo0 == 0 && !SystemParametersInfo(SPI_SETSCREENSAVEACTIVE, 1, IntPtr.Zero, SPIF))
                        Shell.Log("protetor de tela do Windows: não ligou (" + Marshal.GetLastWin32Error() + ")");
                });
            if (!Instalado) Shell.Log($"protetor de tela do Windows: ligado ({c.BloqueioSegundos} s, pede a senha ao voltar)");
            Instalado = true;
        }

        static void Remover(Config c)
        {
            Instalado = false;
            if (c.Anterior == null) return;
            var a = c.Anterior;
            using (var k = Registry.CurrentUser.CreateSubKey(Desktop, true))
            {
                if (Nosso(k.GetValue("SCRNSAVE.EXE") as string))
                {
                    if (string.IsNullOrEmpty(a.Arquivo)) k.DeleteValue("SCRNSAVE.EXE", false); else k.SetValue("SCRNSAVE.EXE", a.Arquivo);
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        if (a.Segundos > 0) SystemParametersInfo(SPI_SETSCREENSAVETIMEOUT, (uint)a.Segundos, IntPtr.Zero, SPIF);
                        SystemParametersInfo(SPI_SETSCREENSAVESECURE, a.Seguro ? 1u : 0u, IntPtr.Zero, SPIF);
                        SystemParametersInfo(SPI_SETSCREENSAVEACTIVE, a.Ativo && !string.IsNullOrEmpty(a.Arquivo) ? 1u : 0u, IntPtr.Zero, SPIF);
                    });
                }
            }
            c.Anterior = null;
            Settings.Touch();
            Shell.Log("protetor de tela do Windows: devolvido ao de antes");
        }

        /// <summary>Grava o .scr (que vem dentro desta DLL) na pasta do Utilo, se ainda não estiver igual.</summary>
        static void Gravar()
        {
            using var s = typeof(Protetor).Assembly.GetManifestResourceStream(Arquivo)
                ?? throw new IOException("protetor de tela não encontrado na extensão");
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            var destino = Caminho;
            if (File.Exists(destino) && new FileInfo(destino).Length == bytes.Length && File.ReadAllBytes(destino).AsSpan().SequenceEqual(bytes)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            File.WriteAllBytes(destino, bytes);
        }

        static uint Parado()
        {
            var li = new NativeM.LASTINPUTINFO { cbSize = 8 };
            return NativeM.GetLastInputInfo(ref li) ? unchecked((uint)Environment.TickCount - li.dwTime) : 0;
        }

        static string Curto(string longo)
        {
            var sb = new System.Text.StringBuilder(260);
            uint n = GetShortPathName(longo, sb, (uint)sb.Capacity);
            return n > 0 && n < sb.Capacity ? sb.ToString() : longo;
        }

        static string Longo(string curto)
        {
            var sb = new System.Text.StringBuilder(1024);
            uint n = GetLongPathName(curto, sb, (uint)sb.Capacity);
            return n > 0 && n < sb.Capacity ? sb.ToString() : curto;
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, out int pv, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetShortPathName(string longo, System.Text.StringBuilder curto, uint n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetLongPathName(string curto, System.Text.StringBuilder longo, uint n);
    }
}
