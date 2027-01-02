using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using SharpGen.Runtime;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// As capturas abertas: a da cena à vista e, numa troca, também a da que está saindo. Cada uma nasce quando uma cena passa a precisar dela e é solta
    /// quando nenhuma precisa. Enquanto a nova não manda a primeira imagem, vale a de antes: nunca há um quadro preto no meio.
    /// </summary>
    sealed class FontesDasCenas : IDisposable
    {
        /// <summary>Quanto se espera pela primeira imagem de uma fonte antes de mostrar a cena sem ela.</summary>
        public const double Espera = 0.7;
        sealed class Aberta { public Tela T; public string Erro; public bool Fechou; public double DeNovo, Desde; }
        readonly Dictionary<string, Aberta> _todas = new();
        string _atual, _antes;

        /// <summary>Alguma fonte mandou imagem nova na última volta.</summary>
        public bool Mudou { get; private set; }

        static string Chave(Ajustes a, Cena c) => c.Fonte.Chave() + a.Metodo + a.Cursor;

        /// <summary>Abre o que falta e solta o que sobra.</summary>
        public void Preparar(Gpu g, Ajustes a, Cena sai, double agora, double ritmo)
        {
            var cena = a.Atual; var quer = new Dictionary<string, Cena>();
            if (sai is { Tela: true }) quer[Chave(a, sai)] = sai;
            if (cena.Tela)
            {
                var k = Chave(a, cena); quer[k] = cena;
                if (k != _atual) { _antes = _atual; _atual = k; }
                if (_antes != null && Pronta(a, cena, agora)) _antes = null;
            }
            foreach (var k in _todas.Keys.Where(k => !quer.ContainsKey(k) && k != _antes).ToList()) { _todas[k].T?.Dispose(); _todas.Remove(k); }
            foreach (var (k, c) in quer)
            {
                if (!_todas.TryGetValue(k, out var x)) _todas[k] = x = new Aberta { Desde = agora };
                if (x.T == null && agora >= x.DeNovo) Abrir(g, a, c, x, agora);
                x.T?.Ritmo(ritmo);
            }
        }

        static void Abrir(Gpu g, Ajustes a, Cena c, Aberta x, double agora)
        {
            x.DeNovo = agora + 2;
            if (c.Fonte.Tipo == "janela" && c.Fonte.Janela == 0) { x.Erro = c.Fonte.Programa == null ? "Escolha a janela que esta cena mostra." : "A janela desta cena não está aberta."; return; }
            try { x.T = Tela.Abrir(g, a, c.Fonte); x.Erro = null; x.Fechou = false; x.Desde = agora; }
            catch (Exception ex) when (ex is SharpGenException or COMException or ArgumentException or NotSupportedException)
            {
                if (x.Erro == null) Fala.Falha("abrir a fonte", ex);
                x.Erro = c.Fonte.Tipo == "janela" ? "A janela desta cena não está mais aberta." : "O Windows não deixou capturar esta tela. O Utilo Record tenta de novo sozinho.";
            }
        }

        /// <summary>Pega as imagens novas. Verdadeiro: a janela da cena à vista acabou de fechar.</summary>
        public bool Atualizar()
        {
            Mudou = false; bool fechou = false;
            foreach (var (k, x) in _todas)
            {
                if (x.T == null) continue;
                Mudou |= x.T.Atualizar();
                if (!x.T.Perdida) continue;
                bool janela = k[0] == 'j'; x.T.Dispose(); x.T = null; Mudou = true;
                // o monitor saiu: abre o que houver, já
                if (!janela) { x.DeNovo = 0; continue; }
                x.Erro = "A janela desta cena foi fechada."; x.DeNovo = Relogio.Segundos + 2; x.Fechou = true; fechou |= k == _atual;
            }
            return fechou;
        }

        /// <summary>A fonte já tem imagem, não vai ter, ou demorou demais: a cena pode aparecer.</summary>
        public bool Pronta(Ajustes a, Cena c, double agora) => !c.Tela || _todas.TryGetValue(Chave(a, c), out var x) && (x.T?.Imagem != null || x.Erro != null || agora - x.Desde > Espera);

        /// <summary>A captura de uma cena (nulo: não há). "Antes" vale enquanto a nova não chega.</summary>
        public Tela De(Ajustes a, Cena c)
        {
            if (!c.Tela || !_todas.TryGetValue(Chave(a, c), out var x)) return null;
            if (x.T?.Imagem != null) return x.T;
            return _antes != null && Chave(a, c) == _atual && x.Erro == null && _todas.TryGetValue(_antes, out var v) ? v.T : x.T;
        }

        /// <summary>Por que a cena não mostra a fonte dela; vazio: mostra.</summary>
        public string Erro(Ajustes a, Cena c) => c.Tela && _todas.TryGetValue(Chave(a, c), out var x) ? x.Erro ?? "" : "";

        public void Dispose() { foreach (var x in _todas.Values) x.T?.Dispose(); _todas.Clear(); _atual = _antes = null; }
    }
}
