# Gera os logos do pacote do menu novo (package/Assets): o Windows agrupa os itens do Utilo num submenu "Utilo" e
# desenha o ícone dele a partir do Square44x44Logo, procurando primeiro as versões targetsize-N(_altform-unplated).
import sys
from PIL import Image
ico = Image.open(sys.argv[1]); out = sys.argv[2]
frames = {}
for s in ico.info["sizes"]:
    ico.size = s; ico.load(); frames[s[0]] = ico.copy().convert("RGBA")
def img(n):
    if n in frames: return frames[n]
    base = min((k for k in frames if k >= n), default=max(frames))
    return frames[base].resize((n, n), Image.LANCZOS)
for n in (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256):
    for suf in ("", "_altform-unplated", "_altform-lightunplated"):
        img(n).save(f"{out}/Square44x44Logo.targetsize-{n}{suf}.png")
img(44).save(f"{out}/Square44x44Logo.png")
img(150).save(f"{out}/Square150x150Logo.png")
img(50).save(f"{out}/StoreLogo.png")
