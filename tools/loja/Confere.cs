// Confere a cor da luz de fundo da Loja e o formato das descrições do catálogo: dotnet run --project tools/loja/confere.csproj
using System.Text.Json;
using Utilo;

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
