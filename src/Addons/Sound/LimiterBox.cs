using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A caixinha do Limitador: mostra o teto em dB e muda com a roda do mouse, de 0,5 em 0,5. Enquanto o limitador segura o
    /// som, o número fica no tom de atenção.
    /// </summary>
    sealed class CaixaDoLimitador : ContentControl
    {
        const double Passo = 0.5;
        readonly TextBlock _t = Kit.Texto("", "ValorDoLimitador");
        double _valor = double.NaN, _roda;
        long _ultima;

        public event Action<double> Mudou;

        public CaixaDoLimitador()
        {
            Kit.Estilo(this, "CaixaDeRoda");
            Content = _t;
            SmoothWheel.SetOwnWheel(this, true);
            Kit.Dica(this, "Limitador", "O volume máximo do que o Utilo Sound toca nesta saída. Nada passa dele, nem um grito no microfone.",
                "Com o mouse em cima do número, gire a roda para subir ou descer.", "Perto de 0 dB, ele só evita que o som distorça.",
                "Desça, por exemplo até −12 dB, para proteger os ouvidos.");
        }

        public double Valor
        {
            get => _valor;
            set { if (_valor == value) return; _valor = value; _t.Text = Kit.Decibeis(value, "0.0"); }
        }

        /// <summary>Está segurando o som agora?</summary>
        public bool Agindo { set { var tag = value ? "atencao" : null; if (!Equals(_t.Tag, tag)) _t.Tag = tag; } }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            // sempre tratada aqui: a página de fora não anda junto, nem no fim do curso
            e.Handled = true;
            if (ToolTip is ToolTip { IsOpen: true } dica) dica.IsOpen = false;
            // rodas livres e touchpads mandam frações de clique: elas somam até virar um passo
            long agora = Environment.TickCount64;
            if (agora - _ultima > 400 || Math.Sign(_roda) != Math.Sign(e.Delta)) _roda = 0;
            _ultima = agora;
            _roda += e.Delta / 120.0;
            int passos = (int)_roda;
            if (passos == 0) return;
            _roda -= passos;
            double novo = Math.Clamp(Math.Round(_valor / Passo) * Passo + passos * Passo, Canal.TetoMin, Canal.TetoMax);
            if (novo == _valor) return;
            Valor = novo;
            Mudou?.Invoke(novo);
        }
    }
}
