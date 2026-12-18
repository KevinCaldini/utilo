# Folha de prévias v2: cópia fiel das 7 referências do Kevin (caixa 100x100 por ícone)
import math

def rpoly(pts, rs):
    """Polígono com cantos arredondados (curva quadrática), raio por canto."""
    n = len(pts); out = []
    for i in range(n):
        p0, p1, p2 = pts[i-1], pts[i], pts[(i+1) % n]
        r = rs[i] if isinstance(rs, (list, tuple)) else rs
        def toward(a, b, d):
            dx, dy = b[0]-a[0], b[1]-a[1]; L = math.hypot(dx, dy) or 1
            d = min(d, L*0.45); return (a[0]+dx/L*d, a[1]+dy/L*d)
        a = toward(p1, p0, r); b = toward(p1, p2, r)
        out.append((a, p1, b))
    d = f"M{out[0][2][0]:.2f},{out[0][2][1]:.2f} "
    for i in range(1, n+1):
        a, c, b = out[i % n]
        d += f"L{a[0]:.2f},{a[1]:.2f} Q{c[0]:.2f},{c[1]:.2f} {b[0]:.2f},{b[1]:.2f} "
    return d + "Z"

def P(d, **kw):
    a = " ".join(f'{k.replace("_","-")}="{v}"' for k, v in kw.items())
    return f'<path d="{d}" {a}/>'

def solid(shapes, fill, border, bw, flt=None, extra=""):
    """shapes: lista de ('f', svg) preenchidos ou ('s', d, largura) traços. Borda = união dilatada."""
    bl, fl = [], []
    for s in shapes:
        if s[0] == 'f':
            bl.append(s[1].replace('/>', f' fill="{border}" stroke="{border}" stroke-width="{bw*2}" stroke-linejoin="round"/>'))
            fl.append(s[1].replace('/>', f' fill="{fill}"/>'))
        else:
            _, d, w = s
            bl.append(f'<path d="{d}" fill="none" stroke="{border}" stroke-width="{w+bw*2}" stroke-linecap="round" stroke-linejoin="round"/>')
            fl.append(f'<path d="{d}" fill="none" stroke="{fill}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>')
    f = f' filter="url(#{flt})"' if flt else ''
    b = "".join(bl) if bw > 0 else ""
    return f'<g{f}>{b}{"".join(fl)}</g>{extra}'

# ---------- formas base ----------
ARROW_U = rpoly([(22,10),(80,58),(50,66),(23,90)], [7,6,3,6])            # Conceito / Obsidiana
DART    = [(20,9),(82,60),(41,52),(21,91)]                              # Origami / Futurista
ARROW_CLAY = rpoly([(20,8),(82,53),(52,63),(61,85),(47,91),(36,70),(20,80)], [9,8,3,6,6,3,8])

def hand(fat=0):
    f = fat
    return [
        ('f', f'<rect x="{34-f}" y="{5-f}" width="{13+2*f}" height="60" rx="{6.5+f}"/>'),
        ('f', f'<rect x="{47-f*0.5}" y="{29-f}" width="{12+f}" height="34" rx="{6+f*0.5}"/>'),
        ('f', f'<rect x="{59}" y="{33-f}" width="{11+f}" height="30" rx="{5.5+f*0.5}"/>'),
        ('f', f'<rect x="{70+f*0.5}" y="{39-f}" width="{10+f}" height="26" rx="{5+f*0.5}"/>'),
        ('f', f'<rect x="{32-f}" y="48" width="{49+2*f}" height="{46+f}" rx="{14+f}"/>'),
        ('f', f'<rect x="-19" y="{-6.5-f*0.6}" width="38" height="{13+f*1.2}" rx="{6.5+f*0.6}" transform="translate(24,67) rotate(40)"/>'),
    ]
def knuckles(col, op=0.55, w=1.3):
    return (f'<g stroke="{col}" stroke-width="{w}" stroke-linecap="round" opacity="{op}" fill="none">'
            '<path d="M47.2,33 V52"/><path d="M59.2,37 V54"/><path d="M70.2,43 V56"/></g>')

def ring_arc(cx, cy, r, a0, a1):
    x0, y0 = cx + r*math.cos(math.radians(a0)), cy + r*math.sin(math.radians(a0))
    x1, y1 = cx + r*math.cos(math.radians(a1)), cy + r*math.sin(math.radians(a1))
    large = 1 if (a1 - a0) % 360 > 180 else 0
    return f"M{x0:.2f},{y0:.2f} A{r},{r} 0 {large} 1 {x1:.2f},{y1:.2f}"

