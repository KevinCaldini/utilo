import re, sys
sys.path.insert(0,'/tmp/trace')
from preview import parse, render, LIGHT, DARK
st = {s['h'][1]: s for s in parse(open('/tmp/trace/formas.txt').read())}
R = ["Arrow","Hand","Wait","IBeam","SizeAll","Crosshair"]
R2 = ["SizeAll","SizeNWSE","SizeNESW","SizeNS","SizeWE","UpArrow"]
def row(title, sid, pal, size=72, roles=None):
    roles = roles or R
    bg = "#20262E" if pal is LIGHT else "#E9ECF1"
    cells = "".join(render(st[sid], r, pal).replace("{W}", str(size)) for r in roles)
    return f'<div class="row"><div class="t">{title}</div><div class="cells" style="background:{bg}">{cells}</div></div>'
def scaled(sid, pal, k, px):
    svg = render(st[sid], "Arrow", pal).replace("{W}", str(px))
    svg = svg.replace('<g filter', f'<g transform="translate(4 3) scale({k}) translate(-4 -3)"><g filter', 1).replace('</svg>', '</g></svg>')
    return svg
sizes = ""
for lab, k in [("Pequeno", 0.76), ("Médio", 0.88), ("Grande (atual)", 1.0)]:
    sizes += f'<div class="sz"><div class="cells" style="background:#20262E">{scaled("conceito", LIGHT, k, 32)}{scaled("conceito", LIGHT, k, 48)}{scaled("origami", LIGHT, k, 32)}{scaled("origami", LIGHT, k, 48)}</div><span>{lab}</span></div>'
html = f'''<html><head><meta charset="utf-8"><style>
body{{margin:0;padding:22px;background:#1C2128;font-family:"Segoe UI Variable","Segoe UI",Inter,sans-serif;color:#E8EBEF;width:1000px}}
h2{{font-size:16px;font-weight:600;margin:18px 0 8px}} .row{{display:flex;align-items:center;gap:14px;margin:6px 0}}
.t{{width:250px;font-size:13px;color:#C9CFD7}} .cells{{display:flex;gap:10px;padding:8px 12px;border-radius:8px;align-items:center}}
.hot{{display:none}} .szs{{display:flex;gap:16px}} .sz{{display:flex;flex-direction:column;align-items:center;gap:6px;font-size:12.5px;color:#C9CFD7}}
</style></head><body>
<h2>Argila: igual à referência (branca e fofa, sombra para fora)</h2>
{row("Argila", "argila", LIGHT)}
<h2>Dardo: mão refeita, LED no centro da seta, anel vazado</h2>
{row("Dardo · claro (Windows escuro)", "dardo", LIGHT)}{row("Dardo · escuro (Windows claro)", "dardo", DARK)}
<h2>Dois Tons: ponta mais fechada</h2>
{row("Dois Tons", "doistons", LIGHT)}
<h2>Conceito Utilo: setas de redimensionar soltas, sem linhas cruzando</h2>
{row("Conceito · claro", "conceito", LIGHT, roles=R2)}{row("Conceito · escuro", "conceito", DARK, roles=R2)}
<h2>Tamanho escolhido na extensão (tamanho real na tela, a 100% e 150%)</h2>
<div class="szs">{sizes}</div>
</body></html>'''
open('/tmp/trace/idea.html','w').write(html)
