using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SkiaSharp;

namespace Utilo.Addons.Fotos
{
    /// <summary>Quebra e desenha um texto. A tela, a miniatura e o arquivo passam todos por aqui.</summary>
    static class TextLayout
    {
        /// <summary>A folga entre o texto e a beirada da pílula, em relação ao corpo da letra.</summary>
        public const double Folga = 0.35;
        static readonly object _vez = new(); static readonly Dictionary<(string, int, bool), SKTypeface> _tipos = new(); static readonly Dictionary<int, SKTypeface> _outras = new();

        static SKTypeface Tipo(Letra l)
        {
            lock (_vez)
            {
                var k = (l.Fonte ?? "Segoe UI", l.Peso, l.Italico); if (_tipos.TryGetValue(k, out var t)) return t; if (_tipos.Count > 60) _tipos.Clear();
                return _tipos[k] = SKTypeface.FromFamilyName(k.Item1, l.Peso, (int)SKFontStyleWidth.Normal, l.Italico ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright) ?? SKTypeface.Default;
            }
        }
        static bool Tem(SKTypeface t, int letra) { using var f = new SKFont(t); return f.ContainsGlyph(letra); }
        /// <summary>A fonte do sistema que tem este desenho, para um emoji no meio do texto não virar um quadrado.</summary>
        static SKTypeface Quem(SKTypeface t, int letra)
        {
            if (letra <= 0x2FF || Tem(t, letra)) return t;
            lock (_vez) { if (!_outras.TryGetValue(letra, out var o)) { if (_outras.Count > 500) _outras.Clear(); o = _outras[letra] = SKFontManager.Default.MatchCharacter(letra); } return o ?? t; }
        }

        static IEnumerable<(string Texto, SKTypeface Tipo)> Pedacos(string s, SKTypeface t)
        {
            var junto = new System.Text.StringBuilder(); SKTypeface vez = t; var e = StringInfo.GetTextElementEnumerator(s);
            while (e.MoveNext()) { var g = e.GetTextElement(); int c = char.ConvertToUtf32(g, 0) is var u && u > 0 ? u : 32; var q = Quem(t, c); if (q != vez && junto.Length > 0) { yield return (junto.ToString(), vez); junto.Clear(); } vez = q; junto.Append(g); }
            if (junto.Length > 0) yield return (junto.ToString(), vez);
        }
        static SKFont Fonte(SKTypeface t, double corpo) => new(t, (float)corpo) { Subpixel = true, Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.None, LinearMetrics = true };
        static double Largura(string s, SKTypeface t, double corpo) { double w = 0; foreach (var (x, q) in Pedacos(s, t)) { using var f = Fonte(q, corpo); w += f.MeasureText(x); } return w; }

        // um par de substituição solto (colado pela metade) derrubaria a conta
        static string Limpo(string s) { var b = new System.Text.StringBuilder(); s = (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' '); for (int i = 0; i < s.Length; i++) { if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { b.Append(s[i]).Append(s[++i]); } else if (!char.IsSurrogate(s[i]) && (s[i] == '\n' || !char.IsControl(s[i]))) b.Append(s[i]); } return b.ToString(); }

        public static List<string> Linhas(Letra l, double largura)
        {
            var t = Tipo(l); double cabe = Math.Max(l.Corpo * 0.5, largura - 2 * Folga * l.Corpo) + 0.5; var r = new List<string>();
            foreach (var paragrafo in Limpo(l.Texto).Split('\n'))
            {
                string linha = "";
                foreach (var palavra in Palavras(paragrafo))
                {
                    if (Largura((linha + palavra).TrimEnd(), t, l.Corpo) <= cabe) { linha += palavra; continue; }
                    if (linha.Trim().Length > 0) { r.Add(linha.TrimEnd()); linha = ""; }
                    // uma palavra maior que a caixa quebra onde der
                    var e = StringInfo.GetTextElementEnumerator(palavra); while (e.MoveNext()) { var g = e.GetTextElement(); if (linha.Length > 0 && Largura(linha + g.TrimEnd(), t, l.Corpo) > cabe) { r.Add(linha); linha = ""; } linha += g; }
                }
                r.Add(linha.TrimEnd());
            }
            return r;
        }
        static IEnumerable<string> Palavras(string s) { int de = 0; for (int i = 1; i <= s.Length; i++) if (i == s.Length || s[i - 1] == ' ' && s[i] != ' ') { yield return s[de..i]; de = i; } }

        static double Entrelinha(Letra l) { using var f = Fonte(Tipo(l), l.Corpo); var m = f.Metrics; return (m.Descent - m.Ascent) * 1.02; }
        /// <summary>A altura que a caixa precisa ter nesta largura.</summary>
        public static double Altura(Letra l, double largura) => Math.Ceiling(Linhas(l, largura).Count * Entrelinha(l) + 2 * Folga * 0.6 * l.Corpo);
        /// <summary>A largura do texto sem nenhuma quebra.</summary>
        public static double LarguraSolta(Letra l) { var t = Tipo(l); return Math.Ceiling(Limpo(l.Texto).Split('\n').Max(p => Largura(p, t, l.Corpo)) + 2 * Folga * l.Corpo + 2); }

        /// <summary>Na caixa de (0, 0) a (w, h), com o texto no meio da altura.</summary>
        public static void Desenhar(SKCanvas tela, Letra l, double w, double h)
        {
            if (l.Fundo != null) { using var p = new SKPaint { IsAntialias = true, Color = Cor(l.Fundo) }; float r = (float)Math.Min(l.Raio, Math.Min(w, h) / 2); tela.DrawRoundRect(0, 0, (float)w, (float)h, r, r, p); }
            var linhas = Linhas(l, w); double passo = Entrelinha(l), y = h / 2 - linhas.Count * passo / 2, folga = Folga * l.Corpo; var t = Tipo(l); using var tinta = new SKPaint { IsAntialias = true, Color = Cor(l.Cor) };
            using var fonte = Fonte(t, l.Corpo); double subida = -fonte.Metrics.Ascent * 1.01;
            foreach (var linha in linhas)
            {
                double larg = Largura(linha, t, l.Corpo), x = l.Alinhar switch { Alinhar.Esquerda => folga, Alinhar.Direita => w - folga - larg, _ => (w - larg) / 2 };
                foreach (var (texto, tipo) in Pedacos(linha, t)) { using var f = Fonte(tipo, l.Corpo); tela.DrawText(texto, (float)x, (float)(y + subida), SKTextAlign.Left, f, tinta); x += f.MeasureText(texto); }
                y += passo;
            }
        }
        static SKColor Cor(string hex) => SKColor.TryParse(hex, out var c) ? c : SKColors.Black;
    }
}
