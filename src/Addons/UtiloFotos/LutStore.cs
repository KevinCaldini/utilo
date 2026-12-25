using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Utilo.Addons.Fotos
{
    /// <summary>Os arquivos .cube importados, copiados para a pasta do Utilo: o filtro continua valendo se o original sumir.</summary>
    static class LutStore
    {
        static string _pasta; static readonly Dictionary<string, Lut3D> _prontas = new(StringComparer.OrdinalIgnoreCase); static readonly object _vez = new();
        public static void Ligar(string pasta) { _pasta = pasta; Filtros.DeArquivo = Pegar; }
        public static string[] Todas() { try { return Directory.Exists(_pasta) ? Directory.GetFiles(_pasta, "*.cube").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray() : Array.Empty<string>(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); return Array.Empty<string>(); } }

        public static string Importar(string arquivo)
        {
            Lut3D l; try { if (new FileInfo(arquivo).Length > 80L << 20) throw new FormatException("tamanho"); using var t = new StreamReader(arquivo); l = Lut3D.Ler(t); } catch (FormatException ex) { throw new ErroDeFoto("Este arquivo .cube está incompleto ou não é uma tabela de cores.", ex); }
            Directory.CreateDirectory(_pasta); var nome = Path.GetFileNameWithoutExtension(PhotoExportService.Livre(_pasta, PhotoExportService.NomeLimpo(Path.GetFileNameWithoutExtension(arquivo), "LUT"), ".cube")); File.Copy(arquivo, Path.Combine(_pasta, nome + ".cube")); lock (_vez) _prontas[nome] = l; return nome;
        }
        public static void Apagar(string nome) { lock (_vez) _prontas.Remove(nome); File.Delete(Path.Combine(_pasta, nome + ".cube")); }

        static Lut3D Pegar(string nome)
        {
            lock (_vez)
            {
                if (_prontas.TryGetValue(nome, out var l)) return l; if (_pasta == null || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null; var a = Path.Combine(_pasta, nome + ".cube");
                try { if (File.Exists(a)) { using var t = new StreamReader(a); l = Lut3D.Ler(t); } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { Falha.Registrar(ex); }
                return _prontas[nome] = l;
            }
        }
    }
}
