using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// As escolhas da pessoa. Toda mudança passa por <see cref="Mudar"/>, que guarda no disco, manda ao motor e avisa a tela: não há outro caminho,
    /// então o que se vê, o que se grava e o que fica guardado são sempre a mesma coisa.
    /// </summary>
    static class Escolhas
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Ajustes A { get; private set; } = new Ajustes().Conferir();
        /// <summary>Algo mudou: a tela se refaz.</summary>
        public static event Action Mudou;

        static string Arquivo => Path.Combine(Disk.AppData("Record"), "config.json");

        public static void Load()
        {
            A = (Disk.Load<Ajustes>(Arquivo) ?? new Ajustes()).Conferir();
            // o número de uma janela só vale enquanto o programa dela está aberto: na próxima abertura ela é achada de novo
            foreach (var c in A.Cenas) c.Fonte.Janela = 0;
            A.CamOculta = false;
        }

        /// <param name="avisa">Falso no meio de um arraste: o motor e o disco acompanham, e a tela só se refaz no fim.</param>
        public static void Mudar(Action<Ajustes> como, bool avisa = true)
        {
            como(A);
            Guardar();
            Motor.Mandar();
            if (avisa) Mudou?.Invoke();
        }

        /// <summary>Só a tela se refaz: mudou algo que não interessa ao motor.</summary>
        public static void Avisar() => Mudou?.Invoke();

        /// <summary>Só o disco: o lugar da janela, a aba aberta e o que não interessa ao motor.</summary>
        public static void Guardar()
        {
            _pendente = true;
            if (_espera == null)
            {
                _espera = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
                _espera.Tick += (_, __) => { _espera.Stop(); Gravar(false); };
            }
            _espera.Stop(); _espera.Start();
        }

        /// <summary>Grava já o que falta (a extensão vai parar).</summary>
        public static void Flush() { _espera?.Stop(); _espera = null; Gravar(true); }

        static void Gravar(bool agora)
        {
            if (!_pendente) return;
            _pendente = false;
            var texto = JsonSerializer.Serialize(A, _formato);
            long n = ++_pedido;
            void Escrever()
            {
                lock (_disco)
                {
                    if (n <= _gravado) return;      // uma gravação mais nova já passou na frente
                    try { Disk.WriteAtomic(Arquivo, texto); _gravado = n; }
                    catch (Exception ex) { Falha.Registrar(ex); }
                }
            }
            if (agora) Escrever(); else Task.Run(Escrever);
        }

        /// <summary>Onde as gravações ficam (a mesma conta do motor, em Nomes.Pasta).</summary>
        public static string Pasta => !string.IsNullOrWhiteSpace(A.Pasta) ? A.Pasta : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Utilo Record");
    }
}
