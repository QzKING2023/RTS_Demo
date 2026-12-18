"""Export a fresh copy of the saved Colossus with the project's T1 packer. Validate the actual FBX."""
import bpy, sys, math, json, re
from pathlib import Path
from mathutils import Vector
import numpy as np
sys.dont_write_bytecode=True
BASE=Path(__file__).resolve().parent
sys.path[:0]=[str(BASE),str(BASE.parent/'T1')]
from finish import attach,binding,rig,MODEL,NEAR_SOURCE,hashfile,OUT,view
from layout import point,SHOES,HEIGHT,STRAIGHT,R
import packing

def axle_channels(obj):
    # Preserve shoe indices independently of vertex reordering on both FBX importers.
    mesh=obj.data
    coords=np.array([[v.co.y*4,v.co.z*4] for v in mesh.vertices])
    centres=np.array([point(i)[:2] for i in range(SHOES)])
    ids=np.square(coords[:,None,:]-centres[None,:,:]).sum(-1).argmin(axis=-1)
    assert set(ids)==set(range(SHOES)),obj.name
    third=mesh.uv_layers.new(name='Links',do_init=False)
    for face in mesh.polygons:
        k=ids[face.vertices[0]]
        assert all(ids[i]==k for i in face.vertices), (obj.name,k,[ids[i] for i in face.vertices])
        for i in face.loop_indices: third.data[i].uv=((float(k)+.5)/64,.5)
    mesh.uv_layers.active_index=0

def manifest(sc,order):
    parts=[]
    def read(o):
        out=[]
        for p in sorted((x for x in o.children if 'socket' in x),key=lambda x:x['socket']):
            x,y,z=p.location
            out.append(dict(name=p['socket'],point=[round(float(v),7) for v in (-x,z,-y)]))
        return out
    for name,parent,p in order:
        vals=[read(rig.mounts[l,name]) for l in range(3)]
        for test in vals[1:]:
            assert len(vals[0])==len(test)
            for a,b in zip(vals[0],test):
                assert a['name']==b['name'] and (Vector(a['point'])-Vector(b['point'])).length<1e-6,(name,a,b)
        parts.append(dict(name=name,parent=parent or '',sockets=vals[0]))
    d=dict(id=122,cells=0,design=sc['version'],revision=sc['finish'],radius=4,height=HEIGHT,simulationHeight=8,straight=STRAIGHT,rollerRadius=R,parts=parts,
           shoes=SHOES,units='one chassis radius',forward='+Z',up='+Y')
    (OUT/'ColossusRig.json').write_text(json.dumps(d,indent=2)+'\n',encoding='utf8')

def check(filepath,expected):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(filepath))
    seen=set()
    table={}
    for ob in bpy.context.scene.objects:
        assert ob.type=='MESH' and ob.parent is None
        mesh=ob.data
        key=ob.name
        span=packing.world_span(ob)
        n,p,d=expected[key]
        assert len(mesh.loop_triangles)==n and (ob.location-p).length<.0001 and (span-d).length<.0002,key
        assert len(mesh.uv_layers)==(3 if key.startswith('Tread') and not key.endswith('_2') else 2),key
        assert all(q.vector.length>.98 for q in mesh.corner_normals),key
        assert not any(f.area<1e-11 for f in mesh.polygons),(key,min(f.area for f in mesh.polygons))
        assert all(-.001<=v<=1.001 for uv in mesh.uv_layers[0].data for v in uv.uv)
        tags=mesh.uv_layers[1]
        assert all(0<=int(uv.uv.x*16)<14 and round(uv.uv.y) in [0,1,2] for uv in tags.data)
        if len(mesh.uv_layers)==3:
            assert {math.floor(u.uv.x*64) for u in mesh.uv_layers[2].data}==set(range(SHOES))
        seen.add(key)
        table[key]=dict(triangles=n,origin=list(p),span=list(d),uv=len(mesh.uv_layers))
    assert seen==set(expected) and len(seen)==120
    return table

def main(args):
    sc=bpy.context.scene
    # T1's baker addresses Blender node names in English. This process never saves preferences.
    bpy.context.preferences.view.language='en_US'
    bpy.context.preferences.view.use_translate_new_dataname=False
    assert Path(bpy.data.filepath)==MODEL and sc['design_hash']==hashfile(NEAR_SOURCE)
    attach(sc)
    order=binding()
    assert sc['part_order'].split()==[v[0] for v in order]
    manifest(sc,order)
    targets=[]
    near=[]
    counts=[]
    for l in range(3):
        g=rig.layers[l]
        g.hide_viewport=False
        bpy.context.view_layer.update()
        batch=[]
        for key,parent,_ in order:
            ob=packing.combine(l,key,sc.collection)
            if key.startswith('Tread') and l!=2:axle_channels(ob)
            batch.append(ob)
        g.hide_viewport=g.hide_render=True
        targets+=batch
        if l==0:near=batch
        counts.append(sum(len(ob.data.loop_triangles) for ob in batch))
        low=min(ob.location.z+v.co.z for ob in batch for v in ob.data.vertices)
        high=max(ob.location.z+v.co.z for ob in batch for v in ob.data.vertices)
        print('LOD',l,'triangles',counts[-1],'sole',low,'top',high,flush=True)
        assert abs(low+1)<.001 and abs(high+1-HEIGHT*.25)<.001
    if 'dry' in args: return
    for c in sc.collection.children:c.hide_render=True
    view.gpu(sc)
    print('Bake device',sc.cycles.device,flush=True)
    packing.bake(sc,'Colossus',OUT,near,targets)
    for ob in targets:ob.data.uv_layers.active_index=0
    packing.select(targets)
    fbx=OUT/'Colossus.fbx'
    bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH'},
        axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,
        use_mesh_modifiers=False,use_triangles=True,bake_anim=False,add_leaf_bones=False)
    expected={ob.name:(len(ob.data.loop_triangles),ob.location.copy(),packing.world_span(ob)) for ob in targets}
    record=dict(design=hashfile(NEAR_SOURCE),blend=hashfile(MODEL),revision=sc['finish'],triangles=counts,
                files={p.name:hashfile(p) for p in [fbx,OUT/'ColossusAO.png',OUT/'ColossusRig.json']})
    record['meshes']=check(fbx,expected)
    (OUT/'inspection.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf8')
    print('FBX pass',len(expected),counts,flush=True)
if __name__=='__main__':main(sys.argv[sys.argv.index('--')+1:])
