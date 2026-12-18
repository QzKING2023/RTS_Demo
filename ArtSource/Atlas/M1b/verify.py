"""Run with Blender in the checkout or the expanded source archive. No files are written."""
import sys, math
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from studio import *
from mathutils.bvhtree import BVHTree
from layouts import FIELDS


def assembly(file):
    bpy.ops.wm.open_mainfile(filepath=str(ART/file))
    refs=set()
    for lib in bpy.data.libraries:
        path=Path(bpy.path.abspath(lib.filepath)).resolve()
        assert lib.filepath.startswith('//') and path.is_relative_to(ART) and path.is_file(),path
        refs.add(path.stem)
    assert not any(o.is_missing for o in bpy.data.objects)
    assert bpy.context.scene.camera and bpy.context.scene.render.engine=='CYCLES'
    sites=[]
    for ob in bpy.context.scene.objects:
        if 'unit_id' not in ob:continue
        u=ob['unit_id']
        cells=CELLS.get(u,MODELS.get(u,('',0))[1])
        radius=cells*2/3 if cells else .6
        assert all(abs(x-radius)<1e-5 for x in ob.scale) and len(ob.children)>0
        assert all(c.instance_collection and len(c.instance_collection.all_objects)>0 for c in ob.children)
        if cells:
            x,y=(a*.75 for a in ob.location[:2])
            assert all(abs(v-cells*.5+.5-round(v-cells*.5+.5))<1e-4 for v in (x,y)),(u,x,y)
            for X,Y,C in sites:assert max(abs(x-X),abs(y-Y))>=(cells+C)/2-.0001,(ob.name,X,Y)
            sites.append((x,y,cells))
    if file=='AtlasM1b.blend':
        assert len(sites)==12 and len(refs)==11,(sites,refs)
    if file=='AtlasM1bUpgrades.blend':
        assert len(sites)==15 and refs=={'AtlasRefit','MassExtractor','UniversalFactory','CoreBase'},refs
    print('PASS',file,'relative libraries',len(refs),'non-overlapping grid sites',len(sites),flush=True)


def sources():
    for key,(name,cells,tier) in {**MODELS,'kit':('AtlasRefit',0,0)}.items():
        bpy.ops.wm.open_mainfile(filepath=str(ART/name/(name+'.blend')))
        scene=bpy.context.scene
        if cells:assert (scene['unit_id'],scene['cells'],scene['tier'])==(int(str(key).split('-')[0]),cells,tier)
        assert not [p for p in bpy.utils.blend_paths(absolute=True) if p and not Path(p).exists()]
        assert sorted(m['paint'] for m in bpy.data.materials if 'paint' in m)==list(range(14))
        layers={c['detail']:c for c in scene.collection.children if 'detail' in c}
        assert sorted(layers)==[0,1,2]
        data=json.loads((PRESENTATION/name/(name+'Rig.json')).read_text(encoding='utf-8'))
        assert data['cells']==cells
        origins={}
        for l in range(3):
            col=layers[l]
            assert col.hide_render==(l!=0) and col.hide_viewport==(l!=0)
            col.hide_viewport=False
            bpy.context.view_layer.update()
            pivots={p['role']:p for p in col.all_objects if 'role' in p}
            assert set(pivots)=={r['name'] for r in data['parts']}
            for record in data['parts']:
                role=record['name']
                pivot=pivots[role]
                position=pivot.matrix_world.translation-Vector(pivot.get('rack',(0,0,0)))
                if not l:origins[role]=position
                assert (position-origins[role]).length<.00001
                assert any(o.type=='MESH' for o in pivot.children)
                assert (pivot.parent['role'] if pivot.parent else '')==record['parent']
                sockets={c['socket']:c.location for c in pivot.children if 'socket' in c}
                assert set(sockets)=={p['name'] for p in record['sockets']}
                for p in record['sockets']:
                    x,y,z=sockets[p['name']]
                    assert (Vector((-x,z,-y))-Vector(p['point'])).length<.00001
        print('PASS',name,'editable groups',len(origins),'sockets',sum(len(r['sockets']) for r in data['parts']),flush=True)


def export(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(PRESENTATION/name/(name+'.fbx')))
    objects={}
    for obj in bpy.context.scene.objects:
        part,level=obj.name.split('_')
        mesh=obj.data
        assert len(mesh.uv_layers)==2 and all(n.vector.length>.98 for n in mesh.corner_normals)
        assert all(len(f.vertices)==3 and f.area>1e-10 for f in mesh.polygons)
        vertices=[obj.matrix_world@v.co+Vector((0,0,1)) for v in mesh.vertices]
        objkey=part,int(level)
        assert objkey not in objects
        objects[objkey]=[tuple(vertices[j] for j in f.vertices) for f in mesh.polygons]
    return objects


def tree(tris):
    return BVHTree.FromPolygons([p for tri in tris for p in tri],
           [(i,i+1,i+2) for i in range(0,len(tris)*3,3)],all_triangles=True)


def span(tris):
    pts=[v for tri in tris for v in tri]
    return [(min(a),max(a)) for a in zip(*pts)]


