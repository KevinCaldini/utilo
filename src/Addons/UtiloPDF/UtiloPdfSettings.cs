using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Pdf
{
    enum Unidade { Pontos, Pixels }

    /// <summary>O que fica guardado entre uma abertura e outra.</summary>
    sealed class Preferencias
    {
        public const int VersaoAtual = 1;

        public int Versao { get; set; } = VersaoAtual;
        /// <summary>A pasta em que a janela de salvar começa; nula: a do documento.</summary>
        public string Pasta { get; set; }
        /// <summary>A compressão com que um documento novo começa.</summary>
        public Nivel Compressao { get; set; } = Nivel.Nenhum;
        /// <summary>Só o que a tela mostra: por dentro tudo é em pontos.</summary>
        public Unidade Unidade { get; set; } = Unidade.Pontos;
        /// <summary>O raio com que o Ret. arredondado nasce, em pontos.</summary>
        public double Raio { get; set; } = 12;
        /// <summary>Falso: os rascunhos existem só enquanto o documento está aberto.</summary>
        public bool RascunhosNoDisco { get; set; }
        public bool PaginasEmLista { get; set; }
        public int MaxDesfazer { get; set; } = 50;
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        /// <summary>A parte da coluna da direita que fica com as Opções.</summary>
        public double Divisao { get; set; } = 0.5;
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece.</summary>
        public void Conferir()
        {
            Versao = VersaoAtual;
            if (!Enum.IsDefined(Compressao)) Compressao = Nivel.Nenhum;
            if (!Enum.IsDefined(Unidade)) Unidade = Unidade.Pontos;
            Raio = double.IsFinite(Raio) ? Math.Clamp(Raio, 0, 100) : 12;
            Divisao = double.IsFinite(Divisao) ? Math.Clamp(Divisao, 0.05, 0.95) : 0.5;
            MaxDesfazer = Math.Clamp(MaxDesfazer, 10, 500);
        }
    }

    static class UtiloPdfSettings
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("UtiloPDF"), "config.json");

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
            var texto = JsonSerializer.Serialize(Valor, _formato); long n = ++_pedido;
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

    /// <summary>As medidas como a pessoa escolheu ver: pontos ou pixels (96 por polegada).</summary>
    static class Medida
    {
        static bool Px => UtiloPdfSettings.Valor.Unidade == Unidade.Pixels;
        public static string Escrever(double pt) => Math.Round(Px ? pt * 96 / 72 : pt, 1).ToString("0.#", Portugues) + (Px ? " px" : " pt");
        public static string Numero(double pt) => Math.Round(Px ? pt * 96 / 72 : pt, 1).ToString("0.#", Portugues);
        public static double? Ler(string t) => double.TryParse((t ?? "").Trim().Replace('.', ','), System.Globalization.NumberStyles.Float, Portugues, out var v) && double.IsFinite(v) ? Px ? v * 72 / 96 : v : null;
        public static readonly System.Globalization.CultureInfo Portugues = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
    }
}
