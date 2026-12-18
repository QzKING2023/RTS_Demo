"""Verify scale and clearance in every offline layout, using the actual packed vertex stream."""
import gzip,sys,json,math,hashlib
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from plans import *
from clearance import curves,transform
from motions import chains
import numpy as np
from types import SimpleNamespace
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree

cache=OUT/'Web'
meta=json.loads((cache/'models.json').read_text(encoding='utf-8'))
buf=gzip.decompress((cache/'data.gz').read_bytes())
vertices=np.ndarray((meta['vertexBytes']//meta['stride'],3),dtype='<f4',buffer=buf,strides=(meta['stride'],4))
assert meta['start']=='site' and meta['plans']==PLANS
assert meta['prior']=={str(i):'old'+str(i) for i in IDS if version(i)>1}
assert set(meta['scene'])==set(map(str,ALL))|set(meta['prior'].values())
assert meta['aligned']==aligned(PLANS) and meta['groups']==FAMILIES
for i in ALL:
    model=meta['scene'][str(i)]
    assert (model['size'],model['version'],model['chains'])==(radius(i),version(i),chains(i))
    assert len(model['lods'])==3
views={k:p['items'] for k,p in PLANS.items()}
for group,pair in meta['aligned'].items():
    for angle,items in pair.items():views[group+'/'+angle]=items
views['site/plan']=meta['aligned']['site']['front']

def unit(code,rate,level,prior):
    key=meta['prior'].get(str(code),str(code)) if prior else str(code)
    model=meta['scene'][key]
    assert model['version']==version(code)-int(key.startswith('old'))
    lod=model['lods'][level]
    d={p['name']:SimpleNamespace(origin=Vector(p['pivot'])) for p in lod}
    points=[]
    for part in lod:
        m=transform(d,model['chains'].get(part['name'],[]),rate)
        a=part['start']
        points.append(vertices[a:a+part['count']]@np.asarray(m.to_3x3()).T+np.asarray(m.translation))
    return np.concatenate(points)*model['size']

def sweep(level,t,prior):
    checked=0
    rate=curves(t)
    positions={}
    for group,items in views.items():
        tree={}
        geo={}
        def hull(i):
            if i not in tree:
                pts=geo[i][0]
                tree[i]=BVHTree.FromPolygons(pts.tolist(),np.arange(len(pts)).reshape(-1,3).tolist(),all_triangles=True)
            return tree[i]
        for row in items:
            i=row['id']
            if i not in positions:positions[i]=unit(i,rate,level,prior)
            yaw=np.asarray(Matrix.Rotation(math.radians(row['yaw']),3,'Z'))
            h=row['h']*(1-rate['Park'] if i in FREIGHT else 1)
            if group in ('site/front','site/side'):h+=2.85*(tier(i)-1)
            pts=positions[i]@yaw.T+np.array([row['x']*CELL,row['y']*CELL,h])
            low,high=pts.min(axis=0),pts.max(axis=0)
            assert low[2]>-.002,(group,i,level,t,low[2])
            for j,(_,a,b) in geo.items():
                if '/' in group:
                    # Multiple rows are separated on the tarmac in plan, and vertically in front/profile.
                    axis=1 if group.endswith('/plan') else 2
                    gaps=np.maximum(low-b,a-high)
                    gap=max(gaps[0],gaps[axis]) if group.startswith('site/') or group.endswith('/plan') else low[0]-b[0]
                    margins[group]=min(float(gap),margins.get(group,999))
            neighbors=[j for j,(_,a,b) in geo.items() if (a<high).all() and (low<b).all()]
            geo[i]=(pts,low,high)
            for j in neighbors:
                overlaps=hull(i).overlap(hull(j))
                if overlaps:bad.append((prior,group,i,j,level,t,len(overlaps)))
            checked+=1
    return checked

bad=[]
totals=[]
margins={}
frames=(0,.056,.0625,.106,.11,.125,.2,.215,.25,.265,.315,.375,.425,.465,.5,.585,.625,.735,.75,.8,.875)
for prior in (False,True):
    for lod in range(3):
        count=sum(sweep(lod,f,prior) for f in frames)
        totals.append(count)
        print('CHECKED','first' if prior else 'revised',lod,len(frames),count,'instances',len(bad),'overlaps',flush=True)
print('GAPS',[(k,round(v,4)) for k,v in margins.items()],flush=True)
if bad:print('CONTACT',bad[:18],flush=True)
assert not bad
assert min(margins.values())>.06
summary=f"PASS {len(views)} offline layouts, {len(frames)} poses, 3 levels, 2 revisions, {sum(totals)} instances, no inter-model mesh intersections"
report=[summary,'Phases: '+', '.join(map(str,frames))]
for key,items in views.items():
    report.append(key+'  '+', '.join(str(o['id']) for o in items))
for name in ('models.json','data.gz'):
    report.append(hashlib.sha256((cache/name).read_bytes()).hexdigest()+'  '+name)
(cache/'groups.txt').write_text('\n'.join(report)+'\n',encoding='utf-8')
print(summary)
