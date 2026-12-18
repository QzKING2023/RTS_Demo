"""Compare moving production vehicles with the actual open factory meshes imported in Unity.
Driveway contact is checked separately from body clearance. All units are world units.
"""
import sys,json,math,struct
from pathlib import Path
import numpy as np
from mathutils import Matrix,Vector,Quaternion
from mathutils.bvhtree import BVHTree
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from check_motion import OUT,load,digest
from egress import META,check as route,BUILD

def car(path):
    with path.open('rb') as f:
        def count():return struct.unpack('<i',f.read(4))[0]
        total=0
        verts=[]
        inds=[]
        for _ in range(count()):
            n=count()
            xyz=np.ndarray(buffer=f.read(n*19),dtype='<f4',shape=(n,3),strides=(19,4))
            verts.append(xyz.copy())
            m=count()
            tri=np.frombuffer(f.read(m*2),dtype='<u2').reshape(-1,3).astype(int)
            assert tri.max()<n
            inds.append(tri+total)
            total+=n
        assert not f.read()
    return np.concatenate(verts).astype(float),np.concatenate(inds)

def opened(parts,rows,level):
    out={}
    # The cargo bay is open for the entire Launch study.
    for index,(k,transform) in enumerate(zip(parts,rows[14,2:].reshape(-1,7),strict=True)):
        if k in ('Hull','Plant','Crane','LeafL','LeafR','Ramp','Hatch','WristR','WristL','ToolR','ToolL'):
            assert np.max(np.abs(rows[:,2+index*7:9+index*7]-transform))<.00001,k
        parent,_,mesh=parts[k]
        x,y,z,qx,qy,qz,qw=transform
        local=Matrix.LocRotScale(Vector((x,y,z)),Quaternion((qw,qx,qy,qz)),None)
        world=out[parent][0]@local if parent else local
        m=np.array(world,dtype=float)
        p,faces=mesh[level]
        pts=p@m[:3,:3].T + m[:3,3]+[0,4,0]
        out[k]=(world,pts,np.asarray(faces,dtype=int))
    return out


def corridor(parts,frames):
    tests=[]
    for l in range(3):
        bodies=opened(parts,frames['Launch'],l)
        for k,(_,pts,faces) in bodies.items():
            mask=(pts[faces].min(1)<[1.23,2.32,-1.86]).all(1)&(pts[faces].max(1)>[-1.23,-.03,-13]).all(1)
            if not np.any(mask):continue
            tri=faces[mask]
            tests.append((l,k,pts[tri].min((0,1)),pts[tri].max((0,1)),
               BVHTree.FromPolygons(pts.tolist(),tri.tolist(),all_triangles=True)))
    print('In passage',[(i,k) for i,k,*_ in tests],flush=True)
    return tests

def vehicle(row):
    points,indices=car(OUT/'Stage'/f"{row['id']}.bin")
    points[:,1]+=1
    points*=row['radius']
    assert np.max(np.abs(points[:,0]))<1.23
    return points,indices

def transform(points,station):
    dist,rise,tilt=station
    s,c=math.sin(math.radians(tilt)),math.cos(math.radians(tilt))
    x,y,z=points.T
    pv=np.array([-x,y*c-z*s+rise,-z*c-y*s-dist]).T
    assert pv[:,1].min()>-.03 and pv[:,1].max()<2.32 and pv[:,2].max()<-1.86 and pv[:,2].min()>-13
    return pv

def collision(pv,indices,tests):
    lo,hi=pv.min(0),pv.max(0)
    tree=None
    for l,k,base,cap,solid in tests:
        if np.any(lo>cap) or np.any(hi<base):continue
        if tree is None:tree=BVHTree.FromPolygons(pv.tolist(),indices,all_triangles=True)
        if tree.overlap(solid):return l,k
    return None

def steps(stations,n):
    table=np.asarray(stations)
    for m in range((len(table)-1)*n+1):
        j,r=divmod(m,n)
        yield j,(table[j] if not r else table[j]*(1-r/n)+table[j+1]*(r/n)),r

def solve(tests,src):
    # Lift only in the neighbourhood of an actual triangle intersection. Preserve the pitch and speed.
    fixes={}
    for entry in META['unity']['designScale']:
        row=route(entry)
        v,faces=vehicle(row)
        # The body check below uses every triangle. This solver only needs the wheels and tracks.
        d=faces[np.min(v[faces,1],axis=1)<.64].tolist()
        correction=np.zeros(len(row['stations']))
        for j,q,r in steps(row['stations'],16):
            pv=transform(v,q)
            hit=collision(pv,d,tests)
            if not hit:continue
            assert hit[1] in ('Ramp','Plant'),hit
            top=.001
            while collision(pv+[0,top,0],d,tests):
                top*=2
                assert top<.065,(row['id'],j,hit)
            bottom=0.
            for _ in range(9):
                trial=(bottom+top)*.5
                if collision(pv+[0,trial,0],d,tests):bottom=trial
                else:top=trial
            for i in ([j,j+1] if r else [j]):
                correction[i]=max(correction[i],top+.00065)
        # Round the short transitions instead of stepping a whole wheel at one sample.
        result=correction.copy()
        for i,f in enumerate(correction):
            if not f:continue
            for delta,weight in [(1,.72),(2,.32),(3,.08)]:
                for h in [i-delta,i+delta]:
                    if 0<=h<len(result):result[h]=max(result[h],f*weight)
        fixes[row['id']]=[round(float(x),6) for x in result]
        print('support',row['id'],np.count_nonzero(correction),max(fixes[row['id']]),flush=True)
    report=dict(source=digest(src),profile=fixes)
    (BUILD/'Shape/support.json').write_text(json.dumps(report,separators=(',',':'))+'\n',encoding='utf8')

def check(tests,src):
    rows=json.loads((OUT/'Shape/egress.json').read_bytes())['vehicles']
    report=dict(source=digest(src),stationsPerRoute=161,substeps=16,levels=3,vehicles={},
                reach=dict(x=[-1.23,1.23],y=[-.03,2.32],z=[-13,-1.86]),candidates=[(i,k) for i,k,*_ in tests])
    hits=[]
    for row in rows:
        pid=row['id']
        path=OUT/'Stage'/f'{pid}.bin'
        points,indices=vehicle(row)
        # Restrict by a per-face lower bound on height throughout the pitch range.
        assert max(abs(sample[2]) for sample in row['stations'])<=12
        assert min(sample[1] for sample in row['stations'])>=0.
        bottom=points[:,1]*math.cos(math.radians(12))-abs(points[:,2])*math.sin(math.radians(12))
        faces=indices[bottom[indices].min(1)<=max(c[3][1] for c in tests)].tolist()
        assert len(row['stations'])==161
        count=0
        for j,q,r in steps(row['stations'],report['substeps']):
            pv=transform(points,q)
            hit=collision(pv,faces,tests)
            if hit:hits.append([pid,j,r,*hit])
            count+=1
        report['vehicles'][pid]=dict(sha256=digest(path),triangles=len(indices),samples=count)
        print(pid,count,'crossings',len(hits),hits[:3],flush=True)
    report['intersections']=hits
    output=OUT/('Studio/passage.json' if hits else 'Shape/passage.json')
    output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf8')
    assert not hits,hits[:6]

if __name__=='__main__':
    src=OUT/'Stage/colossus.bin'
    parts,_,frames=load(src)
    tests=corridor(parts,frames)
    if 'solve' in sys.argv:solve(tests,src)
    else:check(tests,src)
