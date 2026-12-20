import json, base64, cv2
from vec import *
# estilo, papel, box, modo, limiar, k regiões (0 = só silhueta), reto?
J=[('origami','arrow',(42,53,53,68),'light',22,6,True),('origami','hand',(115,59,48,59),'light',22,6,True),
   ('gato','arrow',(26,39,60,67),'light',22,3,False),('gato','hand',(106,49,50,58),'light',22,3,False),
   ('dardo','arrow',(32,40,56,66),'any',14,5,False),('dardo','hand',(100,42,60,66),'any',14,4,False),
   ('duo','arrow',(18,27,49,56),'light',22,4,False),('duo','hand',(89,28,48,57),'light',22,0,False),
   ('argila','arrow',(29,30,52,71),'light',22,0,False),('argila','hand',(103,35,50,62),'light',22,0,False),
   ('obs','arrow',(42,129,38,46),'light',8,0,False),('obs','hand',(108,128,40,40),'light',8,0,False),
   ('utilo','arrow',(39,117,32,40),'light',22,0,False),('utilo','hand',(107,118,34,42),'light',22,0,False),
   ('utilo','text',(46,196,15,33),'light',22,0,False),('utilo','move',(107,194,34,35),'light',22,0,False),('utilo','cross',(177,195,34,33),'light',22,0,False),
   ('obs','text',(46,205,20,44),'light',12,0,False),('obs','move',(110,205,40,44),'light',12,0,False),('obs','cross',(180,205,42,42),'light',12,0,False)]
out={}; rows=""
for st,role,box,mode,thr,k,straight in J:
    big=crop(F[st],box); m=silhouette(big,mode,thr,holes=(role=='cross'))
    T=fit(m); sil=to_path(m,T,smooth=(1.7 if st in ('utilo','obs') else 1.0), eps=0.2)
    regs=regions(big,m,k,T,straight) if k else []
    out.setdefault(st,{})[role]={'sil':sil,'regs':regs}
    _,png=cv2.imencode('.png',cv2.resize(big,None,fx=0.25,fy=0.25)); b=base64.b64encode(png).decode()
    body=f'<path d="{sil}" fill="#e9ebee" stroke="#9aa1ab" stroke-width="1.6"/>'+"".join(f'<path d="{d}" fill="{c}" fill-rule="evenodd"/>' for c,d,_ in regs)
    rows+=f'<div class="t"><img src="data:image/png;base64,{b}"><svg viewBox="0 0 100 100" width="150" height="150">{body}</svg><span>{st} {role}</span></div>'
json.dump(out,open('vec.json','w'))
open('cmp.html','w').write(f'<html><body style="background:#3a424c;margin:0;display:flex;flex-wrap:wrap;gap:8px;width:1400px;font:12px sans-serif;color:#fff">'
 '<style>.t{{display:flex;align-items:center;gap:6px}} img{{height:150px}}</style>'+rows+'</body></html>')
