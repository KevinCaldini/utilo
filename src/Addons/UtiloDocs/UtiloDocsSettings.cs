using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Docs
{
    /// <summary>O que fica guardado entre uma abertura e outra.</summary>
    sealed class Preferencias
    {
        public const int VersaoAtual = 1;

        public int Versao { get; set; } = VersaoAtual;
        /// <summary>Idioma do OCR ("pt-BR"); nulo: automático, com o português na frente.</summary>
        public string Idioma { get; set; }
        /// <summary>O filtro com que uma foto chega. PDF sempre chega como é.</summary>
        public Filtro FiltroDasFotos { get; set; } = Filtro.Documento;
        /// <summary>Procurar as bordas do papel assim que a foto abre.</summary>
        public bool AcharBordas { get; set; } = true;
        public bool DetectarTabelas { get; set; } = true;
        /// <summary>A pasta em que a janela de salvar começa; nula: a do documento.</summary>
        public string Pasta { get; set; }
        /// <summary>O formato em destaque no menu Exportar.</summary>
        public FormatoDeSaida Formato { get; set; } = FormatoDeSaida.Pdf;
        public bool TodasAsPaginas { get; set; } = true;
        /// <summary>Várias tabelas numa planilha só, em vez de uma planilha para cada.</summary>
        public bool TabelasJuntas { get; set; }
        /// <summary>A linha que ensina a instalar o OCR em português já foi fechada.</summary>
        public bool AvisoDeIdiomaVisto { get; set; }
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece.</summary>
        public void Conferir()
        {
            Versao = VersaoAtual;
            if (!Enum.IsDefined(FiltroDasFotos)) FiltroDasFotos = Filtro.Documento;
            if (!Enum.IsDefined(Formato)) Formato = FormatoDeSaida.Pdf;
        }
    }

    static class UtiloDocsSettings
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("UtiloDocs"), "config.json");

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
