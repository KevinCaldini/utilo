# Gera installer/pasta-utilo.ico: pasta no estilo do Windows 11 com o bloco azul do Utilo, desenhada em cada tamanho
# (16, 20, 24, 32, 48, 64, 256) para ficar nítida no menu Novo, na área de trabalho e no Explorer.
import sys
from PIL import Image, ImageDraw

def grad(w, h, c0, c1):
    g = Image.new("RGBA", (w, h))
    for y in range(h):
        t = y / max(1, h - 1)
        g.paste(tuple(int(c0[i] + (c1[i] - c0[i]) * t) for i in range(4)), (0, y, w, y + 1))
    return g

def desenhar(n):
    s = 8                       # supersampling
    N = n * s
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    def R(v): return int(round(v * N / 256))
    # aba de trás
    back = Image.new("L", (N, N), 0); d = ImageDraw.Draw(back)
    d.rounded_rectangle([R(16), R(44), R(240), R(220)], radius=R(18), fill=255)
    d.rounded_rectangle([R(16), R(36), R(112), R(80)], radius=R(16), fill=255)
    img.paste(grad(N, N, (224, 168, 40, 255), (196, 136, 20, 255)), (0, 0), back)
    # frente
    front = Image.new("L", (N, N), 0); d = ImageDraw.Draw(front)
    d.rounded_rectangle([R(16), R(78), R(240), R(220)], radius=R(18), fill=255)
    img.paste(grad(N, N, (255, 214, 102, 255), (246, 182, 52, 255)), (0, 0), front)
    # bloco azul do Utilo (girado como no logo)
    t = Image.new("RGBA", (R(104), R(104)), (0, 0, 0, 0)); td = ImageDraw.Draw(t)
    tm = Image.new("L", t.size, 0); ImageDraw.Draw(tm).rounded_rectangle([0, 0, t.size[0] - 1, t.size[1] - 1], radius=R(26), fill=255)
    t.paste(grad(t.size[0], t.size[1], (154, 215, 255, 255), (47, 130, 230, 255)), (0, 0), tm)
    t = t.rotate(-14, resample=Image.BICUBIC, expand=True)
    img.alpha_composite(t, (R(150) - t.size[0] // 2, R(150) - t.size[1] // 2))
    return img.resize((n, n), Image.LANCZOS)

tam = [16, 20, 24, 32, 48, 64, 256]
imgs = [desenhar(n) for n in tam]
imgs[-1].save(sys.argv[1], format="ICO", sizes=[(n, n) for n in tam], append_images=imgs[:-1])