def conic_ring(r, w, c0, c1, a0=-90, sweep=300, steps=60, glow=None, cap=True):
    """Arco com gradiente ao longo do giro (segmentos curtos sobrepostos)."""
    def mix(a, b, t):
        a = [int(a[i:i+2], 16) for i in (1,3,5)]; b = [int(b[i:i+2], 16) for i in (1,3,5)]
        return "#" + "".join(f"{round(a[k]+(b[k]-a[k])*t):02x}" for k in range(3))
    s = ""
    for i in range(steps):
        t0 = a0 + sweep*i/steps; t1 = a0 + sweep*(i+1.4)/steps
        s += f'<path d="{ring_arc(50,50,r,t0,min(t1,a0+sweep))}" stroke="{mix(c0,c1,i/(steps-1))}" stroke-width="{w}" fill="none"/>'
    if cap:
        e = math.radians(a0+sweep); h = math.radians(a0)
        s += f'<circle cx="{50+r*math.cos(h):.2f}" cy="{50+r*math.sin(h):.2f}" r="{w/2}" fill="{c0}"/>'
        s += f'<circle cx="{50+r*math.cos(e):.2f}" cy="{50+r*math.sin(e):.2f}" r="{w/2}" fill="{c1}"/>'
    g = f' filter="url(#{glow})"' if glow else ''
    return f'<g{g}>{s}</g>'

IBEAM_THIN = "M36,14 Q50,13 50,24 V76 Q50,87 36,86 M64,14 Q50,13 50,24 M64,86 Q50,87 50,76"
IBEAM_ORN  = "M37,15 C42,11 47,13 50,19 C53,13 58,11 63,15 M50,19 V81 M37,85 C42,89 47,87 50,81 C53,87 58,89 63,85 M45,50 H55"
def move_shapes(shaft=5, head=13, rr=2):
    s = [('s', "M50,20 V80 M20,50 H80", shaft)]
    for (tx, ty, ax, ay) in [(50,7,0,1),(50,93,0,-1),(7,50,1,0),(93,50,-1,0)]:
        px, py = -ay, ax
        bx, by = tx + ax*head*1.05, ty + ay*head*1.05
        s.append(('f', P(rpoly([(tx,ty),(bx+px*head*0.85,by+py*head*0.85),(bx-px*head*0.85,by-py*head*0.85)],[rr,rr,rr]))))
    return s
CROSS_D = "M50,10 V40 M50,60 V90 M10,50 H40 M60,50 H90"

# ---------- estilos ----------
STYLES = []

# 01 Origami
def facet_arrow():
    t, r, n, b = DART
    lm = (20.5, 50); lo = (20.8, 72); rm = (55, 39)
    faces = [([t, n, lm], "#F7F8FA"), ([t, rm, n], "#E4E7EB"), ([rm, r, n], "#D3D7DD"),
             ([lm, n, lo], "#DADDE2"), ([lo, n, b], "#C3C8CF")]
    s = f'<g filter="url(#shO)"><polygon points="{" ".join(f"{x},{y}" for x,y in DART)}" fill="#B8BEC6" stroke="#9AA1AB" stroke-width="2" stroke-linejoin="round"/>'
    for pts, c in faces:
        s += f'<polygon points="{" ".join(f"{x},{y}" for x,y in pts)}" fill="{c}" stroke="{c}" stroke-width="0.4" stroke-linejoin="round"/>'
    return s + '</g>'
def facet_hand():
    polys = [
      ("34,62 34,12 40.5,4 47,12 47,62", "#F2F4F6"), ("40.5,4 47,12 47,62 41,62", "#DCE0E5"),
      ("47,62 47,33 53,27 59,33 59,62", "#E6E9ED"), ("53,27 59,33 59,62 54,60", "#D0D5DB"),
      ("59,62 59,37 64.5,32 70,37 70,62", "#E9ECEF"), ("64.5,32 70,37 70,62", "#D3D8DE"),
      ("70,62 70,43 75,38 80,43 80,66", "#E2E5E9"), ("75,38 80,43 80,66", "#C9CFD6"),
      ("33,52 80,56 80,77 69,93 43,94 34,86", "#E8EBEE"),
      ("33,52 58,70 34,86", "#F4F5F7"), ("58,70 80,77 69,93", "#CDD2D8"), ("58,70 69,93 43,94", "#D9DDE2"),
      ("34,86 11,60 15,52 26,55 40,72", "#F0F2F4"), ("15,52 26,55 40,72 34,86", "#DDE1E6"),
    ]
    s = '<g filter="url(#shO)"><g stroke="#9AA1AB" stroke-width="3" stroke-linejoin="round" fill="#9AA1AB">'
    s += "".join(f'<polygon points="{p}"/>' for p, _ in polys) + '</g>'
    s += "".join(f'<polygon points="{p}" fill="{c}" stroke="{c}" stroke-width="0.5" stroke-linejoin="round"/>' for p, c in polys)
    return s + '</g>'
