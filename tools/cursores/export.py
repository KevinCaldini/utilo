# Exporta os 7 estilos aprovados para o gerador do Utilo (Formas.cs) e desenha uma prévia
# com a MESMA descrição de camadas, para conferir antes de compilar.
import json, math, re, sys
sys.path.insert(0, '/tmp/trace'); sys.path.insert(0, '/tmp/mock')
from sym import A, W, half, mirror, arrow_pts
V = json.load(open('/tmp/trace/vec.json'))

# ---------------- geometria (caixa 100) ----------------
def rpoly(pts, rs):
    n = len(pts); out = []
    for i in range(n):
        p0, p1, p2 = pts[i-1], pts[i], pts[(i+1) % n]
        r = rs[i] if isinstance(rs, (list, tuple)) else rs
        def toward(a, b, d):
            dx, dy = b[0]-a[0], b[1]-a[1]; L = math.hypot(dx, dy) or 1
            d = min(d, L*0.45); return (a[0]+dx/L*d, a[1]+dy/L*d)
        out.append((toward(p1, p0, r), p1, toward(p1, p2, r)))
    d = f"M{out[0][2][0]:.2f},{out[0][2][1]:.2f}"
    for i in range(1, n+1):
        a, c, b = out[i % n]
        d += f" L{a[0]:.2f},{a[1]:.2f} Q{c[0]:.2f},{c[1]:.2f} {b[0]:.2f},{b[1]:.2f}"
    return d + " Z"
def poly(pts): return "M" + " L".join(f"{x:.2f},{y:.2f}" for x, y in pts) + " Z"
def line(*pts): return "M" + " L".join(f"{x:.2f},{y:.2f}" for x, y in pts)
def circle(cx, cy, r):
    k = 0.5523 * r
    return (f"M{cx+r:.2f},{cy:.2f} C{cx+r:.2f},{cy+k:.2f} {cx+k:.2f},{cy+r:.2f} {cx:.2f},{cy+r:.2f} C{cx-k:.2f},{cy+r:.2f} {cx-r:.2f},{cy+k:.2f} {cx-r:.2f},{cy:.2f} "
            f"C{cx-r:.2f},{cy-k:.2f} {cx-k:.2f},{cy-r:.2f} {cx:.2f},{cy-r:.2f} C{cx+k:.2f},{cy-r:.2f} {cx+r:.2f},{cy-k:.2f} {cx+r:.2f},{cy:.2f} Z")
def ellipse(cx, cy, rx, ry, rot=0):
    d = circle(0, 0, 1)
    c, s = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    return xf(d, lambda x, y: (cx + rx*x*c - ry*y*s, cy + rx*x*s + ry*y*c))
NUM = re.compile(r'(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)')
def xf(d, f, prec=2):
    return NUM.sub(lambda m: "{:.{p}f},{:.{p}f}".format(*f(float(m.group(1)), float(m.group(2))), p=prec), d)
def rot(deg, cx=50, cy=50):
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    return lambda x, y: (cx + (x-cx)*c - (y-cy)*s, cy + (x-cx)*s + (y-cy)*c)

S = lambda st, r: V[st][r]['sil']
def dark_reg(st, r): return min(V[st][r]['regs'], key=lambda x: x[2])[1]

IBEAM_THIN = "M36,14 Q50,13 50,24 L50,76 Q50,87 36,86 M64,14 Q50,13 50,24 M64,86 Q50,87 50,76"
IBEAM_ORN = "M37,13 C42,9 47,11 50,17 C53,11 58,9 63,13 M50,17 L50,83 M37,87 C42,91 47,89 50,83 C53,89 58,91 63,87 M45,50 L55,50"
CROSS_L = "M50,10 L50,40 M50,60 L50,90 M10,50 L40,50 M60,50 L90,50"
def head(tx, ty, ax, ay, size, rr):
    px, py = -ay, ax; bx, by = tx + ax*size*1.05, ty + ay*size*1.05
    return rpoly([(tx, ty), (bx+px*size*0.85, by+py*size*0.85), (bx-px*size*0.85, by-py*size*0.85)], [rr]*3)
def move_body(w, h, rr):
    return dict(fills=[head(50,7,0,1,h,rr), head(50,93,0,-1,h,rr), head(7,50,1,0,h,rr), head(93,50,-1,0,h,rr)],
                strokes=[("M50,20 L50,80 M20,50 L80,50", w)])
