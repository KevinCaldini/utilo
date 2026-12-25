using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Fotos
{
    enum OndeAIA { Automatico, Placa, Processador }

    /// <summary>O que fica guardado entre uma abertura e outra.</summary>
    sealed class Preferencias
    {
        public const int VersaoAtual = 1;

        public int Versao { get; set; } = VersaoAtual;
        public bool Avancado { get; set; }
        public bool MoldurasEmLista { get; set; }
        // ---- exportar ----
        /// <summary>Nula: a pasta da foto principal.</summary>
        public string Pasta { get; set; }
        public Formato Formato { get; set; } = Formato.Png;
        public int Jpg { get; set; } = 95;
        public int Webp { get; set; } = 90;
        public bool WebpSemPerda { get; set; } = true;
        public string FundoDoJpg { get; set; } = "#FFFFFF";
        public bool Exif { get; set; } = true;
        public bool Gps { get; set; }
        /// <summary>O último jeito de exportar: verdadeiro, molduras separadas.</summary>
        public bool Separadas { get; set; }
        public bool SubPasta { get; set; } = true;
        public bool SoVisiveis { get; set; } = true;
        public bool ManterTela { get; set; } = true;
        // ---- o resto ----
        public int MaxDesfazer { get; set; } = 50;
        public OndeAIA IA { get; set; }
        /// <summary>O recorte do fundo pelo modelo leve; nulo: a escolha é do aparelho (<see cref="Aparelho"/>).</summary>
        public bool? FundoLeve { get; set; }
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        /// <summary>A parte da coluna da direita que fica com as Opções.</summary>
        public double Divisao { get; set; } = 0.46;
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece.</summary>
        public void Conferir()
        {
            Versao = VersaoAtual; if (!Enum.IsDefined(Formato)) Formato = Formato.Png; if (!Enum.IsDefined(IA)) IA = OndeAIA.Automatico;
            Jpg = Math.Clamp(Jpg, 1, 100); Webp = Math.Clamp(Webp, 1, 100); if (Sound.CorDoBotao.Ler(FundoDoJpg) == null) FundoDoJpg = "#FFFFFF";
            Divisao = double.IsFinite(Divisao) ? Math.Clamp(Divisao, 0.05, 0.95) : 0.46; MaxDesfazer = Math.Clamp(MaxDesfazer, 10, 500);
        }
    }

    static class UtiloFotosSettings
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("UtiloFotos"), "config.json");
        /// <summary>O que é grande e pode ser refeito fica fora do perfil que viaja: cópias das fotos abertas e módulos de IA.</summary>
        public static string Local => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Fotos");
        static string Sessoes => Path.Combine(Local, "Sessoes");
        public static string NovaSessao() => Path.Combine(Sessoes, Environment.ProcessId + "-" + Ids.Novo());

        public static void Load()
        {
            var t = Disk.ReadWithBackup(Arquivo, x => { try { return JsonSerializer.Deserialize<Preferencias>(x, _formato) != null; } catch (JsonException) { return false; } });
            Valor = t == null ? new() : JsonSerializer.Deserialize<Preferencias>(t, _formato); Valor.Conferir();
        }

        public static void LimparSessoes()
        {
            try
            {
                if (!Directory.Exists(Sessoes)) return; var eu = Environment.ProcessId + "-";
                foreach (var d in Directory.GetDirectories(Sessoes)) if (!Path.GetFileName(d).StartsWith(eu, StringComparison.Ordinal)) try { Directory.Delete(d, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        }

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
            _pendente = false; var texto = JsonSerializer.Serialize(Valor, _formato); long n = ++_pedido;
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