def facet_ring():
    return ('<g filter="url(#shO)"><circle cx="50" cy="50" r="33" fill="none" stroke="#9AA1AB" stroke-width="13"/>'
            + conic_ring(33, 11, "#F4F5F7", "#C2C7CE", a0=-90, sweep=270, steps=40, cap=False)
            + f'<path d="{ring_arc(50,50,33,180,270)}" stroke="#8D949E" stroke-width="11" fill="none"/>'
            '<circle cx="50" cy="50" r="27.5" fill="none" stroke="#000" stroke-opacity="0.08" stroke-width="1"/></g>')
def facet_ibeam():
    return ('<g filter="url(#shO)"><g fill="#9AA1AB" stroke="#9AA1AB" stroke-width="2.4" stroke-linejoin="round">'
            '<polygon points="34,12 66,12 60,19 40,19"/><polygon points="40,81 60,81 66,88 34,88"/><rect x="45.5" y="18" width="9" height="64"/></g>'
            '<polygon points="34,12 66,12 60,19 40,19" fill="#F3F4F6"/><polygon points="40,81 60,81 66,88 34,88" fill="#CDD2D8"/>'
            '<rect x="45.5" y="18" width="4.5" height="64" fill="#F3F4F6"/><rect x="50" y="18" width="4.5" height="64" fill="#D5D9DF"/></g>')
def facet_move():
    s = '<g filter="url(#shO)"><g fill="#9AA1AB" stroke="#9AA1AB" stroke-width="2.4" stroke-linejoin="round">'
    heads = [((50,6),(37,21),(63,21)), ((50,94),(63,79),(37,79)), ((6,50),(21,63),(21,37)), ((94,50),(79,37),(79,63))]
    s += '<rect x="45.5" y="20" width="9" height="60"/><rect x="20" y="45.5" width="60" height="9"/>'
    s += "".join(f'<polygon points="{a[0]},{a[1]} {b[0]},{b[1]} {c[0]},{c[1]}"/>' for a,b,c in heads) + '</g>'
    s += '<rect x="45.5" y="20" width="4.5" height="60" fill="#F3F4F6"/><rect x="50" y="20" width="4.5" height="60" fill="#D5D9DF"/>'
    s += '<rect x="20" y="45.5" width="60" height="4.5" fill="#EEF0F2"/><rect x="20" y="50" width="60" height="4.5" fill="#CDD2D8"/>'
    for a, b, c in heads:
        m = ((b[0]+c[0])/2, (b[1]+c[1])/2)
        s += f'<polygon points="{a[0]},{a[1]} {b[0]},{b[1]} {m[0]},{m[1]}" fill="#F5F6F8"/><polygon points="{a[0]},{a[1]} {m[0]},{m[1]} {c[0]},{c[1]}" fill="#C9CFD6"/>'
    return s + '</g>'
def facet_cross():
    s = '<g filter="url(#shO)">'
    s += '<circle cx="50" cy="50" r="22" fill="none" stroke="#9AA1AB" stroke-width="8"/>'
    s += conic_ring(22, 5.6, "#F4F5F7", "#C2C7CE", a0=-135, sweep=360, steps=36, cap=False)
    for (x0,y0,x1,y1) in [(50,9,50,38),(50,62,50,91),(9,50,38,50),(62,50,91,50)]:
        s += f'<path d="M{x0},{y0} L{x1},{y1}" stroke="#9AA1AB" stroke-width="8" stroke-linecap="square"/>'
    for (x0,y0,x1,y1) in [(50,9,50,38),(50,62,50,91),(9,50,38,50),(62,50,91,50)]:
        if x0 == x1:
            s += f'<rect x="47.2" y="{y0}" width="2.8" height="{y1-y0}" fill="#F4F5F7"/><rect x="50" y="{y0}" width="2.8" height="{y1-y0}" fill="#CDD2D8"/>'
        else:
            s += f'<rect x="{x0}" y="47.2" width="{x1-x0}" height="2.8" fill="#F4F5F7"/><rect x="{x0}" y="50" width="{x1-x0}" height="2.8" fill="#CDD2D8"/>'
    return s + '</g>'
