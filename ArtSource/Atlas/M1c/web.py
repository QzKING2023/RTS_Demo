"""Offline review payload. Use the same triangle stream as the opening site's viewer."""
import sys, base64, gzip, json
from pathlib import Path

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path[:0]=[str(HERE),str(HERE.parent/'M1a'),str(HERE.parent/'T1')]
from webmodel import parts,occlusion,STRIDE,AO_SIZE
from foundry import finishes, paints, palette
from layouts import ALL, PLANS, validate
from catalog import *

CACHE=OUT/'Web'
DEST=BUILDS/'Gallery'
REFERENCE_LABELS={106:'工程兵',111:'轻坦',107:'物质矿机',108:'通用母厂',109:'电厂 T1',
                  170:'电厂 T2',172:'物质仓 T1',175:'核心雷达 T3'}


def build():
    validate()
    models={**{str(k):v for k,v in ALL.items()},'kit':('AtlasRefit',0)}
    stream=bytearray()
    scene={}
    for key,(name,cells) in models.items():
        lods=parts(name,stream)
        scene[key]=dict(cells=cells,size=(cells*2/3 if cells else .6),lods=lods)
        print('WEB',key,[sum(p['count'] for p in lod)//3 for lod in lods],flush=True)
    size=len(stream)
    for key,(name,_) in models.items():
        scene[key]['ao']=len(stream)
        stream.extend(occlusion(name))
    finishes()
    meta=dict(scene=scene,plans=PLANS,draft=DRAFT,cell=CELL,labels={**REFERENCE_LABELS,**{i:title(i) for i in IDS}},
              families=LABELS,groups=GROUPS,marine=sorted(WATER),aoSize=AO_SIZE,vertexBytes=size,stride=STRIDE.size,
              seats=[palette['Seat'+side+str(n)] for side in 'AB' for n in range(1,5)]+[palette['TurretHighlight']],
              pigments=[list(p.diffuse_color[:3]) for p in paints])
    compressed=gzip.compress(stream,compresslevel=6,mtime=0)
    CACHE.mkdir(exist_ok=True,parents=True)
    (CACHE/'models.json').write_text(json.dumps(meta,separators=(',',':')),encoding='utf-8')
    (CACHE/'data.gz').write_bytes(compressed)
    print('WEB packed',size,len(stream),len(compressed),flush=True)


def publish():
    html=(HERE/'viewer.html').read_text(encoding='utf-8')
    for k,v in {
            '/*RENDER*/':(HERE/'renderer.js').read_text(encoding='utf-8'),
            '/*META*/':(CACHE/'models.json').read_text(encoding='utf-8'),
            '/*DATA*/':base64.b64encode((CACHE/'data.gz').read_bytes()).decode('ascii'),
            '/*STILL*/':base64.b64encode((DOC/'site.jpg').read_bytes()).decode('ascii')
        }.items():
        assert html.count(k)==1,k
        html=html.replace(k,v)
    DEST.mkdir(exist_ok=True,parents=True)
    out=DEST/'Atlas-M1c-3D.html'
    out.write_text(html,encoding='utf-8')
    print('WEB delivered',out.stat().st_size,flush=True)


if __name__=='__main__':
    if 'template' not in sys.argv:build()
    if 'data' not in sys.argv:publish()
