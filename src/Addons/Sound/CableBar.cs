using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A faixa em cima dos cartões enquanto falta algum dos cabos da VB-Audio: um convite para a tela "Preparar o Utilo Sound",
    /// que é do próprio Utilo e cuida da instalação. O X esconde o convite de cada cabo de vez.
    /// </summary>
    sealed class FaixaDoCabo : Border
    {
        readonly TextBlock _titulo = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold };
        readonly TextBlock _texto = new() { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
        readonly Button _abrir;
        // nulo: ainda não se sabe
        CaboVirtual.Estado? _vb, _hifi;
        string _lido;

        public FaixaDoCabo()
        {
            Margin = new Thickness(12, 0, 12, 6); CornerRadius = new CornerRadius(6); BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            Visibility = Visibility.Collapsed; ClipToBounds = true;
            Cores.Pintar(_texto, TextBlock.ForegroundProperty, Tokens.TextoFraco);

            var g = Kit.Colunas("Auto", "*", "Auto", "Auto");
            g.Margin = new Thickness(14, 7, 8, 7);
            var i = Kit.Glifo(Icone.Cabo, 16); i.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(i);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 1) };
            t.Children.Add(_titulo); t.Children.Add(_texto);
            g.Children.Add(Kit.Em(t, 1));
            _abrir = Kit.Botao("AccentPill", "x", null, Preparo.Abrir); _abrir.Content = Kit.Meio("Configurar");
            _abrir.Height = 32; _abrir.Margin = new Thickness(0, 0, 4, 0);
            var fechar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 11), "Agora não", () =>
            {
                if (FaltaVoz) Store.Mesa.SemCabo = true; else Store.Mesa.SemHiFi = true;
                Store.Touch(); Mostrar();
            });
            g.Children.Add(Kit.Em(_abrir, 2)); g.Children.Add(Kit.Em(fechar, 3));
            Child = g;
        }

        bool FaltaVoz => !Motor.Catalogo.TemCabo && !Store.Mesa.SemCabo;

        /// <summary>A pessoa ligou "Utilo Sound" sem o cabo: o convite volta, mesmo que ela já o tenha fechado.</summary>
        public void Convidar() { Store.Mesa.SemCabo = false; Store.Touch(); Mostrar(); }

        /// <summary>Os aparelhos mudaram: pergunta ao Windows de novo (fora da linha da interface) e acerta a faixa.</summary>
        public void Atualizar()
        {
            if (!Motor.CatalogoLido) return;
            string agora = Motor.Catalogo.TemCabo + "|" + (Motor.Catalogo.HiFi != null);
            if (agora != _lido && !(Motor.Catalogo.TemCabo && Motor.Catalogo.HiFi != null))
            {
                _lido = agora;
                Task.Run(() => (CaboVirtual.Ver(CaboVirtual.Driver.VbCable), CaboVirtual.Ver(CaboVirtual.Driver.HiFi)))
                    .ContinueWith(t => { if (t.IsCompletedSuccessfully) Dispatcher.BeginInvoke(() => { (_vb, _hifi) = t.Result; Mostrar(); }); else Falha.Registrar(t.Exception); });
            }
            Mostrar();
        }

        void Mostrar()
        {
            bool voz = FaltaVoz && _vb != null, som = !voz && Motor.Catalogo is { TemCabo: true, HiFi: null } && !Store.Mesa.SemHiFi && _hifi is CaboVirtual.Estado.Falta or CaboVirtual.Estado.Reiniciar;
            Visibility = voz || som ? Visibility.Visible : Visibility.Collapsed;
            if (!voz && !som) return;
            bool reiniciar = (voz ? _vb : _hifi) == CaboVirtual.Estado.Reiniciar;
            _abrir.Visibility = reiniciar ? Visibility.Collapsed : Visibility.Visible;
            (_titulo.Text, _texto.Text) = reiniciar ? ("Falta reiniciar o PC", $"O {CaboVirtual.Nome(voz ? CaboVirtual.Driver.VbCable : CaboVirtual.Driver.HiFi)} foi instalado, mas o Windows só o mostra depois de reiniciar.")
                : voz ? ("Microfone virtual", "Para jogos, Discord e chamadas ouvirem o Utilo Sound. VB-CABLE, da VB-Audio: gratuito, com doação.")
                : ("Som do PC separado da sua voz", "Para ouvir o PC em uma ou mais saídas (S1, S2…). HI-FI Cable, da VB-Audio: gratuito, com doação.");
        }
    }

    /// <summary>A tela "Preparar o Utilo Sound", do Utilo: a mesma de quando a extensão é instalada pela Loja.</summary>
    static class Preparo
    {
        public static void Abrir()
        {
            if (AppDomain.CurrentDomain.GetData("Utilo.PrepararSom") is Action abrir) abrir();
            else Externo.Abrir(CaboVirtual.Site);
        }
    }
}
