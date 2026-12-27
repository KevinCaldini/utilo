using System;
using System.Collections.Generic;

namespace Utilo.Addons.Fotos
{
    /// <summary>Quanto uma máscara cobre cada ponto da foto, de 0 a 1.</summary>
    sealed class MaskField
    {
        public Mascara M { get; }
        readonly Mapa _pincel; readonly double _w, _h; readonly float _pena;
        public MaskField(Mascara m, double w, double h) { M = m; _w = w; _h = h; _pena = (float)Math.Clamp(m.Pena, 0, 100) / 100; if (m.Tipo == TipoDeMascara.Pincel) _pincel = BrushRaster.De(m.Tracos, w, h, m.Pena); }

        /// <summary>Em frações da foto.</summary>
        public float Em(double u, double v)
        {
            float r;
            switch (M.Tipo)
            {
                case TipoDeMascara.Pincel: r = M.Tracos.Count == 0 ? 0 : _pincel.Em(u, v); break;
                case TipoDeMascara.Linear:
                {
                    // em pixels, para a linha de meio caminho ficar em pé em relação à seta também numa foto deitada
                    double dx = (M.B.X - M.A.X) * _w, dy = (M.B.Y - M.A.Y) * _h, l = dx * dx + dy * dy, t = l < 1e-9 ? 0 : ((u - M.A.X) * _w * dx + (v - M.A.Y) * _h * dy) / l;
                    r = 1 - Rampa((float)t); break;
                }
                default:
                {
                    double x = (u - M.A.X) / Math.Max(1e-6, Math.Abs(M.B.X)), y = (v - M.A.Y) / Math.Max(1e-6, Math.Abs(M.B.Y)); float d = (float)Math.Sqrt(x * x + y * y), de = 1 - Math.Max(0.01f, _pena); r = 1 - Tom.Suave(de, 1, d); break;
                }
            }
            return M.Inverter ? 1 - r : r;
        }
        float Rampa(float t) { float m = Math.Max(0.01f, _pena) / 2; return Tom.Suave(0.5f - m, 0.5f + m, t); }

        public static MaskField[] De(Serie<Mascara> ms, double w, double h) { var l = new List<MaskField>(); foreach (var m in ms) l.Add(new(m, w, h)); return l.ToArray(); }
    }
}
