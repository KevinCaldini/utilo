import cv2, numpy as np, json, sys
U=12
def load(f):
    im=cv2.imread(f'/mnt/user-data/uploads/{f}-image.png'); return im
def mask_for(im, box, mode, thr, pad=4):
    x,y,w,h=box; x0,y0=max(0,x-pad),max(0,y-pad); x1,y1=x+w+pad,y+h+pad
    c=im[y0:y1,x0:x1]
    big=cv2.resize(c,None,fx=U,fy=U,interpolation=cv2.INTER_CUBIC)
    lab=cv2.cvtColor(big,cv2.COLOR_BGR2LAB).astype(float)
    L=lab[:,:,0]
    # fundo = mediana da borda
    edge=np.concatenate([lab[0],lab[-1],lab[:,0],lab[:,-1]])
    bg=np.median(edge,axis=0)
    if mode=='light': m=L>bg[0]+thr
    elif mode=='dark': m=L<bg[0]-thr
    else: m=np.linalg.norm(lab-bg,axis=2)>thr
    m=m.astype(np.uint8)*255
    m=cv2.GaussianBlur(m,(0,0),U*0.35); m=(m>127).astype(np.uint8)*255
    return m,(x0,y0),big
def contours(m, minarea=0.02):
    cs,hi=cv2.findContours(m,cv2.RETR_CCOMP,cv2.CHAIN_APPROX_NONE)
    A=m.shape[0]*m.shape[1]
    out=[]
    for i,c in enumerate(cs):
        if cv2.contourArea(c)>A*minarea*(0.15 if hi[0][i][3]>=0 else 1): out.append((c,hi[0][i][3]>=0))
    return out
def smooth_path(c, off, scale, origin, eps=0.9):
    pts=c[:,0,:].astype(float)
    # suaviza ao longo do contorno
    n=len(pts); k=int(U*0.9)|1
    ker=np.ones(k)/k
    xs=np.convolve(np.r_[pts[-k:,0],pts[:,0],pts[:k,0]],ker,'same')[k:-k]
    ys=np.convolve(np.r_[pts[-k:,1],pts[:,1],pts[:k,1]],ker,'same')[k:-k]
    p=np.stack([xs,ys],1).astype(np.float32).reshape(-1,1,2)
    ap=cv2.approxPolyDP(p,eps*U*0.25,True)[:,0,:]
    # para coords: px original -> caixa 100
    q=[((off[0]+a/U-origin[0])*scale,(off[1]+b/U-origin[1])*scale) for a,b in ap]
    # Catmull-Rom -> Bezier
    n=len(q); d=f"M{q[0][0]:.2f},{q[0][1]:.2f}"
    for i in range(n):
        p0,p1,p2,p3=q[i-1],q[i],q[(i+1)%n],q[(i+2)%n]
        c1=(p1[0]+(p2[0]-p0[0])/6,p1[1]+(p2[1]-p0[1])/6); c2=(p2[0]-(p3[0]-p1[0])/6,p2[1]-(p3[1]-p1[1])/6)
        d+=f" C{c1[0]:.2f},{c1[1]:.2f} {c2[0]:.2f},{c2[1]:.2f} {p2[0]:.2f},{p2[1]:.2f}"
    return d+"Z", len(q)
