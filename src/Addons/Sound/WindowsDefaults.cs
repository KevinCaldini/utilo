using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Põe os cabos como aparelhos padrão do Windows (geral, mídia e comunicação juntos), a pedido da pessoa, e devolve o que ela usava antes. Só muda a
    /// escolha do Windows (<see cref="AparelhoPadrao"/>), sem administrador: o microfone e o fone de verdade ficam como estão.
    /// </summary>
    static class PadroesDoWindows
    {
        public enum Resultado { Pronto, SemCabo, SemHiFi, Recusado, SemAparelho }

        /// <summary>
        /// O aparelho certo de cada lado, com o nome que tiver: a CABLE Output do VB-CABLE é o microfone e a Hi-Fi Cable Input, a
        /// saída. Nunca a CABLE Input nem a "CABLE In 16ch": o que toca nelas entra no microfone virtual. Nulo: falta o cabo.
        /// </summary>
        public static Aparelho Ponta(Catalogo cat, bool captura)
        {
            if (!captura) return cat.HiFi?.Entrada;
            return (cat.Cabos.FirstOrDefault(c => c.Nome == Catalogo.NomeDoVbCable) ?? cat.ResolverCabo(null))?.Saida;
        }

        /// <summary>O microfone virtual vira o padrão geral, de mídia e de comunicação.</summary>
        public static Task<Resultado> Microfone() => Por(true, (AparelhoPadrao.Geral, (a, i) => a.MicGeral = i), (AparelhoPadrao.Midia, (a, i) => a.MicMidia = i), (AparelhoPadrao.Chamadas, (a, i) => a.Chamada = i));

        /// <summary>O HI-FI Cable vira a saída padrão geral, de mídia e de comunicação. Sem ele, nada muda: o VB-CABLE nunca entra no lugar.</summary>
        public static Task<Resultado> Saida() => Por(false, (AparelhoPadrao.Geral, (a, i) => a.SaidaGeral = i), (AparelhoPadrao.Midia, (a, i) => a.SaidaMidia = i), (AparelhoPadrao.Chamadas, (a, i) => a.SaidaChamada = i));

        /// <summary>Já está em tudo: geral, mídia e comunicação?</summary>
        public static bool Definido(Catalogo cat, bool captura) => Ponta(cat, captura) is { } p && cat.PadraoDoWindows(captura)?.Id == p.Id && cat.PadraoDeChamadas(captura)?.Id == p.Id;

        /// <summary>Chamado pela linha da interface, que é a dona da Mesa; as conversas com o Windows vão para uma tarefa.</summary>
        static async Task<Resultado> Por(bool captura, params (int Papel, Action<PadraoAnterior, PadraoAnterior.Item> Guardar)[] papeis)
        {
            var cat = Motor.Catalogo;
            if (Ponta(cat, captura) is not { } ponta) return captura ? Resultado.SemCabo : Resultado.SemHiFi;
            int fluxo = captura ? AparelhoPadrao.Microfone : AparelhoPadrao.Saida;
            var (existe, antes) = await Task.Run(() => (Existe(ponta.Id), papeis.Select(p => Ler(fluxo, p.Papel)).ToArray()));
            if (!existe) return captura ? Resultado.SemCabo : Resultado.SemHiFi;
            var guardado = Store.Mesa.Antes.Copia();
            // guarda antes de trocar: se algo falhar no meio, dá para voltar. O próprio cabo não conta como "o de antes"
            for (int i = 0; i < papeis.Length; i++)
                if (antes[i] != null && cat.Todos.FirstOrDefault(a => a.Id == antes[i]) is { Cabo: null } velho) papeis[i].Guardar(Store.Mesa.Antes, new(velho.Id, velho.Nome));
            Store.Touch();
            var (ok, mudou) = await Task.Run(() => (papeis.Count(p => Trocar(ponta.Id, fluxo, p.Papel)) == papeis.Length, !papeis.Select(p => Ler(fluxo, p.Papel)).SequenceEqual(antes)));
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
                (antes.MicGeral, AparelhoPadrao.Microfone, AparelhoPadrao.Geral, () => antes.MicGeral = null),
                (antes.MicMidia, AparelhoPadrao.Microfone, AparelhoPadrao.Midia, () => antes.MicMidia = null),
                (antes.Chamada, AparelhoPadrao.Microfone, AparelhoPadrao.Chamadas, () => antes.Chamada = null),
                (antes.SaidaGeral, AparelhoPadrao.Saida, AparelhoPadrao.Geral, () => antes.SaidaGeral = null),
                (antes.SaidaMidia, AparelhoPadrao.Saida, AparelhoPadrao.Midia, () => antes.SaidaMidia = null),
                (antes.SaidaChamada, AparelhoPadrao.Saida, AparelhoPadrao.Chamadas, () => antes.SaidaChamada = null),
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
