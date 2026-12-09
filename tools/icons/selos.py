# Gera os selos de nota (canto inferior esquerdo) em cada cor: installer/nota-overlay-<cor>.ico
from PIL import Image, ImageDraw
import sys, os
CORES = {"amarelo": (0xFC, 0xD3, 0x4D), "azul": (0x4C, 0xC2, 0xFF), "verde": (0x6C, 0xCB, 0x5F), "vermelho": (0xFF, 0x7A, 0x7A), "roxo": (0xC9, 0xA0, 0xFF)}
out = sys.argv[1]

def selo(size, rgb):
    S = 8  # desenha grande e reduz (bordas suaves)
    W = size * S
    im = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    frac = 0.40 if size <= 16 else 0.36
    b = round(W * frac)
    x0, y1 = round(W * 0.02), W - round(W * 0.02)
    x1, y0 = x0 + b, y1 - b
    r = b * 0.18
    fold = b * 0.30
    o = max(S, round(b * 0.07))  # contorno escuro para aparecer em qualquer fundo
    dark = (30, 30, 30, 235)
    d.rounded_rectangle([x0, y0, x1, y1], r, fill=dark)
    d.rounded_rectangle([x0 + o, y0 + o, x1 - o, y1 - o], max(1, r - o), fill=rgb + (255,))
    # canto dobrado embaixo à direita
    d.polygon([(x1 - o - fold, y1 - o), (x1 - o, y1 - o - fold), (x1 - o, y1 - o)], fill=dark)
    sh = tuple(int(c * 0.78) for c in rgb) + (255,)
    d.polygon([(x1 - o - fold, y1 - o), (x1 - o - fold, y1 - o - fold), (x1 - o, y1 - o - fold)], fill=sh)
    if size >= 24:  # linhas do texto
        lw = max(S, round(b * 0.09))
        lx0 = x0 + o + b * 0.16
        for k, ln in ((0.30, 0.62), (0.50, 0.40)):
            yy = y0 + b * k
            d.rounded_rectangle([lx0, yy, lx0 + b * ln, yy + lw], lw / 2, fill=(40, 40, 40, 200))
    return im.resize((size, size), Image.LANCZOS)

for nome, rgb in CORES.items():
    imgs = [selo(s, rgb) for s in (16, 24, 32, 48, 64, 256)]
    imgs[-1].save(os.path.join(out, f"nota-overlay-{nome}.ico"), sizes=[(s, s) for s in (16, 24, 32, 48, 64, 256)], append_images=imgs[:-1])
