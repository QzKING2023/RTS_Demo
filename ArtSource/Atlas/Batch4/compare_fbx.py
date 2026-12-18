"""Compare FBX content after import, ignoring container metadata. Run in a fresh Blender process."""
import bpy, hashlib, json, sys
from pathlib import Path
import numpy as np

def digest(raw):return hashlib.sha256(raw).hexdigest()

def channel(items,key,width,kind='<f4'):
    a=np.empty(len(items)*width,dtype=kind)
    items.foreach_get(key,a)
    if a.dtype.kind=='f':
        assert np.isfinite(a).all()
        a[a==0]=0
    return digest(a.tobytes())

def read(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    assert bpy.ops.import_scene.fbx(filepath=str(path))=={'FINISHED'}
    out={}
    for ob in bpy.context.scene.objects:
        assert ob.type=='MESH' and ob.parent is None
        mesh=ob.data
        out[ob.name]=dict(
          matrix=digest(np.array(ob.matrix_world,dtype='<f4').tobytes()),
          positions=channel(mesh.vertices,'co',3),
          indices=channel(mesh.loops,'vertex_index',1,'<i4'),
          triangles=channel(mesh.loop_triangles,'vertices',3,'<i4'),
          normals=channel(mesh.corner_normals,'vector',3),
          materials=channel(mesh.polygons,'material_index',1,'<i4'),
          uv=[channel(uv.uv,'vector',2) for uv in mesh.uv_layers])
    assert len(out)==120
    return out

def compare(left,right,out):
    assert left.is_file() and right.is_file()
    a,b=read(left),read(right)
    assert a.keys()==b.keys()
    changed={k:[n for n in v if v[n]!=b[k][n]] for k,v in a.items() if v!=b[k]}
    print('Changed channels',len(changed),list(changed.items())[:6],flush=True)
    assert not changed
    sidecars=['ColossusRig.json','ColossusAO.png']
    for n in sidecars:assert (left.parent/n).read_bytes()==(right.parent/n).read_bytes()
    p,q=(json.loads((src.parent/'inspection.json').read_bytes()) for src in [left,right])
    assert p['meshes']==q['meshes'] and p['design']==q['design'] and p['revision']==q['revision']
    proof=dict(snapshot=p['design'],version=p['revision'],firstFbx=digest(left.read_bytes()),
               rebuiltFbx=digest(right.read_bytes()),meshCount=len(a),channels=list(next(iter(a.values())).keys()),
               meshDigest=digest(json.dumps(a,sort_keys=True,separators=(',',':')).encode()),
               matchingFiles={n:digest((left.parent/n).read_bytes()) for n in sidecars})
    print('Matched',proof,flush=True)
    out.write_text(json.dumps(proof,indent=2)+'\n',encoding='utf8',newline='\n')

if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:]
    compare(*(Path(arg).resolve() for arg in args))
