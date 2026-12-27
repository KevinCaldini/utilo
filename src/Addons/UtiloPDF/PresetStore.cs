using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Utilo.Addons.Pdf
{
    /// <summary>Um "Padrão" com nome: a aparência de uma ferramenta e, nos campos, o que se repete de um formulário para outro.</summary>
    sealed record Padrao
    {
        public string Nome { get; init; }
        public Estilo Estilo { get; init; }
        public Campo Campo { get; init; }
        public string Texto { get; init; }
    }

    /// <summary>
    /// Os padrões de cada ferramenta, em %AppData%\Utilo\UtiloPDF\presets.json. A leitura cai para a cópia .bak se o arquivo estiver estragado, e
    /// cada gravação entra de uma vez só (.tmp e troca).
    /// </summary>
    static class PresetStore
    {
        sealed class Tudo { public int Versao { get; set; } = 1; public Dictionary<string, List<Padrao>> Padroes { get; set; } = new(); }

        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() } };
        static readonly object _disco = new();
        static Tudo _tudo;
        static string Arquivo => Path.Combine(Disk.AppData("UtiloPDF"), "presets.json");

        static Tudo Ler()
        {
            if (_tudo != null) return _tudo;
            Tudo lido = null;
            var t = Disk.ReadWithBackup(Arquivo, x => { try { return JsonSerializer.Deserialize<Tudo>(x, _formato)?.Padroes != null; } catch (JsonException) { return false; } });
            if (t != null) lido = JsonSerializer.Deserialize<Tudo>(t, _formato);
            _tudo = new Tudo();
            foreach (var (k, l) in lido?.Padroes ?? new())
                if (Enum.TryParse<Tipo>(k, out _) && l != null)
                    _tudo.Padroes[k] = l.Where(p => !string.IsNullOrWhiteSpace(p?.Nome) && p.Estilo != null).Select(p => p with { Estilo = p.Estilo.Conferir() }).ToList();
            return _tudo;
        }

        public static IReadOnlyList<Padrao> De(Tipo t) => Ler().Padroes.GetValueOrDefault(t.ToString()) ?? (IReadOnlyList<Padrao>)Array.Empty<Padrao>();
        public static int Quantos => Ler().Padroes.Values.Sum(l => l.Count);

        /// <summary>Guarda ou, se já há um com este nome, troca.</summary>
        public static void Guardar(Tipo t, Padrao p)
        {
            var d = Ler().Padroes; if (!d.TryGetValue(t.ToString(), out var l)) d[t.ToString()] = l = new();
            int i = l.FindIndex(x => string.Equals(x.Nome, p.Nome, StringComparison.CurrentCultureIgnoreCase));
            if (i < 0) l.Add(p); else l[i] = p;
            Gravar();
        }
        public static void Renomear(Tipo t, Padrao p, string nome)
        {
            var l = Ler().Padroes[t.ToString()]; int i = l.IndexOf(p); if (i < 0 || string.IsNullOrWhiteSpace(nome)) return;
            l.RemoveAll(x => x != p && string.Equals(x.Nome, nome.Trim(), StringComparison.CurrentCultureIgnoreCase));
            l[l.IndexOf(p)] = p with { Nome = nome.Trim() }; Gravar();
        }
        public static void Excluir(Tipo t, Padrao p) { Ler().Padroes[t.ToString()].Remove(p); Gravar(); }
        public static void ExcluirTodos() { Ler().Padroes.Clear(); Gravar(); }

        static long _pedido, _gravado;
        static void Gravar()
        {
            var texto = JsonSerializer.Serialize(_tudo, _formato); long n = ++_pedido;
            Task.Run(() => { lock (_disco) { if (n <= _gravado) return; try { Disk.WriteAtomic(Arquivo, texto); _gravado = n; } catch (Exception ex) { Falha.Registrar(ex); } } });
        }
    }
}
