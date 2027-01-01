using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// O som em uso dentro de um plugin, até onde ele conta: a lista de programas do VST3 ou, no Splice INSTRUMENT, o nome que ele escreve no
    /// próprio estado. Muitos plugins não contam nada, e a tela só mostra o nome deles.
    /// </summary>
    sealed record SomDoPlugin
    {
        public string Nome { get; init; }
        /// <summary>O nome do arquivo do som na biblioteca do Splice.</summary>
        public string Arquivo { get; init; }
        public IReadOnlyList<string> Programas { get; init; } = Array.Empty<string>();
        public int Programa { get; init; } = -1;
        /// <summary>Os controles de tocar que ele oferece (vazia: nenhum conhecido).</summary>
        public IReadOnlyList<ControleDoPlugin> Controles { get; init; } = Array.Empty<ControleDoPlugin>();

        public string Mostra => !string.IsNullOrWhiteSpace(Nome) ? Nome : Programa >= 0 && Programa < Programas.Count && Programas[Programa].Length > 0 ? Programas[Programa] : null;
    }

    /// <summary>Um controle de tocar do plugin (dinâmica, reverberação…), como ele o descreve. Os valores vão de 0 a 1.</summary>
    sealed record ControleDoPlugin(uint Id, string Titulo, string Unidade, int Passos, double Padrao)
    {
        /// <summary>O nome em português, quando é um dos conhecidos.</summary>
        public string Nome
        {
            get
            {
                foreach (var (em, por) in Nomes) if (Titulo.StartsWith(em, StringComparison.OrdinalIgnoreCase))
                {
                    string resto = Titulo[em.Length..];
                    return resto.Trim().ToLowerInvariant() is "amount" or "level" or "mix" ? por : por + resto;
                }
                return Titulo;
            }
        }
        static readonly (string, string)[] Nomes =
        {
            ("Dynamics", "Dinâmica"), ("Expression", "Expressão"), ("Reverb", "Reverberação"), ("Release", "Soltura"), ("Tightness", "Precisão"), ("Vibrato", "Vibrato"),
            ("Variation", "Variação"), ("Attack", "Ataque"), ("Decay", "Decaimento"), ("Sustain", "Sustentação"), ("Global Gain", "Ganho"), ("Global Pan", "Panorama"), ("Global Tune", "Afinação"), ("Tone", "Timbre"), ("Brightness", "Brilho"),
        };

        /// <summary>
        /// O valor como a pessoa lê. O plugin que só escreve um número de 0 a 1, igual ao do controle, aparece em porcentagem; o que tem unidade ou
        /// texto próprio fica como ele escreve.
        /// </summary>
        public string Escrever(double v, string texto)
        {
            if (string.IsNullOrEmpty(texto) || double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && Math.Abs(n - v) < 0.011 && Unidade.Length == 0)
                return Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + "%";
            return Unidade.Length == 0 || texto.EndsWith(Unidade, StringComparison.OrdinalIgnoreCase) ? texto : texto + " " + Unidade;
        }
    }

    /// <summary>Um som da biblioteca do Splice INSTRUMENT que está baixado neste PC.</summary>
    sealed record SomInstalado(string Arquivo, string Versao, string Nome, string Biblioteca);

    /// <summary>
    /// A biblioteca do Splice INSTRUMENT, lida só pelos nomes: o arquivo aberto INSTRUMENT.locations diz em que pastas ela está, e o nome de cada
    /// arquivo diz o som. O conteúdo deles é cifrado e nunca é aberto, copiado nem decifrado.
    /// </summary>
    static class PluginSounds
    {
        static string Lugares => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "com.splice.INSTRUMENT", "INSTRUMENT.locations");

        /// <summary>Em ordem alfabética (linha de fundo). Vazia: não há Splice aqui, ou ele mudou de formato.</summary>
        public static List<SomInstalado> Listar(string lugares = null)
        {
            var r = new List<SomInstalado>();
            try
            {
                var f = new FileInfo(lugares ?? Lugares);
                if (!f.Exists || f.Length > 1 << 20) return r;
                using var j = JsonDocument.Parse(File.ReadAllText(f.FullName));
                foreach (var produto in j.RootElement.EnumerateObject())
                {
                    if (produto.Value.ValueKind != JsonValueKind.Object || !produto.Value.TryGetProperty("presets", out var pastas) || pastas.ValueKind != JsonValueKind.Array) continue;
                    foreach (var p in pastas.EnumerateArray()) if (p.ValueKind == JsonValueKind.String) Pasta(p.GetString(), r);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException) { Falha.Registrar(ex); }
            Anotar(r.Count);
            return r.DistinctBy(s => s.Arquivo).OrderBy(s => s.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>
        /// "…\LABS - Opia\Presets\v1.0.4\LABS_Piano_Pad.zpreset": vale a versão mais nova. O som entra se a biblioteca dele tem algum instrumento
        /// baixado, e não só se há um com o mesmo nome: o "Intimate Grand Piano" da Spitfire Audio, por exemplo, usa arquivos terminados em
        /// "_Pedal_Down" e "_Pedal_Up" e sumia inteiro da lista.
        /// </summary>
        static void Pasta(string presets, List<SomInstalado> r)
        {
            var d = new DirectoryInfo(presets);
            if (!d.Exists) { DeFora(presets, "a pasta não existe mais"); return; }
            if (Nova(d) is not { } nova) { DeFora(presets, "não há nenhuma versão dentro"); return; }
            string biblioteca = d.Parent.Name.Replace(" - ", " · ");
            var patches = new DirectoryInfo(Path.Combine(d.Parent.FullName, "Patches")); var mesma = new DirectoryInfo(Path.Combine(patches.FullName, nova.Pasta.Name));
            var instrumentos = mesma.Exists ? mesma : patches.Exists ? Nova(patches)?.Pasta : null;
            if (instrumentos?.EnumerateFiles("*.zmulti").Any() != true) { DeFora(d.Parent.Name, "o instrumento não foi baixado"); return; }
            foreach (var f in nova.Pasta.GetFiles("*.zpreset").Take(500))
            {
                string nome = Path.GetFileNameWithoutExtension(f.Name);
                r.Add(new SomInstalado(nome, nova.V.ToString(), Limpo(nome), biblioteca));
            }
        }

        static (DirectoryInfo Pasta, Version V)? Nova(DirectoryInfo d)
        {
            var l = d.GetDirectories("v*").Select(x => (Pasta: x, V: Version.TryParse(x.Name[1..], out var v) ? v : null)).Where(x => x.V != null).OrderByDescending(x => x.V).ToList();
            return l.Count > 0 ? l[0] : null;
        }

        // ---- o que ficou de fora vai para o registro, com o porquê; a mesma lista não é escrita duas vezes ----
        static readonly List<string> _fora = new(); static string _escrito;
        static void DeFora(string qual, string porque) { lock (_fora) _fora.Add(qual + " (" + porque + ")"); }
        static void Anotar(int quantos)
        {
            lock (_fora)
            {
                string t = quantos + " sons na biblioteca do Splice" + (_fora.Count > 0 ? "; de fora: " + string.Join("; ", _fora) : ""); _fora.Clear();
                if (t == _escrito) return;
                _escrito = t; Shell.Log("splice: " + t);
            }
        }

        /// <summary>"LABS_Soft_Piano" para "Soft Piano" e "LABS_INTIMATE_GRAND_PIANO_Ambient" para "Intimate Grand Piano Ambient".</summary>
        internal static string Limpo(string arquivo)
        {
            var s = Regex.Replace(arquivo, "^(LABS|SPLICE|INSTRUMENT)_", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Replace('_', ' ').Trim();
            s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Length > 3 && p == p.ToUpperInvariant() ? p[0] + p[1..].ToLowerInvariant() : p));
            return s.Length > 0 ? s : arquivo;
        }
    }
}
