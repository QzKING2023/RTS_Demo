"""Reopen linked aircraft, all source rigs and every delivered FBX."""
import sys,json
from pathlib import Path
from math import radians
import bpy
from mathutils import Vector
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
from plans import *
from motions import cycle
from clearance import exercise
sys.path.insert(1,str(here.parent/'M1c'))
from geometry import Mesh, clear

def check(code):
    name=MODEL[code]
    root=folder(code)
    desc=json.loads((root/(name+'Rig.json')).read_text(encoding='utf8'))
    assert (desc['id'],desc['cells'])==(code,0)
    assert (desc['radius'],desc['tier'],desc['gestures'])==(radius(code),tier(code),list(cycle(code)))
    bpy.ops.wm.open_mainfile(filepath=str(source(code)))
    scene=bpy.context.scene
    assert (scene['unit_id'],scene['tier'],scene['review_radius'])==(code,tier(code),radius(code))
    assert (desc['revision'],desc['family'],desc['height'],desc['band'])==(version(code),family(code),PRODUCTS[code][4],PRODUCTS[code][5])
    assert (scene['revision'],scene['flight_band'])==(version(code),PRODUCTS[code][5])
    assert scene.camera and not [p for p in bpy.utils.blend_paths(absolute=True) if p and not Path(p).exists()]
    assert sorted(m['paint'] for m in bpy.data.materials if 'paint' in m)==list(range(14))
    layers={c['detail']:c for c in scene.collection.children if 'detail' in c}
    origins={}
    for level in range(3):
        col=layers[level]
        assert col.hide_render==(level!=0) and col.hide_viewport==(level!=0)
        col.hide_viewport=False
        bpy.context.view_layer.update()
        pivots={p['role']:p for p in col.all_objects if 'role' in p}
        assert set(pivots)=={r['name'] for r in desc['parts']}
        for entry in desc['parts']:
            role=entry['name']
            obj=pivots[role]
            pos=obj.matrix_world.translation
            if not level:origins[role]=pos.copy()
            assert (pos-origins[role]).length<.00001
            assert (obj.parent['role'] if obj.parent else '')==entry['parent']
            assert any(c.type=='MESH' for c in obj.children)
            actual={c['socket']:c.location for c in obj.children if 'socket' in c}
            assert set(actual)=={p['name'] for p in entry['sockets']}
            for p in entry['sockets']:
                x,y,z=actual[p['name']]
                assert (Vector((-x,z,-y))-Vector(p['point'])).length<.00001
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex=bpy.data.images.load(str(root/(name+'AO.png')))
    assert tuple(tex.size)==(2048,2048)
    import numpy as np
    arr=np.empty(2048*2048*4,dtype=np.float32)
    tex.pixels.foreach_get(arr)
    assert np.isfinite(arr).all() and arr[::4].std()>.01,name
    bpy.ops.import_scene.fbx(filepath=str(root/(name+'.fbx')))
    lod=[{}, {}, {}]
    for obj in bpy.context.scene.objects:
        assert obj.type=='MESH' and obj.parent is None
        role,index=obj.name.rsplit('_',1)
        assert role not in lod[int(index)]
        piece=lod[int(index)][role]=Mesh(obj)
        assert all(.999<normal.vector.length<1.001 for normal in obj.data.corner_normals)
        assert all(abs((uv.uv.x*16)%1-.5)<.002 for uv in obj.data.uv_layers[1].data),obj.name
        assert (piece.origin-origins[role]).length<.0001
    counts=[]
    heights=[]
    sweeps=[]
    for level,d in enumerate(lod):
        assert d.keys()==origins.keys()
        v=[p for piece in d.values() for p in piece.vertices]
        assert all(abs(float(q))<5 for p in v for q in p)
        assert abs(min(p.z for p in v))<.0011
        assert 7 in set.union(*(k.paint for k in d.values()))
        for data in desc['parts']:
            mesh=d[data['name']]
            for socket in data['sockets']:
                label=socket['name']
                if not label.startswith(('Muzzle','Thrust','Rocket')):continue
                x,y,z=socket['point']
                delta=Vector((-x,-z,y))
                if label.startswith('Rocket'):
                    assert code==140 and data['name']=='Pod'+label[6]
                    # The virtual origin lies on the actual nose, including the
                    # small flat discs that replace the tips at long range.
                    gap=mesh.hull().find_nearest(mesh.origin+delta)[3]
                    assert gap<.003,(code,level,label,gap)
                    continue
                axis=delta.normalized()
                extent=max((v-mesh.origin).dot(axis) for v in mesh.vertices)
                assert abs(extent-delta.length)<.012,(code,level,label,extent,delta.length)
                if label.startswith('Thrust'):
                    assert data['name']=='Vector'+label[6:] and axis.y>.8 and axis.z<0
                else:assert axis.y<-.98,(code,level,label,axis)
        heights.append(max(p.z for p in v))
        counts.append(sum(len(k.faces) for k in d.values()))
        sweeps.append(exercise(code,level,d))
    assert counts[0]>counts[1]>counts[2]>0
    assert max(heights)-min(heights)<.25  # Aerials are omitted in the distance.
    print('PASS',code,name,'triangles',*counts,'parts',len(origins),
          'sockets',sum(len(p['sockets']) for p in desc['parts']),
          'height',round(max(heights),5),' | '.join(sweeps),flush=True)

