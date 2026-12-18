"""Extract evaluated geometry for mechanical tests and draft comparison, with paths outside Assets."""
import bpy,sys,json,hashlib,gzip
from pathlib import Path
from mathutils import Vector
from collections import Counter
from math import radians
import numpy as np
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
OUT=ROOT/'Builds/AtlasBatch4/Shape'
OUT.mkdir(parents=True,exist_ok=True)
sys.dont_write_bytecode=True
sys.path[:0]=[str(HERE),str(HERE.parent/'T1')]
import view
def report(sc,version):
    view.pose(sc,'rest')
    near=next(c for c in sc.collection.children if c.get('detail')==0)
    dg=bpy.context.evaluated_depsgraph_get()
    parts={}
    def v3(x): return [round(float(a),6) for a in x]
    for o in near.all_objects:
        if 'role' not in o:continue
        parts[o['role']]=dict(parent=o.parent['role'] if o.parent else '',at=v3(o.matrix_world.translation),
            sockets={p['socket']:v3(p.location) for p in o.children if 'socket' in p},
            meshes=[])
    pts=[]
    counts=Counter()
    seen=set()
    for o in near.all_objects:
        if o.type!='MESH' or o.hide_render:continue
        item=o.evaluated_get(dg)
        mesh=item.data
        role=o.parent['role']
        points=[v3(item.matrix_world@v.co) for v in mesh.vertices]
        pts.extend(points)
        tri=[[*f.vertices,int(mesh.materials[f.material_index]['paint'])] for f in mesh.loop_triangles]
        parts[role]['meshes'].append([o.name,points,tri])
        counts[role]+=len(tri)
        seen.add(o.name)
    p=np.array(pts)
    digest=hashlib.sha256(Path(bpy.data.filepath).read_bytes()).hexdigest()
    bounds=[v3(p.min(axis=0)),v3(p.max(axis=0))]
    data=dict(version=version,source=digest,parts=parts,bounds=bounds)
    target=OUT/(version+'.json.gz')
    target.write_bytes(gzip.compress(json.dumps(data,ensure_ascii=False,separators=(',',':')).encode(),mtime=0))
    print('SHAPE',version,'objects',len(seen),'tris',sum(counts.values()),'bounds',bounds,flush=True)
    print('COUNTS',counts)
    print('SOCKETS',sum(len(g['sockets']) for g in parts.values()),'roles',len(parts))
if __name__=='__main__':
    scene=bpy.context.scene
    assert scene.get('unit')==122
    report(scene,scene['version'])