def double_body(w, h, rr):
    return dict(fills=[head(50,7,0,1,h,rr), head(50,93,0,-1,h,rr)], strokes=[("M50,20 L50,80", w)])
def up_body(w, h, rr):
    return dict(fills=[head(50,7,0,1,h,rr)], strokes=[("M50,20 L50,92", w)])
def no_body(w):
    return dict(fills=[], strokes=[(circle(50,50,33), w), (line((27,27),(73,73)), w)])
def cross_body(w, r=24): return dict(fills=[], strokes=[(CROSS_L, w), (circle(50,50,r), w)])
def text_body(w, d=IBEAM_THIN): return dict(fills=[], strokes=[(d, w)])
PEN = xf(rpoly([(41,6),(59,6),(59,68),(50,93),(41,68)], [7,7,2,1.5,2]), rot(45))
PEN_TIP = rot(45)(50, 92)

# ---------------- tons a partir das cores da prévia ----------------
def luma(h):
    r, g, b = (int(h[i:i+2], 16) for i in (1, 3, 5)); return 0.2126*r + 0.7152*g + 0.0722*b
def tone(hexc, fill, border):
    t = (luma(fill) - luma(hexc)) / (luma(fill) - luma(border))
    return f"T{t:.2f}"

# ---------------- camadas ----------------
# B: corpo (preenchimento do estilo + borda); T: tom recortado no corpo; S: traço; G: brilho; P: forma solta; C: anel em degradê; Q: selo "?"
def B(body, fill='-', border='-', bw=None): return dict(k='B', fills=body.get('fills', []), strokes=body.get('strokes', []), fill=fill, border=border, bw=bw)
def Bp(d, **kw): return B(dict(fills=[d]), **kw)
def T(key, d): return dict(k='T', c=key, d=d)
def Sl(key, w, d, clip=1): return dict(k='S', c=key, w=w, d=d, clip=clip)
def G(key, blur, w, d): return dict(k='G', c=key, blur=blur, w=w, d=d)
def Pp(key, d, rot=0, cx=50, cy=50): return dict(k='P', c=key, d=d, rot=rot, cx=cx, cy=cy)
def C(r, w, c0, c1, a0, sweep, glow=0, cx=50, cy=50): return dict(k='C', cx=cx, cy=cy, r=r, w=w, c0=c0, c1=c1, a0=a0, sweep=sweep, glow=glow)
def glowline(d, w, a='A', core='AL0.75'): return [G(a, 2.2, w, d), Sl(core, w*0.4, d, 0)]
HALF_DIAG = poly([(100,0),(100,100),(0,100)])
HALF_RIGHT = poly([(50,-5),(105,-5),(105,105),(50,105)])

class Style:
    lw = 5; head = 14
    def generic(self, body): return [B(body)]
    def text(self): return self.generic(text_body(self.lw))
    def move(self): return self.generic(move_body(self.lw, self.head, 2.5))
    def cross(self): return self.generic(cross_body(self.lw))
    def double(self): return self.generic(double_body(self.lw, self.head, 2.5))
    def up(self): return self.generic(up_body(self.lw, self.head, 2.5))
    def no(self): return self.generic(no_body(self.lw + 2))
    def pen(self): return self.generic(dict(fills=[PEN]))

