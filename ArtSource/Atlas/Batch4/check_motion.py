"""Inspect Unity's sampled local matrices against the imported skinned-by-part geometry.
This is a scoped mechanical test, separate from live gameplay and physics.
"""
import sys,json,struct,itertools,math,hashlib
from pathlib import Path
import numpy as np
from mathutils import Matrix,Vector,Quaternion
from mathutils.bvhtree import BVHTree
HERE=Path(__file__).resolve().parent
OUT=HERE.parents[2]/'Builds/AtlasBatch4'
def digest(f):return hashlib.sha256(Path(f).read_bytes()).hexdigest()
def load(src,shoes=44):
    with src.open('rb') as f:
        def integer():return struct.unpack('<i',f.read(4))[0]
        def word():return f.read(f.read(1)[0]).decode()
        def point():return np.frombuffer(f.read(12),dtype='<f4').copy()
        assert integer()==12204
        n=integer()
        pieces={}
        for j in range(n):
            k=word()
            parent=integer()
            assert parent<j
            loc=point()
            levels=[]
            for i in range(3):
                count=integer()
                attrib=np.frombuffer(f.read(19*count),dtype=[('xyz','<f4',(3,)),('uv','<u2',(2,)),
                    ('id','u1'),('shade','u1'),('link','u1')])
                pos=attrib['xyz'].copy()
                faces=np.frombuffer(f.read(2*integer()),'<u2').reshape(-1,3)
                assert np.isfinite(pos).all() and faces.max()<count
                assert attrib['id'].max()<14 and attrib['shade'].max()<=2
                if k.startswith('Tread') and i<2:
                    assert set(attrib['link'])==set(range(shoes))
                    assert np.all(np.ptp(attrib['link'][faces],axis=1)==0)
                a,b,c=pos[faces].astype('f8').transpose(1,0,2)
                area=np.linalg.norm(np.cross(b-a,c-a),axis=-1)/2
                assert area.min()>1e-10,(k,i,area.min())
                levels.append((pos,faces.tolist()))
            pieces[k]=(list(pieces)[parent] if parent>=0 else None,loc,levels)
        marks={}
        for i in range(integer()):
            name=word()
            marks[name]=(list(pieces)[integer()],point())
        frames={}
        m,t=integer(),integer()
        for i in range(m):
            key=word()
            frames[key]=np.frombuffer(f.read(4*t*(2+7*n)),dtype='<f4').reshape(t,2+n*7)
        assert not f.read()
    return pieces,marks,frames

def draft(parts):
    import bpy
    sc=bpy.context.scene
    assert sc.get('unit_id')==122
    for layer in sc.collection.children:
        if 'detail' not in layer:continue
        layer.hide_viewport=False
        level=layer['detail']
        bpy.context.view_layer.update()
        dg=bpy.context.evaluated_depsgraph_get()
        for role in layer.all_objects:
            if 'role' not in role:continue
            key=role['role']
            pts=[]
            tris=[]
            for item in role.children:
                if item.type!='MESH' or item.hide_render:continue
                ob=item.evaluated_get(dg)
                index=len(pts)
                mat=role.matrix_world.inverted()@ob.matrix_world
                for v in ob.data.vertices:
                    x,y,z=mat@v.co
                    pts.append([x*4,z*4,-y*4])
                for t in ob.data.loop_triangles:tris.append([index+i for i in t.vertices])
            parts[key][2][level]=(np.array(pts),tris)
        layer.hide_viewport=level>0