def analyze():
    import clearance as lane  # Also rechecks the original open/closed dispatch gate and vehicle envelopes.
    models={**NAMES,**{u:n for u,(n,_,_) in MODELS.items()}}
    bank={k:export(name) for k,name in {**models,0:'AtlasRefit'}.items()}
    for k,data in bank.items():
        levels=[]
        for level in range(3):
            triangles=[tri for (role,l),ts in data.items() if l==level for tri in ts]
            levels.append(len(triangles))
            bounds=span(triangles)
            assert max(abs(v) for t in bounds[:2] for v in t)<=1.00001 and abs(bounds[2][0])<.0001,(k,bounds)
        assert levels[0]>levels[1]>levels[2]
        print('PASS FBX',k,levels,flush=True)
    kit=bank[0]
    for role,l in kit:
        if l==0:assert len(kit[role,0])>len(kit[role,1])>len(kit[role,2]),role
    for l in range(3):
        def mesh(k,*roles):
            return [tri for role in roles for tri in bank[k][role,l]]
        def bound(k,*roles):return span(mesh(k,*roles))
        def variant(unit,extra,removed):
            pieces={**bank[unit],**{key:value for key,value in kit.items() if key[0] in extra}}
            return {(r,i):[tuple(v*CELLS[unit] for v in tri) for tri in ts]
                    for (r,i),ts in pieces.items() if i==l and r not in removed}
        # The ordinary T3 is a superset of T2. Closed specializations never dispatch.
        lane.parts=variant(175,['BridgeWings','BridgeFins'],[])
        assert lane.check(175,l,106,*lane.vehicles[106],'T3 open',1)
        assert not lane.check(175,l,106,*lane.vehicles[106],'T3 closed control',0)
        for module in ('Gantry','AirDeck','Slipway'):
            lane.parts=variant(108,['DockLift','DockSpine',module],[] if module=='Gantry' else ['Gantry'])
            for v in (106,111):
                for t in (0,.5,1):
                    assert lane.check(108,l,v,*lane.vehicles[v],'T3 '+module+' '+str(t),t)
        # Travel limits in world units. The inspection volume is wider than the actual head.
        gaps=[]
        for axis in (0,1):
            a=max(abs(v) for v in bound(107,'Foundation','Upper','Ram','Chuck')[axis])
            b=max(abs(v) for v in bound(0,'MineLift','MineCrown')[axis])
            c=max(abs(v) for v in bound('172-3','Foundation','Upper','Magazine')[axis])
            gaps.append((2-max(a,b)-c)*2/3)
        assert min(gaps)>0
        jaws=[]
        for sign,role in ((-1,'DieL'),(1,'DieR')):
            edge=min(sign*v for v in bound(174,role)[0])-.07
            floor=bound(174,role)[2][0]
            raised=[p for tri in mesh(174,'Lift') for p in lane.clip(tri,2,floor-.098,1)]
            billet=max(sign*v.x for v in raised)
            jaws.append((edge-billet)*4/3)
        assert min(jaws)>0,jaws
        print('PASS LOD',l,'mine site gap',round(min(gaps),6),'billet gap',round(min(jaws),6),flush=True)
        for k,parts,move,delta in [
            (107,('MineCrown','MineLift'),'Ram',(0,0,.174765)),
            (108,('DockLift','DockSpine','AirDeck','Slipway'),'Rail',(0,-1.159/3,0)),
            (108,('DockLift','DockSpine','AirDeck','Slipway'),'Trolley',(-1.039/3,-1.159/3,0)),
            (108,('DockLift','DockSpine','AirDeck','Slipway'),'Hoist',(-1.039/3,-1.159/3,-.073))]:
            obstacles=tree(mesh(0,*parts))
            for step in range(21):
                shift=Vector(delta)*(step/20)
                moving=tree([tuple(v+shift for v in tri) for tri in mesh(k,move)])
                assert not moving.overlap(obstacles),(l,k,move,step)
            print('PASS stroke',l,move,'21 steps',flush=True)
        # Spin test uses only geometry beyond the bearing seat. Contact inside a fixed bearing is intentional.
        for role,unit,c,inside,others,roles in [
             ('Inductor',171,(0,.131/3,0),1.35/3,171,('Upper',)),
             ('Keep',0,(0,-.03/5,0),1.845/5,0,('Bastion','BridgeWings','BridgeFins')),
             ('Scanner',0,(0,0,0),1.345/5,0,('Aerial','BridgeWings','BridgeFins'))]:
            center=Vector(c)
            obstacle=tree(mesh(others,*roles))
            tris=[tri for tri in mesh(unit,role) if min((p-center).xy.length for p in tri)>inside]
            assert tris
            hits=[]
            for a in range(0,360,5):
                rotation=Matrix.Rotation(math.radians(a),3,'Z')
                moving=tree([tuple(center+rotation@(v-center) for v in tri) for tri in tris])
                overlaps=moving.overlap(obstacle)
                if overlaps:
                    if not hits:
                        for i,j in overlaps[:3]:
                            print('INTERSECTION',role,a,i,j,'static',mesh(others,*roles)[j],
                                  'moving',tris[i],flush=True)
                    hits.append(a)
            print('SPIN',l,role,len(hits),'of 72 intersections',hits[:5],flush=True)
            assert not hits,(l,role,hits[:5])
    print('PASS FBX checks finished',flush=True)


args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
if not args or 'source' in args:
    for f in FIELDS:
        print('PASS',f['name'],'3 land mines + 12 stores + 1 core, water stores',
            sum(1 for row in f['buildings'] if row[3]),flush=True)
    assembly('AtlasM1b.blend')
    assembly('AtlasM1bUpgrades.blend')
    sources()
if not args or 'fbx' in args:analyze()
