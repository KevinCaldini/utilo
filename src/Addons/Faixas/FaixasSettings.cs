using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Faixas
{
    /// <summary>O que fica guardado entre uma abertura e outra.</summary>
    sealed class Preferencias
    {
        public const int VersaoAtual = 1;
        /// <summary>Quanto as setas e os botões de avançar e voltar andam, em ms. As quatro opções de Configurações.</summary>
        public static readonly int[] Passos = { 1, 10, 100, 1000 };

        public int Versao { get; set; } = VersaoAtual;
        public int PassoMs { get; set; } = 100;
        /// <summary>Onde a IA roda: "auto" (placa de vídeo, com o processador de reserva), "gpu" ou "cpu".</summary>
        public string Motor { get; set; } = "auto";
        /// <summary>"mp3" ou "wav".</summary>
        public string Formato { get; set; } = "mp3";
        public int Modo { get; set; } = 2;
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece.</summary>
        public void Conferir()
        {
            Versao = VersaoAtual;
            if (!Passos.Contains(PassoMs)) PassoMs = 100;
            if (Motor is not ("cpu" or "gpu")) Motor = "auto";
            if (Formato != "wav") Formato = "mp3";
            if (!Modos.Todos.Contains(Modo)) Modo = 2;
        }

        public static string NomeDoPasso(int ms) => ms == 1000 ? "1 s (1000 ms)" : ms + " ms";
    }

    static class FaixasSettings
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("Faixas"), "config.json");

        public static void Load() { Valor = Disk.Load<Preferencias>(Arquivo) ?? new Preferencias(); Valor.Conferir(); }

        /// <summary>Mudou: grava daqui a pouco, uma vez só para uma série de mudanças.</summary>
        public static void Touch()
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
            var texto = JsonSerializer.Serialize(Valor, _formato);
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
    }
}
