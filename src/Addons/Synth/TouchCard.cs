using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>Como as teclas respondem: a força, o pedal e a transposição.</summary>
    sealed class TouchCard : Card
    {
        readonly Border _curva, _pedal;

        public TouchCard(UtiloSynthView v) : base(v, "\uE815", "Toque", out var corpo)
        {
            _curva = Peca.Partes<CurvaDeToque>("Curva", 4, c => { P.Curva = c; Mudou(); }, (CurvaDeToque.Leve, "Leve", null), (CurvaDeToque.Normal, "Normal", null), (CurvaDeToque.Firme, "Firme", null), (CurvaDeToque.Fixa, "Fixa", null));
            _pedal = Peca.Partes<ModoDoPedal>("Pedal", 3, m => { P.Pedal = m; Mudou(); }, (ModoDoPedal.Pedal, "Do teclado", null), (ModoDoPedal.Ligado, "Sempre", null), (ModoDoPedal.Desligado, "Nunca", null));
            var tom = Peca.Barra("Transposição", -Preferencias.MaximoDeTom, Preferencias.MaximoDeTom, x => { P.Tom = (int)Math.Round(x); Mudou(); }, out var linha,
                x => Math.Round(x) switch { 0 => "0", 1 => "+1 semitom", -1 => "-1 semitom", var n => n.ToString("+0;-0") + " semitons" });
            tom.TickFrequency = 1; tom.IsSnapToTickEnabled = true; tom.LargeChange = 1;
            Peca.Por(tom, P.Tom);
            ((FrameworkElement)linha).Margin = new Thickness(0, 12, 0, 0);
            Kit.Dica((FrameworkElement)linha, "Transposição", "Sobe ou desce tudo o que você toca, de semitom em semitom. 12 semitons são uma oitava. Dois cliques na barra voltam ao zero.");
            corpo.Children.Add(new StackPanel { Children =
            {
                Rotulo("Força das teclas", "Leve: um toque fraco já sai forte. Firme: é preciso apertar mais. Fixa: todas as notas saem com a mesma força, para teclados que não sentem o toque.", 0), _curva,
                Rotulo("Pedal de sustentação", "Do teclado: vale o pedal ligado nele. Sempre: as notas continuam soando ao soltar as teclas. Nunca: o pedal é ignorado."), _pedal, linha,
            } });
        }

        void Mudou() { SynthSettings.Touch(); V.Motor.Ajustar(new Toque(P.Curva, P.Pedal, P.Tom)); }

        public override void Atualizar() { Peca.Marcar(_curva, P.Curva); Peca.Marcar(_pedal, P.Pedal); }
    }
}
