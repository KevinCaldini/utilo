namespace Utilo.Addons.Record
{
    /// <summary>
    /// Os programas da placa. Tudo é um retângulo: "Ret" diz onde ele fica (frações do alvo), "Uv" que pedaço da imagem usa e "Tam" os tamanhos em
    /// pixels do retângulo e da imagem. As máscaras da webcam são contas, não figuras: ficam nítidas em qualquer tamanho.
    /// </summary>
    static class Sombreadores
    {
        public const string Fonte = @"
cbuffer P : register(b0) { float4 Ret; float4 Uv; float4 Tam; float4 A; float4 B; float4 C; };
Texture2D T0 : register(t0); Texture2D T1 : register(t1); SamplerState S : register(s0);
struct V { float4 p : SV_Position; float2 uv : TEXCOORD0; float2 l : TEXCOORD1; };

V Vs(uint i : SV_VertexID)
{
    V o; float2 c = float2(i & 1, i >> 1); float2 q = Ret.xy + c * Ret.zw;
    o.p = float4(q.x * 2 - 1, 1 - q.y * 2, 0, 1); o.uv = Uv.xy + c * Uv.zw; o.l = c; return o;
}

// aumentando (2K e 4K a partir de uma tela menor, zoom): curva cúbica de Catmull-Rom em nove leituras. As letras ficam nítidas, sem o borrão da média comum. A leitura
// nunca sai do pedaço pedido
float4 Aumentar(Texture2D t, float2 uv, float2 tam)
{
    float2 p = uv * tam, m = floor(p - 0.5) + 0.5, f = p - m;
    float2 w0 = f * (-0.5 + f * (1 - 0.5 * f)), w1 = 1 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f), w12 = w1 + w2;
    float2 lo = min(Uv.xy, Uv.xy + Uv.zw) + 0.5 / tam, hi = max(Uv.xy, Uv.xy + Uv.zw) - 0.5 / tam;
    float2 a = clamp((m - 1) / tam, lo, hi), b = clamp((m + w2 / w12) / tam, lo, hi), d = clamp((m + 2) / tam, lo, hi);
    float4 s = (t.SampleLevel(S, float2(a.x, a.y), 0) * w0.x + t.SampleLevel(S, float2(b.x, a.y), 0) * w12.x + t.SampleLevel(S, float2(d.x, a.y), 0) * w3.x) * w0.y;
    s += (t.SampleLevel(S, float2(a.x, b.y), 0) * w0.x + t.SampleLevel(S, float2(b.x, b.y), 0) * w12.x + t.SampleLevel(S, float2(d.x, b.y), 0) * w3.x) * w12.y;
    s += (t.SampleLevel(S, float2(a.x, d.y), 0) * w0.x + t.SampleLevel(S, float2(b.x, d.y), 0) * w12.x + t.SampleLevel(S, float2(d.x, d.y), 0) * w3.x) * w3.y;
    return saturate(s);
}

// diminuindo, uma leitura só perderia linhas finas e letras: lê a área inteira que cai no pixel
float4 Ler(Texture2D t, float2 uv, float2 tam)
{
    float2 dx = ddx(uv), dy = ddy(uv); float f = max(length(dx * tam), length(dy * tam));
    if (f < 0.95) return Aumentar(t, uv, tam);
    if (f <= 1.05) return t.SampleLevel(S, uv, 0);
    int n = f < 2.05 ? 2 : f < 4.2 ? 3 : 4; float4 s = 0;
    [loop] for (int y = 0; y < n; y++) [loop] for (int x = 0; x < n; x++)
        s += t.SampleLevel(S, uv + dx * ((x + 0.5) / n - 0.5) + dy * ((y + 0.5) / n - 0.5), 0);
    return s / (n * n);
}

// cosseno e seno de um ângulo somado a outro: as ondas saem de multiplicações, sem calcular ângulo nenhum por ponto
float2 Vezes(float2 a, float2 b) { return float2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x); }
float2 Girar(float2 a, float por) { return Vezes(a, float2(cos(por), sin(por))); }

