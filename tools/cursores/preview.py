# Lê formas.txt (o mesmo arquivo que vai para o C#) e desenha os 17 estados de cada estilo, com a mesma lógica de cores.
import math, sys
def hx(h): return tuple(int(h[i:i+2], 16) for i in (1, 3, 5))
def hs(c): return "#%02X%02X%02X" % tuple(max(0, min(255, round(v))) for v in c)
def mix(a, b, t): return tuple(a[i] + (b[i]-a[i])*t for i in range(3))
def luma(c): return (0.2126*c[0] + 0.7152*c[1] + 0.0722*c[2]) / 255
W, K = (255,255,255), (0,0,0)
def color(key, p):
    if '|' in key:
        a_, b_ = key.split('|'); key = a_ if luma(p[0]) > 0.35 else b_
    a = 1.0
    if '@' in key: key, a = key.split('@'); a = float(a)
    F, B, Ac = p
    if key.startswith('#'): c = hx(key)
    elif key == 'F': c = F
    elif key == 'B': c = B
    elif key == 'A': c = Ac
    elif key[:2] == 'BL': c = mix(B, W, float(key[2:]))
    elif key[:2] == 'BD': c = mix(B, K, float(key[2:]))
    elif key[:2] == 'AL': c = mix(Ac, W, float(key[2:]))
    elif key[:2] == 'AD': c = mix(Ac, K, float(key[2:]))
    elif key[0] == 'L': c = mix(F, W, float(key[1:]))
    elif key[0] == 'D': c = mix(F, K, float(key[1:]))
    elif key[0] == 'T':
        t = float(key[1:])
        if luma(F) > 0.35: c = mix(F, W, -t) if t < 0 else mix(F, mix(B, K, 0.1), t)
        else: c = mix(F, W, -t*0.8) if t < 0 else mix(F, K, t*0.55)
    return hs(c), a

LIGHT = (hx("#FFFFFF"), hx("#8A929E"), hx("#0078D4"))
DARK = (hx("#2C323C"), hx("#9AA6B6"), hx("#4CC2FF"))
def parse(txt):
    styles = []; cur = None; role = None
    for ln in txt.split("\n"):
        f = ln.split("\t")
        if f[0] == "STYLE": cur = dict(h=f, roles={}); styles.append(cur)
        elif f[0] == "ROLE": role = []; cur['roles'][f[1]] = (role, (float(f[2]), float(f[3])))
        else: role.append(f)
    return styles

uid = [0]
def nid(): uid[0] += 1; return f"i{uid[0]}"
def arc(cx, cy, r, a0, a1):
    x0, y0 = cx + r*math.cos(math.radians(a0)), cy + r*math.sin(math.radians(a0))
    x1, y1 = cx + r*math.cos(math.radians(a1)), cy + r*math.sin(math.radians(a1))
    return f"M{x0:.3f},{y0:.3f} A{r},{r} 0 {1 if a1-a0>180 else 0} 1 {x1:.3f},{y1:.3f}"

