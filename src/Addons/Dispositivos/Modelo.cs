using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>Estado de tela de um aparelho (fechado ou, nos dobráveis, aberto).</summary>
    public sealed class Tela
    {
        [JsonPropertyName("w")] public int W { get; set; }
        [JsonPropertyName("h")] public int H { get; set; }
        [JsonPropertyName("dpr")] public double Dpr { get; set; } = 1;
        [JsonPropertyName("recorte")] public string Recorte { get; set; } = "none";
    }

    /// <summary>Ficha técnica de um aparelho (vem do aparelhos.json embutido). Separada dos cartões salvos.</summary>
    public sealed class Aparelho
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("nome")] public string Nome { get; set; }
        /// <summary>celular, tablet, notebook ou dobravel.</summary>
        [JsonPropertyName("tipo")] public string Tipo { get; set; } = "celular";
        [JsonPropertyName("w")] public int W { get; set; }
        [JsonPropertyName("h")] public int H { get; set; }
        [JsonPropertyName("dpr")] public double Dpr { get; set; } = 1;
        [JsonPropertyName("mobile")] public bool Mobile { get; set; }
        [JsonPropertyName("toque")] public bool Toque { get; set; }
        [JsonPropertyName("ua")] public string Ua { get; set; }
        /// <summary>Raio dos cantos da tela, em px CSS.</summary>
        [JsonPropertyName("raio")] public double Raio { get; set; }
        /// <summary>Espessura da borda em volta da tela, em px CSS.</summary>
        [JsonPropertyName("moldura")] public double Moldura { get; set; } = 12;
        /// <summary>none, notch, dynamicIsland, punchHole ou webcamNotch.</summary>
        [JsonPropertyName("recorte")] public string Recorte { get; set; } = "none";
        [JsonPropertyName("girar")] public bool Girar { get; set; }
        /// <summary>Só nos dobráveis: a tela aberta.</summary>
        [JsonPropertyName("aberto")] public Tela Aberto { get; set; }

        public bool Dobravel => Aberto != null;
        public bool Notebook => Tipo == "notebook";

        /// <summary>Tela no estado pedido (dobrável aberto ou fechado), ainda em retrato.</summary>
        public Tela Estado(bool aberto) => aberto && Aberto != null ? Aberto : new Tela { W = W, H = H, Dpr = Dpr, Recorte = Recorte };
    }

    public static class Catalogo
    {
        public static readonly List<Aparelho> Todos = Carregar();
        public static readonly (string tipo, string nome)[] Grupos =
            { ("celular", "Celulares"), ("tablet", "Tablets"), ("notebook", "Notebooks"), ("dobravel", "Dobráveis") };

        public static Aparelho Get(string id) => Todos.FirstOrDefault(a => a.Id == id) ?? Todos[0];

        static List<Aparelho> Carregar()
        {
            try
            {
                using var s = typeof(Catalogo).Assembly.GetManifestResourceStream("aparelhos.json");
                using var doc = JsonDocument.Parse(s);
                var list = JsonSerializer.Deserialize<List<Aparelho>>(doc.RootElement.GetProperty("aparelhos").GetRawText());
                list.RemoveAll(a => a == null || string.IsNullOrEmpty(a.Id) || a.W < 100 || a.H < 100);
                if (list.Count > 0) return list;
            }
            catch (Exception ex) { Shell.Log("catálogo: " + ex.Message); }
            return new List<Aparelho> { new() { Id = "iphone16pro", Nome = "iPhone 16 Pro", W = 393, H = 852, Dpr = 3, Mobile = true, Toque = true, Raio = 55, Moldura = 13, Recorte = "dynamicIsland", Girar = true } };
        }
    }

    /// <summary>Cartão salvo: um aparelho com página, escala e opções próprias.</summary>
    public sealed class Salvo
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
        public string Titulo { get; set; } = "";
        public string Aparelho { get; set; } = "iphone16pro";
        public string Url { get; set; } = "";
        public string Notas { get; set; } = "";
        /// <summary>Escala automática (cabe na tela) ou a escolhida em <see cref="Escala"/>.</summary>
        public bool EscalaAuto { get; set; } = true;
        /// <summary>Escala visual (1 = 100%). Nunca muda a resolução CSS da página.</summary>
        public double Escala { get; set; } = 1;
        public bool Fixo { get; set; }
        public bool PorCima { get; set; } = true;
        public bool Paisagem { get; set; }
        /// <summary>Só nos dobráveis: tela aberta (desdobrado).</summary>
        public bool Desdobrado { get; set; }
        /// <summary>Centro do aparelho na tela (pixels); NaN = ainda não foi posto.</summary>
        public double X { get; set; } = double.NaN;
        public double Y { get; set; } = double.NaN;
        /// <summary>Estava na tela quando o Utilo fechou: volta sozinho.</summary>
        public bool AbrirAoIniciar { get; set; }

        [JsonIgnore] public Aparelho Ficha => Catalogo.Get(Aparelho);

        public Salvo Copia() => (Salvo)MemberwiseClone();
    }

    /// <summary>Padrões para novos aparelhos (só valem com <see cref="Ligado"/>).</summary>
    public sealed class Padroes
    {
        public bool Ligado { get; set; }
        public string Aparelho { get; set; } = "iphone16pro";
        public string Url { get; set; } = "";
        public bool PegarAba { get; set; }
        public bool EscalaAuto { get; set; } = true;
        public double Escala { get; set; } = 1;
        public bool Fixo { get; set; }
        public bool PorCima { get; set; } = true;
        public bool Paisagem { get; set; }
        public bool Desdobrado { get; set; }
    }

    /// <summary>Gravado em %APPDATA%\Utilo\Dispositivos\dispositivos.json.</summary>
    public sealed class Config
    {
        public const int VersaoAtual = 1;
        public int Versao { get; set; } = VersaoAtual;
        /// <summary>auto, claro ou escuro.</summary>
        public string Tema { get; set; } = "auto";
        public bool SyncUrl { get; set; }
        public bool SyncRolagem { get; set; }
        public List<Salvo> Salvos { get; set; } = new();
        public Padroes Padroes { get; set; } = new();

        public void Clamp()
        {
            if (Tema is not ("claro" or "escuro")) Tema = "auto";
            Salvos ??= new();
            Salvos.RemoveAll(s => s == null);
            Padroes ??= new();
            foreach (var s in Salvos)
            {
                s.Id ??= Guid.NewGuid().ToString("N")[..10];
                s.Titulo ??= ""; s.Url ??= ""; s.Notas ??= "";
                if (Catalogo.Todos.All(a => a.Id != s.Aparelho)) s.Aparelho = Catalogo.Todos[0].Id;
                if (double.IsNaN(s.Escala) || s.Escala <= 0) { s.Escala = 1; s.EscalaAuto = true; }
                s.Escala = Math.Clamp(s.Escala, Layout.Min, Layout.Max);
            }
            Padroes.Url ??= "";
            if (Catalogo.Todos.All(a => a.Id != Padroes.Aparelho)) Padroes.Aparelho = Catalogo.Todos[0].Id;
            Padroes.Escala = Math.Clamp(double.IsNaN(Padroes.Escala) ? 1 : Padroes.Escala, Layout.Min, Layout.Max);
        }
    }

    public static class Settings
    {
        static string Dir => Disk.AppData("Dispositivos");
        static string FilePath => Path.Combine(Dir, "dispositivos.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();

        public static void Load()
        {
            bool novo = !File.Exists(FilePath);
            try
            {
                if (!novo) Current = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Json) ?? new();
            }
            catch (Exception ex)
            {
                // arquivo estragado: guarda uma cópia e começa do zero, sem derrubar o Utilo
                Shell.Log("ler opções: " + ex.Message);
                try { File.Copy(FilePath, FilePath + ".estragado", true); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                Current = new();
                novo = true;
            }
            if (Current.Versao > Config.VersaoAtual) Shell.Log("opções de uma versão mais nova; lendo o que der");
            Current.Versao = Config.VersaoAtual;
            Current.Clamp();
            if (novo && Current.Salvos.Count == 0)
            {
                foreach (var id in new[] { "iphone16pro", "ipadpro11", "macbookair13", "galaxyzfold" })
                    Current.Salvos.Add(new Salvo { Aparelho = id, Titulo = Catalogo.Get(id).Nome, Url = "https://www.google.com" });
                Touch();
            }
        }

        public static void Touch()
        {
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                _save.Tick += (_, __) => { _save.Stop(); SaveNow(); };
            }
            _save.Stop();
            _save.Start();
        }

        public static void Flush()
        {
            if (_save == null || !_save.IsEnabled) return;
            _save.Stop();
            SaveNow();
        }

        static void SaveNow()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(Current, Json)); }
            catch (Exception ex) { Shell.Log("gravar opções: " + ex.Message); }
        }

        /// <summary>Novo cartão: com os padrões do usuário (se ligados) ou os de fábrica.</summary>
        /// <param name="aba">O endereço da aba aberta no navegador, quando os padrões pedem ela.</param>
        public static Salvo Novo(string aba)
        {
            var p = Current.Padroes;
            var s = p.Ligado
                ? new Salvo { Aparelho = p.Aparelho, Url = p.Url, EscalaAuto = p.EscalaAuto, Escala = p.Escala, Fixo = p.Fixo, PorCima = p.PorCima, Paisagem = p.Paisagem, Desdobrado = p.Desdobrado }
                : new Salvo { Aparelho = "iphone16pro", Url = "https://www.google.com" };
            if (aba != null) s.Url = aba;
            var nome = s.Ficha.Nome;
            var t = nome; int n = 2;
            while (Current.Salvos.Any(x => string.Equals(x.Titulo, t, StringComparison.OrdinalIgnoreCase))) t = $"{nome} {n++}";
            s.Titulo = t;
            Current.Salvos.Add(s);
            Touch();
            return s;
        }
    }
}
