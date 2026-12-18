"""Check the delivered meshes in isolation. Coordinates use Blender space with a zero sole."""
import sys, json
from pathlib import Path
from math import hypot, radians
import bpy
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from catalog import *
from layouts import ALL, FILES, PLANS, validate

Z=Vector((0,0,1))


class Mesh:
    def __init__(self, obj):
        self.origin=obj.matrix_world.translation+Z
        data=obj.data
        self.vertices=[obj.matrix_world@v.co+Z for v in data.vertices]
        self.faces=[tuple(f.vertices) for f in data.polygons]
        assert all(len(f.vertices)==3 and f.area>1e-10 for f in data.polygons),obj.name
        assert len(data.uv_layers)==2 and all(n.vector.length>.98 for n in data.corner_normals)
        self.paint={int(v.uv[0]*16) for v in data.uv_layers[1].data}
        assert self.paint <= set(range(14))
        for uv in data.uv_layers[0].data:
            assert min(uv.uv)>-.001 and max(uv.uv)<1.001

    def hull(self, transform=None, keep=None):
        pts=self.vertices if transform is None else [transform@pt for pt in self.vertices]
        faces=self.faces if keep is None else [f for f in self.faces if any(keep(pts[v]) for v in f)]
        return BVHTree.FromPolygons(pts,faces,all_triangles=True)


def pivot(obj, angle, axis='Z'):
    return Matrix.Translation(obj.origin) @ Matrix.Rotation(radians(angle),4,axis) @ Matrix.Translation(-obj.origin)


def clear(a,b,label):
    overlaps=a.overlap(b)
    if overlaps: raise AssertionError((label,'intersections',len(overlaps),overlaps[:4]))


def sweep(code,level,parts):
    label=(code,level)
    top=parts['Upper']
    base=top.hull()
    group=family(code)
    limit=0
    ceiling=max(p.z for p in top.vertices)
    def turn_clear(piece,matrix,reason):
        # Rotation around Z preserves height. Skip the 72 overlap tests only for disjoint Z intervals.
        points=[matrix@p for p in piece.vertices]
        if min(p.z for p in points)>ceiling+1e-6:return
        for degrees in range(0,360,5):
            m=pivot(crown,degrees) @ matrix
            clear(base,piece.hull(m),(label,reason,degrees))
    if 'Crown' in parts:
        crown=parts['Crown']
        orbit=[crown]+[parts[key] for key in ('Cap','Beacon') if key in parts]
        limit=max(hypot(p.x,p.y) for piece in orbit for p in piece.vertices)
        for degrees in range(0,360,5):
            # A tactical spindle may touch its support on a coplanar face. Ignore touch to 0.00005.
            m=Matrix.Translation(Z*.00005) @ pivot(crown,degrees)
            for piece in orbit:
                clear(base,piece.hull(m),(label,'Crown',degrees))
    if 'Leaf' in parts:
        leaf=parts['Leaf']
        # The fixed hub passes through the two side castings on 148–150. Test outside that hub.
        wall=crown.hull(keep=(lambda p:(p-leaf.origin).yz.length>.14) if group==1 else None)
        for step in range(21):
            angle=-step*(10 if group==0 else 18)/20
            m=pivot(leaf,angle,'X')
            h=leaf.hull(m)
            clear(wall,h,(label,'Leaf against Crown',angle))
            turn_clear(leaf,m,('Leaf against base',angle))
            limit=max(limit,max(hypot(v.x,v.y) for p in leaf.vertices for v in [m@p]))
    if group==2:
        # The centre post slides inside a fixed sleeve. Test the whole cap outside the post.
        cap=parts['Cap']
        roof=crown.hull()
        for step in range(21):
            dz=.085*step/20
            m=Matrix.Translation(Z*dz)
            shell=cap.hull(m,lambda p:p.z>crown.origin.z+.63+dz or abs(p.x)>.24)
            clear(roof,shell,(label,'Island against housing',step))
            turn_clear(cap,m,('Cap against base',step))
    if group==4:
        band,cap,beacon=(parts[k] for k in ('Band','Cap','Beacon'))
        limit=max(hypot(p.x,p.y) for p in band.vertices)
        inner=min(hypot(p.x,p.y) for p in band.vertices)
        cap_radius=max(hypot(v.x,v.y) for p in [cap,beacon] for v in p.vertices)
        # Vertex radius on an inscribed polygon overstates the clear opening at a chord midpoint.
        from math import cos,pi
        gap=inner*cos(pi/(32,18,12)[level])-cap_radius
        assert gap>0,(label,'collar radial clearance',gap)
        for degrees in range(0,360,5):
            clear(base,band.hull(pivot(band,degrees)),(label,'Collar against braces',degrees))
        for step in range(21):
            m=Matrix.Translation(Z*(.085*step/20))
            clear(band.hull(),cap.hull(m),(label,'Cap against collar',step))
            clear(base,beacon.hull(m),(label,'Light against stem',step))
        print('CLEAR',code,level,'collar gap',round(gap*radius(code),6),flush=True)
    assert limit <= 1.0001,(label,'off site',limit)
    return limit