STYLES.append(("Faceta Geométrica / Origami", "Seta angular facetada, sem cauda, com chanfros suaves e contorno cinza translúcido.",
               [facet_arrow(), facet_hand(), facet_ring(), facet_ibeam(), facet_move(), facet_cross()]))

# 02 Gatinho
CAT_BODY = rpoly([(12,24),(46,15),(86,57),(52,69),(22,91),(14,58)], [9,12,6,3,6,10])
CAT_EARL = rpoly([(7,12),(12,33),(28,22)], [2.4,2,2])
CAT_EARR = rpoly([(48,5),(37,20),(58,22)], [2.4,2,2])
CAT_TAIL = "M51,71 C51,86 59,93 70,92 C79,91 86,85 87,78"
def cat_arrow():
    sh = [('f', P(CAT_EARL)), ('f', P(CAT_EARR)), ('f', P(CAT_BODY)), ('s', CAT_TAIL, 8)]
    extra = ('<g fill="#9EA4AD"><path d="' + rpoly([(11,18),(14,30),(23,23)], 1.5) + '"/><path d="' + rpoly([(47,11),(41,20),(53,21)], 1.5) + '"/></g>')
    return solid(sh, "url(#catG)", "#A9AFB8", 1.4, "shC", extra)
def cat_paw():
    paw = rpoly([(27,48),(73,48),(76,88),(24,88)], [10,10,14,14])
    sh = [('f', P(paw)), ('f', '<ellipse cx="26" cy="42" rx="12" ry="13"/>'), ('f', '<ellipse cx="41" cy="27" rx="12" ry="14"/>'),
          ('f', '<ellipse cx="59" cy="27" rx="12" ry="14"/>'), ('f', '<ellipse cx="74" cy="42" rx="12" ry="13"/>'),
          ('f', '<rect x="22" y="36" width="56" height="30" rx="8"/>')]
    beans = ('<g fill="#8F959E"><ellipse cx="27" cy="44" rx="5" ry="6.4" transform="rotate(-18 27 44)"/><ellipse cx="41.5" cy="29" rx="5.2" ry="7"/>'
             '<ellipse cx="58.5" cy="29" rx="5.2" ry="7"/><ellipse cx="73" cy="44" rx="5" ry="6.4" transform="rotate(18 73 44)"/>'
             '<path d="M50,49 C57,49 65,57 67,63 C69,70 62,73 56,71 C53,70 47,70 44,71 C38,73 31,70 33,63 C35,57 43,49 50,49 Z"/></g>')
    return solid(sh, "url(#catG)", "#A9AFB8", 1.4, "shC", beans)
def cat_ring():
    return ('<g filter="url(#shC)"><circle cx="50" cy="50" r="31" fill="none" stroke="#A9AFB8" stroke-width="10"/>'
            + conic_ring(31, 7.4, "#FFFFFF", "#7E858F", a0=-62, sweep=330, steps=60, cap=False)
            + '<circle cx="50" cy="50" r="31" fill="none" stroke="#000" stroke-opacity="0" stroke-width="1"/>'
            f'<circle cx="{50+31*math.cos(math.radians(-62)):.2f}" cy="{50+31*math.sin(math.radians(-62)):.2f}" r="4.6" fill="#DADDE2" stroke="#A9AFB8" stroke-width="1"/></g>')
def cat_ibeam():
    sh = [('s', "M38,16 Q50,14 50,24 V76 Q50,86 38,84 M62,16 Q50,14 50,24 M62,84 Q50,86 50,76", 7)]
    ears = '<path d="' + rpoly([(37,9),(36,19),(44,16)],1) + '" fill="#F4F5F7" stroke="#A9AFB8" stroke-width="1.2"/><path d="' + rpoly([(63,9),(64,19),(56,16)],1) + '" fill="#F4F5F7" stroke="#A9AFB8" stroke-width="1.2"/>'
    return f'<g filter="url(#shC)">{ears}</g>' + solid(sh, "url(#catG)", "#A9AFB8", 1.4, "shC")
