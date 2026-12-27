using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// A LaMa faz a transformada de Fourier com contas de matriz, e 144 delas são de uma matriz de 2 dimensões com um bloco de 5 (o último lado é 1).
    /// A DirectML recusa essa forma (80070057, na RTX 3050). A mesma conta sem o lado a mais é M · x = x · M, porque a matriz é simétrica (cos e sen
    /// de k·n). O arquivo baixado não muda: a troca é feita na memória. Um modelo sem essas contas volta como veio.
    /// </summary>
    static class LamaModel
    {
        public static byte[] De(byte[] modelo)
        {
            using var s = new MemoryStream(modelo.Length + 65536);
            FloatModel.Ler(modelo, (f, w, v, x) => { if (f == 7 && w == 2) FloatModel.Escrever(s, 7, Grafo(v)); else FloatModel.Copiar(s, f, w, v, x); });
            return s.ToArray();
        }

        static byte[] Grafo(ReadOnlyMemory<byte> g)
        {
            using var s = new MemoryStream(g.Length + 65536); var abertos = new Dictionary<string, (string X, string Eixo)>(); int trocadas = 0;
            FloatModel.Ler(g, (f, w, v, x) =>
            {
                if (f == 1 && w == 2)
                {
                    var (tipo, entra, sai) = No(v);
                    if (tipo == "Unsqueeze" && entra.Count == 2) abertos[sai] = (entra[0], entra[1]);
                    else if (tipo == "MatMul" && entra.Count == 2 && abertos.TryGetValue(entra[1], out var u))
                    {
                        FloatModel.Escrever(s, 1, Novo("MatMul", sai + "/4d", u.X, entra[0])); FloatModel.Escrever(s, 1, Novo("Unsqueeze", sai, sai + "/4d", u.Eixo)); trocadas++; return;
                    }
                }
                FloatModel.Copiar(s, f, w, v, x);
            });
            if (trocadas > 0) Program.Registro($"apagador: {trocadas} contas refeitas em 4 dimensões"); return s.ToArray();
        }

        static (string Tipo, List<string> Entra, string Sai) No(ReadOnlyMemory<byte> n)
        {
            string tipo = null, sai = null; var entra = new List<string>(); FloatModel.Ler(n, (f, w, v, _) => { if (w != 2) return; if (f == 1) entra.Add(Encoding.UTF8.GetString(v.Span)); else if (f == 2) sai ??= Encoding.UTF8.GetString(v.Span); else if (f == 4) tipo = Encoding.UTF8.GetString(v.Span); }); return (tipo, entra, sai);
        }
        static byte[] Novo(string tipo, string sai, params string[] entra)
        {
            using var s = new MemoryStream(); foreach (var e in entra) FloatModel.Escrever(s, 1, Encoding.UTF8.GetBytes(e)); FloatModel.Escrever(s, 2, Encoding.UTF8.GetBytes(sai)); FloatModel.Escrever(s, 3, Encoding.UTF8.GetBytes(sai + "/" + tipo)); FloatModel.Escrever(s, 4, Encoding.UTF8.GetBytes(tipo)); return s.ToArray();
        }
    }
}