# 01 Origami
OF, OB = "#E9EBEE", "#9BA2AC"
ot = lambda h: tone(h, OF, OB)
class Origami(Style):
    id, name = "origami", "Origami"
    fill = ("lin", "F", "F"); border = "B"; bw = 1.0; dark = 0; shadow = (0.5, 2.8, 3.4); inner = 0
    T0 = (17, 7); tip = (17.7, 8.4)
    def arrow(self):
        Tp = self.T0; E = 86; c = (E*math.cos(A), E*math.sin(A))
        t, r, n, l = arrow_pts(Tp, E, 0.74)
        Cc = W(Tp, 0.52*E, 0); M1 = W(Tp, c[0]*0.5, c[1]*0.5); M2 = W(Tp, c[0]*0.5, -c[1]*0.5)
        return [Bp(rpoly([t, r, n, l], [1.6, 1.6, 1, 1.6])),
                T(ot("#F7F8FA"), poly([t, M1, Cc])), T(ot("#E6E9EC"), poly([t, Cc, M2])), T(ot("#D7DBE0"), poly([M1, l, Cc])),
                T(ot("#CBD0D6"), poly([Cc, M2, r])), T(ot("#B4BAC2"), poly([Cc, l, n])), T(ot("#A2A9B3"), poly([Cc, n, r]))]
    handtip = (41.1, 8)
    def hand(self):
        F = [("34,62 34,12 40.5,4 47,12 47,62", "#F4F5F7"), ("40.5,4 47,12 47,62 41,62", "#DCE0E4")]
        P = [((33,4),(40,4),(40,62),(33,62),"#F4F5F7"), ((40,4),(50,4),(48,46),(40,62),"#DCE0E4")]
        polys = [([(33,4),(40,4),(40,62),(33,62)], "#F4F5F7"), ([(40,4),(50,4),(48,46),(40,62)], "#DCE0E4"),
                 ([(48,26),(62,26),(62,46),(48,46)], "#F0F2F4"), ([(62,30),(74,30),(74,48),(62,47)], "#E6E9EC"), ([(74,36),(90,36),(90,50),(74,49)], "#CCD1D7"),
                 ([(47,46),(90,48),(80,58),(52,64),(40,60)], "#F1F3F5"),
                 ([(10,46),(24,44),(37,62),(30,72)], "#ECEEF1"), ([(10,50),(30,72),(40,94),(28,88)], "#C5CAD1"),
                 ([(34,62),(52,64),(50,78),(38,94)], "#DDE0E4"), ([(52,64),(80,58),(90,70),(65,80),(50,78)], "#E5E8EB"),
                 ([(50,78),(65,80),(80,94),(38,94)], "#B6BCC4"), ([(65,80),(90,70),(80,94)], "#A5ACB6")]
        return [Bp(S('origami','hand'))] + [T(ot(c), poly(p)) for p, c in polys]
    def wait(self):
        return [Sl("B", 13, circle(50,50,36), 0), C(36, 11, ot("#F5F6F8"), ot("#D2D6DB"), 0, 270), C(36, 11, ot("#9CA3AC"), ot("#9CA3AC"), -90, 90)]
    def generic(self, body): return [B(body), T(ot("#CED3D9"), HALF_DIAG)]

# 02 Gatinho
GF, GB = "#FFFFFF", "#AEB4BC"
class Gato(Style):
    id, name = "gatinho", "Gatinho"
    fill = ("lin", "F", "T0.22"); border = "B"; bw = 1.0; dark = 0; shadow = (0.35, 2.4, 2.6); inner = 0
    lw = 7; head = 15
    tip = (13.5, 19.5); handtip = (50, 12)
    def arrow(self): return [Bp(S('gato','arrow')), T("T0.75", dark_reg('gato','arrow'))]
    def hand(self): return [Bp(S('gato','hand')), T("T0.95", dark_reg('gato','hand'))]
    def wait(self):
        hx, hy = 50+36*math.cos(math.radians(-60)), 50+36*math.sin(math.radians(-60))
        return [Sl("B", 9.5, circle(50,50,36), 0), C(36, 7.6, "L0.5", "T1.05", -60, 335), Pp("T0.5", circle(hx, hy, 4.4), 1)]
    def beans(self, s):
        f = lambda x, y: (50 + (x-50)*s, 50 + (y-50)*s)
        return [Pp("T0.85", xf(circle(50,54,6), f)), Pp("T0.85", xf(circle(42.5,44.5,2.7), f)), Pp("T0.85", xf(circle(50,41.5,2.7), f)), Pp("T0.85", xf(circle(57.5,44.5,2.7), f))]
    def text(self): return [B(text_body(5))]
    def move(self): return [B(move_body(8, 15, 4))] + self.beans(0.75)
    def cross(self): return [B(cross_body(7))] + self.beans(0.55)

