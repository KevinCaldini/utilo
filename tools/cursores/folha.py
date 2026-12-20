# Folha v3: silhuetas decalcadas das referências + detalhes posicionados sobre elas
import json, math, sys
sys.path.insert(0, '/tmp/mock')
from gen2 import rpoly, ring_arc, conic_ring, DEFS as DEFS2
V = json.load(open('/tmp/trace/vec.json'))
uid = [0]
def nid(p): uid[0] += 1; return f"{p}{uid[0]}"

def body(d, fill, border, bw, flt=None, extra="", clip_extra=""):
    """Silhueta com borda suave (traço por baixo) + preenchimento + detalhes recortados pela silhueta."""
    cid = nid("c")
    f = f' filter="url(#{flt})"' if flt else ''
    s = f'<clipPath id="{cid}"><path d="{d}" fill-rule="evenodd"/></clipPath>'
    s += f'<g{f}>'
    if bw: s += f'<path d="{d}" fill="{border}" stroke="{border}" stroke-width="{bw*2}" stroke-linejoin="round" fill-rule="evenodd"/>'
    s += f'<path d="{d}" fill="{fill}" fill-rule="evenodd"/>'
    if clip_extra: s += f'<g clip-path="url(#{cid})">{clip_extra}</g>'
    s += '</g>' + extra
    return s

def poly(pts, fill, extra=""):
    return f'<polygon points="{" ".join(f"{x},{y}" for x,y in pts)}" fill="{fill}" stroke="{fill}" stroke-width="0.5" stroke-linejoin="round"{extra}/>'

S = lambda st, r: V[st][r]['sil']

from sym import *
from gen2 import move_shapes, CROSS_D, IBEAM_THIN, P
ARROW_U = rpoly(arrow_pts((19,7),86,0.74), [8,8,3,8])
def gstroke(shapes, fill, border, bw, flt=None, half=None, extra=""):
    def layer(col, w_add):
        o=""
        for sh in shapes:
            if sh[0]=='f': o+=sh[1].replace('/>', f' fill="{col}" stroke="{col}" stroke-width="{w_add*2 if w_add else 0.01}" stroke-linejoin="round"/>')
            else: o+=f'<path d="{sh[1]}" fill="none" stroke="{col}" stroke-width="{sh[2]+w_add*2}" stroke-linecap="round" stroke-linejoin="round"/>'
        return o
    f = f' filter="url(#{flt})"' if flt else ''
    s=f'<g{f}>'+(layer(border,bw) if bw else '')+layer(fill,0)
    if half:
        cid=nid("h"); s+=f'<clipPath id="{cid}"><polygon points="{half[1]}"/></clipPath><g clip-path="url(#{cid})">{layer(half[0],0)}</g>'
    return s+'</g>'+extra
UT_TEXT=[('s', IBEAM_THIN, 5)]
UT_MOVE=move_shapes(5, 14, 2.5)
UT_CROSS=[('s', CROSS_D, 5), ('s', ring_arc(50,50,24,0,359.9), 5)]

def ring(r, w, base, flt=None, extra=""):
    f = f' filter="url(#{flt})"' if flt else ''
    return f'<g{f}><circle cx="50" cy="50" r="{r}" fill="none" stroke="{base}" stroke-width="{w}"/>{extra}</g>'
def arc(r, w, col, a0, a1, extra=''):
    return f'<path d="{ring_arc(50,50,r,a0,a1)}" stroke="{col}" stroke-width="{w}" fill="none"{extra}/>'

STY = []
# ---------- 01 Origami ----------
_T=(17,7); _E=86; _c=(_E*math.cos(A),_E*math.sin(A))
_t,_r,_n,_l = arrow_pts(_T,_E,0.74)
_C = W(_T,0.52*_E,0); _M1 = W(_T,_c[0]*0.5,_c[1]*0.5); _M2 = W(_T,_c[0]*0.5,-_c[1]*0.5)
o_arrow = body(rpoly([_t,_r,_n,_l],[1.6,1.6,1,1.6]), "#E9EBEE", "#9BA2AC", 1.0, "shO2", clip_extra="".join([
    poly([_t,_M1,_C], "#F7F8FA"), poly([_t,_C,_M2], "#E6E9EC"), poly([_M1,_l,_C], "#D7DBE0"),
    poly([_C,_M2,_r], "#CBD0D6"), poly([_C,_l,_n], "#B4BAC2"), poly([_C,_n,_r], "#A2A9B3")]))
