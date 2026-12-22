using System;
using System.Windows.Automation;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Move a lista do Explorador por pixels, por fora do processo dele, pela Automação da Interface do Windows (a mesma
    /// que os leitores de tela usam): <c>ScrollPattern.SetScrollPercent</c> no contêiner que rola debaixo do mouse.
    ///
    /// Por que não WM_MOUSEWHEEL com deltas pequenos: a lista do Explorador (DirectUIHWND) junta os deltas até um clique
    /// inteiro (120) e só então salta as 3 linhas; mandar 12 de cada vez dava exatamente o mesmo salto de sempre (era o
    /// "não muda nada"). A posição em porcentagem não tem esse degrau: cada quadro anda poucos pixels.
    ///
    /// Tudo aqui roda na linha da animação (MTA), nunca na do gancho nem na da interface.
    /// </summary>
    /// <summary>Quem leva uma lista do Explorador até uma posição (em pixels desde o começo do giro).</summary>
    abstract class Rolador
    {
        public string Nome { get; protected set; } = "";
        /// <summary>Pixels por clique próprios do controle (a árvore anda em linhas inteiras); 0 = conta padrão.</summary>
        public double PxPorClique { get; protected set; }
        /// <summary>Precisa conferir na primeira vez se a posição pedida pegou.</summary>
        public virtual bool Conferir => false;
        public virtual bool Pendente => false;
        /// <summary>Antes de cada passo: quanto falta andar (px) e a constante da freada (ms), para quem anda em degraus.</summary>
        public virtual void Ritmo(double restantePx, double tauMs) { }
        /// <summary>O giro terminou (devolve o que tiver mudado no controle).</summary>
        public virtual void Fim() { }
        public abstract bool Comecar(out string info);
        public abstract bool Ir(double px, out double pct);
        public virtual double Atual() => double.NaN;
    }

    sealed class RoladorUia : Rolador
    {
        readonly AutomationElement _el;
        readonly ScrollPattern _sp;
        // medidas lidas no começo de cada giro
        double _base, _faixaPx, _ultimo = double.NaN;

        RoladorUia(AutomationElement el, ScrollPattern sp, string nome) { _el = el; _sp = sp; Nome = nome; }

        public override bool Conferir => true;

        /// <summary>Acha o contêiner que rola debaixo do ponto (sobe a árvore a partir do item sob o mouse).</summary>
        public static RoladorUia Achar(Native.POINT pt, IntPtr raiz, out string motivo)
        {
            motivo = "";
            AutomationElement el;
            try { el = AutomationElement.FromPoint(new System.Windows.Point(pt.X, pt.Y)); }
            catch (ElementNotAvailableException) { motivo = "elemento sumiu"; return null; }
            catch (InvalidOperationException ex) { motivo = "automação indisponível: " + ex.Message; return null; }
            var walker = TreeWalker.RawViewWalker;
            for (int n = 0; el != null && n < 14; n++)
            {
                try
                {
                    if (el.TryGetCurrentPattern(ScrollPattern.Pattern, out object o) && o is ScrollPattern sp)
                    {
                        // contêiner que rola na vertical (ou que hoje cabe inteiro, mas é o da lista)
                        var c = sp.Current;
                        if (c.VerticallyScrollable || c.VerticalViewSize >= 100)
                            return new RoladorUia(el, sp, "ScrollPattern em " + el.Current.ControlType.ProgrammaticName.Replace("ControlType.", "") + " '" + el.Current.Name + "'");
                    }
                    if (el.Current.NativeWindowHandle == raiz.ToInt32()) break;
                    el = walker.GetParent(el);
                }
                catch (ElementNotAvailableException) { motivo = "elemento sumiu"; return null; }
                catch (InvalidOperationException ex) { motivo = ex.Message; return null; }
            }
            motivo = "nenhum contêiner com ScrollPattern";
            return null;
        }

        /// <summary>Começo de um giro: lê a posição atual e o tamanho do caminho rolável em pixels. Falso: não rola agora.</summary>
        public override bool Comecar(out string info)
        {
            info = "";
            var c = _sp.Current;
            if (!c.VerticallyScrollable || c.VerticalViewSize <= 0 || c.VerticalViewSize >= 100) { info = "cabe inteiro"; return false; }
            var r = _el.Current.BoundingRectangle;
            double visivel = r.Height;
            if (double.IsNaN(visivel) || visivel <= 0) { info = "sem tamanho"; return false; }
            double total = visivel * 100.0 / c.VerticalViewSize;
            _faixaPx = Math.Max(1, total - visivel);
            _base = c.VerticalScrollPercent;
            _ultimo = _base;
            info = $"visível {c.VerticalViewSize:0.#}%, posição {_base:0.##}%, faixa {_faixaPx:0} px";
            return true;
        }

        /// <summary>
        /// Leva a lista para <paramref name="px"/> pixels a partir do começo do giro (positivo = para cima, como a roda).
        /// Devolve falso quando bateu no começo ou no fim (o resto do giro não tem para onde ir).
        /// </summary>
        public override bool Ir(double px, out double pct)
        {
            pct = Math.Clamp(_base - px / _faixaPx * 100.0, 0, 100);
            bool livre = pct > 0 && pct < 100;
            // menos de meio pixel desde o último envio: não chama o Explorador à toa
            if (!double.IsNaN(_ultimo) && Math.Abs(pct - _ultimo) / 100.0 * _faixaPx < 0.5) return livre;
            _sp.SetScrollPercent(ScrollPattern.NoScroll, pct);
            _ultimo = pct;
            return livre;
        }

        public override double Atual() => _sp.Current.VerticalScrollPercent;
    }
}