float Forma(float2 l, float2 tam, int forma, float raio)
{
    float2 p = (l - 0.5) * tam, m = tam * 0.5;
    if (forma == 1) return length(p) - min(m.x, m.y);
    if (forma == 2) { float2 q = abs(p) - (m - raio); return length(max(q, 0)) + min(max(q.x, q.y), 0) - raio; }
    if (forma == 3)
    {
        const float3 k = float3(-0.866025404, 0.5, 0.577350269); float r = min(m.x * 0.9, m.y * 0.8660254) - raio; p = abs(p);
        p -= 2 * min(dot(k.xy, p), 0) * k.xy; p -= float2(clamp(p.x, -k.z * r, k.z * r), r); return length(p) * sign(p.y) - raio;
    }
    if (forma >= 4)
    {
        // as orgânicas: um círculo com ondas somadas (os números são os de Formas.Raio, no Contract.cs). A inclinação corrige a distância, para a borda
        // ter a mesma espessura e a mesma suavidade em toda a volta
        float2 q = p / m; float n = length(q), f, g; float2 a = n > 1e-4 ? q / n : float2(1, 0), a2 = Vezes(a, a), a3 = Vezes(a2, a), a4 = Vezes(a2, a2);
        if (forma == 4)
        {
            float2 x = Girar(a2, 0.6), y = Girar(a3, -0.9), z = Girar(Vezes(a4, a), 1.7);
            f = (1 + 0.075 * x.x + 0.07 * y.x + 0.02 * z.x) / 1.15; g = -(0.15 * x.y + 0.21 * y.y + 0.1 * z.y) / 1.15;
        }
        else if (forma == 5)
        {
            float2 x = Girar(a2, -0.8), y = Girar(a3, 0.7), z = Girar(a4, 0.35);
            f = (1 + 0.05 * x.x + 0.055 * y.x + 0.05 * z.x) / 1.135; g = -(0.1 * x.y + 0.165 * y.y + 0.2 * z.y) / 1.135;
        }
        else { float2 x = Vezes(Vezes(a4, a4), a); f = (1 + 0.045 * x.x) / 1.045; g = -0.405 * x.y / 1.045; }
        return (n - f) * min(m.x, m.y) / sqrt(1 + g * g / (f * f));
    }
    return -1e4;
}

// A: opacidade, forma, raio, usa a máscara em T1; B: cor da borda; C.x: largura da borda
float4 PsImagem(V i) : SV_Target
{
    float4 c = Ler(T0, i.uv, Tam.zw); float d = Forma(i.l, Tam.xy, (int)A.y, A.z);
    if (A.w > 0.5) c.a *= T1.SampleLevel(S, i.l, 0).r;
    if (C.x > 0) c.rgb = lerp(c.rgb, B.rgb, saturate(d + C.x + 0.5) * B.a);
    c.a *= A.x * saturate(0.5 - d); return c;
}
float4 PsOpaca(V i) : SV_Target { return float4(Ler(T0, i.uv, Tam.zw).rgb, 1); }

// diminui num eixo só, com a curva cúbica esticada pela redução: cada ponto lê tudo o que cai nele, e as bordas das letras continuam firmes. A.xy: o eixo, A.z: quantas vezes
// diminui, B.xy: a primeira e a última leitura que valem
float4 PsEixo(V i) : SV_Target
{
    float2 tam = Tam.zw; float p = dot(i.uv * tam, A.xy), f = max(A.z, 1), c = floor(p - 0.5) + 0.5, t = 0; float3 s = 0; int n = min(24, (int)ceil(2 * f));
    [loop] for (int k = -n; k <= n; k++)
    {
        float q = c + k, x = abs(q - p) / f; if (x >= 2) continue;
        float w = x < 1 ? 1 + x * x * (1.5 * x - 2.5) : 2 + x * (-4 + x * (2.5 - 0.5 * x));
        s += T0.SampleLevel(S, i.uv * (1 - A.xy) + A.xy * clamp(q, B.x, B.y) / tam, 0).rgb * w; t += w;
    }
    return float4(s / t, 1);
}

// um passo do desfoque; A.xy: direção em frações, A.z: raio em leituras
float4 PsBorrar(V i) : SV_Target
{
    float4 s = 0; float t = 0; int r = (int)A.z;
    [loop] for (int k = -r; k <= r; k++) { float w = exp(-3.0 * k * k / (float)(r * r + 1)); s += T0.SampleLevel(S, i.uv + A.xy * k, 0) * w; t += w; }
    return s / t;
}

// destaque do cursor: A: x opacidade, z largura do anel em px, w quanto a borda cresce (0,5: o disco cheio até a medida); B: cor
float4 PsDisco(V i) : SV_Target
{
    float r = Tam.x * 0.5, d = length((i.l - 0.5) * Tam.xy); float a = A.z > 0 ? saturate(A.z * 0.5 + 0.5 - abs(d - (r - A.z))) : saturate(r - d + A.w);
    return float4(B.rgb, a * A.x * B.a);
}

