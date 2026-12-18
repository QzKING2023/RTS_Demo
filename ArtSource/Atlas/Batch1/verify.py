"""Batch 1. Check local assets, linked lineups, cosmetic motion and the common contact plane."""
import sys,json
from pathlib import Path
from math import sin,cos,hypot,radians
import bpy
from mathutils import Vector, Matrix
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
from plans import *
from gestures import cycle
sys.path.insert(1,str(here.parent/'M1c'))
from geometry import Mesh, pivot, clear, Z

def land_motion(code,l,d):
    crown=d['Crown']
    label=(code,l)
    top=d['Hull']
    base=top.hull()
    # The centre spindle is seated inside the deck. At distance it is a single cylinder.
    ceiling=max(p.z for p in top.vertices)
    moving={k:v for k,v in d.items() if k not in ('Hull','Frame','Crown') and not k.startswith(('Jack','Pad'))}
    supports=''
    if code==116:
        # The saddle elevates both tubes. The separate sleeves constrain their recoil.
        a=radians(25)
        for label_side in ('L','R'):
            tube=d['Tube'+label_side]
            guide=Matrix.Rotation(a,4,'X')@Matrix.Translation(-tube.origin)
            assert abs(abs(tube.origin.x)-.14)<1e-5
            for step in range(21):
                slide=Matrix.Translation((0,.069*step/20,0))
                joint(d['Flak'],tube,guide,slide@guide,
                      [(-.0741,.0741),(-.621,-.44),(-.0741,.0741)],(label,label_side,step,'sleeve'))
        supports='two .069 slides, '
    if code in (115,126):
        shoes=list(legs(code))
        supports=f'{len(shoes)} feet stow .239 plant 0, '
        for name,s,y,x,span in shoes:
            jack,pad=d['Jack'+name],d['Pad'+name]
            for step in range(21):
                offset=s*span*min(step/10,1)
                drop=.239*max(0,step/10-1)
                cross=Matrix.Translation((offset,0,0))
                lower=Matrix.Translation((offset,0,-drop))
                # The sliding rail runs inside the body. Its cap and entire shoe stay outside.
                clear(pad.hull(lower),base,(label,name,'shoe/hull',step))
                clear(pad.hull(lower),d['Frame'].hull(),(label,name,'shoe/track',step))
                clear(jack.hull(cross,lambda p:s*p.x>x+s*offset-.094 and abs(p.y-y)>.121),
                      base,(label,name,'outside cap',step))
                assert abs(min((lower@v).z for v in pad.vertices)-(.239-drop))<.0001
                assert max(v.z for v in jack.vertices)<.669
                assert min(s*(lower@v).x for v in pad.vertices)>x+s*offset-.132
    for a in range(0,360,5):
        m=pivot(crown,a)
        def outside_bearing(p):
            return (p.xy-crown.origin.xy).length>.495 or (l!=2 and p.z>.773)
        tree=crown.hull(m,outside_bearing)
        if tree.overlap(base):
            faces=[f for f in crown.faces if any(outside_bearing(m@crown.vertices[v]) for v in f)]
            for u,v in tree.overlap(base)[:3]:
                print('CONTACT',code,l,a,[[tuple(round(x,4) for x in pt) for pt in poly] for poly in
                 ([m@crown.vertices[i] for i in faces[u]],[top.vertices[i] for i in top.faces[v]])])
        clear(base,tree,(label,'turn',a))
    limit=0
    for j in range(21):
        t=j/20
        shifted=[]
        for key,piece in moving.items():
            if code in (102,125):
                m=Matrix.Translation((0,.084*t,0))
                # Dovetails deliberately slip under the foredeck. Test from the exposed sleeve out.
                clear(crown.hull(),piece.hull(m,lambda p:p.y<-.688),(label,key,j))
            elif code in (115,126):
                m=pivot(piece,(-28 if code==115 else -34)*t,'X')
                if key=='Spine':
                    inclination=radians(10 if code==115 else 9)
                    kick=(.067 if code==115 else .083)
                    back=Matrix.Translation((0,kick*cos(inclination),-kick*sin(inclination)))
                    clear(crown.hull(),piece.hull(m@back),(label,key,j,'stroke'))
                    # The first part of the tube runs inside the cradle.
                    guide=Matrix.Rotation(inclination,4,'X')@Matrix.Translation(-piece.origin)
                    joint(d['Cradle'],piece,guide,Matrix.Translation((0,kick*t,0))@guide,
                          [(-.16,.16),(-.572,-.313),(-.143,.143)],
                          (label,key,j,'guide'))
                # The axle is the only intentional interface between cradle and bracket.
                clear(crown.hull(),piece.hull(m,lambda p:abs(p.x)<.17 or
                      hypot(p.y-piece.origin.y,p.z-piece.origin.z)>.101),(label,key,j))
            elif code==116 and key.startswith('Tube'):
                m=pivot(d['Flak'],-26*t,'X')
                shift=Matrix.Translation((0,.069*cos(radians(25)),-.069*sin(radians(25))))
                clear(crown.hull(),piece.hull(m),(label,key,j,'elevation'))
                clear(crown.hull(),piece.hull(m@shift),(label,key,j,'stroke'))
                m=m@shift if key=='TubeL' else m
            else:
                m=pivot(piece,(-15 if key.startswith('Pod') else -26)*t,'X')
                # Limit every point of contact to the cross-shaft inside the wing.
                joint(crown,piece,Matrix.Identity(4),m,
                      [(-.69,.69),(piece.origin.y-.106,piece.origin.y+.106),
                       (piece.origin.z-.106,piece.origin.z+.106)],(label,key,j,'hinge'))
            pts=[m@v for v in piece.vertices]
            z=min(p.z for p in pts)
            assert z>ceiling+.00005,(label,key,j,z,ceiling)
            limit=max(limit,max(p.z for p in pts))
            if code not in (115,126):
                tree=piece.hull(m)
                for name,other in shifted:
                    if code==116 and 'Flak' in (key,name):continue  # checked in sleeve space
                    clear(tree,other,(label,key,name,'adjacent',j))
                shifted.append((key,tree))
    return f'{supports}sweep height {limit:.5f}'

