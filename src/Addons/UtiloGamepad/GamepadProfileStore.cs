using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Gamepad
{
    sealed class Preferencias
    {
        public const int VersaoAtual = 1, MaximoDePerfis = 30;
        public int Versao { get; set; } = VersaoAtual;
        public List<Perfil> Perfis { get; set; }
        /// <summary>O último perfil que a pessoa escolheu para cada modelo de controle, quando nenhum é dono dele.</summary>
        public Dictionary<string, string> Ultimos { get; set; } = [];
        /// <summary>O controle desenhado sem nenhum ligado, e o da demonstração.</summary>
        public Familia Desenho { get; set; }
        public bool Remapear { get; set; } = true;
        public bool ComAJanelaFechada { get; set; } = true;
        public bool Solta { get; set; }
        public bool Fixado { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }

        /// <summary>Um arquivo mexido à mão ou de outra versão nunca deixa um valor que a tela não conhece, nem a lista vazia.</summary>
        public void Conferir()
        {
            Versao = VersaoAtual; Ultimos ??= [];
            if (!Enum.IsDefined(Desenho)) Desenho = Familia.Xbox;
            Perfis = (Perfis ?? []).Where(p => p != null).Take(MaximoDePerfis).ToList();
            foreach (var p in Perfis) p.Conferir();
            if (Perfis.Count == 0) Perfis = DeFabrica();
        }

        static List<Perfil> DeFabrica() =>
        [
            new() { Nome = "Xbox", Familia = Familia.Xbox }, new() { Nome = "PS5", Familia = Familia.DualSense }, new() { Nome = "PS4", Familia = Familia.DualShock4 }, new() { Nome = "Switch", Familia = Familia.Switch },
            new() { Nome = "8BitDo", Familia = Familia.Bitdo }, new() { Nome = "Genérico", Familia = Familia.Generico },
        ];
    }

    /// <summary>Os perfis e as opções, em %AppData%\Utilo\Gamepad\config.json. Usado só na linha da interface; o disco fica em outra.</summary>
    static class GamepadProfileStore
    {
        static readonly object _disco = new();
        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() }, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        static DispatcherTimer _espera;
        static bool _pendente;
        static long _pedido, _gravado;

        public static Preferencias Valor { get; private set; } = Novo();
        static Preferencias Novo() { var p = new Preferencias(); p.Conferir(); return p; }
        static string Arquivo => Path.Combine(Disk.AppData("Gamepad"), "config.json");

        public static void Load() { Valor = Disk.Load<Preferencias>(Arquivo, _formato) ?? new(); Valor.Conferir(); }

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

        // ---------------- perfis ----------------

        /// <summary>
        /// O perfil de um controle que acabou de ser ligado: o dono do modelo dele; sem dono, o último que a pessoa escolheu para ele; depois, um da mesma
        /// família; por fim, o genérico.
        /// </summary>
        public static Perfil Para(Preferencias v, Identidade q) =>
            v.Perfis.FirstOrDefault(p => p.Automatico && p.Modelo == q.Modelo)
            ?? (v.Ultimos.TryGetValue(q.Modelo, out var id) ? v.Perfis.FirstOrDefault(p => p.Id == id) : null)
            ?? v.Perfis.FirstOrDefault(p => p.Automatico && p.Modelo == null && p.Familia == q.Familia)
            ?? v.Perfis.FirstOrDefault(p => p.Modelo == null && p.Familia == Familia.Generico)
            ?? v.Perfis[0];

        /// <summary>"Nome", ou "Nome 2", "Nome 3"… se já houver um igual.</summary>
        public static string NomeLivre(Preferencias v, string nome)
        {
            string x = nome;
            for (int n = 2; v.Perfis.Any(p => string.Equals(p.Nome, x, StringComparison.CurrentCultureIgnoreCase)); n++)
            {
                string fim = " " + n;
                x = (nome.Length + fim.Length > Perfil.MaiorNome ? nome[..(Perfil.MaiorNome - fim.Length)] : nome) + fim;
            }
            return x;
        }

        /// <summary>Prende o perfil a um modelo de controle. Um modelo tem um dono só: o de antes volta a servir a qualquer um da família.</summary>
        public static void Prender(Preferencias v, Perfil p, Identidade q)
        {
            if (q != null) foreach (var o in v.Perfis) if (o != p && o.Modelo == q.Modelo) { o.Modelo = null; o.ModeloNome = null; }
            p.Modelo = q?.Modelo; p.ModeloNome = q?.Nome;
            if (q != null) { p.Familia = q.Familia; p.Automatico = true; }
        }
    }
}