def cat_move():
    return solid(move_shapes(8, 13, 4), "url(#catG)", "#A9AFB8", 1.4, "shC",
                 '<g fill="#8F959E"><circle cx="50" cy="52" r="5.2"/><circle cx="43.5" cy="43.5" r="2.3"/><circle cx="50" cy="41" r="2.3"/><circle cx="56.5" cy="43.5" r="2.3"/></g>')
def cat_cross():
    sh = [('s', CROSS_D, 6), ('s', ring_arc(50,50,22,0,359.9), 6)]
    return solid(sh, "url(#catG)", "#A9AFB8", 1.4, "shC",
                 '<g fill="#8F959E"><circle cx="50" cy="52" r="3.4"/><circle cx="45.4" cy="46" r="1.6"/><circle cx="50" cy="44.3" r="1.6"/><circle cx="54.6" cy="46" r="1.6"/></g>')
STYLES.append(("Gatinho / Patinha", "Desenho orgânico com orelhinhas na ponta da seta, link em forma de patinha macia e um rabinho sutil.",
               [cat_arrow(), cat_paw(), cat_ring(), cat_ibeam(), cat_move(), cat_cross()]))

# 03 Dardo Futurista
def dart_arrow():
    t, r, n, b = DART
    d = rpoly(DART, [4, 3, 2, 3])
    lm = (21, 50)
    s = f'<g filter="url(#shD)"><path d="{d}" fill="#1B2027" stroke="#1B2027" stroke-width="3.2" stroke-linejoin="round"/>'
    s += f'<clipPath id="dc"><path d="{d}"/></clipPath><g clip-path="url(#dc)">'
    s += f'<polygon points="{t[0]},{t[1]} {r[0]},{r[1]} {n[0]},{n[1]}" fill="url(#dTop)"/>'
    s += f'<polygon points="{t[0]-3},{t[1]-3} {n[0]},{n[1]} {lm[0]-3},{lm[1]}" fill="#4A5462"/>'
    s += f'<polygon points="{lm[0]-3},{lm[1]} {n[0]},{n[1]} {b[0]},{b[1]+3} {b[0]-3},{b[1]+3}" fill="#2B323C"/>'
    s += f'<polygon points="{n[0]},{n[1]} {r[0]+3},{r[1]} {b[0]+4},{b[1]+4}" fill="#232931"/>'
    s += f'<path d="M{t[0]},{t[1]} L{n[0]},{n[1]} L{r[0]},{r[1]} M{n[0]},{n[1]} L{b[0]},{b[1]}" stroke="#171B21" stroke-width="1.4" fill="none"/>'
    s += f'<path d="M{t[0]+1.6},{t[1]+6} L{t[0]+1.6},{b[1]-8}" stroke="#6FD3FF" stroke-opacity="0.45" stroke-width="1"/></g></g>'
    s += '<g filter="url(#glowB)"><path d="M28.5,30 L29.5,44" stroke="#5CD0FF" stroke-width="3.4" stroke-linecap="round"/></g>'
    s += '<path d="M28.5,30 L29.5,44" stroke="#D8F6FF" stroke-width="1.2" stroke-linecap="round"/>'
    return s
def dart_hand():
    s = solid(hand(), "url(#dHand)", "#161A20", 1.8, "shD", knuckles("#161A20", 0.9, 1.4))
    s += '<g filter="url(#glowB)"><path d="M70,74 Q68,82 66,88" stroke="#5CD0FF" stroke-width="2.6" fill="none" stroke-linecap="round"/></g>'
    s += '<path d="M70,74 Q68,82 66,88" stroke="#D8F6FF" stroke-width="1" fill="none" stroke-linecap="round"/><circle cx="70" cy="73" r="1.8" fill="#BDEFFF"/>'
    return s
def dart_ring():
    return ('<g filter="url(#shD)"><circle cx="50" cy="50" r="36" fill="#262C35" stroke="#161A20" stroke-width="2"/>'
            '<circle cx="50" cy="50" r="24" fill="url(#dDisc)" stroke="#161A20" stroke-width="1.5"/></g>'
            '<g filter="url(#glowB)">' + conic_ring(29.5, 3.2, "#2E8FD6", "#7FE0FF", a0=-90, sweep=359, steps=48, cap=False) + '</g>')
def dart_ibeam():
    return (solid([('s', "M38,13 H62 M38,87 H62 M50,13 V87", 6)], "#2B323C", "#161A20", 1.6, "shD")
            + '<g filter="url(#glowB)"><path d="M50,38 V62" stroke="#5CD0FF" stroke-width="2" stroke-linecap="round"/></g>')
