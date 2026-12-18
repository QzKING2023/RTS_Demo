"""Offline review payload. Use the same triangle stream as the opening site's viewer."""
import sys, base64, gzip, json
from pathlib import Path
import bpy

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path[:0]=[str(HERE.parent/'M1a'),str(HERE.parent/'T1'),str(HERE)]
from webmodel import parts,occlusion,STRIDE,AO_SIZE
from studio import ROOT, ART, OUT, MODELS, NAMES, CELLS, finishes, paints, palette
from layouts import FIELDS

CACHE=OUT/'Web'
DEST=ROOT/'Builds/AtlasM1b/Gallery'


def collect(name):
    bpy.ops.wm.open_mainfile(filepath=str(ART/name))
    return [dict(tag=obj['variant'],pos=list(obj.location),yaw=obj.rotation_euler.z)
        for obj in bpy.context.scene.objects if 'variant' in obj]


def build():
    plans={'site':collect('AtlasM1b.blend'),'district':collect('AtlasM1bUpgrades.blend')}
    models={**{str(k):(v,CELLS[k]) for k,v in NAMES.items()},
            **{str(k):v[:2] for k,v in MODELS.items()},'106':('Engineer',0),'kit':('AtlasRefit',0)}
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
    meta=dict(scene=scene,plans=plans,fields=FIELDS,aoSize=AO_SIZE,vertexBytes=size,stride=STRIDE.size,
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
            '/*STILL*/':base64.b64encode((ROOT/'docs/replays/atlas/m1b/site.jpg').read_bytes()).decode('ascii')
        }.items():
        assert html.count(k)==1,k
        html=html.replace(k,v)
    DEST.mkdir(exist_ok=True,parents=True)
    out=DEST/'Atlas-M1b-3D.html'
    out.write_text(html,encoding='utf-8')
    print('WEB delivered',out.stat().st_size,flush=True)


if __name__=='__main__':
    if 'template' not in sys.argv:build()
    if 'data' not in sys.argv:publish()
