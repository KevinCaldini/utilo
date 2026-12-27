using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Utilo.Addons.Docs
{
    /// <summary>Uma tabela já com o texto das células.</summary>
    sealed class Grade
    {
        public string Nome;
        public string[,] Celulas;
        public int[,] Ocupa;

        public static Grade De(Tabela t, IReadOnlyList<LinhaLida> linhas, double proporcao)
        {
            var palavras = linhas.SelectMany(l => l.Palavras).Where(p => t.Caixa.Tem(p.Caixa.Cx, p.Caixa.Cy)).ToList();
            var g = new Grade { Celulas = new string[t.Linhas, t.Colunas], Ocupa = t.Ocupa };
            for (int l = 0; l < t.Linhas; l++)
                for (int c = 0; c < t.Colunas; c++)
                    g.Celulas[l, c] = t.Ocupa[l, c] == 0 ? "" :
                        string.Join("\n", TextLayout.EmLinhas(palavras.Where(p => { var r = t.Celula(l, c); return p.Caixa.Cx >= r.X && p.Caixa.Cx < r.Direita && p.Caixa.Cy >= r.Y && p.Caixa.Cy < r.Embaixo; }), proporcao).Select(x => string.Join(" ", x.Select(p => p.Texto))));
            return g;
        }
    }

    /// <summary>Um valor de célula entendido do jeito brasileiro: 1.250,00 é mil duzentos e cinquenta.</summary>
    static class Numero
    {
        public enum Tipo { Texto, Inteiro, Milhar, Decimal, Reais, Porcento, Data }
        static readonly Regex Valor = new(@"^(?<neg>[-–(])?\s*(?<moeda>R\$)?\s*(?<neg2>-)?\s*(?<n>\d{1,3}(?:\.\d{3})+|\d+)(?:,(?<d>\d{1,6}))?\s*(?<p>%)?\)?$", RegexOptions.Compiled);
        static readonly Regex Dia = new(@"^\d{1,2}/\d{1,2}/(\d{4}|\d{2})$", RegexOptions.Compiled);
        static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

        public static (Tipo, double) Ler(string t)
        {
            t = t.Trim();
            if (Dia.IsMatch(t) && DateTime.TryParseExact(t, new[] { "d/M/yyyy", "d/M/yy" }, Br, DateTimeStyles.None, out var d) && d.Year >= 1900) return (Tipo.Data, d.ToOADate());
            // o OCR às vezes separa o ponto ou a vírgula do número: "1 .250, 00"
            t = Regex.Replace(t, @"(?<=\d)\s*([.,])\s*(?=\d)", "$1");
            var m = Valor.Match(t);
            if (!m.Success) return (Tipo.Texto, 0);
            var n = m.Groups["n"].Value; bool dec = m.Groups["d"].Success, reais = m.Groups["moeda"].Success, por = m.Groups["p"].Success;
            var limpo = n.Replace(".", "");
            // código, CEP, telefone, documento: zero na frente ou comprido demais não é uma quantidade
            if (!dec && !reais && !por && ((limpo.Length > 1 && limpo[0] == '0') || limpo.Length > 9)) return (Tipo.Texto, 0);
            double v = double.Parse(limpo + (dec ? "." + m.Groups["d"].Value : ""), CultureInfo.InvariantCulture);
            if (m.Groups["neg"].Success || m.Groups["neg2"].Success) v = -v;
            return por ? (Tipo.Porcento, v / 100) : reais ? (Tipo.Reais, v) : dec ? (Tipo.Decimal, v) : n.Contains('.') ? (Tipo.Milhar, v) : (Tipo.Inteiro, v);
        }
    }

    /// <summary>Tabelas em Excel (.xlsx) e CSV.</summary>
    static class SheetWriter
    {
        /// <summary>CSV do Excel em português: ponto e vírgula entre as colunas, vírgula nos decimais e UTF-8 com marca, que é o que mantém os acentos.</summary>
        public static void Csv(string arquivo, IReadOnlyList<Grade> grades)
        {
            var s = new StringBuilder();
            foreach (var g in grades)
            {
                if (s.Length > 0) s.Append("\r\n");
                for (int l = 0; l < g.Celulas.GetLength(0); l++)
                {
                    for (int c = 0; c < g.Celulas.GetLength(1); c++)
                    {
                        var t = g.Celulas[l, c].Replace("\n", " ");
                        // texto que o Excel leria como fórmula sai protegido; número negativo continua número
                        if (t.Length > 0 && "=+@".IndexOf(t[0]) >= 0 || t.StartsWith('-') && Numero.Ler(t).Item1 == Numero.Tipo.Texto) t = "'" + t;
                        if (t.IndexOfAny(new[] { ';', '"' }) >= 0) t = '"' + t.Replace("\"", "\"\"") + '"';
                        if (c > 0) s.Append(';');
                        s.Append(t);
                    }
                    s.Append("\r\n");
                }
            }
            File.WriteAllText(arquivo, s.ToString(), new UTF8Encoding(true));
        }

        /// <param name="juntas">Todas numa planilha só, uma embaixo da outra; senão, uma planilha para cada tabela.</param>
        public static void Xlsx(string arquivo, IReadOnlyList<Grade> grades, bool juntas)
        {
            using var doc = SpreadsheetDocument.Create(arquivo, SpreadsheetDocumentType.Workbook);
            var livro = doc.AddWorkbookPart(); livro.Workbook = new Workbook();
            var estilos = livro.AddNewPart<WorkbookStylesPart>(); estilos.Stylesheet = Estilos();
            var abas = livro.Workbook.AppendChild(new Sheets());
            uint n = 0;
            foreach (var grupo in juntas ? new[] { grades } : grades.Select(g => (IReadOnlyList<Grade>)new[] { g }))
            {
                n++;
                var parte = livro.AddNewPart<WorksheetPart>();
                var dados = new SheetData(); var juncoes = new List<string>(); var larguras = new List<double>();
                uint linha = 0;
                foreach (var g in grupo)
                {
                    if (linha > 0) linha++;
                    for (int l = 0; l < g.Celulas.GetLength(0); l++)
                    {
                        var r = new Row { RowIndex = ++linha };
                        for (int c = 0; c < g.Celulas.GetLength(1); c++)
                        {
                            while (larguras.Count <= c) larguras.Add(9);
                            var t = Limpo(g.Celulas[l, c]);
                            if (g.Ocupa[l, c] == 1) larguras[c] = Math.Min(60, Math.Max(larguras[c], t.Split('\n').Max(x => x.Length) * 1.1 + 2));
                            r.Append(Celula(Nome(c, linha), t, l == 0));
                            if (g.Ocupa[l, c] > 1) juncoes.Add(Nome(c, linha) + ":" + Nome(c + g.Ocupa[l, c] - 1, linha));
                        }
                        dados.Append(r);
                    }
                }
                var colunas = new Columns(larguras.Select((w, i) => new Column { Min = (uint)i + 1, Max = (uint)i + 1, Width = w, CustomWidth = true }));
                parte.Worksheet = new Worksheet(colunas, dados);
                if (juncoes.Count > 0) parte.Worksheet.Append(new MergeCells(juncoes.Select(j => new MergeCell { Reference = j })));
                abas.Append(new Sheet { Id = livro.GetIdOfPart(parte), SheetId = n, Name = juntas ? "Tabelas" : grupo[0].Nome ?? "Tabela " + n });
            }
            livro.Workbook.Save();
        }

        /// <summary>O XML do Office não aceita caracteres de controle.</summary>
        public static string Limpo(string t) => new((t ?? "").Where(c => c >= ' ' || c is '\n' or '\t').ToArray());

        static string Nome(int coluna, uint linha) { var s = ""; for (int c = coluna + 1; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s; return s + linha; }

        static Cell Celula(string onde, string t, bool cabeca)
        {
            var (tipo, v) = Numero.Ler(t);
            if (cabeca || tipo == Numero.Tipo.Texto)
                return new Cell { CellReference = onde, StyleIndex = cabeca ? 1u : 0u, DataType = CellValues.InlineString, InlineString = new InlineString(new Text(t) { Space = SpaceProcessingModeValues.Preserve }) };
            return new Cell { CellReference = onde, StyleIndex = (uint)tipo + 1, CellValue = new CellValue(v.ToString("R", CultureInfo.InvariantCulture)) };
        }

        static Stylesheet Estilos()
        {
            var borda = new Border(new LeftBorder(Cinza()) { Style = BorderStyleValues.Thin }, new RightBorder(Cinza()) { Style = BorderStyleValues.Thin }, new TopBorder(Cinza()) { Style = BorderStyleValues.Thin }, new BottomBorder(Cinza()) { Style = BorderStyleValues.Thin }, new DiagonalBorder());
            static Color Cinza() => new() { Rgb = "FFBFBFBF" };
            CellFormat F(uint fonte, uint numero, bool quebra) => new() { FontId = fonte, FillId = 0, BorderId = 1, NumberFormatId = numero, ApplyFont = true, ApplyBorder = true, ApplyNumberFormat = numero != 0, ApplyAlignment = true, Alignment = new Alignment { Vertical = VerticalAlignmentValues.Center, WrapText = quebra } };
            return new Stylesheet(
                new NumberingFormats(new NumberingFormat { NumberFormatId = 164, FormatCode = "\"R$\" #,##0.00;-\"R$\" #,##0.00" }) { Count = 1 },
                new Fonts(new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" }), new Font(new Bold(), new FontSize { Val = 11 }, new FontName { Val = "Calibri" })) { Count = 2 },
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
                new Borders(new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder()), borda) { Count = 2 },
                new CellStyleFormats(new CellFormat { NumberFormatId = 0, FontId = 0, FillId = 0, BorderId = 0 }) { Count = 1 },
                // texto, cabeçalho, inteiro, milhar, decimal, reais, porcento, data: a ordem é a de Numero.Tipo mais um
                new CellFormats(F(0, 0, true), F(1, 0, true), F(0, 1, false), F(0, 3, false), F(0, 4, false), F(0, 164, false), F(0, 10, false), F(0, 14, false)) { Count = 8 },
                new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }) { Count = 1 });
        }
    }
}