def joint(a,b,ma,mb,limits,label):
    """Bound every colliding triangle pair to a specific, intentionally nested joint."""
    pa=[ma@v for v in a.vertices]
    pb=[mb@v for v in b.vertices]
    for ia,ib in a.hull(ma).overlap(b.hull(mb)):
        for axis,(low,high) in enumerate(limits):
            one=[pa[i][axis] for i in a.faces[ia]]
            two=[pb[i][axis] for i in b.faces[ib]]
            bounds=(max(min(one),min(two)),min(max(one),max(two)))
            assert low<=bounds[0] and bounds[1]<=high,(label,ia,ib,axis,bounds,(low,high))

def walk(l,d):
    label=(118,l)
    I=Matrix.Identity(4)
    for suffix in ('L','R'):
        boot,knee,hip=(d[name+suffix] for name in ('Boot','Shin','Thigh'))
        assert abs(min(p.z for p in boot.vertices))<.0001
        assert knee.origin.y+.33 < min(hip.origin.y,boot.origin.y)
        assert abs(d['Brace'+suffix].origin.x)>.96
    legs=[d[k] for k in ('ThighL','ThighR','Frame','Hull','ShinL','ShinR')]
    high=max(p.z for mesh in legs for p in mesh.vertices)
    low=[m.hull() for m in legs]
    body,waist,beam=d['Body'],d['Crown'],d['Beam']
    shell=body.hull()
    minimum=9
    assert beam.origin.x<-.96 and d['Hand'].origin.x>.96
    assert beam.origin.y-min(p.y for p in beam.vertices)>2.3
    # Bound intersections in each joint's own neutral coordinate system, not in world axes.
    def seated(parent,child,relative,x,fore,aft,z):
        centre=Matrix.Translation(-child.origin)
        joint(parent,child,centre,centre@relative,
              [(-x,x),(fore,aft),(-z,z)],(label,key,j,'local interface'))
    for j in range(21):
        t=j/20
        tilt=pivot(body,7*t,'X')
        joint(waist,body,I,tilt,
              [(-.426,.426),(-.282,.343),(1.525,1.789)],(label,'waist',j))
        for suffix,upper,lower in [('L',-9,-5),('R',-8,-13)]:
            key='Brace'+suffix
            joint1,fore=d[key],d['Fore'+suffix]
            a=pivot(joint1,upper*t,'X')
            b=pivot(fore,lower*t,'X')
            # The only cross-body contact allowed is the inboard end of the
            # shoulder shaft. No intersections with the outside of the armour.
            mount=Matrix.Translation(-joint1.origin)
            shaft=(.176,.326) if suffix=='L' else (-.326,-.176)
            joint(body,joint1,mount,mount@a,[shaft,(-.132,.132),(-.132,.132)],(label,key,j,'axle'))
            seated(joint1,fore,b,.218,-.081,.173,.166)
            if suffix=='L':
                # The slide can occupy any point along its guide, independent of the turn.
                end=beam
                c=Matrix.Translation((0,.096*t,0))
                seated(fore,beam,c,.125,-.902,-.57,.124)
            else:
                end=d['Hand']
                c=pivot(end,17*t,'X')
                seated(fore,end,c,.18,-.15,.02,.164)
            clear(shell,fore.hull(a@b),(label,key,j,'forearm / body'))
            clear(shell,end.hull(a@b@c),(label,key,j,'tip / body'))
            clear(joint1.hull(),end.hull(b@c),(label,key,j,'elbow / tip'))
            for piece,local in [(joint1,a),(fore,a@b),(end,a@b@c)]:
                matrix=tilt@local
                # Arms remain on opposite sides of the cabin for the entire pose.
                assert all((matrix@p).x*joint1.origin.x>.52 for p in piece.vertices)
                bottom=min((matrix@p).z for p in piece.vertices)
                minimum=min(minimum,bottom)
                if bottom>high:continue
                for deg in range(-60,61,5):
                    tree=piece.hull(pivot(waist,deg)@matrix)
                    for k,lower_tree in enumerate(low):
                        clear(lower_tree,tree,(label,key,'pelvis',k,deg,j))
    return f'feet 0, lean 7 deg, low arm {minimum:.5f}'
