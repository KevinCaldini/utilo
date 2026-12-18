import sys, re, json
sys.path.insert(0,'/tmp/trace')
import preview as pv
styles = {s['h'][1]: s for s in pv.parse(open('/tmp/trace/formas.txt').read())}
print(list(styles))
CUSTOM = (pv.hx("#C9B6FF"), pv.hx("#6B5BB8"), pv.hx("#FFD76B"))
def svg(st, role, pal, ph=0.0):
    x = pv.render(styles[st], role, pal, ph, 0.7)
    x = re.sub(r'<circle[^>]*class="hot"/>', '', x).replace('{W}', '100%')
    return x
D = {}
for st in styles:
    for pn, pal in (('l', pv.LIGHT), ('d', pv.DARK), ('c', CUSTOM)):
        D[f'{st}_{pn}_Arrow'] = svg(st, 'Arrow', pal)
        D[f'{st}_{pn}_Hand'] = svg(st, 'Hand', pal)
        D[f'{st}_{pn}_IBeam'] = svg(st, 'IBeam', pal)
        for i in range(12):
            D[f'{st}_{pn}_Wait{i}'] = svg(st, 'Wait', pal, i/12)
HOT = {st: {r: styles[st]['roles'][r][1] for r in ('Arrow','Hand','IBeam','Wait')} for st in styles}
open('/home/user/utilo/tools/videos/cursores.js','w').write('const CURS='+json.dumps(D)+';\nconst CURHOT='+json.dumps(HOT)+';\n')
