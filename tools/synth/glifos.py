# Gera src/Addons/Synth/MusicGlyphs.cs a partir da Bravura.otf (https://github.com/steinbergmedia/bravura, SIL OFL 1.1):
#   python3 -I tools/synth/glifos.py Bravura.otf src/Addons/Synth/MusicGlyphs.cs
import sys
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
f=TTFont(sys.argv[1]); gs=f.getGlyphSet(); cm=f.getBestCmap()
# 4 espaços da pauta = 1 em; aqui 1 espaço = 100 unidades, eixo y para baixo
k=100/(f['head'].unitsPerEm/4)
L=[('ClaveDeSol',0xE050),('ClaveDeFa',0xE062),('Cheia',0xE0A4),('Vazada',0xE0A3),('Redonda',0xE0A2),('Bemol',0xE260),('Bequadro',0xE261),('Sustenido',0xE262),('PausaInteira',0xE4E3),('PausaMeia',0xE4E4),('Pausa4',0xE4E5),('Pausa8',0xE4E6),('Pausa16',0xE4E7),('Bandeira8Cima',0xE240),('Bandeira8Baixo',0xE241),('Bandeira16Cima',0xE242),('Bandeira16Baixo',0xE243),('Ponto',0xE1E7),('Chave',0xE000)]+[(f'Num{i}',0xE080+i) for i in range(10)]
out=[]
for n,c in L:
    g=gs[cm[c]]; p=SVGPathPen(gs,ntos=lambda v:str(round(v))); g.draw(TransformPen(p,(k,0,0,-k,0,0))); out.append((n,round(g.width*k),p.getCommands()))
s='''namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Os sinais de música da partitura do vídeo, em contorno: 100 unidades são um espaço da pauta, e o zero é a linha em que o sinal se apoia.
    /// Vêm da fonte Bravura, da Steinberg (SIL Open Font License 1.1, em LICENCAS.txt), por tools/synth/glifos.py.
    /// </summary>
    static class MusicGlyphs
    {
'''
for n,w,d in out: s+=f'        public const string {n} = "{d}";\n'
s+='''    }
}
'''
open(sys.argv[2],'w').write(s)