o_hand = body(S('origami','hand'), "#E6E9EC", "#9BA2AC", 1.0, "shO2", clip_extra="".join([
    poly([(33,4),(40,4),(40,62),(33,62)], "#F4F5F7"), poly([(40,4),(50,4),(48,46),(40,62)], "#DCE0E4"),
    poly([(48,26),(62,26),(62,46),(48,46)], "#F0F2F4"), poly([(62,30),(74,30),(74,48),(62,47)], "#E6E9EC"), poly([(74,36),(90,36),(90,50),(74,49)], "#CCD1D7"),
    poly([(47,46),(90,48),(80,58),(52,64),(40,60)], "#F1F3F5"),
    poly([(10,46),(24,44),(37,62),(30,72)], "#ECEEF1"), poly([(10,50),(30,72),(40,94),(28,88)], "#C5CAD1"),
    poly([(34,62),(52,64),(50,78),(38,94)], "#DDE0E4"), poly([(52,64),(80,58),(90,70),(65,80),(50,78)], "#E5E8EB"),
    poly([(50,78),(65,80),(80,94),(38,94)], "#B6BCC4"), poly([(65,80),(90,70),(80,94)], "#A5ACB6")]))
o_wait = ring(36, 13, "#A3A9B2", "shO", conic_ring(36, 11, "#F5F6F8", "#D2D6DB", a0=0, sweep=270, steps=48, cap=False) + arc(36, 11, "#9CA3AC", -90, 0)
              + '<circle cx="50" cy="50" r="30.5" fill="none" stroke="#000" stroke-opacity="0.07"/>')
def o_flat(d):
    return gstroke(d, "#F1F3F5", "#A3A9B2", 1.0, "shO", half=("#CED3D9","100,0 100,100 0,100"))
STY.append(("Faceta Geométrica / Origami", "Seta angular facetada, sem cauda, chanfros suaves e contorno cinza translúcido.",
            [o_arrow, o_hand, o_wait, o_flat(UT_TEXT), o_flat(UT_MOVE), o_flat(UT_CROSS)]))

# ---------- 02 Gatinho ----------
def dark_regs(st, r, col):
    regs = V[st][r]['regs']; d = min(regs, key=lambda x: x[2])[1]
    return f'<path d="{d}" fill="{col}" fill-rule="evenodd"/>'
CATF = "url(#catG)"
g_arrow = body(S('gato','arrow'), CATF, "#AEB4BC", 1.0, "shC", clip_extra=dark_regs('gato','arrow','#A2A8B1'))
g_paw = body(S('gato','hand'), CATF, "#AEB4BC", 1.0, "shC", clip_extra=dark_regs('gato','hand','#8E949D'))
g_wait = ring(36, 9.5, "#AEB4BC", "shC", conic_ring(36, 7.6, "#FFFFFF", "#868D97", a0=-60, sweep=335, steps=60, cap=False)
              + f'<circle cx="{50+36*math.cos(math.radians(-60)):.2f}" cy="{50+36*math.sin(math.radians(-60)):.2f}" r="4.4" fill="#C7CBD1"/>')
beans = lambda s: f'<g fill="#9AA0A9" transform="translate(50 50) scale({s}) translate(-50 -50)"><circle cx="50" cy="54" r="6"/><circle cx="42.5" cy="44.5" r="2.7"/><circle cx="50" cy="41.5" r="2.7"/><circle cx="57.5" cy="44.5" r="2.7"/></g>'
STY.append(("Gatinho / Patinha", "Orelhinhas na ponta da seta, link em forma de patinha macia e um rabinho sutil.",
            [g_arrow, g_paw, g_wait, gstroke(UT_TEXT, CATF, "#AEB4BC", 1.0, "shC"),
             gstroke(move_shapes(8,15,4), CATF, "#AEB4BC", 1.0, "shC", extra=beans(0.75)), gstroke([('s', CROSS_D, 7), ('s', ring_arc(50,50,24,0,359.9), 7)], CATF, "#AEB4BC", 1.0, "shC", extra=beans(0.55))]))

