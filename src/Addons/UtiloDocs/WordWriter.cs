using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using Pic = DocumentFormat.OpenXml.Drawing.Pictures;

namespace Utilo.Addons.Docs
{
    /// <summary>Uma página pronta para virar Word.</summary>
    sealed record PaginaDeTexto(IReadOnlyList<LinhaLida> Linhas, IReadOnlyList<Tabela> Tabelas, double Proporcao, IReadOnlyList<Selo> Selos);

    /// <summary>
    /// Word editável (.docx): as linhas do OCR juntas em parágrafos, títulos em negrito pelo tamanho da letra e tabelas de verdade. O alvo é
    /// um texto bom de editar, não uma cópia da página.
    /// </summary>
    static class WordWriter
    {
        const double LarguraUtil = 9638;       // A4 com margens de 2 cm, em vigésimos de ponto

        public static void Gravar(string arquivo, IReadOnlyList<PaginaDeTexto> paginas)
        {
            using var doc = WordprocessingDocument.Create(arquivo, WordprocessingDocumentType.Document);
            var parte = doc.AddMainDocumentPart();
            Estilos(parte.AddNewPart<StyleDefinitionsPart>());
            var corpo = new Body();
            uint figura = 1;
            for (int i = 0; i < paginas.Count; i++)
            {
                if (i > 0) corpo.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));
                foreach (var b in Blocos(paginas[i])) corpo.Append(b);
                foreach (var s in paginas[i].Selos) corpo.Append(Figura(parte, s, figura++));
            }
            corpo.Append(new SectionProperties(new PageSize { Width = 11906, Height = 16838 }, new PageMargin { Top = 1134, Right = 1134, Bottom = 1134, Left = 1134, Header = 708, Footer = 708, Gutter = 0 }));
            parte.Document = new Document(corpo);
            parte.Document.Save();
        }

        static IEnumerable<OpenXmlElement> Blocos(PaginaDeTexto p)
        {
            var feitas = new HashSet<Tabela>();
            var corridas = p.Linhas.Where(l => l.Palavras.Count > 0 && !p.Tabelas.Any(t => t.Caixa.Tem(l.Caixa.Cx, l.Caixa.Cy))).ToList();
            if (corridas.Count == 0) corridas = p.Linhas.Where(l => l.Palavras.Count > 0).ToList();
            double corpo = corridas.Count == 0 ? 0.012 : corridas.Select(l => TextLayout.Corpo(l).Corpo).OrderBy(v => v).ElementAt(corridas.Count / 2);
            var bloco = new List<LinhaLida>();
            foreach (var l in p.Linhas.Where(l => l.Palavras.Count > 0))
            {
                var t = p.Tabelas.FirstOrDefault(t => t.Caixa.Tem(l.Caixa.Cx, l.Caixa.Cy));
                if (t != null)
                {
                    if (bloco.Count > 0) { yield return Paragrafo(bloco, corpo, corridas, p.Proporcao); bloco.Clear(); }
                    if (feitas.Add(t)) { yield return EmTabela(Grade.De(t, p.Linhas, p.Proporcao), t); yield return new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "60" })); }
                    continue;
                }
                if (bloco.Count > 0 && !Continua(bloco, l, corridas, p.Proporcao)) { yield return Paragrafo(bloco, corpo, corridas, p.Proporcao); bloco.Clear(); }
                bloco.Add(l);
            }
            if (bloco.Count > 0) yield return Paragrafo(bloco, corpo, corridas, p.Proporcao);
            foreach (var t in p.Tabelas.Where(t => !feitas.Contains(t))) { yield return EmTabela(Grade.De(t, p.Linhas, p.Proporcao), t); yield return new Paragraph(); }
        }

        /// <summary>A linha segue o mesmo parágrafo: mesma letra, logo abaixo, e a anterior foi até a margem direita.</summary>
        static bool Continua(List<LinhaLida> bloco, LinhaLida l, List<LinhaLida> todas, double proporcao)
        {
            if (l.Quebra) return false;
            var a = bloco[^1]; Ret ca = a.Caixa, cb = l.Caixa;
            double ta = TextLayout.Corpo(a).Corpo, tb = TextLayout.Corpo(l).Corpo;
            if (Math.Abs(ta - tb) > 0.22 * Math.Max(ta, tb) || cb.Y < ca.Y || cb.Cy - ca.Cy > 1.95 * ta) return false;
            // a coluna em que as duas estão: até onde vão as linhas que começam perto
            double direita = todas.Where(x => Math.Abs(x.Caixa.X - ca.X) < 0.08 && x.Caixa.X < ca.Direita && x.Caixa.Direita > ca.X).Select(x => x.Caixa.Direita).DefaultIfEmpty(ca.Direita).Max();
            double letra = ta * proporcao * 0.5;
            // cabia mais uma palavra na linha de cima: ela acabou ali. Frase que continua em minúscula não acabou, a margem é que é irregular
            char fim = a.Palavras[^1].Texto[^1], comeco = l.Palavras[0].Texto[0];
            bool segue = char.IsLower(comeco) && ".:;!?".IndexOf(fim) < 0;
            if (!segue && direita - ca.Direita > (l.Palavras[0].Texto.Length + 2) * letra) return false;
            // recuo de parágrafo novo, ou item de lista
            if (cb.X - ca.X > 2.2 * letra && bloco.Count > 1) return false;
            return !System.Text.RegularExpressions.Regex.IsMatch(l.Texto, @"^([•\-–*]|\d{1,3}[.)]|[a-z]\))\s");
        }

        static Paragraph Paragrafo(List<LinhaLida> bloco, double corpo, List<LinhaLida> todas, double proporcao)
        {
            var texto = "";
            foreach (var l in bloco)
            {
                var t = SheetWriter.Limpo(TextLayout.Texto(l, proporcao));
                // palavra partida no fim da linha volta a ser uma só
                if (texto.Length > 1 && texto[^1] == '-' && char.IsLetter(texto[^2]) && t.Length > 0 && char.IsLower(t[0])) texto = texto[..^1] + t;
                else texto += (texto == "" ? "" : " ") + t;
            }
            double tam = bloco.Average(l => TextLayout.Corpo(l).Corpo) / corpo;
            bool caixaAlta = texto.Any(char.IsLetter) && texto.Count(char.IsLetter) >= 4 && !texto.Any(char.IsLower);
            string estilo = tam >= 1.55 ? "Heading1" : tam >= 1.25 ? "Heading2" : null;
            var p = new ParagraphProperties();
            if (estilo != null) p.Append(new ParagraphStyleId { Val = estilo });
            double x0 = todas.Min(l => l.Caixa.X), x1 = todas.Max(l => l.Caixa.Direita), largo = x1 - x0;
            bool centro = largo > 0.3 && bloco.All(l => Math.Abs(l.Caixa.Cx - (x0 + x1) / 2) < 0.025 && l.Caixa.W < largo * 0.86);
            bool direita = !centro && largo > 0.3 && bloco.All(l => l.Caixa.X > x0 + largo * 0.5 && x1 - l.Caixa.Direita < 0.02);
            if (centro || direita) p.Append(new Justification { Val = centro ? JustificationValues.Center : JustificationValues.Right });
            var r = new Run();
            if (estilo == null && caixaAlta && bloco.Count <= 2) r.Append(new RunProperties(new Bold()));
            var partes = texto.Split('\t');
            for (int i = 0; i < partes.Length; i++) { if (i > 0) r.Append(new TabChar()); r.Append(new Text(partes[i]) { Space = SpaceProcessingModeValues.Preserve }); }
            return new Paragraph(p, r);
        }

        static Table EmTabela(Grade g, Tabela t)
        {
            var cols = Enumerable.Range(0, t.Colunas).Select(c => (int)((t.X[c + 1] - t.X[c]) / (t.X[^1] - t.X[0]) * LarguraUtil)).ToArray();
            BorderType Risco<T>() where T : BorderType, new() => new T { Val = BorderValues.Single, Size = 4, Color = "8C8C8C" };
            var tab = new Table(
                new TableProperties(new TableWidth { Type = TableWidthUnitValues.Dxa, Width = ((int)LarguraUtil).ToString() },
                    new TableBorders(Risco<TopBorder>(), Risco<LeftBorder>(), Risco<BottomBorder>(), Risco<RightBorder>(), Risco<InsideHorizontalBorder>(), Risco<InsideVerticalBorder>()),
                    new TableLayout { Type = TableLayoutValues.Fixed }),
                new TableGrid(cols.Select(w => new GridColumn { Width = w.ToString() })));
            for (int l = 0; l < t.Linhas; l++)
            {
                var linha = new TableRow();
                for (int c = 0; c < t.Colunas; c++)
                {
                    int n = t.Ocupa[l, c]; if (n == 0) continue;
                    var prop = new TableCellProperties(new TableCellWidth { Type = TableWidthUnitValues.Dxa, Width = cols.Skip(c).Take(n).Sum().ToString() });
                    if (n > 1) prop.Append(new GridSpan { Val = n });
                    prop.Append(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });
                    var celula = new TableCell(prop);
                    var textos = SheetWriter.Limpo(g.Celulas[l, c]).Split('\n');
                    bool numero = l > 0 && textos.Length == 1 && Numero.Ler(textos[0]).Item1 != Numero.Tipo.Texto;
                    foreach (var x in textos)
                    {
                        var pp = new ParagraphProperties(new SpacingBetweenLines { Before = "30", After = "30" });
                        if (numero) pp.Append(new Justification { Val = JustificationValues.Right });
                        var r = new Run(); if (l == 0) r.Append(new RunProperties(new Bold()));
                        r.Append(new Text(x) { Space = SpaceProcessingModeValues.Preserve });
                        celula.Append(new Paragraph(pp, r));
                    }
                    linha.Append(celula);
                }
                tab.Append(linha);
            }
            return tab;
        }

        static Paragraph Figura(MainDocumentPart parte, Selo s, uint n)
        {
            var img = parte.AddImagePart(ImagePartType.Png);
            using (var m = new MemoryStream(s.Png)) img.FeedData(m);
            long w = (long)(Math.Clamp(s.L, 0.05, 1) * 21 / 2.54 * 914400), h = (long)(w / s.Aspecto);
            var nome = (s.Texto == null ? "Assinatura " : "Data ") + n;
            var desenho = new Drawing(new DW.Inline(
                new DW.Extent { Cx = w, Cy = h }, new DW.DocProperties { Id = n, Name = nome, Description = s.Texto ?? "Assinatura visual" },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(new A.GraphicData(new Pic.Picture(
                    new Pic.NonVisualPictureProperties(new Pic.NonVisualDrawingProperties { Id = n, Name = nome }, new Pic.NonVisualPictureDrawingProperties()),
                    new Pic.BlipFill(new A.Blip { Embed = parte.GetIdOfPart(img) }, new A.Stretch(new A.FillRectangle())),
                    new Pic.ShapeProperties(new A.Transform2D(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = w, Cy = h }), new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" })) { DistanceFromTop = 0, DistanceFromBottom = 0, DistanceFromLeft = 0, DistanceFromRight = 0 });
            var onde = s.Cx < 0.36 ? JustificationValues.Left : s.Cx > 0.64 ? JustificationValues.Right : JustificationValues.Center;
            return new Paragraph(new ParagraphProperties(new Justification { Val = onde }), new Run(desenho));
        }

        static void Estilos(StyleDefinitionsPart parte)
        {
            static Style Titulo(string id, string nome, int nivel, string tam) => new(
                new StyleName { Val = nome }, new BasedOn { Val = "Normal" }, new NextParagraphStyle { Val = "Normal" }, new PrimaryStyle(),
                new StyleParagraphProperties(new KeepNext(), new SpacingBetweenLines { Before = "200", After = "100" }, new OutlineLevel { Val = nivel }),
                new StyleRunProperties(new Bold(), new FontSize { Val = tam })) { Type = StyleValues.Paragraph, StyleId = id };
            parte.Styles = new Styles(
                new DocDefaults(new RunPropertiesDefault(new RunPropertiesBaseStyle(new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", ComplexScript = "Calibri" }, new FontSize { Val = "22" }, new Languages { Val = "pt-BR" })),
                    new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(new SpacingBetweenLines { After = "120", Line = "264", LineRule = LineSpacingRuleValues.Auto }))),
                new Style(new StyleName { Val = "Normal" }, new PrimaryStyle()) { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true },
                Titulo("Heading1", "heading 1", 0, "32"), Titulo("Heading2", "heading 2", 1, "26"));
            parte.Styles.Save();
        }
    }
}