# 03 Dardo  (chave "a|b": a quando o preenchimento é claro, b quando é escuro)
class Dardo(Style):
    id, name = "dardo", "Dardo"
    fill = ("lin", "F|L0.2", "T0.14|L0.06"); border = "BD0.3|D0.5"; bw = 2.2; dark = 0; shadow = (0.45, 2.6, 3.0); inner = 0
    tip = (19.7, 9.6); handtip = (41.9, 8.5)
    def arrow(self):
        Tp = (19, 8); E = 86
        t, r, n, l = arrow_pts(Tp, E, 0.72); Cc = W(Tp, 0.5*E, 0)
        return ([Bp(rpoly([t, r, n, l], [3.5, 3, 2, 3])),
                 T("T-0.3|L0.24", poly([t, Cc, l])), T("T0.06|L0.17", poly([t, r, Cc])), T("T0.3|L0.04", poly([Cc, n, l])), T("T0.55|D0.12", poly([Cc, r, n])),
                 Sl("T0.85|D0.45", 1.6, line(t, Cc)), Sl("#FFFFFF@0.9|B@0.8", 1.1, line(Cc, r)), Sl("#FFFFFF@0.9|B@0.8", 1.1, line(Cc, l))]
                + glowline(line(W(Tp, 0.36*E, 0), W(Tp, 0.47*E, 0)), 3.6))
    handtip = (35.3, 7.5)
    def hand(self): return [Bp(S('duo','hand'))] + glowline("M70,62 Q68.5,72 66.5,82", 2.6)
    def wait(self):
        return [B(dict(strokes=[(circle(50,50,35), 13)])), C(35, 4.2, "AD0.3", "AL0.5", -90, 359, glow=2.2)]
    def generic(self, body, dot=True):
        out = [B(body, fill="T0.02|L0.1", border="BD0.3|D0.5", bw=1.8), T("T0.3|D0.05", HALF_DIAG)]
        if dot: out += [G("A", 2.2, 0, circle(50,50,3.6)), Pp("AL0.8", circle(50,50,1.5))]
        return out
    def text(self): return self.generic(text_body(5), False)
    def double(self): return self.generic(double_body(5, 14, 2.5), False)
    def up(self): return self.generic(up_body(5, 14, 2.5), False)
    def no(self): return self.generic(no_body(7), False)
    def pen(self): return self.generic(dict(fills=[PEN]), False)

# 04 Dois Tons
class Duo(Style):
    id, name = "doistons", "Dois Tons"
    fill = ("lin", "F", "T0.12"); border = "B"; bw = 0.8; dark = 0; shadow = (0.35, 2.6, 3.0); inner = 0
    tip = (20.5, 9.5); handtip = (35.3, 7.5)
    def arrow(self):
        Tp = (19, 6); E = 88; g = 4.4; c = (E*math.cos(A), E*math.sin(A))
        lp = [(2, 1.3), (c[0], c[1]), (0.74*E, g)]
        D = W(Tp, 0.42*E, 0); hole = "!" + circle(D[0], D[1], 12.8)
        return [B(dict(fills=[rpoly(half(Tp, lp), [4, 7, 7]), hole])), B(dict(fills=[rpoly(mirror(Tp, lp), [4, 7, 7]), hole]), fill="lin:T0.02:T0.32"),
                G("#5ED8EE@0.7", 1.4, 0, circle(D[0], D[1], 8.4)), Pp("#2B8EA3", circle(D[0], D[1], 9)), Pp("#5ED8EE", circle(D[0], D[1], 7.2)),
                Pp("#D9FAFF@0.8", circle(D[0]-2, D[1]-2, 2.6))]
    def hand(self): return [Bp(S('duo','hand'))]
    def wait(self): return [Sl("B@0.55", 8, circle(50,50,37), 0), C(37, 8, "#5A7BEA", "#5FE6C9", 40, 230, glow=2.6)]
    def generic(self, body, dot=True):
        out = [B(body), T("T0.32", HALF_RIGHT)]
        if dot: out += [G("#5ED8EE", 2.6, 0, circle(50,50,4.6)), Pp("#5ED8EE", circle(50,50,4.6))]
        return out
    def text(self): return self.generic(text_body(5), False)
    def double(self): return self.generic(double_body(5, 14, 2.5), False)
    def up(self): return self.generic(up_body(5, 14, 2.5), False)
    def no(self): return self.generic(no_body(7), False)
    def pen(self): return self.generic(dict(fills=[PEN]), False)

# 05 Argila
class Argila(Style):
    id, name = "argila", "Argila"
    fill = ("rad", "F", "T0.14"); border = "T0.32"; bw = 0.4; dark = 0; shadow = (0.42, 3.4, 4.6); inner = 1
    lw = 8; head = 16
    tip = (19.5, 7.5); handtip = (41.1, 9)
    def arrow(self): return [Bp(S('argila','arrow'))]
    def hand(self): return [Bp(S('argila','hand'))]
    def wait(self): return [B(dict(strokes=[(circle(50,50,35), 14)])), C(35, 14, "T0.0", "T0.45", -95, 95)]
    def text(self): return [B(text_body(8))]
    def move(self): return [B(move_body(8, 16, 4))]
    def cross(self): return [B(cross_body(8))]