def render(style, role, p, phase=0.0, outline=0.0):
    h = style['h']; layers, hot = style['roles'][role]
    dark = h[8] == '1'
    if dark and p is LIGHT: p = DARK
    fmode, k1, k2, bkey = h[3], h[4], h[5], h[6]
    sop, sblur, sdy, inner = float(h[9]), float(h[10]), float(h[11]), h[12] == '1'
    defs = ""; out = ""; clip = None
    def brush(spec):
        nonlocal defs
        if spec == '-': mode, a, b = fmode, k1, k2
        elif spec.startswith('lin:'): mode, a, b = 'lin', *spec[4:].split(':')
        else: return color(spec, p)[0]
        g = nid(); ca, cb = color(a, p)[0], color(b, p)[0]
        if mode == 'lin': defs += f'<linearGradient id="{g}" x1="0.1" y1="0" x2="0.8" y2="1"><stop offset="0" stop-color="{ca}"/><stop offset="1" stop-color="{cb}"/></linearGradient>'
        else: defs += f'<radialGradient id="{g}" cx="0.35" cy="0.3" r="0.9"><stop offset="0" stop-color="{ca}"/><stop offset="1" stop-color="{cb}"/></radialGradient>'
        return f"url(#{g})"
    rotd = phase*360
    for f in layers:
        k = f[0]
        if k == 'B' or k == 'Q':
            if k == 'Q':
                cx, cy, r = map(float, f[1:4])
                fills = [f"M{cx+r},{cy} A{r},{r} 0 1 1 {cx+r-0.001},{cy-0.01} Z"]; strokes = []; fill = '-'; border = '-'; bw = 0.2
            else:
                fill, border, bw = f[1], f[2], float(f[3])
                fills = [] if f[4] == '-' else f[4].split(';')
                strokes = [] if f[5] == '-' else [(s.rsplit('@', 1)[0], float(s.rsplit('@', 1)[1])) for s in f[5].split(';')]
            holes = [d[1:] for d in fills if d.startswith('!')]; fills = [d for d in fills if not d.startswith('!')]
            shapes = "".join(f'<path d="{d}"/>' for d in fills)
            sshapes = "".join(f'<path d="{d}" fill="none" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>' for d, w in strokes)
            bc, ba = color(bkey if border == '-' else border, p)
            g = nid(); clip = g
            # recorte = união (traços viram faixas)
            defs += f'<mask id="{g}" maskUnits="userSpaceOnUse" x="-10" y="-10" width="60" height="60"><g fill="#fff" stroke="#fff">{shapes}{sshapes.replace("<path", "<path stroke=\"#fff\"")}</g>{"".join(f'<path d="{h}" fill="#000"/>' for h in holes)}</mask>'
            hm = ""
            if holes:
                hm_id = nid(); defs += f'<mask id="{hm_id}" maskUnits="userSpaceOnUse" x="-10" y="-10" width="60" height="60"><rect x="-10" y="-10" width="60" height="60" fill="#fff"/>' + "".join(f'<path d="{h}" fill="#000"/>' for h in holes) + '</mask>'
                hm = f' mask="url(#{hm_id})"'
            out += f'<g fill="{bc}" stroke="{bc}" opacity="{ba}"{hm}>' + "".join(f'<path d="{d}" stroke-width="{bw*2}" stroke-linejoin="round"/>' for d in fills) + "".join(f'<path d="{d}" fill="none" stroke-width="{w+bw*2}" stroke-linecap="round" stroke-linejoin="round"/>' for d, w in strokes) + '</g>'
            out += f'<rect x="-5" y="-5" width="42" height="42" fill="{brush(fill)}" mask="url(#{g})"/>'
            if k == 'Q':
                out += f'<text x="{cx}" y="{cy+3.2}" font-size="9.5" font-weight="700" text-anchor="middle" font-family="Segoe UI,Arial" fill="{color("T0.9", p)[0]}">?</text>'
            if inner:
                # massinha: as bordas escurecem de leve para fora (volume convexo) e o alto fica branco
                fb = nid()
                defs += f'<filter id="{fb}" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="1.0"/></filter>'
                allp = lambda sw: "".join(f'<path d="{d}" fill="none" stroke-width="{sw}"/>' for d in fills) + "".join(f'<path d="{d}" fill="none" stroke-width="{w+sw}" stroke-linecap="round"/>' for d, w in strokes)
                out += f'<g mask="url(#{g})"><g filter="url(#{fb})" transform="translate(0.35 0.55)" stroke="{color("T0.5", p)[0]}" opacity="0.55">{allp(2.6)}</g></g>'
        elif k == 'T':
            c, a = color(f[1], p); out += f'<path d="{f[2]}" fill="{c}" opacity="{a}" mask="url(#{clip})"/>'
        elif k == 'S':
            c, a = color(f[1], p); m = f' mask="url(#{clip})"' if f[3] == '1' else ''
            out += f'<path d="{f[4]}" fill="none" stroke="{c}" opacity="{a}" stroke-width="{f[2]}" stroke-linecap="round" stroke-linejoin="round"{m}/>'
        elif k == 'G':
            c, a = color(f[1], p); fb = nid(); w = float(f[3])
            defs += f'<filter id="{fb}" x="-100%" y="-100%" width="300%" height="300%"><feGaussianBlur stdDeviation="{float(f[2])}"/></filter>'
            sty = f'fill="none" stroke="{c}" stroke-width="{w}" stroke-linecap="round"' if w > 0 else f'fill="{c}"'
            out += f'<g filter="url(#{fb})" opacity="{a}"><path d="{f[4]}" {sty}/><path d="{f[4]}" {sty}/></g>'
        elif k == 'P':
            c, a = color(f[1], p); t = f' transform="rotate({rotd} {f[3]} {f[4]})"' if f[2] == '1' else ''
            out += f'<path d="{f[5]}" fill="{c}" opacity="{a}"{t}/>'
        elif k == 'C':
            cx, cy, r, w = map(float, f[1:5]); c0, c1 = color(f[5], p)[0], color(f[6], p)[0]
            a0, sw, glow = float(f[7]) + rotd, float(f[8]), float(f[9])
            n = 48; seg = ""
            for i in range(n):
                t0 = a0 + sw*i/n; t1 = a0 + sw*min(i+1.4, n)/n
                cc = hs(mix(hx(c0), hx(c1), i/(n-1)))
                seg += f'<path d="{arc(cx, cy, r, t0, t1)}" stroke="{cc}" stroke-width="{w}" fill="none"/>'
            if glow:
                fb = nid(); defs += f'<filter id="{fb}" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="{glow}"/></filter>'
                out += f'<g filter="url(#{fb})">{seg}</g>'
            out += seg
    sh = nid()
    defs += f'<filter id="{sh}" x="-30%" y="-30%" width="160%" height="160%"><feDropShadow dx="0" dy="{sdy}" stdDeviation="{sblur}" flood-color="#000" flood-opacity="{sop}"/></filter>'
    hsx, hsy = hot
    if outline > 0:
        ol = nid()
        defs += (f'<filter id="{ol}" x="-20%" y="-20%" width="140%" height="140%"><feMorphology in="SourceAlpha" operator="dilate" radius="{outline}" result="d"/>'
                 f'<feFlood flood-color="#121418"/><feComposite in2="d" operator="in" result="o"/><feMerge><feMergeNode in="o"/><feMergeNode in="SourceGraphic"/></feMerge></filter>')
        out = f'<g filter="url(#{ol})">{out}</g>'
    return f'<svg viewBox="0 0 32 32" width="{{W}}" height="{{W}}"><defs>{defs}</defs><g filter="url(#{sh})">{out}</g><circle cx="{hsx}" cy="{hsy}" r="0.6" fill="#FF2D55" class="hot"/></svg>'

if __name__ == "__main__":
    styles = parse(open('/tmp/trace/formas.txt').read())
    pal = DARK if 'dark' in sys.argv else LIGHT
    size = int(sys.argv[1]) if len(sys.argv) > 1 and sys.argv[1].isdigit() else 64
    hot = 'hot' in sys.argv
    order = ["Arrow","Hand","Wait","AppStarting","IBeam","Crosshair","SizeAll","SizeNS","SizeWE","SizeNWSE","SizeNESW","UpArrow","No","Help","Pin","Person","NWPen"]
    rows = ""
    for s in styles:
        cells = "".join(render(s, r, pal).replace("{W}", str(size)) for r in order)
        rows += f'<div class="r"><b>{s["h"][2]}</b>{cells}</div>'
    bg = "#20262E" if pal is LIGHT else "#F3F3F3"
    css = "" if hot else ".hot{display:none}"
    open('/tmp/trace/prev.html', 'w').write(f'<html><body style="margin:0;padding:10px;background:{bg};font:12px sans-serif;color:#888"><style>.r{{display:flex;align-items:center;gap:6px;margin:4px 0}} b{{width:90px}} svg{{background:rgba(127,127,127,.08)}} {css}</style>{rows}</body></html>')
