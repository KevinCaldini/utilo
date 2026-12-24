using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>A cor e o desenho de cada faixa. Cada cor tem o par escuro o bastante para o tema claro.</summary>
    static class Paleta
    {
        public static Color De(Instrumento i) => i switch
        {
            Instrumento.Voz => Cores.Claro ? Color.FromRgb(0x00, 0x67, 0xC0) : Color.FromRgb(0x4C, 0xC2, 0xFF),
            Instrumento.Bateria => Cores.Claro ? Color.FromRgb(0xC4, 0x5A, 0x00) : Color.FromRgb(0xFF, 0x9F, 0x45),
            Instrumento.Baixo => Cores.Claro ? Color.FromRgb(0x1B, 0x7F, 0x43) : Color.FromRgb(0x5F, 0xD3, 0x8D),
            Instrumento.Guitarra => Cores.Claro ? Color.FromRgb(0xC2, 0x31, 0x4B) : Color.FromRgb(0xFF, 0x7A, 0x8A),
            Instrumento.Piano => Cores.Claro ? Color.FromRgb(0x8A, 0x6D, 0x00) : Color.FromRgb(0xF2, 0xD2, 0x4B),
            _ => Cores.Claro ? Color.FromRgb(0x7A, 0x3F, 0xC7) : Color.FromRgb(0xB4, 0x8C, 0xFF),
        };

        /// <summary>O ponteiro: branco no escuro e quase preto no claro, onde o branco sumiria.</summary>
        public static Color Ponteiro => Cores.Claro ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        public static Color Fraca(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        /// <summary>Desenhos de traço, na caixa de 16 x 16: a fonte do Windows não tem bateria nem contrabaixo.</summary>
        public static Geometry Desenho(Instrumento i) => Geometry.Parse(i switch
        {
            Instrumento.Voz => "M8,1.5 A2.3,2.3 0 0 1 10.3,3.8 L10.3,7.7 A2.3,2.3 0 0 1 5.7,7.7 L5.7,3.8 A2.3,2.3 0 0 1 8,1.5 Z M3.4,7.4 A4.6,4.6 0 0 0 12.6,7.4 M8,12 L8,14.5 M5.6,14.5 L10.4,14.5",
            Instrumento.Bateria => "M2,7.2 A6,2.2 0 0 1 14,7.2 A6,2.2 0 0 1 2,7.2 Z M2,7.2 L2,12.2 A6,2.2 0 0 0 14,12.2 L14,7.2 M8.6,5.2 L13.6,1.4 M6.6,5.2 L2.4,1.4",
            Instrumento.Baixo => "M9.2,6.8 L14.2,1.8 M12.7,1.2 L14.8,3.3 M9.2,6.8 C8,5.4 5.8,5.6 5.4,7.4 C5.2,8.4 4.4,8.6 3.4,8.8 C1.4,9.2 0.9,11.6 2.6,13.4 C4.4,15.1 6.8,14.6 7.2,12.6 C7.4,11.6 7.6,10.8 8.6,10.6 C10.4,10.2 10.6,8 9.2,6.8 Z M5.4,10.6 L6.6,9.4",
            Instrumento.Guitarra => "M8,1.2 L8,5.4 M6.5,1.2 L9.5,1.2 M8,5.4 C10,5.4 11,6.5 10.7,8 C10.5,9 12.4,9.6 12.4,11.5 C12.4,13.5 10.6,14.7 8,14.7 C5.4,14.7 3.6,13.5 3.6,11.5 C3.6,9.6 5.5,9 5.3,8 C5,6.5 6,5.4 8,5.4 Z M9.4,10.8 A1.4,1.4 0 1 1 6.6,10.8 A1.4,1.4 0 1 1 9.4,10.8 Z",
            Instrumento.Piano => "M2.7,2.8 L13.3,2.8 A1.2,1.2 0 0 1 14.5,4 L14.5,12 A1.2,1.2 0 0 1 13.3,13.2 L2.7,13.2 A1.2,1.2 0 0 1 1.5,12 L1.5,4 A1.2,1.2 0 0 1 2.7,2.8 Z M5.8,8.4 L5.8,13.2 M10.2,8.4 L10.2,13.2 M4.8,2.8 L4.8,8.4 L6.8,8.4 L6.8,2.8 M9.2,2.8 L9.2,8.4 L11.2,8.4 L11.2,2.8",
            _ => "M5.6,12.4 L5.6,3 L13.4,1.6 L13.4,11 M5.6,12.4 A1.9,1.6 0 1 1 1.8,12.4 A1.9,1.6 0 1 1 5.6,12.4 Z M13.4,11 A1.9,1.6 0 1 1 9.6,11 A1.9,1.6 0 1 1 13.4,11 Z",
        });
    }
}
