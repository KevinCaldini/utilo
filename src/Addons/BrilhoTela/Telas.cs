using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Utilo.Addons.BrilhoTela
{
    enum Tipo { Monitor, TV, Mini, Laptop, Celular }

    /// <summary>Uma tela ligada agora, como o Windows a descreve. Nada aqui fala com o monitor.</summary>
    sealed class DadosDaTela
    {
        /// <summary>Identidade que não muda entre uma ligação e outra: modelo e série ou, sem série (ou repetida), o lugar em que está ligada.</summary>
        public string Id;
        public string Nome, Device;
        public IntPtr Monitor;
        /// <summary>A posição entre os monitores físicos da mesma área (telas duplicadas).</summary>
        public int Indice;
        public Native.RECT Area;
        public bool Interna;
        public Tipo Tipo;
        public double Proporcao => Area.B > Area.T ? (double)(Area.R - Area.L) / (Area.B - Area.T) : 16 / 9.0;
    }

    static class Telas
    {
        /// <summary>Quem lista as telas e quem fala com cada uma. Trocados só no banco de provas, onde não há monitor de verdade.</summary>
        internal static Func<List<DadosDaTela>> Listar = DoWindows;
        internal static Func<DadosDaTela, IDdc> Ligar = Ddc.De;

        static List<DadosDaTela> DoWindows()
        {
            var caminhos = Native.Caminhos();
            var l = new List<(DadosDaTela Tela, string Lugar)>();
            foreach (var (h, device, area) in Native.Monitores())
            {
                var daArea = caminhos.Where(c => string.Equals(c.Device, device, StringComparison.OrdinalIgnoreCase)).ToList();
                if (daArea.Count == 0) daArea.Add(new Native.Caminho(device, null, null, uint.MaxValue)); // área de trabalho remota
                for (int i = 0; i < daArea.Count; i++)
                {
                    var c = daArea[i];
                    Edid e = null;
                    try { e = Edid.DoRegistro(c.Registro); } catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    bool interna = c.Conexao is 0x80000000 /*INTERNAL*/ or 11 /*eDP*/ or 6 /*LVDS*/ or 13 /*UDI interna*/;
                    var nome = new[] { c.Nome, e?.Nome }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))?.Trim();
                    var t = new DadosDaTela
                    {
                        Device = device, Monitor = h, Indice = i, Area = area, Interna = interna,
                        Nome = nome ?? (interna ? "Tela do notebook" : "Tela"),
                        Tipo = Adivinhar(interna, nome, e?.Polegadas ?? 0, area),
                    };
                    var lugar = c.Registro?.Split('#') is { Length: >= 3 } p ? p[1] + "#" + p[2] : device;
                    t.Id = e?.Serie != null ? $"{e.Fabricante}{e.Produto:X4}-{e.Serie}" : lugar;
                    l.Add((t, lugar));
                }
            }
            // duas telas iguais com a mesma série (acontece): vale o lugar
            foreach (var g in l.GroupBy(x => x.Tela.Id).Where(g => g.Count() > 1).ToList())
                foreach (var x in g) x.Tela.Id = x.Lugar;
            foreach (var g in l.GroupBy(x => x.Tela.Nome).Where(g => g.Count() > 1).ToList())
            {
                int n = 0;
                foreach (var x in g) x.Tela.Nome += $" ({++n})";
            }
            return l.Select(x => x.Tela).OrderBy(t => t.Area.L).ThenBy(t => t.Area.T).ToList();
        }

        static readonly Regex Celular = new(@"\b(iphone|galaxy|pixel|android|phone|redmi|xiaomi|motorola)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Televisao = new(@"\b(tv|ftv|uhdtv|hdtv|bravia|hisense|vizio|roku|tcl|chromecast|smart ?tv)\b|-tv\b|\btv", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>O melhor palpite: a conexão, o nome e o tamanho. A pessoa pode trocar nas configurações da tela.</summary>
        public static Tipo Adivinhar(bool interna, string nome, double polegadas, Native.RECT area)
        {
            if (interna) return Tipo.Laptop;
            nome ??= "";
            double w = Math.Max(1, area.R - area.L), h = Math.Max(1, area.B - area.T), prop = Math.Max(w, h) / Math.Min(w, h);
            if (Celular.IsMatch(nome) || polegadas is > 0 and < 7.5 && prop > 1.9) return Tipo.Celular;
            if (Televisao.IsMatch(nome)) return Tipo.TV;
            if (polegadas is > 0 and < 14.5) return Tipo.Mini;
            // de 40 polegadas em diante, no formato comum: TV. As ultralargas desse tamanho são monitores
            if (polegadas >= 39.5 && prop < 1.95) return Tipo.TV;
            return Tipo.Monitor;
        }
    }
}
