"""M1d source vs delivered FBX, on-grid linked scenes and swept cosmetic poses."""
import sys,json
from pathlib import Path
from math import sin,cos,hypot,radians
import bpy
from mathutils import Vector, Matrix
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
from layouts import *
sys.path.insert(1,str(here.parent/'M1c'))
from geometry import Mesh, pivot, clear, Z

def exercise(code,l,d):
    label=(code,l)
    top=d['Upper']
    base=top.hull()
    def within(verts):
        assert all(max(abs(q.x),abs(q.y))<=1.0001 and q.z>=-.0001 for q in verts),label
    if code<162:
        crown=d['Crown']
        stem=d['Spine']
        # The two round mounting bosses intentionally enter the corresponding cheeks.
        # Check the nose, back, panels and decorative lights against the full crown.
        against=crown.hull()
        ceiling=max(p.z for p in top.vertices)
        for i in range(0,360,5):
            m=Matrix.Translation(Z*.00005) @ pivot(crown,i)
            clear(base,crown.hull(m),(label,'shoulder',i))
        radius=max(hypot(p.x,p.y) for p in crown.vertices)
        for step in range(21):
            tilt=pivot(stem,-step*.5,'X')
            for role in ('Spine','Beacon'):
                piece=d[role]
                pts=[tilt@p for p in piece.vertices]
                assert min(p.z for p in pts)>ceiling+.00005,(label,role,'deck')
                radius=max(radius,max(hypot(p.x,p.y) for p in pts))
                clear(against,piece.hull(tilt,lambda p:abs(p.x)<.21 or
                      hypot(p.y-stem.origin.y,p.z-stem.origin.z)>.151),(label,role,step))
        assert radius<1.0001,(label,radius)
        return 'radial extent %.5f'%radius
    if code<164:
        for step in range(21):
            w=step*.021
            sides=[]
            for role,delta in (('West',-w),('East',w)):
                piece=d[role]
                m=Matrix.Translation((delta,0,0))
                within(m@p for p in piece.vertices)
                side=piece.hull(m)
                clear(base,side,(label,role,'lid',step))
                clear(d['Beacon'].hull(),side,(label,role,'lamp',step))
                sides.append(side)
            clear(*sides,(label,'seam',step))
        return 'full width %.5f'%(max(p.x for p in d['East'].vertices)*2+.84)
    if code<166:
        # The lower portion of the lantern fits inside a hollow socket.
        for step in range(21):
            m=Matrix.Translation(Z*(step*.006))
            for role in ('Lantern','Beacon'):
                piece=d[role]
                within(m@p for p in piece.vertices)
                clear(base,piece.hull(m),(label,role,step))
        return 'lift +0.12000'
    axis=Vector((0,-sin(radians(59)),cos(radians(59))))
    for deg in range(0,360,5):
        for role in ('Halo','Beacon'):
            piece=d[role]
            m=pivot(piece,deg,axis)
            within(m@p for p in piece.vertices)
            clear(base,piece.hull(m),(label,role,'ring',deg))
    return 'halo 72 poses'

def check(code):
    name=MODEL[code]
    root=folder(code)
    desc=json.loads((root/(name+'Rig.json')).read_text(encoding='utf8'))
    assert (desc['id'],desc['cells'])==(code,SIZES[code])
    bpy.ops.wm.open_mainfile(filepath=str(source(code)))
    scene=bpy.context.scene
    assert (scene['unit_id'],scene['tier'],scene['cells'],scene['land_only'])==(code,tier(code),SIZES[code],True)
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
        assert (piece.origin-origins[role]).length<.0001
    counts=[]
    heights=[]
    sweeps=[]
    for level,d in enumerate(lod):
        assert d.keys()==origins.keys()
        v=[p for piece in d.values() for p in piece.vertices]
        assert max(max(abs(p.x),abs(p.y)) for p in v)<1.0001
        assert abs(min(p.z for p in v))<.0001
        assert 7 in set.union(*(k.paint for k in d.values()))
        assert not (set.union(*(k.paint for role,k in d.items() if role!='Beacon')) & {9,10,11})
        heights.append(max(p.z for p in v))
        counts.append(sum(len(k.faces) for k in d.values()))
        sweeps.append(exercise(code,level,d))
    assert counts[0]>counts[1]>counts[2]>0
    assert max(heights)-min(heights)<.12
    print('PASS',code,name,'triangles',*counts,'parts',len(origins),
          'sockets',sum(len(p['sockets']) for p in desc['parts']),
          'height',round(max(heights),5),max(sweeps),flush=True)

def assembly(key):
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
        name,cells=ALL[code]
        required.add(name)
        group=groups[code]
        scale=cells*CELL/2 if cells else .6
        assert all(abs(x-scale)<1e-5 for x in group.scale)
        assert abs(group.rotation_euler.z-radians(item['yaw']))<1e-5
        assert (group.location-Vector((CELL*item['x'],CELL*item['y'],0))).length<1e-5
        assert group.instance_type=='COLLECTION' and group.instance_collection
        shapes=[o for o in group.instance_collection.all_objects if o.type=='MESH']
        assert shapes and all(o.library and o.library.name==name+'.blend' for o in shapes)
    assert refs==required,(key,refs,required)
    print('PASS',file,'relative libraries',len(refs),'groups',len(groups),flush=True)

if __name__=='__main__':
    ids=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    if not ids or 'site' in ids:
        validate()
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
