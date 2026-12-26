using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>Quanto de cada cor passa para a tela (1 = tudo).</summary>
    readonly record struct Filtro(double R, double G, double B)
    {
        public static readonly Filtro Nenhum = new(1, 1, 1);
        public Filtro Vezes(double k) => new(R * k, G * k, B * k);
        public double Menor => Math.Min(R, Math.Min(G, B));
        public bool Neutro => R > .999 && G > .999 && B > .999;
    }

    /// <summary>
    /// Brilho e temperatura pelo Windows, para a tela que não aceita DDC/CI: a rampa de cor da placa e, no que ela não alcança (o Windows recusa
    /// escurecer mais que a metade, e em HDR ou numa tela USB ela nem existe), um véu transparente que não aparece em capturas nem pega o mouse.
    /// Nada disso muda o monitor: desligou a extensão, a tela volta ao que era.
    /// </summary>
    static class PorSoftware
    {
        // a menor proporção que o Windows aceita na rampa sem mexer no registro
        const double Minimo = 0.505;

        static readonly Dictionary<string, ushort[]> _originais = new();
        static readonly HashSet<string> _mexidas = new();
        static readonly Dictionary<string, Veu> _veus = new();

        /// <summary>O brilho de 0 a 100 vira de metade a todo o sinal, que é de um quinto à luz toda: em 0 a tela ainda se lê, como no botão do monitor.</summary>
        public static double DoBrilho(int v) => Minimo + (1 - Minimo) * Math.Clamp(v, 0, 100) / 100.0;

        /// <summary>Alguma tela está com a cor mudada por aqui.</summary>
        public static bool Mexida { get { lock (_originais) return _mexidas.Count > 0; } }

        /// <summary>A parte da rampa. Fora da linha da interface. Devolve o que sobrou para o véu.</summary>
        public static Filtro Rampa(string device, Filtro f, bool suja)
        {
            lock (_originais)
            {
                if (f.Neutro && !_mexidas.Contains(device) && !suja) return Filtro.Nenhum;
                var dc = Native.CreateDC(null, device, null, IntPtr.Zero);
                if (dc == IntPtr.Zero) return f;
                try
                {
                    if (!_originais.TryGetValue(device, out var original))
                    {
                        original = new ushort[768];
                        // a calibração de cor da pessoa mora nesta rampa: a nossa multiplica a dela. Se o Utilo caiu com a rampa trocada, a de agora é a nossa
                        if (suja || !Native.GetDeviceGammaRamp(dc, original) || original[255] == 0)
                            for (int i = 0; i < 256; i++) original[i] = original[i + 256] = original[i + 512] = (ushort)(i * 257);
                        _originais[device] = original;
                    }
                    double resto = f.Menor < Minimo ? f.Menor / Minimo : 1;
                    var r = f.Vezes(1 / resto);
                    var rampa = new ushort[768];
                    for (int i = 0; i < 256; i++)
                    {
                        rampa[i] = (ushort)(original[i] * Math.Min(1, r.R));
                        rampa[i + 256] = (ushort)(original[i + 256] * Math.Min(1, r.G));
                        rampa[i + 512] = (ushort)(original[i + 512] * Math.Min(1, r.B));
                    }
                    if (!Native.SetDeviceGammaRamp(dc, rampa)) return f;
                    if (f.Neutro) _mexidas.Remove(device); else _mexidas.Add(device);
                    return new Filtro(resto, resto, resto);
                }
                finally { Native.DeleteDC(dc); }
            }
        }

        /// <summary>O que a rampa não faz. Na linha da interface.</summary>
        public static void PorVeu(string id, Native.RECT area, Filtro resto)
        {
            _veus.TryGetValue(id, out var v);
            if (resto.Neutro || resto.Menor > .995) { if (v != null) { _veus.Remove(id); v.Dispose(); } return; }
            if (v == null) _veus[id] = v = new Veu();
            // branco por baixo de uma cor C com opacidade a vira (1-a)+a*C: a conta para o branco sair exatamente no filtro pedido
            double a = 1 - resto.Menor;
            int Cor(double m) => (int)Math.Round(255 * Math.Clamp((m - resto.Menor) / a, 0, 1));
            v.Por(area, Color.FromArgb(Cor(resto.R), Cor(resto.G), Cor(resto.B)), a);
        }

        /// <summary>As telas mudaram: a rampa guardada pode ser a de outra.</summary>
        public static void Esquecer()
        {
            lock (_originais) { Devolver(); _originais.Clear(); }
            Limpar();
        }

        /// <summary>Tudo de volta ao que era.</summary>
        public static void Soltar() { lock (_originais) Devolver(); Limpar(); }

        static void Devolver()
        {
            foreach (var device in _mexidas.ToList())
            {
                var dc = Native.CreateDC(null, device, null, IntPtr.Zero);
                if (dc == IntPtr.Zero) continue;    // a tela saiu
                try { Native.SetDeviceGammaRamp(dc, _originais[device]); }
                finally { Native.DeleteDC(dc); }
            }
            _mexidas.Clear();
        }

        static void Limpar() { foreach (var v in _veus.Values) v.Dispose(); _veus.Clear(); }

        /// <summary>A janela do véu: cobre a tela inteira, sem foco, sem botão na barra e invisível para o mouse e para as capturas.</summary>
        sealed class Veu : Form
        {
            public Veu() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; Text = "Utilo Brilho"; }
            protected override bool ShowWithoutActivation => true;
            protected override CreateParams CreateParams
            {
                get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80000 | 0x20 | 0x80 | 0x8; return p; } // NOACTIVATE, LAYERED, TRANSPARENT, TOOLWINDOW, TOPMOST
            }

            public void Por(Native.RECT a, Color cor, double opacidade)
            {
                BackColor = cor; Opacity = opacidade;
                if (!Visible) { Show(); Native.SetWindowDisplayAffinity(Handle, 0x11 /*WDA_EXCLUDEFROMCAPTURE*/); }
                Native.SetWindowPos(Handle, new IntPtr(-1), a.L, a.T, a.R - a.L, a.B - a.T, 0x10 /*NOACTIVATE*/);
            }
        }
    }
}
