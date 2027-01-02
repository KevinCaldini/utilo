using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>As peças que só servem aos perfis daqui (o resto, em Peca.cs, também é do Teletexto).</summary>
    static partial class Peca
    {
        /// <summary>O quadrado do perfil: o ícone por cima da cor dele.</summary>
        public static Border Quadro(string icone, Color cor, double lado) => new()
        {
            Width = lado, Height = lado, CornerRadius = Tokens.Raio, Background = Fixa(cor), Child = Desenhos.Fazer(icone, Math.Round(lado * .56), Fixa(Paleta.Letra(cor))), Tag = "cor-fixa",
        };
    }

    /// <summary>Um dia, escolhido no calendário do Utilo. Vale também o que ainda não chegou.</summary>
    sealed class CampoData : CampoQueAbre
    {
        readonly Action<DateTime> _escolher;
        DateTime _dia;

        public CampoData(DateTime dia, Action<DateTime> escolher) : base(Simbolo.Calendario, Simbolo.Baixo) { _escolher = escolher; Por(dia); }

        void Por(DateTime d) { _dia = d.Date; Rotulo.Text = Agenda.Data(_dia); }

        protected override UIElement Dentro()
        {
            var c = new CalendarioDoMes(futuro: true) { Width = 252, Margin = new Thickness(0) };
            c.Escolheu += d => { Fechar(); Por(d); _escolher(d); };
            c.Mostrar(_dia);
            return c;
        }
    }
}