def audit():
    src=OUT/'Stage/colossus.bin'
    parts,marks,frames=load(src)
    assert len(parts)==40 and len(marks)==32 and len(frames)==5
    assert len([k for k in marks if k.startswith('Muzzle')])==16
    stats={'source':digest(src),'poses':{k:len(v) for k,v in frames.items()},'links':len(parts),'sockets':len(marks)}
    assert all(len(v)==361 and np.isfinite(v).all() for v in frames.values())
    counts=[sum(len(level[i][1]) for _,_,level in parts.values()) for i in range(3)]
    assert counts==json.loads((OUT/'Production/inspection.json').read_bytes())['triangles']
    if 'draft' in sys.argv:draft(parts)
    stats['triangles']=counts
    keys=list(parts)
    def pose(row):
        output={}
        for k,val in zip(keys,row[2:].reshape(-1,7)):
            parent=parts[k][0]
            x,y,z,qx,qy,qz,qw=val
            local=Matrix.LocRotScale(Vector((x,y,z)),Quaternion((qw,qx,qy,qz)),None)
            output[k]=output[parent]@local if parent else local
        return output
    # Pose-level maximum envelopes and exact return on the loop seam.
    bounds=[2.95*2,2.01*2,4.32*2]
    total=np.zeros(3)
    residual=0
    for name,rows in frames.items():
        residual=max(residual,float(np.abs(rows[0,2:]-rows[-1,2:]).max()))
        xforms=np.array([[np.array(t) for t in pose(row).values()] for row in rows])
        assert np.allclose(np.linalg.det(xforms[:,:,:3,:3]),1,atol=1e-5)
        for j,k in enumerate(parts):
            m=xforms[:,j]
            # All 8 local box corners enclose each mesh. Moving treads checked by the Unity tests.
            for i in range(3):
                vs=parts[k][2][i][0]
                corners=np.array(list(itertools.product(*zip(vs.min(0),vs.max(0)))))
                sample=np.einsum('tij,pj->tpi',m[:,:3,:3],corners)+m[:,None,:3,3]
                ext=np.abs(sample).max((0,1))
                if (ext>np.array(bounds)+1e-5).any():
                    ext=np.zeros(3)
                    for mat in m:
                        ext=np.maximum(ext,np.abs(vs@mat[:3,:3].T+mat[:3,3]).max(0))
                total=np.maximum(ext,total)
    print('BOUNDS',total,'<=',bounds,'seam',residual,flush=True)
    stats.update(maxAbs=total.tolist(),limit=bounds,loopSeam=residual)
    # Test unsynchronised parts around the entrance and outside each gun's own trunnion.
    pairs=[('Ramp','Hatch'),('LeafL','LeafR')]
    for k in ['Ramp','Hatch','LeafL','LeafR','Crane','ToolL','ToolR','WristL','WristR']:
        for fixed in ['Plant','Spire','Hull']:
            pairs.append((k,fixed))
    for k in ['Crane','ToolL','ToolR','WristL','WristR']:
        for gate in ['LeafL','LeafR','Hatch','Ramp']:pairs.append((k,gate))
    for a in ['ToolL','WristL']:
        for b in ['ToolR','WristR']:pairs.append((a,b))
    guns=[]
    for barrel in ['BoreFL','BoreFR','BoreRL','BoreRR','AutoL1','AutoL2','AutoR1','AutoR2']:
        for k in ['Spire','Plant','Hull','LeafL','LeafR','Ramp','Hatch']:guns.append((barrel,k))
    # Fire control in four of the studies shares the same curve. Only Operation changes doors under fire.
    results=[]
    for level in range(3):
        incidents={}
        cache={}
        for title in ('Operation','Assembly','Launch','Sealed'):
            rows=frames[title]
            for j,row in enumerate(rows if title!='Sealed' else rows[:1]):
                world=pose(row)
                def geo(k):
                    mat=np.asarray(world[k],dtype=float)
                    last=cache.get(k)
                    if last is None or not np.array_equal(last[0],mat):
                        points,triangles=parts[k][2][level]
                        p=points@mat[:3,:3].T+mat[:3,3]
                        cache[k]=[mat,p.min(0),p.max(0),p,triangles,None]
                    return cache[k]
                def tree(g):
                    if g[5] is None:g[5]=BVHTree.FromPolygons(g[3].tolist(),g[4],all_triangles=True)
                    return g[5]
                for a,b in pairs+(guns if title in ('Operation','Sealed') else []):
                    u=geo(a);v=geo(b)
                    if not (np.minimum(u[2],v[2])-np.maximum(u[1],v[1])>.00001).all():continue
                    hits=tree(u).overlap(tree(v))
                    if not hits:continue
                    key=a+' + '+b
                    r=incidents.setdefault(key,{'hits':0,'frames':0,'first':[title,j]})
                    r['frames']+=1
                    if len(hits)>r['hits']:
                        r.update(hits=len(hits),worst=[title,j])
                        ids=[u[4][t] for t,_ in hits]
                        q=u[3][ids].reshape(-1,3)
                        r['sample']=[np.round(q.min(0),4).tolist(),np.round(q.max(0),4).tolist()]
        print('CROSSINGS',level,len(incidents),[(k,v['frames'],v['hits']) for k,v in incidents.items()],flush=True)
        results.append(incidents)
    stats.update(chamberPairs=len(pairs),gunPairs=len(guns),crossings=results)
    output='Studio/draft.json' if 'draft' in sys.argv else 'Shape/animation.json'
    (OUT/output).write_text(json.dumps(stats,indent=2)+'\n')
    assert (total<=bounds).all() and residual<.00005
    if 'draft' not in sys.argv:assert not any(results),results
if __name__=='__main__':audit()
