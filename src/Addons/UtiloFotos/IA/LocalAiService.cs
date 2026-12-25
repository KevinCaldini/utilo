using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Fotos
{
    /// <summary>Os três trabalhos da IA numa foto do projeto. Cada um devolve algo novo para a moldura; a foto original nunca muda.</summary>
    static class LocalAiService
    {
        static async Task<bool> Rodar(Modulo q, OndeAIA onde, Action<string> entrada, Action<string> mascara, int fator, Action<string> saida, IProgress<double> anda, CancellationToken t)
        {
            var pasta = UtiloFotosSettings.NovaSessao() + "-ia"; Directory.CreateDirectory(pasta); string e = Path.Combine(pasta, "e"), m = mascara == null ? null : Path.Combine(pasta, "m"), s = Path.Combine(pasta, "s");
            try { entrada(e); mascara?.Invoke(m); bool cpu = await WorkerProcess.Rodar(Modelo.EmUso(q) ?? throw new ErroDeFoto("Baixe o módulo antes de usar."), onde, e, m, s, fator, anda, t).ConfigureAwait(false); saida(s); return cpu; }
            finally { try { Directory.Delete(pasta, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); } }
        }

        static void Gravar(string a, int w, int h, byte[] v) { using var f = File.Create(a); f.Write(BitConverter.GetBytes(w)); f.Write(BitConverter.GetBytes(h)); f.Write(v); }
        static (int W, int H, byte[] V) Ler(string a, int canais) { using var f = File.OpenRead(a); var c = new byte[8]; f.ReadExactly(c); int w = BitConverter.ToInt32(c, 0), h = BitConverter.ToInt32(c, 4); var v = new byte[(long)w * h * canais]; f.ReadExactly(v); return (w, h, v); }
        static byte[] Oito(Imagem.Nivel n) { if (n.B8 != null) return n.B8; var v = new byte[n.B16.Length]; Parallel.For(0, n.H, y => { for (int i = y * n.W * 4, f = i + n.W * 4; i < f; i++) v[i] = (byte)((n.B16[i] + 128) / 257); }); return v; }

        /// <summary>A chave do recorte do fundo. Sem placa e sem memória para o preciso, faz pelo leve (e diz), se ele estiver no disco.</summary>
        public static async Task<(string Mapa, bool Cpu, bool Leve)> Fundo(ImageStore fotos, string chave, bool leve, OndeAIA onde, IProgress<double> anda, CancellationToken t)
        {
            try { var (k, cpu) = await Fundo(fotos, chave, leve ? Modulo.FundoLeve : Modulo.Fundo, onde, anda, t); return (k, cpu, leve); }
            catch (FaltaMemoria) when (Modelo.De(Modulo.FundoLeve).Instalado) { var (k, cpu) = await Fundo(fotos, chave, Modulo.FundoLeve, onde, anda, t); return (k, cpu, true); }
            catch (FaltaMemoria) { throw new ErroDeFoto("Sem placa de vídeo, o modo preciso precisa de uns 8 GB de memória livres. Feche outros programas ou use o modo leve."); }
        }
        static Task<(string Mapa, bool Cpu)> Fundo(ImageStore fotos, string chave, Modulo q, OndeAIA onde, IProgress<double> anda, CancellationToken t) => Task.Run(async () =>
        {
            var im = fotos.Pegar(chave); var n = im.Niveis[0]; foreach (var x in im.Niveis) { n = x; if (Math.Max(x.W, x.H) <= 2600) break; } string k = null;
            bool cpu = await Rodar(q, onde, a => Gravar(a, n.W, n.H, Oito(n)), null, 1, a => { var (w, h, v) = Ler(a, 1); var m = new Mapa(w, h); v.CopyTo(m.V, 0); k = fotos.GuardarMapa(m); }, anda, t); return (k, cpu);
        }, t);

        /// <summary>A foto com o que foi pintado completado.</summary>
        public static Task<(ImageStore.Ficha Foto, bool Cpu)> Apagar(ImageStore fotos, string chave, Serie<Traco> tracos, OndeAIA onde, IProgress<double> anda, CancellationToken t) => Task.Run(async () =>
        {
            var im = fotos.Pegar(chave); var n = im.Niveis[0]; ImageStore.Ficha f = null; var pincel = BrushRaster.De(tracos, n.W, n.H, 0); var marca = new byte[n.W * n.H]; Parallel.For(0, n.H, y => { for (int x = 0; x < n.W; x++) marca[y * n.W + x] = (byte)(pincel.Em((x + 0.5) / n.W, (y + 0.5) / n.H) * 255); });
            var antes = Oito(n); bool cpu = await Rodar(Modulo.Apagador, onde, a => Gravar(a, n.W, n.H, antes), a => Gravar(a, n.W, n.H, marca), 1, a =>
            {
                var (w, h, v) = Ler(a, 4); if (n.B16 == null) { f = fotos.Guardar(new Imagem(w, h, v, null, t), fotos.De(chave)); return; }
                // numa foto de 16 bits, só o que a IA mudou vem em 8
                var u = (ushort[])n.B16.Clone(); for (int i = 0; i < u.Length; i++) if (v[i] != antes[i]) u[i] = (ushort)(v[i] * 257); f = fotos.Guardar(new Imagem(w, h, null, u, t), fotos.De(chave));
            }, anda, t); return (f, cpu);
        }, t);

        public static Task<(ImageStore.Ficha Foto, bool Cpu)> Ampliar(ImageStore fotos, string chave, int fator, OndeAIA onde, IProgress<double> anda, CancellationToken t) => Task.Run(async () =>
        {
            var n = fotos.Pegar(chave).Niveis[0]; if ((long)n.W * n.H * fator * fator > 120_000_000) throw new ErroDeFoto(fator == 4 && (long)n.W * n.H * 4 <= 120_000_000 ? "Esta foto já é grande: 4x passaria do limite. Use 2x." : "Esta foto já é grande demais para ser ampliada."); ImageStore.Ficha f = null;
            bool cpu = await Rodar(Modulo.Nitidez, onde, a => Gravar(a, n.W, n.H, Oito(n)), null, fator, a => { var (w, h, v) = Ler(a, 4); f = fotos.Guardar(new Imagem(w, h, v, null, t), fotos.De(chave)); }, anda, t); return (f, cpu);
        }, t);
    }
}
