"""Offline WebGL export. A selection of complete families can be reviewed during production."""
import sys, base64, gzip, json
from pathlib import Path
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),str(here.parent/'M1a'),str(here.parent/'T1')]
from webmodel import parts,occlusion,STRIDE,AO_SIZE
from foundry import finishes, paints, palette
from plans import *
from motions import chains
from comparison import append_before


CACHE=OUT/'Web'
DEST=BUILDS/'Gallery'
def build(selection):
    chosen={i['id'] for k in selection for i in PLANS[k]['items']} if selection else set(ALL)
    plans={k:p for k,p in PLANS.items() if all(i['id'] in chosen for i in p['items'])}
    start=selection[0] if selection else 'site'
    families={k:v for k,v in FAMILIES.items() if k in plans}
    stream=bytearray()
    scene={}
    for i in sorted(chosen):
        name=MODEL[i]
        lods=parts(name,stream)
        scene[str(i)]=dict(cells=3 if i==108 else 0,family=family(i) if i in IDS else '',band=PRODUCTS[i][5] if i in IDS else '',version=version(i),size=radius(i),tier=tier(i),study=i in IDS,name=name,lods=lods,chains=chains(i))
        print('WEB',i,[sum(p['count'] for p in lod)//3 for lod in lods],flush=True)
    prior,old_maps=append_before(scene,stream,STRIDE.size,AO_SIZE,chosen)
    size=len(stream)
    for i in sorted(chosen):
        scene[str(i)]['ao']=len(stream)
        stream.extend(occlusion(MODEL[i]))
    for key,ao in old_maps.items():
        scene[key]['ao']=len(stream)
        stream.extend(ao)
    finishes()
    meta=dict(scene=scene,prior=prior,plans=plans,aligned=aligned(plans),cell=CELL,labels={i:title(i) for i in sorted(chosen)},
              groups=families,start=start,aoSize=AO_SIZE,vertexBytes=size,stride=STRIDE.size,
              seats=[palette['Seat'+side+str(n)] for side in 'AB' for n in range(1,5)]+[palette['TurretHighlight']],
              pigments=[list(p.diffuse_color[:3]) for p in paints])
    compressed=gzip.compress(stream,compresslevel=6,mtime=0)
    CACHE.mkdir(exist_ok=True,parents=True)
    (CACHE/'models.json').write_text(json.dumps(meta,separators=(',',':')),encoding='utf-8')
    (CACHE/'data.gz').write_bytes(compressed)
    print('WEB packed',size,len(stream),len(compressed),flush=True)

def publish():
    html=(here/'viewer.html').read_text(encoding='utf-8')
    info=(CACHE/'models.json').read_text(encoding='utf-8')
    start=json.loads(info)['start']
    still=OUT/'Site'/(start+'.png')
    compact=DOC/(start+'.jpg')
    if compact.exists() and (not still.exists() or compact.stat().st_mtime_ns>=still.stat().st_mtime_ns):
        still=compact
        html=html.replace('data:image/png;base64,/*STILL*/','data:image/jpeg;base64,/*STILL*/')
    renderer=(ART/'M1c/renderer.js').read_text(encoding='utf-8')
    # From below, use diffuse fill and hide the simulated ground behind the model.
    renderer=renderer.replace('vec2 xy=pt.xy',"""if(facing.z<.002){
    frag=vec4(silhouette?vec3(.81,.87,.89):mix(vec3(.21,.31,.39),vec3(.37,.49,.56),.5+.5*plane.y),1.);
    return;
 }
 vec2 xy=pt.xy""").replace('vec3 color=mix(paint',"""diffuse+=vec3(.45,.48,.5)*max(0.,-front.z)*max(0.,-n.z);
 vec3 color=mix(paint""")
    for k,v in {
            '/*RENDER*/':renderer,
            '/*META*/':info,
            '/*DATA*/':base64.b64encode((CACHE/'data.gz').read_bytes()).decode('ascii'),
            '/*STILL*/':base64.b64encode(still.read_bytes()).decode('ascii')
        }.items():
        assert html.count(k)==1,k
        html=html.replace(k,v)
    DEST.mkdir(exist_ok=True,parents=True)
    out=DEST/('Atlas-Batch2-3D.html' if start=='site' else 'Atlas-'+start+('-v'+str(max(version(i) for i in FAMILIES[start])) if start in FAMILIES and any(version(i)>1 for i in FAMILIES[start]) else '')+'-3D.html')
    temp=out.with_suffix('.tmp')
    temp.write_text(html,encoding='utf-8')
    temp.replace(out)
    print('WEB delivered',out.name,out.stat().st_size,flush=True)

if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    if 'template' not in args:build([i for i in args if i in PLANS])
    if 'data' not in args:publish()
