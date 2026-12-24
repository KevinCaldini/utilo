using System;
using System.Runtime.InteropServices;

namespace Utilo.Addons
{
    /// <summary>
    /// O aparelho de som padrão do Windows: ler (interface documentada) e trocar (a que o próprio painel de Som usa, sem
    /// administrador). Sempre fora da linha da interface. Só muda a escolha do Windows: nunca o volume nem o mudo de ninguém.
    /// </summary>
    public static class AparelhoPadrao
    {
        // EDataFlow e ERole do Windows
        public const int Saida = 0, Microfone = 1;
        public const int Geral = 0, Midia = 1, Chamadas = 2;

        /// <summary>O id do aparelho padrão (nulo: nenhum).</summary>
        public static string Ler(int fluxo, int papel)
        {
            var en = SomDoWindows.Enumerador();
            try
            {
                if (en.GetDefaultAudioEndpoint(fluxo, papel, out var d) != 0 || d == null) return null;
                try { return d.GetId(out var id) == 0 ? id : null; }
                finally { Marshal.ReleaseComObject(d); }
            }
            finally { Marshal.ReleaseComObject(en); }
        }

        /// <summary>Troca o padrão deste papel. Falso: o Windows não deixou (a interface não é documentada e pode mudar).</summary>
        public static bool Trocar(string id, int papel)
        {
            SomDoWindows.IPolicyConfig cliente = null;
            try
            {
                cliente = SomDoWindows.Politica();
                int r = cliente.SetDefaultEndpoint(id, papel);
                if (r != 0) Falha.Registrar(new COMException("aparelho padrão: o Windows recusou a troca", r));
                return r == 0;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); return false; }
            finally { if (cliente != null) Marshal.ReleaseComObject(cliente); }
        }
    }
}
