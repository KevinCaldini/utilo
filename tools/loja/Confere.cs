// Confere a cor da luz de fundo da Loja e o formato das descrições do catálogo: dotnet run --project tools/loja/confere.csproj
using System.Text.Json;
using Utilo;

// -- cores: refaz src/Utilo/VideoColors.txt, a luz de Recomendados: por segundo de cada prévia, a cor da esquerda, do meio e da direita. Pede o ffmpeg
if (args is ["cores"])
{
    const int W = 48, H = 27;
    var saida = new List<string>();
    foreach (var mp4 in Directory.GetFiles("installer/videos", "*.mp4").Order(StringComparer.Ordinal))
    {
        string id = Path.GetFileNameWithoutExtension(mp4);
        if (id.EndsWith("-tutorial")) continue;
        var pr = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg", ["-v", "error", "-i", mp4, "-vf", $"fps=1,scale={W}:{H}", "-f", "rawvideo", "-pix_fmt", "bgra", "-"]) { RedirectStandardOutput = true })!;
        var tudo = new MemoryStream(); pr.StandardOutput.BaseStream.CopyTo(tudo); pr.WaitForExit();
        if (pr.ExitCode != 0) throw new Exception("ffmpeg: " + mp4);
        var px = tudo.ToArray();
        // parte sem cor nenhuma (uma janela cinza) usa a do quadro inteiro, e o quadro cinza, a do segundo anterior
        (byte r, byte g, byte b)? antes = CorDoVideo.Dominante(px, true);
        if (antes == null) continue;
        var tempos = new List<string>();
        for (int q = 0; q + W * H * 4 <= px.Length; q += W * H * 4)
        {
            var quadro = px[q..(q + W * H * 4)];
            antes = CorDoVideo.Dominante(quadro, true) ?? antes;
            tempos.Add(string.Join('/', Enumerable.Range(0, 3).Select(parte =>
            {
                var c = CorDoVideo.Dominante(quadro.Chunk(4).Where((_, i) => i % W * 3 / W == parte).SelectMany(x => x).ToArray(), true) ?? antes.Value;
                return $"{c.r:X2}{c.g:X2}{c.b:X2}";
            })));
        }
        saida.Add(id + " " + string.Join(' ', tempos));
    }
    File.WriteAllText("src/Utilo/VideoColors.txt", string.Join('\n', saida) + "\n");
    Console.WriteLine(saida.Count + " vídeos.");
    return 0;
}

int falhas = 0;
void Ok(bool certo, string oQue) { if (!certo) { falhas++; Console.WriteLine("FALHOU: " + oQue); } }
byte[] Tela(params (int n, byte r, byte g, byte b)[] partes) =>
    partes.SelectMany(p => Enumerable.Repeat(new[] { p.b, p.g, p.r, (byte)255 }, p.n)).SelectMany(x => x).ToArray();

Ok(CorDoVideo.Dominante(Tela((60, 20, 20, 20), (40, 240, 240, 240))) == null, "só cinza não tem cor");
Ok(CorDoVideo.Dominante([]) == null, "imagem vazia não tem cor");
var azul = CorDoVideo.Dominante(Tela((70, 30, 30, 30), (20, 20, 80, 220), (10, 220, 40, 40)));
Ok(azul is { } a && a.b > a.g && a.g > a.r, "o azul ganha do cinza e do pouco vermelho");
var vermelho = CorDoVideo.Dominante(Tela((50, 255, 0, 10), (50, 255, 10, 0)));
Ok(vermelho is { } v && v.r > v.g + 60 && v.r < 220, "vermelho puro (dos dois lados do zero) sai acalmado");

using var doc = JsonDocument.Parse(typeof(CorDoVideo).Assembly.GetManifestResourceStream("catalogo.json")!);
foreach (var app in doc.RootElement.GetProperty("extensoes").EnumerateArray())
{
    string id = app.GetProperty("id").GetString()!, texto = app.GetProperty("detalhes").GetString()!;
    var linhas = texto.Split('\n');
    int topicos = linhas.Count(l => l.StartsWith("• "));
    Ok(!linhas[0].StartsWith('•') && topicos >= 2, id + ": uma frase e pelo menos dois tópicos");
    Ok(linhas.All(l => l.Trim() == l && l.Length > 2), id + ": linha vazia ou com espaço sobrando");
}
Console.WriteLine(falhas == 0 ? "Tudo certo." : falhas + " falha(s).");
return falhas;