def dart_move():
    return (solid(move_shapes(6, 13, 2), "#2B323C", "#161A20", 1.6, "shD")
            + '<g filter="url(#glowB)"><circle cx="50" cy="50" r="3.2" fill="#5CD0FF"/></g><circle cx="50" cy="50" r="1.4" fill="#E0F8FF"/>')
def dart_cross():
    return (solid([('s', CROSS_D, 5), ('s', ring_arc(50,50,23,0,359.9), 5)], "#2B323C", "#161A20", 1.6, "shD")
            + '<g filter="url(#glowB)"><circle cx="50" cy="50" r="3" fill="#5CD0FF"/>' + conic_ring(23, 1.6, "#2E8FD6", "#7FE0FF", a0=-90, sweep=359, steps=36, cap=False) + '</g>')
STYLES.append(("Dardo Futurista / Stealth", "Dardo aerodinâmico sem cauda, asa dividida, ponta arredondada, ponto de luz azul e sombra grafite azulada.",
               [dart_arrow(), dart_hand(), dart_ring(), dart_ibeam(), dart_move(), dart_cross()]))

# 04 Dois Tons
def duo_arrow():
    left = rpoly([(22,10),(33,44),(39,62),(25,90),(20,86)], [4,2,3,4,4])
    wing = rpoly([(30,13),(84,60),(64,64),(46,64),(38,43)], [4,5,4,3,3])
    s = '<g filter="url(#shDuo)">'
    s += f'<path d="{left}" fill="#AEB4BD" stroke="#AEB4BD" stroke-width="2" stroke-linejoin="round"/><path d="{wing}" fill="#AEB4BD" stroke="#AEB4BD" stroke-width="2" stroke-linejoin="round"/>'
    s += f'<path d="{left}" fill="url(#duoL)"/><path d="{wing}" fill="url(#duoW)"/></g>'
    s += '<g filter="url(#glowC)"><circle cx="36" cy="46" r="6.4" fill="#1E6F86"/><circle cx="36" cy="46" r="4.6" fill="#45D6F2"/></g>'
    s += '<circle cx="34.6" cy="44.6" r="1.6" fill="#E6FBFF"/>'
    return s
def duo_hand():
    return solid(hand(), "url(#duoH)", "#A9AFB8", 1.3, "shDuo", knuckles("#A9AFB8", 0.8))
def duo_ring():
    return ('<circle cx="50" cy="50" r="32" fill="none" stroke="#6B7480" stroke-opacity="0.55" stroke-width="7"/>'
            + conic_ring(32, 7, "#5FE3C8", "#5B78E8", a0=-90, sweep=-0.001 + 250, steps=60, glow="glowC") )
def duo_ibeam():
    s = solid([('s', "M38,13 Q50,13 50,22 V78 Q50,87 38,87 M62,13 Q50,13 50,22 M62,87 Q50,87 50,78", 6)], "#F4F5F7", "#A9AFB8", 1.3, "shDuo")
    return s + '<path d="M50,24 V76" stroke="#C6CBD2" stroke-width="3" stroke-linecap="round" transform="translate(1.5 0)"/>'
def duo_move():
    s = solid(move_shapes(6, 13, 3), "url(#duoW)", "#A9AFB8", 1.3, "shDuo")
    return s + '<g filter="url(#glowC)"><circle cx="50" cy="50" r="4.4" fill="#45D6F2"/></g>'
def duo_cross():
    s = solid([('s', CROSS_D, 5), ('s', ring_arc(50,50,22,0,359.9), 5)], "url(#duoW)", "#A9AFB8", 1.3, "shDuo")
    return s + '<g filter="url(#glowC)"><circle cx="50" cy="50" r="3.6" fill="#45D6F2"/></g>'
STYLES.append(("Dois Tons", "Seta em duas peças, clara e cinza, unidas por um ponto ciano; espera em degradê verde-água para azul.",
               [duo_arrow(), duo_hand(), duo_ring(), duo_ibeam(), duo_move(), duo_cross()]))

# 05 Argila 3D
def clay(shapes):
    return solid(shapes, "url(#clayG)", "#B9BEC6", 0.9, "clay")
def clay_ring():
    return ('<g filter="url(#clay)"><circle cx="50" cy="50" r="31" fill="none" stroke="#F2F3F5" stroke-width="12"/>' + conic_ring(31, 12, "#F2F3F5", "#B9BFC8", a0=-80, sweep=100, steps=30, cap=False) + '</g>'
            )
