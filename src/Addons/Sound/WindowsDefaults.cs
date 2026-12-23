using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Põe o microfone virtual como aparelho padrão do Windows, a pedido da pessoa, e devolve o que ela usava antes. Só muda a
    /// escolha do Windows (<see cref="AparelhoPadrao"/>), sem administrador: o microfone e o fone de verdade ficam como estão.
    /// </summary>
    static class PadroesDoWindows
    {
        public enum Resultado { Pronto, SemCabo, Recusado, SemAparelho }

        /// <summary>
        /// A ponta certa do cabo comum: CABLE Output (microfone) ou CABLE Input (saída), com o nome que tiver. Nunca a "CABLE In
        /// 16ch", que também aparece entre as saídas: o som mandado para ela é de outro formato.
        /// </summary>
        public static Aparelho Ponta(Catalogo cat, bool captura)
        {
            var c = cat.Cabos.FirstOrDefault(c => c.Nome == "CABLE") ?? cat.ResolverCabo(null);
            return (captura ? c?.Saida : c?.Entrada) is { De16Canais: false } a ? a : null;
        }

        /// <summary>O microfone virtual vira o padrão de comunicação (chamadas, Discord, Teams).</summary>
        public static Task<Resultado> Microfone() => Por(true, (AparelhoPadrao.Chamadas, (a, i) => a.Chamada = i));

        /// <summary>O cabo vira a saída padrão, para som geral e mídia. A de comunicação fica no fone.</summary>
        public static Task<Resultado> Saida() => Por(false, (AparelhoPadrao.Geral, (a, i) => a.SaidaGeral = i), (AparelhoPadrao.Midia, (a, i) => a.SaidaMidia = i));

        /// <summary>Chamado pela linha da interface, que é a dona da Mesa; as conversas com o Windows vão para uma tarefa.</summary>
        static async Task<Resultado> Por(bool captura, params (int Papel, Action<PadraoAnterior, PadraoAnterior.Item> Guardar)[] papeis)
        {
            var cat = Motor.Catalogo;
            if (Ponta(cat, captura) is not { } ponta) return Resultado.SemCabo;
            int fluxo = captura ? AparelhoPadrao.Microfone : AparelhoPadrao.Saida;
            var (existe, antes) = await Task.Run(() => (Existe(ponta.Id), papeis.Select(p => Ler(fluxo, p.Papel)).ToArray()));
            if (!existe) return Resultado.SemCabo;
            var guardado = Store.Mesa.Antes.Copia();
            // guarda antes de trocar: se algo falhar no meio, dá para voltar. O próprio cabo não conta como "o de antes"
            for (int i = 0; i < papeis.Length; i++)
                if (antes[i] != null && cat.Todos.FirstOrDefault(a => a.Id == antes[i]) is { Cabo: null } velho) papeis[i].Guardar(Store.Mesa.Antes, new(velho.Id, velho.Nome));
            Store.Touch();
            var (ok, mudou) = await Task.Run(() => (papeis.All(p => Trocar(ponta.Id, fluxo, p.Papel)), !papeis.Select(p => Ler(fluxo, p.Papel)).SequenceEqual(antes)));
            if (!ok && !mudou) { Store.Mesa.Antes = guardado; Store.Touch(); }      // nada saiu do lugar: não há o que restaurar
            Motor.Reler();
            return ok ? Resultado.Pronto : Resultado.Recusado;
        }

        /// <summary>Devolve o que foi trocado daqui. O que estiver desligado agora continua guardado para outra tentativa.</summary>
        public static async Task<Resultado> Restaurar()
        {
            var cat = Motor.Catalogo; var antes = Store.Mesa.Antes;
            var r = Resultado.Pronto;
            foreach (var (item, fluxo, papel, tirar) in new (PadraoAnterior.Item, int, int, Action)[]
            {
                (antes.Chamada, AparelhoPadrao.Microfone, AparelhoPadrao.Chamadas, () => antes.Chamada = null),
                (antes.SaidaGeral, AparelhoPadrao.Saida, AparelhoPadrao.Geral, () => antes.SaidaGeral = null),
                (antes.SaidaMidia, AparelhoPadrao.Saida, AparelhoPadrao.Midia, () => antes.SaidaMidia = null),
            })
            {
                if (item == null) continue;
                if (cat.Resolver(item.Id, item.Nome, fluxo == AparelhoPadrao.Microfone) is not { } a) { r = Resultado.SemAparelho; continue; }
                if (await Task.Run(() => Trocar(a.Id, fluxo, papel))) tirar(); else r = Resultado.Recusado;
            }
            Store.Touch();
            Motor.Reler();
            return r;
        }

        static string Ler(int fluxo, int papel)
        {
            try { return AparelhoPadrao.Ler(fluxo, papel); }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); return null; }
        }

        /// <summary>Troca e confere: a interface não é documentada, então vale o que o Windows diz depois.</summary>
        static bool Trocar(string id, int fluxo, int papel) => Ler(fluxo, papel) == id || AparelhoPadrao.Trocar(id, papel) && Ler(fluxo, papel) == id;

        static bool Existe(string id)
        {
            try
            {
                using var en = new MMDeviceEnumerator();
                using var d = en.GetDevice(id);
                return d.State == DeviceState.Active;
            }
            catch (COMException ex) { Falha.Registrar(ex); return false; }
        }
    }
}