# 06 Obsidiana
ARROW_U = rpoly(arrow_pts((19,7), 86, 0.74), [16, 16, 16, 16])
class Obs(Style):
    id, name = "obsidiana", "Obsidiana"
    fill = ("lin", "L0.16", "D0.06"); border = "BL0.1"; bw = 1.3; dark = 1; shadow = (0.35, 2.6, 3.0); inner = 0
    lw = 6; tip = (22.1, 13.6); handtip = (35, 8)
    def arrow(self): return [Bp(ARROW_U)]
    def hand(self): return [Bp(S('utilo','hand'))]
    def wait(self): return [Sl("BD0.15", 8, circle(50,50,37), 0), C(37, 8, "BD0.4", "BL0.4", -200, 200)]
    def text(self): return [B(text_body(5, IBEAM_ORN), bw=1.75)]
    def move(self): return [B(move_body(6, 15, 2), fill="BD0.15", border="BD0.35", bw=0.6)]
    def cross(self): return [B(cross_body(3.6), fill="BL0.3", border="BD0.3", bw=0.6)]

# 07 Conceito Utilo
class Conceito(Style):
    id, name = "conceito", "Conceito Utilo"
    fill = ("lin", "F|L0.16", "T0.2|D0.06"); border = "B|BL0.1"; bw = 1.15; dark = 0; shadow = (0.32, 2.2, 2.2); inner = 0
    tip = (22.1, 13.6); handtip = (35, 8)
    def arrow(self): return [Bp(ARROW_U)]
    def hand(self): return [Bp(S('utilo','hand'))]
    def wait(self): return [Sl("B@0.6|BD0.15", 7, circle(50,50,36), 0), C(36, 7, "AL0.92", "AL0.3", -90, 190, glow=3)]
    def text(self): return [B(text_body(5))]
    def cross(self): return [B(cross_body(5))]
    def mini(self, rots, a=8, b=38, w=7):
        d = f"M50,{b} L50,{a} M38,{a+12} L50,{a} L62,{a+12}"
        return [B(dict(strokes=[(xf(d, rot(r)), w) for r in rots]))]
    def move(self): return self.mini([0, 90, 180, 270], 9, 37)
    def double(self): return self.mini([0, 180], 7, 36)

STYLES = [Origami(), Gato(), Dardo(), Duo(), Argila(), Conceito()]

# ---------------- montagem nos 32 pontos da grade do cursor ----------------
def place(layers, k, ox, oy):
    """caixa 100 -> grade 32: x' = ox + x*k"""
    f = lambda x, y: (ox + x*k, oy + y*k)
    out = []
    for L in layers:
        L = dict(L)
        if L['k'] == 'B':
            L['fills'] = [xf(d, f) for d in L['fills']]; L['strokes'] = [(xf(d, f), w*k) for d, w in L['strokes']]
            if L['bw'] is not None: L['bw'] = L['bw']*k
            L['scale'] = k
        elif L['k'] == 'C':
            L['cx'], L['cy'] = f(L['cx'], L['cy']); L['r'] *= k; L['w'] *= k; L['glow'] *= k
        elif L['k'] == 'Q':
            pass
        else:
            L['d'] = xf(L['d'], f)
            if 'w' in L: L['w'] *= k
            if 'blur' in L: L['blur'] *= k
            if L['k'] == 'P': L['cx'], L['cy'] = f(L['cx'], L['cy'])
        out.append(L)
    return out
def rotl(layers, deg):
    """gira a descrição (caixa 100) em torno do centro"""
    f = rot(deg); out = []
    for L in layers:
        L = dict(L)
        if L['k'] == 'B':
            L['fills'] = [xf(d, f) for d in L['fills']]; L['strokes'] = [(xf(d, f), w) for d, w in L['strokes']]
        elif 'd' in L: L['d'] = xf(L['d'], f)
        out.append(L)
    return out

KA, KC, KH, KS = 0.245, 0.27, 0.255, 0.155   # seta, centrados, mão, selo
def arrow_at(st, k):
    tx, ty = st.T0 if hasattr(st, 'T0') else st.tip
    return place(st.arrow(), k, 4 - st.tip[0]*k + (st.tip[0]-tx)*0, 3 - st.tip[1]*k), (4, 3)
def centered(layers, k=KC, cx=16, cy=16): return place(layers, k, cx - 50*k, cy - 50*k)