def assembly(key):
    from mathutils.bvhtree import BVHTree
    file=FILES[key]
    bpy.ops.wm.open_mainfile(filepath=str(ART/file))
    scene=bpy.context.scene
    assert scene.camera and scene['plan']==key and scene.render.engine=='CYCLES'
    assert not any(o.is_missing for o in bpy.data.objects)
    groups={o['unit_id']:o for o in scene.objects if 'unit_id' in o}
    expected=PLANS[key]['items']
    assert len(groups)==len(expected)
    refs=set()
    for lib in bpy.data.libraries:
        path=Path(bpy.path.abspath(lib.filepath)).resolve()
        assert lib.filepath.startswith('//') and path.is_relative_to(ART) and path.is_file(),path
        refs.add(path.stem)
    required=set()
    for item in expected:
        code=item['id']
        name=MODEL[code]
        required.add(name)
        group=groups[code]
        scale=radius(code)
        assert all(abs(x-scale)<1e-5 for x in group.scale)
        assert abs(group.rotation_euler.z-radians(item['yaw']))<1e-5
        assert (group.location-Vector((CELL*item['x'],CELL*item['y'],item['h']))).length<1e-5
        assert group.instance_type=='COLLECTION' and group.instance_collection
        shapes=[o for o in group.instance_collection.all_objects if o.type=='MESH']
        assert shapes and all(o.library and o.library.name==name+'.blend' for o in shapes)
    assert refs==required,(key,refs,required)
    # Check the evaluated, instanced meshes at their displayed scale and orientation.
    geo={code:([],[]) for code in groups}
    for entry in bpy.context.evaluated_depsgraph_get().object_instances:
        if not entry.is_instance or entry.object.type!='MESH':continue
        points,faces=geo[entry.parent['unit_id']]
        offset=len(points)
        data=entry.object.data
        points.extend(entry.matrix_world@v.co for v in data.vertices)
        faces.extend(tuple(offset+i for i in tri.vertices) for tri in data.loop_triangles)
    trees={}
    for code,(verts,faces) in geo.items():
        assert faces and abs(min(v.z for v in verts)-groups[code].location.z)<.002,(key,code,'contact')
        hull=BVHTree.FromPolygons(verts,faces,all_triangles=True)
        for other,tree in trees.items():clear(tree,hull,(key,code,other))
        trees[code]=hull
    print('PASS',file,'relative libraries',len(refs),'groups',len(groups),'heights and separation',flush=True)

if __name__=='__main__':
    ids=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    if not ids or 'site' in ids:
        for key in FILES:assembly(key)
        if 'site' in ids:ids.remove('site')
    failures=[]
    for code in (map(int,ids) if ids else IDS):
        try:check(code)
        except AssertionError as error:
            import traceback
            traceback.print_exc()
            failures.append((code,str(error)))
            print('FAIL',code,error,flush=True)
    assert not failures,failures
