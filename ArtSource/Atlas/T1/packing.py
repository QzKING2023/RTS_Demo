"""Bake AO and pack local-space FBX meshes from the editable hierarchy.
One slot per pivot per detail. This module runs only in Blender's export process.
"""
from collections import Counter
from mathutils.bvhtree import BVHTree
from foundry import *

def combine(level,key,channel):
    dg=bpy.context.evaluated_depsgraph_get()
    pivot=rig.mounts[level,key]
    vs,fs,tags=[],[],[]
    for ob in pivot.children:
        if ob.type!='MESH' or ob.hide_render:continue
        data=ob.evaluated_get(dg).data
        start=len(vs)
        mat=pivot.matrix_world.inverted() @ ob.matrix_world
        vs.extend([mat @ v.co for v in data.vertices])
        for f in data.polygons:
            fs.append(tuple(start+i for i in f.vertices))
            coat=data.materials[f.material_index]["paint"]
            edge=f.material_index==ob.get("rolled",-1)
            tags.append((coat,int(edge),ob.name.split('.')[0]))
    # Reject buried faces within a single rigid group. Separate moving pivots never occlude each other.
    if level!=2:
        tree=BVHTree.FromPolygons(vs,fs)
        keep=[]
        for j,indices in enumerate(fs):
            poly=[vs[i] for i in indices]
            center=sum(poly,Vector())/len(poly)
            n=(poly[1]-poly[0]).cross(poly[2]-poly[0]).normalized()
            def hidden(p):
                hit=tree.ray_cast(p+n*.000025,n)
                return hit[0] is not None and (hit[1].dot(n)>.005 or hit[3]<.0001)
            if not (hidden(center) and all(hidden(p.lerp(center,.001)) for p in poly)):
                keep.append(j)
        fs=[fs[i] for i in keep]
        tags=[tags[i] for i in keep]
    name=key+'_'+str(level)
    data=bpy.data.meshes.new(name)
    data.from_pydata(vs,[],fs)
    assert not data.validate(),name
    bm=bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
    bm.to_mesh(data)
    bm.free()
    assert len(data.polygons)==len(tags) and data.polygons[:],name
    data.uv_layers.new(name="Occlusion")
    finish=data.uv_layers.new(name="Finish",do_init=False)
    counts=Counter()
    for f,(index,edge,label) in zip(data.polygons,tags):
        counts[label]+=len(f.vertices)-2
        for i in f.loop_indices:
            finish.data[i].uv=((index+.5)/16,1+edge if not level else 0)
    data.uv_layers.active_index=0
    print("RIGID",name,len(data.loop_triangles),counts.most_common(10),flush=True)
    ob=bpy.data.objects.new(name,data)
    ob.location=pivot.matrix_world.translation-Vector((0,0,1))
    channel.objects.link(ob)
    return ob

def select(objects):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:o.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]

def bake(scene,name,out,near,targets):
    select(near)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=radians(56),island_margin=.002,area_weight=.3,
                             margin_method='FRACTION',scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    print('Unwrapped',flush=True)
    tex=bpy.data.images.new(name+' AO',width=2048,height=2048,alpha=False)
    tex.colorspace_settings.name='Non-Color'
    mat=bpy.data.materials.new('Ambient')
    if not mat.node_tree:mat.use_nodes=True
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    ao=nodes.new('ShaderNodeAmbientOcclusion')
    ao.inputs['Distance'].default_value=.23
    ao.samples=16
    emission=nodes.new('ShaderNodeEmission')
    links.new(ao.outputs['Color'],emission.inputs['Color'])
    links.new(emission.outputs[0],nodes['Material Output'].inputs[0])
    target=nodes.new('ShaderNodeTexImage')
    target.image=tex
    nodes.active=target
    for ob in targets:
        ob.hide_render=ob not in near
        ob.data.materials.append(mat)
    scene.cycles.samples=5
    bpy.ops.object.bake(type='EMIT',margin=4,margin_type='EXTEND',use_clear=True)
    tex.filepath_raw=str(out/(name+'AO.png'))
    tex.file_format='PNG'
    tex.save()
    print('Baked',tex.filepath_raw,flush=True)
    for ob in targets:
        ob.data.materials.clear()
        ob.hide_render=False
        assert ob.data.uv_layers[1].name=='Finish'

def world_span(ob):
    pts=[ob.matrix_world @ v.co for v in ob.data.vertices]
    return Vector([max(a)-min(a) for a in zip(*pts)])

def run(name,out,write,*,isolate=False):
    scene=bpy.context.scene
    for group in rig.layers.values():
        for ob in group.all_objects:
            if ob.type=='MESH' and not ob.get("keep"):
                for mod in list(ob.modifiers):
                    if mod.type=='BEVEL' and mod.name=='Rolled edge':ob.modifiers.remove(mod)
    targets=[]
    for level in range(3):
        g=rig.layers[level]
        g.hide_viewport=False
        bpy.context.view_layer.update()
        keys=[key for n,key in rig.mounts if n==level]
        assert sorted(keys)==sorted(k for n,k in rig.mounts if n==0)
        layer=[combine(level,key,scene.collection) for key in keys]
        targets.extend(layer)
        g.hide_viewport=g.hide_render=True
        print('Detail',level,sum(len(o.data.loop_triangles) for o in layer),flush=True)
        if level==0:near=layer
        minz=min(o.location.z+v.co.z for o in layer for v in o.data.vertices)
        print('Sole',level,minz)
        assert abs(minz+1)<.0011
    if not write:return
    for c in scene.collection.children:c.hide_render=True
    out.mkdir(exist_ok=True,parents=True)
    # Mutually exclusive retrofit parts share an atlas, never an occlusion field.
    if isolate:
        rest=[o.location.copy() for o in near]
        for i,o in enumerate(near):
            o.location+=Vector((3*(i%4),3*(i//4),0))
    bake(scene,name,out,near,targets)
    if isolate:
        for o,p in zip(near,rest):o.location=p
        bpy.context.view_layer.update()
    select(targets)
    fbx=str(out/(name+'.fbx'))
    bpy.ops.export_scene.fbx(filepath=fbx,use_selection=True,object_types={'MESH'},
        axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,
        use_mesh_modifiers=False,use_triangles=True,bake_anim=False,add_leaf_bones=False)
    expected={ob.name:(len(ob.data.loop_triangles),ob.location.copy(),world_span(ob)) for ob in targets}
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx)
    actual={}
    for ob in bpy.context.scene.objects:
        assert ob.type=='MESH' and ob.parent is None
        data=ob.data
        n,p,d=expected[ob.name]
        actual[ob.name]=len(data.loop_triangles)
        assert len(data.uv_layers)==2 and all(q.vector.length>.98 for q in data.corner_normals),ob.name
        assert all(f.area>1e-10 for f in data.polygons),ob.name
        assert n==actual[ob.name] and (ob.location-p).length<.001 and (world_span(ob)-d).length<.001,(ob.name,n,actual[ob.name],ob.location,p,world_span(ob),d)
        print('CHECK',ob.name,tuple(round(v,4) for v in ob.dimensions),tuple(round(v,4) for v in ob.location))
    assert set(actual)==set(expected)
    print('FBX pass',actual)