STYLES.append(("Argila 3D", "Material físico e fofinho como massinha: volume arredondado, sombreado suave e sombra natural.",
               [clay([('f', P(ARROW_CLAY))]), clay(hand(2.5)), clay_ring(),
                clay([('s', "M37,14 H63 M37,86 H63 M50,14 V86", 9)]), clay(move_shapes(9, 15, 5)),
                clay([('s', CROSS_D, 8), ('s', ring_arc(50,50,22,0,359.9), 8)])]))

# 06 Obsidiana
def obs(shapes, extra=""):
    return solid(shapes, "url(#obsG)", "#9AA2AD", 1.3, "shDuo", extra)
def obs_ring():
    return ('<circle cx="50" cy="50" r="32" fill="none" stroke="#9AA2AD" stroke-opacity="0.35" stroke-width="9"/>'
            + conic_ring(32, 7, "#B4BBC5", "#4A525D", a0=-90, sweep=330, steps=60, cap=False))
def obs_ibeam():
    d = IBEAM_ORN
    return ('<g filter="url(#shDuo)">' f'<path d="{d}" stroke="#9AA2AD" stroke-width="8" fill="none" stroke-linecap="round" stroke-linejoin="round"/>'
            f'<path d="{d}" stroke="#343A43" stroke-width="4.6" fill="none" stroke-linecap="round" stroke-linejoin="round"/></g>')
def obs_move():
    return solid(move_shapes(6, 14, 2), "#7E8692", "#5C646F", 0.8, "shDuo")
def obs_cross():
    return ('<g filter="url(#shDuo)">' + f'<path d="{CROSS_D}" stroke="#C9CED6" stroke-width="3.4" stroke-linecap="round"/>'
            '<circle cx="50" cy="50" r="23" fill="none" stroke="#C9CED6" stroke-width="3.4"/></g>')
STYLES.append(("Obsidiana Escuro", "Cinza-carvão azulado como acrílico escuro, cantos arredondados, sem cauda e borda acesa em cinza claro.",
               [obs([('f', P(ARROW_U))]), obs(hand(), knuckles("#9AA2AD", 0.8, 1.2)), obs_ring(), obs_ibeam(), obs_move(), obs_cross()]))

# 07 Conceito Utilo
def ut(shapes, extra=""):
    return solid(shapes, "url(#utG)", "#A3AAB4", 1.2, "shU", extra)
def ut_ring():
    return ('<circle cx="50" cy="50" r="31" fill="none" stroke="#7D8794" stroke-opacity="0.55" stroke-width="6"/>'
            + conic_ring(31, 6, "#EAF6FF", "#5FB4EE", a0=-90, sweep=270, steps=60, glow="glowU"))
STYLES.append(("Conceito Utilo", "Ponteiro icônico no estilo do Windows 11: ponta perfeitamente arredondada, totalmente sem cauda.",
               [ut([('f', P(ARROW_U))]), ut(hand(), knuckles("#A3AAB4", 0.7)), ut_ring(),
                ut([('s', IBEAM_THIN, 3.6)]), ut(move_shapes(4, 13, 2)),
                ut([('s', CROSS_D, 3.6), ('s', ring_arc(50,50,24,0,359.9), 3.6)])]))