def badge_pin(st):
    body = dict(fills=[circle(50, 38, 30), rpoly([(24,52),(76,52),(50,97)], [3,3,4])])
    return [B(body), Pp("BD0.35" if not st.dark else "D0.5", circle(50, 38, 11))]
def badge_person(st):
    return [B(dict(fills=[circle(50, 28, 20), rpoly([(14,58),(86,58),(86,96),(14,96)], [26,26,6,6])]))]

def roles(st):
    R = {}
    def arrowk(k): return place(st.arrow(), k, 4 - st.tip[0]*k, 3 - st.tip[1]*k)
    hot_arrow = (4, 3)
    R['Arrow'] = (arrowk(KA), hot_arrow)
    small = arrowk(0.205)
    R['Help'] = (small + [dict(k='Q', cx=23.2, cy=23.2, r=6.4)], hot_arrow)
    R['Pin'] = (small + centered(badge_pin(st), KS, 23.4, 22.6), hot_arrow)
    R['Person'] = (small + centered(badge_person(st), KS, 23.4, 22.6), hot_arrow)
    R['AppStarting'] = (small + centered(st.wait(), 0.15, 23.2, 23.2), hot_arrow)
    R['Wait'] = (centered(st.wait()), (16, 16))
    hk = KH; hx, hy = st.handtip
    R['Hand'] = (place(st.hand(), hk, 15.5 - 50*hk, 15.5 - 50*hk), (15.5 + (hx-50)*hk, 15.5 + (hy-50)*hk))
    R['IBeam'] = (centered(st.text()), (16, 16))
    R['Crosshair'] = (centered(st.cross()), (16, 16))
    R['SizeAll'] = (centered(st.move()), (16, 16))
    R['SizeNS'] = (centered(st.double()), (16, 16))
    R['SizeWE'] = (centered(rotl(st.double(), 90)), (16, 16))
    R['SizeNWSE'] = (centered(rotl(st.double(), -45), 0.255), (16, 16))
    R['SizeNESW'] = (centered(rotl(st.double(), 45), 0.255), (16, 16))
    R['UpArrow'] = (centered(st.up()), (16, 16 - 43*KC))
    R['No'] = (centered(st.no()), (16, 16))
    R['NWPen'] = (centered(st.pen()), (16 + (PEN_TIP[0]-50)*KC, 16 + (PEN_TIP[1]-50)*KC))
    return R

def num(x): return f"{x:.3f}".rstrip('0').rstrip('.')
def encode():
    lines = []
    for st in STYLES:
        sh = st.shadow
        lines.append("\t".join(["STYLE", st.id, st.name, st.fill[0], st.fill[1], st.fill[2], st.border, num(st.bw * 0.27), str(st.dark), num(sh[0]), num(sh[1]*0.27), num(sh[2]*0.27), str(st.inner)]))
        for role, (layers, hs) in roles(st).items():
            lines.append("\t".join(["ROLE", role, num(hs[0]), num(hs[1])]))
            for L in layers:
                k = L['k']
                if k == 'B':
                    bw = L['bw'] if L['bw'] is not None else st.bw * L['scale']
                    lines.append("\t".join(["B", L['fill'], L['border'], num(bw), ";".join(L['fills']) or "-", ";".join(f"{d}@{num(w)}" for d, w in L['strokes']) or "-"]))
                elif k == 'T': lines.append("\t".join(["T", L['c'], L['d']]))
                elif k == 'S': lines.append("\t".join(["S", L['c'], num(L['w']), str(L['clip']), L['d']]))
                elif k == 'G': lines.append("\t".join(["G", L['c'], num(L['blur']), num(L['w']), L['d']]))
                elif k == 'P': lines.append("\t".join(["P", L['c'], str(L['rot']), num(L['cx']), num(L['cy']), L['d']]))
                elif k == 'C': lines.append("\t".join(["C", num(L['cx']), num(L['cy']), num(L['r']), num(L['w']), L['c0'], L['c1'], num(L['a0']), num(L['sweep']), num(L['glow'])]))
                elif k == 'Q': lines.append("\t".join(["Q", num(L['cx']), num(L['cy']), num(L['r'])]))
    return "\n".join(lines)

if __name__ == "__main__":
    txt = encode()
    open('/tmp/trace/formas.txt', 'w').write(txt)
    print(len(txt), "bytes", txt.count("\nROLE"), "estados")