// o ícone de gravador: um retângulo de cantos redondos. A: x opacidade, z raio; B: cor
float4 PsBloco(V i) : SV_Target { return float4(B.rgb, B.a * A.x * saturate(0.5 - Forma(i.l, Tam.xy, 2, A.z))); }

// trocas de cena: T0 a que sai, T1 a que entra; A.x: andamento, A.y: qual, A.z: largura/altura
float3 Vidro(Texture2D t, float2 uv, float r)
{
    float3 s = t.SampleLevel(S, uv, 0).rgb; float g = 2.39996; const int N = 28;
    [loop] for (int k = 1; k <= N; k++) { float q = sqrt(k / (float)N) * r; float a = k * g; s += t.SampleLevel(S, uv + float2(cos(a), sin(a) * A.z) * q, 0).rgb; }
    return s / (N + 1);
}
float3 Zoom(Texture2D t, float2 uv, float z, float forca)
{
    float3 s = 0; float2 p = (uv - 0.5) / z; const int N = 8;
    [loop] for (int k = 0; k < N; k++) s += t.SampleLevel(S, p * (1 - forca * k / N) + 0.5, 0).rgb;
    return s / N;
}
// a Suave: o mesmo desfoque, curto e com menos leituras
float3 Macio(Texture2D t, float2 uv, float z, float r)
{
    float2 p = (uv - 0.5) / z + 0.5; float3 s = t.SampleLevel(S, p, 0).rgb; const int N = 12;
    [loop] for (int k = 1; k <= N; k++) { float q = sqrt(k / (float)N) * r; float a = k * 2.39996; s += t.SampleLevel(S, p + float2(cos(a), sin(a) * A.z) * q, 0).rgb; }
    return s / (N + 1);
}
float4 PsTroca(V i) : SV_Target
{
    float t = A.x; int q = (int)A.y; float2 uv = i.uv; float e = t * t * (3 - 2 * t); float3 c;
    if (q == 1)
    {
        float k = 1 - pow(1 - t, 3); float x = uv.x + k;
        c = x < 1 ? T0.SampleLevel(S, float2(x, uv.y), 0).rgb : T1.SampleLevel(S, float2(x - 1, uv.y), 0).rgb;
        c *= 1 - 0.28 * exp(-abs(x - 1) * 26) * sin(3.14159 * t);
    }
    else if (q == 2) { float r = sin(3.14159 * t) * 0.045; c = lerp(Vidro(T0, uv, r), Vidro(T1, uv, r), e) + 0.05 * sin(3.14159 * t); }
    else if (q == 3) { float f = sin(3.14159 * t) * 0.12; c = lerp(Zoom(T0, uv, 1 + 0.35 * e, f), Zoom(T1, uv, 1.35 - 0.35 * e, f), smoothstep(0.35, 0.65, t)); }
    else
    {
        // só misturar as duas não se vê quando elas são quase iguais (a mesma tela, com e sem webcam): a imagem também amacia, escurece um pouco e assenta
        float f = sin(3.14159 * t);
        c = lerp(Macio(T0, uv, 1 + 0.025 * e, f * 0.009), Macio(T1, uv, 1.025 - 0.025 * e, f * 0.009), e) * (1 - 0.2 * f);
    }
    return float4(c, 1);
}

// de RGB para o que o codificador lê; A: pesos do vermelho e do azul, B: escala e base do brilho, C: escala da cor
float Luz(float3 c) { return dot(c, float3(A.x, 1 - A.x - A.y, A.y)); }
float PsY(V i) : SV_Target { return Luz(T0.SampleLevel(S, i.uv, 0).rgb) * B.x + B.y; }
float2 PsUV(V i) : SV_Target
{
    float3 c = T0.SampleLevel(S, i.uv, 0).rgb; float y = Luz(c);
    return float2((c.b - y) / (2 * (1 - A.y)), (c.r - y) / (2 * (1 - A.x))) * C.x + 0.50196;
}

// só para os testes: barras que andam, um relógio e um clarão a cada segundo; A.x: segundos
float4 PsTeste(V i) : SV_Target
{
    float t = A.x; float2 uv = i.l; float s = frac(t);
    if (uv.y > 0.8) return s < 0.1 ? float4(1, 1, 1, 1) : float4(0, 0, 0, 1);
    float3 c = 0.5 + 0.5 * cos(6.2831 * (uv.x + float3(0, 0.33, 0.67)) + t); c *= frac(uv.x * 10 - t) < 0.5 ? 1 : 0.6;
    if (abs(uv.x - s) < 0.004) c = 1;
    return float4(c, 1);
}
";
    }
}
