// Confere, sem nenhum controle ligado, as contas e os leitores do Utilo Gamepad: dotnet run --project tools/gamepad/confere.csproj
using System.Buffers.Binary;
using Utilo.Addons.Gamepad;

int erros = 0, feitos = 0;
void E(bool ok, string o) { feitos++; if (!ok) { erros++; Console.WriteLine("ERRADO: " + o); } }
bool P(double a, double b) => Math.Abs(a - b) < 0.011;

// ---- folgas e curva ----
var reto = new Analogico { Interna = 10, Externa = 5, Curva = 50 };
E(StickMath.Tratar(0.07f, 0.05f, reto) == (0, 0), "desvio dentro da folga vira zero");
E(P(StickMath.Tratar(0.96f, 0, reto).X, 1), "fim do curso com a folga externa");
var (dx, dy) = StickMath.Tratar(0.3f, 0.4f, reto); E(P(dx / dy, 0.75), "a folga não muda o sentido");
E(StickMath.Tratar(1, 1, reto) is var (cx, cy) && P(Math.Sqrt(cx * cx + cy * cy), 1), "na diagonal não passa de 1");
E(StickMath.Curva(0.5, 20) < 0.5 && StickMath.Curva(0.5, 80) > 0.5 && P(StickMath.Curva(0.5, 50), 0.5), "curva");
for (int i = 0; i <= 100; i += 10) for (int e = 0; e <= 100; e += 10)
{
    double antes = -1;
    for (float v = 0; v <= 1; v += 0.01f) { double r = StickMath.Tratar(v, 0, reto with { Interna = i, Externa = e }).X; E(r >= antes && r is >= 0 and <= 1.0001 && !double.IsNaN(r), $"folgas {i}/{e} em {v}"); antes = r; }
}
E(StickMath.Gatilho(0.1, 10) == 0 && P(StickMath.Gatilho(1, 10), 1) && P(StickMath.Gatilho(0.55, 10), 0.5), "gatilho");

// ---- PlayStation ----
foreach (bool ds5 in new[] { true, false }) foreach (bool bt in new[] { true, false })
{
    int c = ds5 ? bt ? 2 : 1 : bt ? 3 : 1, bot = ds5 ? 7 : 4, gat = ds5 ? 4 : 7;
    var r = new byte[78]; r[0] = (byte)(bt ? ds5 ? 0x31 : 0x11 : 1);
    (r[c], r[c + 1], r[c + 2], r[c + 3]) = (255, 0, 0, 128); (r[c + gat], r[c + gat + 1]) = (255, 128);
    r[c + bot] = 0x21; r[c + bot + 1] = 0x21; r[c + bot + 2] = 1;
    if (ds5) r[c + 52] = 0x17; else r[c + 29] = 0x17;
    var l = new Leitura(); var b = new Bateria(); string q = $"ds5={ds5} bt={bt} ";
    E(PlayStation.Ler(r, ds5, bt, ref l, ref b), q + "lê");
    E(l.Lx == 1 && l.Ly == 1 && l.Rx == -1 && l.Ry == 0, q + "analógicos"); E(l.Lt == 1 && P(l.Rt, 0.5), q + "gatilhos");
    E(l.Tem(Botao.A) && l.Tem(Botao.Cima) && l.Tem(Botao.Direita) && l.Tem(Botao.LB) && l.Tem(Botao.Menu) && l.Tem(Botao.Guia) && !l.Tem(Botao.B) && !l.Tem(Botao.Baixo), q + "botões");
    E(b == new Bateria(75, true), q + "bateria " + b);
    E(!PlayStation.Ler(r.AsSpan(0, 9), ds5, bt, ref l, ref b), q + "relatório cortado é recusado");
    var s = PlayStation.Saida(ds5, bt, 200, 100, (1, 2, 3), 5, true);
    E(s.Length == (bt ? 78 : ds5 ? 48 : 32) && s.AsSpan().IndexOf(new byte[] { 1, 2, 3 }) == (bt ? 3 : 1) + (ds5 ? 44 : 5) && s.AsSpan().IndexOf(new byte[] { 100, 200 }) > 0, q + "saída");
    if (bt) E(BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(74)) == PlayStation.Crc(0xA2, s.AsSpan(0, 74)), q + "soma de conferência");
}
E(PlayStation.Crc((byte)'1', "23456789"u8) == 0xCBF43926, "CRC-32 contra o valor de referência");

// ---- Switch Pro ----
{
    var r = new byte[49]; r[0] = 0x30; r[2] = 0x90; r[3] = 0x04; r[4] = 2; r[5] = 0x82; int x = 3500, y = 2000;
    r[6] = (byte)x; r[7] = (byte)(x >> 8 | y << 4); r[8] = (byte)(y >> 4); r[9] = (byte)y; r[10] = (byte)(y >> 8 | y << 4); r[11] = (byte)(y >> 4);
    var l = new Leitura(); var b = new Bateria();
    E(SwitchPro.Ler(r, ref l, ref b) && l.Lx == 1 && l.Ly == 0 && l.Rx == 0 && l.Tem(Botao.A) && l.Tem(Botao.Menu) && l.Tem(Botao.Cima) && l.Lt == 1 && b == new Bateria(100, true), "Switch Pro");
}

// ---- lista de controles comuns ----
{
    var m = MapaGenerico.De(0xFFFF, 0xFFFF); var b = new bool[16]; b[1] = true;
    var l = m.Traduzir(b, [0.5f, -1, 0, 0], [1]);
    E(l.Tem(Botao.A) && !l.Tem(Botao.B) && P(l.Lx, 0.5) && l.Ly == 1 && l.Tem(Botao.Cima), "modelo fora da lista usa a ordem comum");
    int n = 0;
    foreach (var linha in File.ReadLines(args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "../../../../../src/Addons/UtiloGamepad/Assets/gamecontrollerdb.txt")))
    {
        if (linha.Length < 34 || linha[0] == '#') continue;
        n++; var g = MapaGenerico.Ler(linha);
        E(g.Nome != null, linha);
        E(g.Traduzir(new bool[32], new float[8], new int[2]).Botoes == 0, "botão preso com tudo solto: " + linha);
        g.Traduzir([], [], []);
    }
    E(n > 500, "lista inteira");
}

// ---- o que vem do disco ----
var mau = new Perfil { Nome = "  ", Vibracao = 900, Esquerdo = null, Mapa = new() { [(Botao)99] = new(), [Botao.A] = new() { Tecla = 9999 }, [Botao.B] = new() { Tipo = TipoDeAcao.Tecla, Tecla = 65 } } };
mau.Conferir(); E(mau.Nome == "Perfil" && mau.Vibracao == 100 && mau.Esquerdo != null && mau.Mapa.Count == 1 && mau.Remapeia, "perfil estragado é consertado");

Console.WriteLine($"{feitos - erros} de {feitos} certos");
return erros == 0 ? 0 : 1;
