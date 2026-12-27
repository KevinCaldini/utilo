using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>Um "Padrão" com nome: os ajustes de uma foto, ou a aparência de uma moldura.</summary>
    sealed record Padrao
    {
        public string Nome { get; init; }
        public Ajustes Ajustes { get; init; }
        public string Cor { get; init; }
        public Gradiente Gradiente { get; init; }
        public string Borda { get; init; }
        public double Espessura { get; init; }
        public double Raio { get; init; }
        public Letra Letra { get; init; }

        /// <summary>O que se guarda desta camada. O texto escrito não faz parte: só a aparência dele.</summary>
        public static Padrao De(string nome, Camada c) => c.EhFoto ? new() { Nome = nome, Ajustes = c.Ajustes } : new() { Nome = nome, Cor = c.Cor, Gradiente = c.Gradiente, Borda = c.Borda, Espessura = c.Espessura, Raio = c.Raio, Letra = c.Letra == null ? null : c.Letra with { Texto = "" } };
        public Camada Em(Camada c) => c.EhFoto ? c with { Ajustes = Ajustes ?? Ajustes.Nenhum } : c with { Cor = Cor, Gradiente = Gradiente, Borda = Borda, Espessura = Espessura, Raio = Raio, Letra = Letra == null ? c.Letra : Letra with { Texto = c.Letra?.Texto ?? "Texto" } };
        public bool Serve(TipoDeCamada t) => t switch { TipoDeCamada.Foto => Ajustes != null, TipoDeCamada.Texto => Letra != null, TipoDeCamada.Gradiente => Gradiente is { Paradas.Count: > 1 }, _ => true };
    }

    /// <summary>
    /// Os padrões de cada tipo de moldura, em %AppData%\Utilo\UtiloFotos\presets.json. A leitura cai para a cópia .bak se o arquivo estiver
    /// estragado, e cada gravação entra de uma vez só (.tmp e troca).
    /// </summary>
    static class PresetStore
    {
        sealed class Tudo { public int Versao { get; set; } = 1; public Dictionary<string, List<Padrao>> Padroes { get; set; } = new(); }

        static readonly JsonSerializerOptions _formato = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() } };
        static readonly object _disco = new();
        static Tudo _tudo; static long _pedido, _gravado;
        static string Arquivo => Path.Combine(Disk.AppData("UtiloFotos"), "presets.json");

        static Dictionary<string, List<Padrao>> Ler()
        {
            if (_tudo != null) return _tudo.Padroes; _tudo = new();
            var t = Disk.ReadWithBackup(Arquivo, x => { try { return JsonSerializer.Deserialize<Tudo>(x, _formato)?.Padroes != null; } catch (JsonException) { return false; } });
            if (t != null) foreach (var (k, l) in JsonSerializer.Deserialize<Tudo>(t, _formato).Padroes)
                if (Enum.TryParse<TipoDeCamada>(k, out var tipo) && l != null) _tudo.Padroes[k] = l.Where(p => !string.IsNullOrWhiteSpace(p?.Nome) && p.Serve(tipo)).Select(p => p with { Ajustes = p.Ajustes?.Conferir() }).ToList();
            return _tudo.Padroes;
        }

        public static IReadOnlyList<Padrao> De(TipoDeCamada t) => Ler().GetValueOrDefault(t.ToString()) ?? (IReadOnlyList<Padrao>)Array.Empty<Padrao>();
        public static int Quantos => Ler().Values.Sum(l => l.Count);

        /// <summary>Guarda ou, se já há um com este nome, troca.</summary>
        public static void Guardar(TipoDeCamada t, Padrao p)
        {
            var d = Ler(); if (!d.TryGetValue(t.ToString(), out var l)) d[t.ToString()] = l = new(); int i = l.FindIndex(x => string.Equals(x.Nome, p.Nome, StringComparison.CurrentCultureIgnoreCase));
            if (i < 0) l.Add(p); else l[i] = p; Gravar();
        }
        public static void Renomear(TipoDeCamada t, Padrao p, string nome)
        {
            var l = Ler()[t.ToString()]; if (!l.Contains(p) || string.IsNullOrWhiteSpace(nome)) return;
            l.RemoveAll(x => x != p && string.Equals(x.Nome, nome.Trim(), StringComparison.CurrentCultureIgnoreCase)); l[l.IndexOf(p)] = p with { Nome = nome.Trim() }; Gravar();
        }
        public static void Excluir(TipoDeCamada t, Padrao p) { Ler()[t.ToString()].Remove(p); Gravar(); }
        public static void ExcluirTodos() { Ler().Clear(); Gravar(); }

        static void Gravar()
        {
            var texto = JsonSerializer.Serialize(_tudo, _formato); long n = ++_pedido;
            Task.Run(() => { lock (_disco) { if (n <= _gravado) return; try { Disk.WriteAtomic(Arquivo, texto); _gravado = n; } catch (Exception ex) { Falha.Registrar(ex); } } });
        }
    }
}