DEFS = '''
<filter id="shO" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="2.4" stdDeviation="2.2" flood-color="#0B0E12" flood-opacity="0.38"/></filter>
<filter id="shC" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="2.6" stdDeviation="2.4" flood-color="#0B0E12" flood-opacity="0.35"/></filter>
<filter id="shD" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="3" stdDeviation="2.6" flood-color="#05080C" flood-opacity="0.55"/></filter>
<filter id="shDuo" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="3" stdDeviation="2.6" flood-color="#0B0E12" flood-opacity="0.35"/></filter>
<filter id="shU" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="2.2" stdDeviation="2.2" flood-color="#0B0E12" flood-opacity="0.32"/></filter>
<filter id="glowB" x="-100%" y="-100%" width="300%" height="300%"><feGaussianBlur stdDeviation="2.2" result="b"/><feMerge><feMergeNode in="b"/><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge></filter>
<filter id="glowC" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation="2.6" result="b"/><feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge></filter>
<filter id="glowU" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation="3" result="b"/><feColorMatrix in="b" type="matrix" values="0 0 0 0 0.55  0 0 0 0 0.8  0 0 0 0 1  0 0 0 0.7 0" result="c"/><feMerge><feMergeNode in="c"/><feMergeNode in="SourceGraphic"/></feMerge></filter>
<filter id="blur1"><feGaussianBlur stdDeviation="2.2"/></filter>
<filter id="clay" x="-30%" y="-30%" width="160%" height="170%">
  <feGaussianBlur in="SourceAlpha" stdDeviation="3" result="bl"/>
  <feDiffuseLighting in="bl" surfaceScale="4" diffuseConstant="1.05" lighting-color="#FFFFFF" result="li"><feDistantLight azimuth="235" elevation="52"/></feDiffuseLighting>
  <feComposite in="li" in2="SourceAlpha" operator="in" result="lit"/>
  <feBlend in="SourceGraphic" in2="lit" mode="multiply" result="m"/>
  <feDropShadow in="m" dx="0" dy="3.4" stdDeviation="3" flood-color="#0B0E12" flood-opacity="0.38"/>
</filter>
<radialGradient id="clayG" cx="0.35" cy="0.3" r="0.9"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#F3F4F6"/></radialGradient>
<linearGradient id="catG" x1="0.1" y1="0" x2="0.9" y2="1"><stop offset="0" stop-color="#FFFFFF"/><stop offset="0.6" stop-color="#F1F2F4"/><stop offset="1" stop-color="#D9DCE1"/></linearGradient>
<linearGradient id="dTop" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#46505E"/><stop offset="1" stop-color="#303741"/></linearGradient>
<linearGradient id="dHand" x1="0" y1="0" x2="0.6" y2="1"><stop offset="0" stop-color="#48525F"/><stop offset="1" stop-color="#262C35"/></linearGradient>
<radialGradient id="dDisc" cx="0.4" cy="0.35" r="0.8"><stop offset="0" stop-color="#3E4652"/><stop offset="1" stop-color="#262C35"/></radialGradient>
<linearGradient id="duoL" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#E6E8EC"/></linearGradient>
<linearGradient id="duoW" x1="0" y1="0" x2="0.3" y2="1"><stop offset="0" stop-color="#F2F3F5"/><stop offset="0.7" stop-color="#DCE0E5"/><stop offset="1" stop-color="#C3C8CF"/></linearGradient>
<linearGradient id="duoH" x1="0" y1="0" x2="0.4" y2="1"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#DDE0E5"/></linearGradient>
<linearGradient id="obsG" x1="0.1" y1="0" x2="0.7" y2="1"><stop offset="0" stop-color="#4C535D"/><stop offset="1" stop-color="#2A2F36"/></linearGradient>
<linearGradient id="utG" x1="0.1" y1="0" x2="0.8" y2="1"><stop offset="0" stop-color="#FFFFFF"/><stop offset="0.65" stop-color="#F1F3F6"/><stop offset="1" stop-color="#D5D9DF"/></linearGradient>
'''

LABELS = ["Seta", "Link", "Espera", "Texto", "Mover", "Precisão"]
cards = ""
for i, (name, desc, icons) in enumerate(STYLES, 1):
    cells = "".join(f'<div class="c"><svg viewBox="0 0 100 100" width="92" height="92">{ic}</svg><span>{lab}</span></div>'
                    for ic, lab in zip(icons, LABELS))
    cards += f'<section><h2>Estilo {i:02d}: {name}</h2><p>{desc}</p><div class="row">{cells}</div></section>'

html = f'''<!doctype html><html><head><meta charset="utf-8"><style>
body{{margin:0;padding:24px;background:#1C2128;font-family:"Segoe UI Variable","Segoe UI",Inter,system-ui,sans-serif;color:#E8EBEF}}
.grid{{display:grid;grid-template-columns:1fr 1fr;gap:18px;width:1120px}}
section{{background:linear-gradient(180deg,#3D4550,#353C46);border:1px solid #4A535F;border-radius:14px;padding:18px 20px 14px}}
h2{{margin:0 0 4px;font-size:17px;font-weight:600}} p{{margin:0 0 12px;font-size:12.5px;color:#B9C0C9;line-height:1.4}}
.row{{display:grid;grid-template-columns:repeat(6,1fr)}} .c{{display:flex;flex-direction:column;align-items:center;gap:4px}}
.c span{{font-size:12px;color:#C9CFD7}}
</style></head><body><svg width="0" height="0" style="position:absolute"><defs>{DEFS}</defs></svg><div class="grid">{cards}</div></body></html>'''
open('/tmp/mock/folha2.html', 'w').write(html)