# ---------- 03 Dardo Futurista ----------
GLOW = lambda d, w: (f'<g filter="url(#glowB)"><path d="{d}" stroke="#4CC8FF" stroke-width="{w}" stroke-linecap="round" fill="none"/></g>'
                     f'<path d="{d}" stroke="#CFF4FF" stroke-width="{w*0.4}" stroke-linecap="round" fill="none"/>')
_T=(19,8); _E=86
_t,_r,_n,_l = arrow_pts(_T,_E,0.72); _C=W(_T,0.5*_E,0)
d_arrow = body(rpoly([_t,_r,_n,_l],[3.5,3,2,3]), "#46515E", "#151A20", 2.2, "shD", clip_extra="".join([
    poly([_t,_C,_l], "#55616F"), poly([_t,_r,_C], "#4A5562"), poly([_C,_n,_l], "#353D48"), poly([_C,_r,_n], "#262D36"),
    f'<path d="M{_t[0]},{_t[1]} L{_C[0]:.1f},{_C[1]:.1f}" stroke="#1A1F26" stroke-width="1.6"/>',
    f'<path d="M{_C[0]:.1f},{_C[1]:.1f} L{_r[0]:.1f},{_r[1]:.1f} M{_C[0]:.1f},{_C[1]:.1f} L{_l[0]:.1f},{_l[1]:.1f}" stroke="#8FA4BA" stroke-width="1.1" stroke-opacity="0.8"/>']),
    extra=GLOW("M%.1f,%.1f L%.1f,%.1f" % (*W(_T,0.3*_E,3), *W(_T,0.42*_E,3)), 3.6))
d_hand = body(S('dardo','hand'), "url(#dHand)", "#151A20", 2.2, "shD", extra=GLOW("M71,63 Q69,73 67,83", 2.6))
d_wait = ('<g filter="url(#shD)"><circle cx="50" cy="50" r="42" fill="#2A313A" stroke="#151A20" stroke-width="2"/>'
          '<circle cx="50" cy="50" r="27" fill="url(#dDisc)" stroke="#151A20" stroke-width="1.6"/></g>'
          + conic_ring(34, 4.2, "#2E8FD6", "#8FE6FF", a0=-90, sweep=359, steps=60, glow="glowB", cap=False))
def d_flat(d, dot=True):
    return gstroke(d, "#3A444F", "#151A20", 1.8, "shD", half=("#2C343E","100,0 100,100 0,100"), extra=('<g filter="url(#glowB)"><circle cx="50" cy="50" r="3.6" fill="#4CC8FF"/></g><circle cx="50" cy="50" r="1.5" fill="#E0F8FF"/>' if dot else ""))
STY.append(("Dardo Futurista / Stealth", "Dardo sem cauda de asa dividida, ponta arredondada, filete azul aceso e sombra grafite azulada.",
            [d_arrow, d_hand, d_wait, d_flat(UT_TEXT, False), d_flat(UT_MOVE), d_flat(UT_CROSS)]))

# ---------- 04 Dois Tons ----------
_T=(19,6); _E=88; _g=2.4; _c=(_E*math.cos(A),_E*math.sin(A))
_lp=[(3,_g),(_c[0],_c[1]),(0.74*_E,_g)]
duo_left = rpoly(half(_T,_lp),[4,7,3]); duo_wing = rpoly(mirror(_T,_lp),[4,7,3])
_D = W(_T,0.42*_E,0); _N = W(_T,0.74*_E,0)
du_arrow = ('<g filter="url(#shDuo)">'
            f'<path d="M{W(_T,6,0)[0]:.1f},{W(_T,6,0)[1]:.1f} L{W(_T,0.72*_E,0)[0]:.1f},{W(_T,0.72*_E,0)[1]:.1f}" stroke="#2B323B" stroke-width="4.6" stroke-linecap="butt"/>'
            f'<path d="{duo_left}" fill="#B3B9C1" stroke="#B3B9C1" stroke-width="1.6" stroke-linejoin="round"/>'
            f'<path d="{duo_wing}" fill="#B3B9C1" stroke="#B3B9C1" stroke-width="1.6" stroke-linejoin="round"/>'
            f'<path d="{duo_left}" fill="url(#duoL)"/><path d="{duo_wing}" fill="url(#duoW)"/></g>'
            f'<g filter="url(#glowC)"><circle cx="{_D[0]:.1f}" cy="{_D[1]:.1f}" r="10" fill="#2B8EA3"/><circle cx="{_D[0]:.1f}" cy="{_D[1]:.1f}" r="7.6" fill="#5ED8EE"/></g>'
            f'<circle cx="{_D[0]-2:.1f}" cy="{_D[1]-2:.1f}" r="2.6" fill="#D9FAFF" opacity="0.8"/>')