def check(code):
    name=MODEL[code]
    desc=json.loads((folder(code)/(name+'Rig.json')).read_text(encoding='utf8'))
    assert (desc['id'],desc['cells'])==(code,SIZES[code])
    bpy.ops.wm.open_mainfile(filepath=str(source(code)))
    scene=bpy.context.scene
    assert (scene['unit_id'],scene['tier'],scene['cells'],scene['water_only'])==(code,tier(code),SIZES[code],code in WATER)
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
    bpy.ops.import_scene.fbx(filepath=str(folder(code)/(name+'.fbx')))
    lod=[{}, {}, {}]
    for obj in bpy.context.scene.objects:
        assert obj.type=='MESH' and obj.parent is None
        role,index=obj.name.rsplit('_',1)
        assert role not in lod[int(index)]
        piece=lod[int(index)][role]=Mesh(obj)
        assert (piece.origin-origins[role]).length<.0001
    counts=[]
    heights=[]
    maxr=0
    for level,d in enumerate(lod):
        assert d.keys()==origins.keys()
        v=[p for piece in d.values() for p in piece.vertices]
        assert max(max(abs(p.x),abs(p.y)) for p in v)<1.0001
        assert abs(min(p.z for p in v))<.0001
        assert 7 in set.union(*(k.paint for k in d.values()))
        heights.append(max(p.z for p in v))
        counts.append(sum(len(k.faces) for k in d.values()))
        maxr=max(maxr,sweep(code,level,d))
    assert counts[0]>counts[1]>counts[2]>0
    assert max(heights)-min(heights)<.12
    print('PASS',code,name,'triangles',*counts,'parts',len(origins),
          'sockets',sum(len(p['sockets']) for p in desc['parts']),
          'height',round(max(heights),5),'sweep',round(maxr,5),flush=True)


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
        assert all(abs(x-scale)<1e-5 for x in group.scale) and group['water']==item['water']
        assert abs(group.rotation_euler.z-radians(item['yaw']))<1e-5
        depth=(DRAFT if code in WATER else .087) if item['water'] else 0
        target=Vector((CELL*item['x'],CELL*item['y'],-depth*scale))
        assert (group.location-target).length<1e-5
        fittings={o.name.split(' / ')[-1]:o for o in group.children}
        roles={'Primary'}
        if item['form']=='core':
            roles.update(('BridgeWings','BridgeFins','SealedBay','Aerial','Scanner'))
        if item['water'] and code not in WATER:roles.add('Float')
        if len(roles)>1:required.add('AtlasRefit')
        assert set(fittings)==roles
        for role,child in fittings.items():
            assert child.instance_type=='COLLECTION' and child.instance_collection
            shapes=[o for o in child.instance_collection.all_objects if o.type=='MESH']
            assert shapes and all(o.library and o.library.name==(name if role=='Primary' else 'AtlasRefit')+'.blend' for o in shapes)
            if role=='Primary':
                assert abs(child.location.z-(.2965 if 'Float' in roles else 0))<1e-5
            else:
                base=next(p for p in child.instance_collection.objects if 'role' in p)
                assert (child.location+Vector(base['rack'])).length<1e-5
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
        try: check(code)
        except AssertionError as error:
            failures.append((code,str(error)))
            print('FAIL',code,error,flush=True)
    assert not failures, failures
