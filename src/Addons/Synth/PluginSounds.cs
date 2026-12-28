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
        /// <summary>"Dinâmica 45%  ·  Reverberação 30%". Nulo: o plugin não diz.</summary>
        public string Ajustes { get; init; }

        public string Mostra => !string.IsNullOrWhiteSpace(Nome) ? Nome : Programa >= 0 && Programa < Programas.Count && Programas[Programa].Length > 0 ? Programas[Programa] : null;

        static string Junta(IEnumerable<string> l) { var s = string.Join("  ·  ", l); return s.Length > 0 ? s : null; }

        /// <summary>Números de 0 a 1 (negativo: não disse).</summary>
        public static string DoEstado(string dinamica, string reverb) =>
            Junta(new[] { ("Dinâmica", dinamica), ("Reverberação", reverb) }.Where(x => double.TryParse(x.Item2, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0)
                .Select(x => x.Item1 + " " + Math.Round(double.Parse(x.Item2, CultureInfo.InvariantCulture) * 100) + "%"));

        /// <summary>"ajustes", nome, valor, nome, valor… como o plugin os escreve.</summary>
        public static string DosParametros(string[] c)
        {
            var r = new List<string>();
            for (int i = 1; i + 1 < c.Length; i += 2) if (c[i + 1].Length > 0) r.Add((c[i].ToLowerInvariant() switch { "dynamics" => "Dinâmica", "expression" => "Expressão", "reverb" => "Reverberação", _ => c[i] }) + " " + c[i + 1]);
            return Junta(r);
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
            return r.DistinctBy(s => s.Arquivo).OrderBy(s => s.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>"…\LABS - Opia\Presets\v1.0.4\LABS_Piano_Pad.zpreset": vale a versão mais nova, e só o som que também tem o instrumento baixado.</summary>
        static void Pasta(string presets, List<SomInstalado> r)
        {
            var d = new DirectoryInfo(presets);
            if (!d.Exists) return;
            var nova = d.GetDirectories("v*").Select(x => (Pasta: x, V: Version.TryParse(x.Name[1..], out var v) ? v : null)).Where(x => x.V != null).OrderByDescending(x => x.V).FirstOrDefault();
            if (nova.Pasta == null) return;
            var instrumentos = Path.Combine(d.Parent.FullName, "Patches", nova.Pasta.Name);
            foreach (var f in nova.Pasta.GetFiles("*.zpreset").Take(500))
            {
                string nome = Path.GetFileNameWithoutExtension(f.Name);
                if (File.Exists(Path.Combine(instrumentos, nome + ".zmulti"))) r.Add(new SomInstalado(nome, nova.V.ToString(), Limpo(nome), d.Parent.Name.Replace(" - ", " · ")));
            }
        }

        /// <summary>"LABS_Soft_Piano" para "Soft Piano".</summary>
        static string Limpo(string arquivo) => Regex.Replace(arquivo, "^(LABS|SPLICE|INSTRUMENT)_", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Replace('_', ' ').Trim() is { Length: > 0 } s ? s : arquivo;
    }
}