du_hand = body(S('duo','hand'), "url(#duoH)", "#AEB4BC", 1.0, "shDuo")
du_wait = ('<circle cx="50" cy="50" r="37" fill="none" stroke="#7A838F" stroke-opacity="0.55" stroke-width="8"/>'
           + conic_ring(37, 8, "#5A7BEA", "#5FE6C9", a0=40, sweep=230, steps=60, glow="glowC"))
def du_flat(d):
    return gstroke(d, "#F4F5F7", "#AEB4BC", 1.0, "shDuo", half=("#D2D6DC","50,0 100,0 100,100 50,100"),
                extra='<g filter="url(#glowC)"><circle cx="50" cy="50" r="4.6" fill="#5ED8EE"/></g>')
STY.append(("Dois Tons", "Seta em duas peças, clara e cinza, unidas por um ponto ciano; espera em degradê verde-água para azul.",
            [du_arrow, du_hand, du_wait, gstroke(UT_TEXT, "#F4F5F7", "#AEB4BC", 1.0, "shDuo", half=("#D2D6DC","50,0 100,0 100,100 50,100")),
             du_flat(UT_MOVE), du_flat(UT_CROSS)]))

# ---------- 05 Argila 3D ----------
clay = lambda d: body(d, "url(#clayG)", "#BCC1C8", 0.7, "clay") if isinstance(d,str) else gstroke(d, "url(#clayG)", "#BCC1C8", 0.7, "clay")
cl_wait = ('<g filter="url(#clay)"><circle cx="50" cy="50" r="35" fill="none" stroke="#F2F3F5" stroke-width="14"/>'
           + conic_ring(35, 14, "#F2F3F5", "#B4BAC3", a0=-95, sweep=95, steps=30, cap=False) + '</g>')
STY.append(("Argila 3D", "Material físico e fofinho como massinha: volume arredondado, sombreado suave e sombra natural.",
            [clay(S('argila','arrow')), clay(S('argila','hand')), cl_wait, clay([('s', IBEAM_THIN, 8)]), clay(move_shapes(8,16,4)), clay([('s', CROSS_D, 8), ('s', ring_arc(50,50,24,0,359.9), 8)])]))

# ---------- 06 Obsidiana ----------
obs = lambda d: body(d, "url(#obsG)", "#A0A8B3", 1.3, "shDuo")
ob_wait = ('<circle cx="50" cy="50" r="37" fill="none" stroke="#7D8590" stroke-width="8"/>'
           + conic_ring(37, 8, "#5E6670", "#C3C9D1", a0=-200, sweep=200, steps=60, cap=False))
ob_text = ('<g filter="url(#shDuo)">'
           '<path d="M37,13 C42,9 47,11 50,17 C53,11 58,9 63,13 M50,17 V83 M37,87 C42,91 47,89 50,83 C53,89 58,91 63,87 M45,50 H55" stroke="#A0A8B3" stroke-width="8.5" fill="none" stroke-linecap="round" stroke-linejoin="round"/>'
           '<path d="M37,13 C42,9 47,11 50,17 C53,11 58,9 63,13 M50,17 V83 M37,87 C42,91 47,89 50,83 C53,89 58,91 63,87 M45,50 H55" stroke="#3A4049" stroke-width="5" fill="none" stroke-linecap="round" stroke-linejoin="round"/></g>')
STY.append(("Obsidiana Escuro", "Cinza-carvão azulado como acrílico escuro, cantos arredondados, sem cauda e borda acesa em cinza claro.",
            [obs(ARROW_U), obs(S('utilo','hand')), ob_wait, ob_text,
             gstroke(move_shapes(6, 15, 2), "#7F8793", "#5E6670", 0.6, "shDuo"), gstroke([('s', CROSS_D, 3.6), ('s', ring_arc(50,50,24,0,359.9), 3.6)], "#CDD2D9", "#6E7682", 0.6, "shDuo")]))

