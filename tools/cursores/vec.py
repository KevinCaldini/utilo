import cv2, numpy as np, json
from trace import U
F={'origami':'b50d76e9','gato':'f4347d23','dardo':'23cb0bee','duo':'2f476436','argila':'8e22c0d6','obs':'f42c2b4f','utilo':'5a7d2e9e'}
def crop(f,box,pad=5):
    im=cv2.imread(f'/mnt/user-data/uploads/{f}-image.png'); x,y,w,h=box
    x0,y0=max(0,x-pad),max(0,y-pad); c=im[y0:y+h+pad,x0:x+w+pad]
    return cv2.resize(c,None,fx=U,fy=U,interpolation=cv2.INTER_CUBIC)
def silhouette(big,mode,thr,holes=False):
    lab=cv2.cvtColor(big,cv2.COLOR_BGR2LAB).astype(float)
    edge=np.concatenate([lab[0],lab[-1],lab[:,0],lab[:,-1]]); bg=np.median(edge,axis=0)
    if mode=='light': m=lab[:,:,0]>bg[0]+thr
    else: m=np.linalg.norm(lab-bg,axis=2)>thr
    m=cv2.GaussianBlur(m.astype(np.uint8)*255,(0,0),U*0.5); m=(m>127).astype(np.uint8)
    n,l,st,_=cv2.connectedComponentsWithStats(m)
    if n>1:
        k=1+np.argmax(st[1:,4]); m=(l==k).astype(np.uint8)
    if not holes:
        cs,_=cv2.findContours(m,cv2.RETR_EXTERNAL,cv2.CHAIN_APPROX_NONE)
        m=np.zeros_like(m); cv2.drawContours(m,cs,-1,1,-1)
    return m*255
def to_path(m, T, smooth=0.9, eps=0.25, straight=False):
    cs,hi=cv2.findContours(m,cv2.RETR_CCOMP,cv2.CHAIN_APPROX_NONE)
    d=""; A=m.size
    for i,c in enumerate(cs):
        if cv2.contourArea(c)<A*0.0008: continue
        pts=c[:,0,:].astype(float)
        k=max(1,int(U*smooth))|1
        if len(pts)>3*k and not straight:
            ker=np.ones(k)/k
            xs=np.convolve(np.r_[pts[-k:,0],pts[:,0],pts[:k,0]],ker,'same')[k:-k]
            ys=np.convolve(np.r_[pts[-k:,1],pts[:,1],pts[:k,1]],ker,'same')[k:-k]
            pts=np.stack([xs,ys],1)
        ap=cv2.approxPolyDP(pts.astype(np.float32).reshape(-1,1,2),eps*U*(2.2 if straight else 1),True)[:,0,:]
        q=[T(a,b) for a,b in ap]; n=len(q)
        if n<3: continue
        if straight:
            d+="M"+" L".join(f"{x:.2f},{y:.2f}" for x,y in q)+"Z "
            continue
        d+=f"M{q[0][0]:.2f},{q[0][1]:.2f}"
        for j in range(n):
            p0,p1,p2,p3=q[j-1],q[j],q[(j+1)%n],q[(j+2)%n]
            c1=(p1[0]+(p2[0]-p0[0])/6,p1[1]+(p2[1]-p0[1])/6); c2=(p2[0]-(p3[0]-p1[0])/6,p2[1]-(p3[1]-p1[1])/6)
            d+=f" C{c1[0]:.2f},{c1[1]:.2f} {c2[0]:.2f},{c2[1]:.2f} {p2[0]:.2f},{p2[1]:.2f}"
        d+="Z "
    return d
def fit(m, size=86):
    ys,xs=np.nonzero(m); x0,x1,y0,y1=xs.min(),xs.max(),ys.min(),ys.max()
    s=size/max(x1-x0,y1-y0); cx,cy=(x0+x1)/2,(y0+y1)/2
    return lambda a,b:(50+(a-cx)*s,50+(b-cy)*s)
def regions(big,m,k,T,straight=False,minfrac=0.01,smooth=0.6):
    lab=cv2.cvtColor(big,cv2.COLOR_BGR2LAB)
    inner=cv2.erode(m,np.ones((int(U*0.8),)*2,np.uint8))
    px=lab[inner>0].astype(np.float32)
    _,lbl,cen=cv2.kmeans(px,k,None,(cv2.TERM_CRITERIA_EPS+cv2.TERM_CRITERIA_MAX_ITER,50,0.5),5,cv2.KMEANS_PP_CENTERS)
    full=np.full(m.shape,-1,np.int32); full[inner>0]=lbl[:,0]
    # preenche borda com vizinho mais próximo
    out=[]
    order=np.argsort([-(lbl==i).sum() for i in range(k)])
    for i in order:
        r=(full==i).astype(np.uint8)*255
        r=cv2.medianBlur(r,int(U*0.9)|1)
        r=cv2.bitwise_and(r,m)
        if r.sum()/255 < m.sum()/255*minfrac: continue
        c=cen[i].reshape(1,1,3).astype(np.uint8); rgb=cv2.cvtColor(c,cv2.COLOR_LAB2RGB)[0,0]
        out.append(('#%02x%02x%02x'%tuple(rgb), to_path(r,T,smooth=smooth,straight=straight), float(cen[i][0])))
    return out
