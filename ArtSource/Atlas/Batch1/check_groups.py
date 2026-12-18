"""Blender background check of sampled group clearances using the actual viewer buffer."""
import gzip,sys,json,math,hashlib
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from plans import OUT,PLANS,CELL,aligned,REACH
import numpy as np
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree

path=OUT/'Web'
info=json.loads((path/'models.json').read_text(encoding='utf-8'))
buf=gzip.decompress((path/'data.gz').read_bytes())
vertices=np.ndarray((info['vertexBytes']//info['stride'],3),dtype='<f4',buffer=buf,strides=(info['stride'],4))
assert info['start']=='site' and info['prior']
assert info['plans']=={k:v for k,v in PLANS.items() if k!='pair'}
assert info['aligned']==aligned(info['plans'])
views=dict(info['plans'])
for group,pair in info['aligned'].items():
    for angle,items in pair.items():views[group+'/'+angle]=dict(items=items)
layouts=[(name,plan,old) for name,plan in views.items() for old in (False,True)
         if not old or any(str(row['id']) in info['prior'] for row in plan['items'])]

def unit(code,t,level):
    def ramp(a,b):
        f=max(0,min(1,(1-abs(2*t-1)-a)/(b-a)))
        return f*f*(3-2*f)
    q=math.sin(t*math.tau)
    curves=dict(Stroke=(1-math.cos(t*math.tau))*.5,Swing=q,First=max(0,q),Second=max(0,-q),
                Spread=ramp(0,.27),Plant=ramp(.27,.5),Aim=ramp(.5,.88),Kick=ramp(.9,1))
    model=info['scene'][str(code)]
    lod=model['lods'][level]
    pivots={k['name']:Vector(k['pivot']) for k in lod}
    points=[]
    for part in lod:
        frame=Matrix.Identity(4)
        for drive in model['chains'].get(part['name'],[]):
            axis=drive['axis']
            v=drive['amount']*curves[drive['curve']]
            p=pivots[drive['part']]
            if axis in ('X','Y','Z'):m=Matrix.Translation(p)@Matrix.Rotation(math.radians(v),4,axis)@Matrix.Translation(-p)
            elif axis=='Slide':m=Matrix.Translation((0,v,0))
            elif axis=='Down':m=Matrix.Translation((0,0,-v))
            elif axis=='Across':m=Matrix.Translation((v,0,0))
            else:
                assert axis=='Recoil'
                a=math.radians(drive['angle'])
                m=Matrix.Translation((0,v*math.cos(a),-v*math.sin(a)))
            frame=m@frame
        a=part['start']
        points.append(vertices[a:a+part['count']]@np.asarray(frame.to_3x3()).T+np.asarray(frame.translation))
    return np.concatenate(points)*model['size']

def sweep(level,t):
    checked=0
    local={}
    for group,plan,old in layouts:
        tree={}
        geometries={}
        def hull(i):
            if i not in tree:
                pts=geometries[i][0]
                tree[i]=BVHTree.FromPolygons(pts.tolist(),np.arange(len(pts)).reshape(-1,3).tolist(),all_triangles=True)
            return tree[i]
        for row in plan['items']:
            i=str(row['id'])
            if old:i=info['prior'].get(i,i)
            if i not in local:
                points=local[i]=unit(i,t,level)
                if row['id'] in REACH:
                    w,back,front=REACH[row['id']]
                    assert np.max(np.abs(points[:,0]))<=w and -points[:,1].min()<=front and points[:,1].max()<=back,(i,t,level)
            yaw=np.asarray(Matrix.Rotation(math.radians(row['yaw']),3,'Z'))
            pts=local[i]@yaw.T+np.array([row['x']*CELL,row['y']*CELL,0])
            low,high=pts.min(axis=0),pts.max(axis=0)
            if '/' in group:
                assert all(b[0]+.38<low[0] for _,_,b in geometries.values()),(group,i,level,t)
            neighbors=[j for j,(_,a,b) in geometries.items() if (a<high).all() and (low<b).all()]
            geometries[i]=(pts,low,high)
            for j in neighbors:
                overlaps=hull(i).overlap(hull(j))
                if overlaps:bad.append((group,i,j,level,t,len(overlaps)))
            checked+=1
    return checked

bad=[]
totals=[]
frames=(0,.125,.135,.25,.325,.4,.44,.5,.56,.6,.675,.75,.865,.875)
for lod in range(3):
    count=sum(sweep(lod,f) for f in frames)
    totals.append(count)
    print('CHECKED',lod,len(frames),count,'instances',len(bad),'overlaps',flush=True)
if bad:print('CONTACT',bad[:35],flush=True)
assert not bad
summary=(f"PASS {len(views)} layouts and {len(layouts)-len(views)} prior variants, "
         f"{len(frames)} poses, 3 levels, {sum(totals)} instances, no inter-model mesh intersections")
report=[summary,'Phases: '+', '.join(map(str,frames))]
for key,plan,old in layouts:
    report.append(key+(' (before)' if old else '')+'  '+', '.join(str(o['id']) for o in plan['items']))
for name in ('models.json','data.gz'):
    report.append(hashlib.sha256((path/name).read_bytes()).hexdigest()+'  '+name)
(path/'groups.txt').write_text('\n'.join(report)+'\n',encoding='utf-8')
print(summary)
