import math
A=math.radians(25)            # meia abertura da ponta (ponta de 50°)
AX=(math.sin(A),math.cos(A)); PL=(-math.cos(A),math.sin(A))   # eixo e perpendicular (lado esquerdo)
def W(T,u,v): return (T[0]+u*AX[0]+v*PL[0], T[1]+u*AX[1]+v*PL[1])
def mirror(T,pts): return [W(T,u,-v) for u,v in pts]
def half(T,pts): return [W(T,u,v) for u,v in pts]
def arrow_pts(T,E,k):
    """Seta simétrica: ponta, canto direito, entalhe, canto esquerdo (lado esquerdo vertical)."""
    c=(E*math.cos(A),E*math.sin(A))
    return [W(T,0,0), W(T,c[0],-c[1]), W(T,k*E,0), W(T,c[0],c[1])]
