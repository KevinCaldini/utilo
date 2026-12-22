# Gera os logos do pacote do menu novo (package/Assets) a partir do desenho vetorial do Utilo (src/Utilo/Assets/utilo.svg):
# cada tamanho é desenhado de novo com 8x de sobreamostragem e reduzido com Lanczos, em RGBA de 32 bits com alfa reto
# (sem paleta, sem máscara de 1 bit, sem fundo para recortar). O ícone do submenu "Utilo" em si vem do Utilo.exe.
import sys
from PIL import Image, ImageDraw

def grad(w, h, c0, c1):
    g = Image.new("RGBA", (w, h))
    d = ImageDraw.Draw(g)
    for i in range(w + h):
        t = i / max(1, w + h - 1)
        c = tuple(int(c0[k] + (c1[k] - c0[k]) * t) for k in range(3)) + (255,)
        d.line([(i, 0), (0, i)], fill=c)   # gradiente na diagonal, como no SVG
    return g

def bloco(lado, raio, c0, c1, ang=0):
    m = Image.new("L", (lado, lado), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, lado - 1, lado - 1], radius=raio, fill=255)
    b = Image.new("RGBA", (lado, lado), (0, 0, 0, 0))
    b.paste(grad(lado, lado, c0, c1), (0, 0), m)
    return b.rotate(-ang, resample=Image.BICUBIC, expand=True) if ang else b

CINZA = ((0xC9, 0xD3, 0xE0), (0x8C, 0x9B, 0xB0))
AZUL = ((0x9A, 0xD7, 0xFF), (0x2F, 0x82, 0xE6))

def desenhar(n):
    s = 8; N = n * s
    k = N / 256
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    lado = round(88 * k); raio = round(22 * k)
    for x, y in ((28, 40), (28, 140), (128, 140)):
        img.alpha_composite(bloco(lado, raio, *CINZA), (round(x * k), round(y * k)))
    az = bloco(lado, raio, *AZUL, ang=14)
    cx, cy = round(190 * k), round(66 * k)
    img.alpha_composite(az, (cx - az.size[0] // 2, cy - az.size[1] // 2))
    return img.resize((n, n), Image.LANCZOS)

out = sys.argv[1]
for n in (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256):
    im = desenhar(n)
    for suf in ("", "_altform-unplated", "_altform-lightunplated"):
        im.save(f"{out}/Square44x44Logo.targetsize-{n}{suf}.png")
desenhar(44).save(f"{out}/Square44x44Logo.png")
desenhar(150).save(f"{out}/Square150x150Logo.png")
desenhar(50).save(f"{out}/StoreLogo.png")
