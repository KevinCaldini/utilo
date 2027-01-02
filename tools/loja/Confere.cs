// Confere a cor da luz de fundo da Loja, o formato das descrições do catálogo e a grade do menu rápido: dotnet run --project tools/loja/confere.csproj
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

// a grade do menu rápido: as setas levam ao vizinho certo, a contrária sempre volta, e na beirada não há nenhuma
for (int n = 1; n <= 40; n++)
    foreach (int cabem in new[] { 7, 12, 30 })
    {
        var (cols, rows) = GradeDoMenu.Layout(n, cabem);
        var l = GradeDoMenu.Lugares(n, cols, rows);
        Ok(l.Length == n && l.Distinct().Count() == n && l.All(p => p.x >= 0 && p.x <= cols - 1 && p.y >= 0 && p.y < rows) && cols <= cabem, $"{n} em {cabem}: cada um no seu lugar");
        Ok(l[0].y == rows - 1, $"{n} em {cabem}: o primeiro fica na linha de baixo");
        for (int i = 0; i < n; i++)
            foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                int j = GradeDoMenu.Vizinho(n, rows, i, dx, dy);
                if (j < 0) { Ok(dx == 0 || !l.Any(p => p.y == l[i].y && p.x == l[i].x + dx), $"{n} em {cabem}: falta a seta do {i}"); continue; }
                Ok(l[j].y == l[i].y + dy && (dy == 0 ? l[j].x == l[i].x + dx : Math.Abs(l[j].x - l[i].x) <= 0.5), $"{n} em {cabem}: o vizinho do {i} não encosta nele");
                Ok(GradeDoMenu.Vizinho(n, rows, j, -dx, -dy) == i, $"{n} em {cabem}: a seta contrária não volta do {j} ao {i}");
            }
    }
Ok(GradeDoMenu.Encaixar(["a", "x", "b", "c", "y"], ["c", "a", "b"]).SequenceEqual(["c", "x", "a", "b", "y"]), "os desligados ficam onde estavam");
Console.WriteLine(falhas == 0 ? "Tudo certo." : falhas + " falha(s).");
return falhas;