def work(code,l,d):
    seat=Matrix.Identity(4)
    low=10
    carriage=d['Hull'].hull()
    for suffix in (['L','R'] if code==169 else ['']):
        base,elbow,wrist,left,right=[d[key+suffix] for key in ('Lift','Reach','Grab','Left','Right')]
        x=base.origin.x
        for j in range(21):
            label=(code,l,suffix,j)
            t=j/20
            a=pivot(base,8*t,'X')
            b=a@pivot(elbow,-33*t,'X')
            c=b@pivot(wrist,25*t,'X')
            joint(d['Hull'],base,seat,a,[(x-.258,x+.258),(.309,.934),(.804,1.049)],(label,'pedestal'))
            upper=base.hull(a)
            head=elbow.hull(b)
            reach=[(elbow,b),(wrist,c),(left,c@pivot(left,23*t,'Y')),(right,c@pivot(right,-23*t,'Y'))]
            jaws=[]
            for k,(mesh,m) in enumerate(reach):
                tree=mesh.hull(m)
                clear(carriage,tree,(label,k,'body'))
                if k:clear(upper,tree,(label,k,'lift'))
                if k>=2:
                    clear(head,tree,(label,k,'reach'))
                    jaws.append(tree)
                    low=min(low,min((m@v).z for v in mesh.vertices))
                if suffix:
                    # Opposing arms keep clear even if controlled independently.
                    assert all((m@v).x*x>0 for v in mesh.vertices)
            clear(*jaws,(label,'jaws'))
    assert low>.81,(code,l,low)
    return f'lowest tool {low:.5f}, waterline .364'

def exercise(code,l,d):
    if code==118:return walk(l,d)
    if code in (168,169):return work(code,l,d)
    return land_motion(code,l,d)

def check(code):
    name=MODEL[code]
    root=folder(code)
    desc=json.loads((root/(name+'Rig.json')).read_text(encoding='utf8'))
    assert (desc['id'],desc['cells'])==(code,0)
    assert (desc['radius'],desc['tier'],desc['gestures'])==(radius(code),tier(code),list(cycle(code)))
    bpy.ops.wm.open_mainfile(filepath=str(source(code)))
    scene=bpy.context.scene
    assert (scene['unit_id'],scene['tier'],scene['review_radius'])==(code,tier(code),radius(code))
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
        assert all(abs(float(q))<5 for p in v for q in p)
        assert abs(min(p.z for p in v))<.0001
        assert 7 in set.union(*(k.paint for k in d.values()))
        for data in desc['parts']:
            mesh=d[data['name']]
            for socket in data['sockets']:
                if not socket['name'].startswith(('Pulse','Rocket')):continue
                x,y,z=socket['point']
                delta=Vector((-x,-z,y))
                extent=max((v-mesh.origin).dot(delta.normalized()) for v in mesh.vertices)
                assert abs(extent-delta.length)<.012,(code,level,data['name'],extent,delta.length)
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
        assert (group.location-Vector((CELL*item['x'],CELL*item['y'],0))).length<1e-5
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
        assert faces and abs(min(v.z for v in verts))<.002,(key,code,'contact')
        hull=BVHTree.FromPolygons(verts,faces,all_triangles=True)
        for other,tree in trees.items():clear(tree,hull,(key,code,other))
        trees[code]=hull
    print('PASS',file,'relative libraries',len(refs),'groups',len(groups),'grounded and separate',flush=True)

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
