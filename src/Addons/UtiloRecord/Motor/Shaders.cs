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

// diminuindo, uma leitura só perderia linhas finas e letras: lê a área inteira que cai no pixel
float4 Ler(Texture2D t, float2 uv, float2 tam)
{
    float2 dx = ddx(uv), dy = ddy(uv); float f = max(length(dx * tam), length(dy * tam));
    if (f <= 1.05) return t.SampleLevel(S, uv, 0);
    int n = f < 2.05 ? 2 : f < 4.2 ? 3 : 4; float4 s = 0;
    [loop] for (int y = 0; y < n; y++) [loop] for (int x = 0; x < n; x++)
        s += t.SampleLevel(S, uv + dx * ((x + 0.5) / n - 0.5) + dy * ((y + 0.5) / n - 0.5), 0);
    return s / (n * n);
}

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

// um passo do desfoque; A.xy: direção em frações, A.z: raio em leituras
float4 PsBorrar(V i) : SV_Target
{
    float4 s = 0; float t = 0; int r = (int)A.z;
    [loop] for (int k = -r; k <= r; k++) { float w = exp(-3.0 * k * k / (float)(r * r + 1)); s += T0.SampleLevel(S, i.uv + A.xy * k, 0) * w; t += w; }
    return s / t;
}

// destaque do cursor: A: x opacidade, y parte cheia (0 a 1), z largura do anel em px; B: cor
float4 PsDisco(V i) : SV_Target
{
    float r = Tam.x * 0.5, d = length((i.l - 0.5) * Tam.xy); float a = A.z > 0 ? saturate(A.z * 0.5 + 0.5 - abs(d - (r - A.z))) : saturate(r - d);
    return float4(B.rgb, a * A.x * B.a);
}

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
    else c = lerp(T0.SampleLevel(S, uv, 0).rgb, T1.SampleLevel(S, uv, 0).rgb, e);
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
