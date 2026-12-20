using System;
using System.Collections.Generic;
using System.Windows;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>Um recorte da tela (ilha, furo da câmera, entalhe, dobra), já no lugar certo da tela do aparelho.</summary>
    public readonly struct Corte
    {
        /// <summary>pill, circle, notchTop, notchLeft ou line.</summary>
        public readonly string Forma;
        public readonly Rect R;
        public readonly double Raio;
        public Corte(string forma, Rect r, double raio) { Forma = forma; R = r; Raio = raio; }
    }

    /// <summary>
    /// Medidas de um aparelho numa escala visual. Tudo em DIPs; a resolução CSS da página (CssW x CssH) nunca muda com a escala.
    /// A escala fica isolada aqui: um modo de calibração física (1 cm na tela = 1 cm real) pode entrar depois só trocando S.
    /// </summary>
    public sealed class Layout
    {
        public const double Min = 0.25, Max = 2.0;
        /// <summary>Espaço transparente em volta do aparelho: alças dos cantos, leitura da escala em cima, 3 botões embaixo.</summary>
        public const double PadX = 30, PadTop = 42, PadBottom = 62, Gap = 10;

        public Aparelho A { get; private set; }
        public Tela T { get; private set; }
        public double S { get; private set; }
        public bool Paisagem { get; private set; }
        public int CssW { get; private set; }
        public int CssH { get; private set; }
        public double Dpr => T.Dpr;
        /// <summary>Tamanho da tela na escala (DIPs).</summary>
        public double Sw { get; private set; }
        public double Sh { get; private set; }
        /// <summary>Tela dentro do aparelho (coordenadas do aparelho).</summary>
        public Rect Screen { get; private set; }
        /// <summary>Contorno do aparelho todo (com a base do notebook).</summary>
        public double Dw { get; private set; }
        public double Dh { get; private set; }
        public double ScreenR { get; private set; }
        public double OuterR { get; private set; }
        /// <summary>Só no notebook: a tampa (onde fica a tela) e a base.</summary>
        public Rect Lid { get; private set; }
        public Rect BaseR { get; private set; }
        public readonly List<Corte> Cortes = new();

        public double WinW => Dw + 2 * PadX;
        public double WinH => PadTop + Dh + PadBottom;
        /// <summary>A tela dentro da janela do aparelho.</summary>
        public Rect ScreenInWin => new(PadX + Screen.X, PadTop + Screen.Y, Sw, Sh);

        public string Leitura => $"{CssW}x{CssH}px | {Math.Round(S * 100)}%";

        public static Layout Of(Salvo m, double s) => Of(m.Ficha, m.Paisagem, m.Desdobrado, s);

        public static Layout Of(Aparelho a, bool paisagem, bool desdobrado, double s)
        {
            var t = a.Estado(desdobrado);
            bool rot = paisagem && a.Girar;
            var L = new Layout { A = a, T = t, S = s, Paisagem = rot };
            L.CssW = rot ? t.H : t.W;
            L.CssH = rot ? t.W : t.H;
            L.Sw = L.CssW * s;
            L.Sh = L.CssH * s;
            double b = Math.Max(3, a.Moldura * s);
            if (a.Notebook)
            {
                double bs = b, bt = b * 1.15, bb = b * 1.6;
                double lidW = L.Sw + 2 * bs, lidH = L.Sh + bt + bb;
                double baseH = Math.Max(5, 15 * s), baseW = lidW * 1.1;
                L.Dw = baseW; L.Dh = lidH + baseH;
                double lx = (baseW - lidW) / 2;
                L.Lid = new Rect(lx, 0, lidW, lidH);
                L.BaseR = new Rect(0, lidH, baseW, baseH);
                L.Screen = new Rect(lx + bs, bt, L.Sw, L.Sh);
                L.ScreenR = a.Raio * s;
                L.OuterR = L.ScreenR + bs;
            }
            else
            {
                L.Dw = L.Sw + 2 * b; L.Dh = L.Sh + 2 * b;
                L.Screen = new Rect(b, b, L.Sw, L.Sh);
                L.ScreenR = a.Raio * s;
                L.OuterR = L.ScreenR + b * 0.92;
            }
            L.MakeCortes(desdobrado && a.Dobravel);
            return L;
        }

        // recortes desenhados em retrato (px CSS) e girados para a paisagem quando preciso
        void MakeCortes(bool aberto)
        {
            double W = T.W, s = S;
            void Add(string forma, double x, double y, double w, double h, double r)
            {
                if (Paisagem)
                {
                    // a parte de cima do retrato vai para a esquerda
                    var rr = new Rect(y * s, (W - x - w) * s, h * s, w * s);
                    Cortes.Add(new Corte(forma == "notchTop" ? "notchLeft" : forma, rr, r * s));
                }
                else Cortes.Add(new Corte(forma, new Rect(x * s, y * s, w * s, h * s), r * s));
            }
            switch (T.Recorte)
            {
                case "dynamicIsland": Add("pill", (W - 125) / 2, 11, 125, 37, 18.5); break;
                case "punchHole":
                    double cx = aberto ? W * 0.75 : W / 2;
                    Add("circle", cx - 6, 12, 12, 12, 6); break;
                case "notch": Add("notchTop", (W - 160) / 2, 0, 160, 30, 15); break;
                case "webcamNotch": Add("notchTop", (W - 190) / 2, 0, 190, 32, 9); break;
            }
            if (aberto)
            {
                // vinco da dobra: uma linha fininha no meio da tela aberta
                if (Paisagem) Cortes.Add(new Corte("line", new Rect(0, Sh / 2 - 0.5, Sw, 1), 0));
                else Cortes.Add(new Corte("line", new Rect(Sw / 2 - 0.5, 0, 1, Sh), 0));
            }
        }

        /// <summary>A maior escala em que o aparelho inteiro (com alças e botões) cabe na área (DIPs), com folga.</summary>
        public static double Fit(Aparelho a, bool paisagem, bool desdobrado, Size area, double folga)
        {
            var one = Of(a, paisagem, desdobrado, 1);
            double sw = (area.Width * folga - 2 * PadX) / one.Dw;
            double sh = (area.Height * folga - PadTop - PadBottom) / one.Dh;
            return Math.Clamp(Math.Min(sw, sh), Min, Max);
        }

        /// <summary>Escala automática: 100% se couber com folga; senão a maior que cabe em 90% da área útil.</summary>
        public static double Auto(Aparelho a, bool paisagem, bool desdobrado, Size area) =>
            Math.Min(1.0, Fit(a, paisagem, desdobrado, area, 0.9));
    }
}