# ---------- 07 Conceito Utilo ----------
ut = lambda d: body(d, "url(#utG)", "#A6ADB7", 1.0, "shU") if isinstance(d,str) else gstroke(d, "url(#utG)", "#A6ADB7", 1.0, "shU")
ut_wait = ('<circle cx="50" cy="50" r="36" fill="none" stroke="#7D8794" stroke-opacity="0.6" stroke-width="7"/>'
           + conic_ring(36, 7, "#F2FAFF", "#5FB4EE", a0=-90, sweep=190, steps=60, glow="glowU"))
STY.append(("Conceito Utilo", "Ponteiro no estilo do Windows 11 com a ponta perfeitamente arredondada, totalmente sem cauda.",
            [ut(ARROW_U), ut(S('utilo','hand')), ut_wait, ut(UT_TEXT), ut(UT_MOVE), ut(UT_CROSS)]))

LABELS = ["Seta", "Link", "Espera", "Texto", "Mover", "Precisão"]
cards = ""
import base64, io
from PIL import Image
REF=[('b50d76e9',(35,45,245,130)),('f4347d23',(20,35,235,112)),('23cb0bee',(28,36,232,110)),('2f476436',(10,20,215,95)),('8e22c0d6',(25,25,232,103)),('f42c2b4f',(30,125,225,250)),('5a7d2e9e',(30,110,225,240))]
def refimg(i):
    f,b=REF[i]; im=Image.open(f'/mnt/user-data/uploads/{f}-image.png').convert('RGB').crop(b)
    bio=io.BytesIO(); im.save(bio,'PNG'); return base64.b64encode(bio.getvalue()).decode()
for i, (name, desc, icons) in enumerate(STY, 1):
    cells = "".join(f'<div class="c"><svg viewBox="-4 -4 108 108" width="96" height="96">{ic}</svg><span>{lab}</span></div>' for ic, lab in zip(icons, LABELS))
    cards += f'<section><div class="ref"><img src="data:image/png;base64,{refimg(i-1)}"><span>Referência</span></div><h2>Estilo {i:02d}: {name}</h2><p>{desc}</p><div class="row">{cells}</div></section>'
DEFS = ('<filter id="shO2" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0.6" dy="3.4" stdDeviation="2.8" flood-color="#0B0E12" flood-opacity="0.5"/></filter>' + DEFS2).replace('<radialGradient id="clayG" cx="0.35" cy="0.3" r="0.9"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#F3F4F6"/></radialGradient>',
                     '<radialGradient id="clayG" cx="0.35" cy="0.3" r="0.9"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#EEF0F3"/></radialGradient>')
html = f'''<!doctype html><html><head><meta charset="utf-8"><style>
body{{margin:0;padding:24px;background:#1C2128;font-family:"Segoe UI Variable","Segoe UI",Inter,system-ui,sans-serif;color:#E8EBEF}}
.grid{{display:grid;grid-template-columns:1fr 1fr;gap:18px;width:1160px}}
.ref{{float:right;margin-left:12px;display:flex;flex-direction:column;align-items:center;gap:2px}} .ref img{{height:62px;border-radius:6px;border:1px solid #55606d}} .ref span{{font-size:10.5px;color:#9AA3AE}}
section{{background:linear-gradient(180deg,#3D4550,#353C46);border:1px solid #4A535F;border-radius:14px;padding:18px 20px 14px}}
h2{{margin:0 0 4px;font-size:17px;font-weight:600}} p{{margin:0 0 12px;font-size:12.5px;color:#B9C0C9;line-height:1.4;min-height:35px}}
.row{{display:grid;grid-template-columns:repeat(6,1fr)}} .c{{display:flex;flex-direction:column;align-items:center;gap:4px}}
.c span{{font-size:12px;color:#C9CFD7}}
</style></head><body><svg width="0" height="0" style="position:absolute"><defs>{DEFS}</defs></svg><div class="grid">{cards}</div></body></html>'''
open('/tmp/trace/folha3.html', 'w').write(html)
