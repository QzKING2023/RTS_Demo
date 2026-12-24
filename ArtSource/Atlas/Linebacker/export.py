"""Pack the workbench into one opaque draw per pivot. Called by linebacker.py."""
from mathutils.bvhtree import BVHTree
from collections import Counter

# Leave the micro chamfers in the editable file, keep the silhouette breaks in game.
retained = {'Split shoulder / fore','Quarter shell','Floating lid','Brow','Cheek','Bridge','Sensor module'}
for items in parts.values():
    for ob in items:
        if ob.name.split('.')[0] not in retained:
            ob.modifiers.clear()

def combine(level,key):
    dg=bpy.context.evaluated_depsgraph_get()
    vertices,faces,info,labels=[],[],[],[]
    for ob in parts[level,key]:
        evaluated=ob.evaluated_get(dg)
        data=evaluated.data
        start=len(vertices)
        vertices.extend([ob.matrix_world @ v.co for v in data.vertices])
        finish=paints.index(ob.data.materials[0])
        label=ob.name.split('.')[0]
        for face in data.polygons:
            if level==0:
                # Flatten tiny screw caps and wheel markings to their exposed painted face.
                normal=face.normal
                outer=normal.x*(1 if ob.location.x>0 else -1)
                if label in {'Hex','Hex socket','Hatch socket','Lid bolt','Door rib','Panel ticks',
                             'Lock','Optic vent','Fore notch','Panel ID','Inspection band'} and normal.z<.99:
                    continue
                if label in {'Inner rim','Bearing','Cap','Side flute','Heat sink','Cast slot'} and outer<.99:
                    continue
                if label=='Road wheel' and outer<-.99:
                    continue
                if label == 'Belly rib':
                    continue
                if label in {'Cooling ring','Band'} and abs(normal.y)>.99:
                    continue
                if label in {'Glow','Lens','Inset','Running light','Optic','Headlight','Front identification'} and normal.y>-.99:
                    continue
                if label=='Rubber pad':
                    # Only keep the tread surface.
                    if abs(normal.x)>.1 or normal.dot(Vector((0,ob.location.y,ob.location.z+.72)))<=0:
                        continue
                    if face.area < max(p.area for p in data.polygons)*.95:
                        continue
            faces.append([i+start for i in face.vertices])
            info.append((finish,face.material_index))
            labels.append(ob.name.split('.')[0])
    if not level:
        # Remove enclosed/contact faces within this rigid assembly only. Keep cut decals.
        tree=BVHTree.FromPolygons(vertices,faces)
        keep=[]
        for j,face in enumerate(faces):
            v=[vertices[i] for i in face]
            # 炮管两端嵌在护套和炮口里，面心也可能落在散热环内。保留贯穿中段的侧壁，端盖仍按原规则处理。
            if key == 'Slide' and labels[j] == 'Spine' and len(face) == 4:
                keep.append(j)
                continue
            center=sum(v,Vector())/len(v)
            n=(v[1]-v[0]).cross(v[2]-v[0]).normalized()
            def hidden(p):
                # Small contact gap, or an exit from a solid in the outward direction.
                hit=tree.ray_cast(p+n*.00002,n)
                return hit[0] is not None and (hit[1].dot(n)>.001 or hit[3]<.00012)
            if not (hidden(center) and all(hidden(p.lerp(center,.001)) for p in v)):
                keep.append(j)
        faces,info,labels=([a[j] for j in keep] for a in (faces,info,labels))
    name=key+'_'+str(level)
    data=bpy.data.meshes.new(name)
    data.from_pydata(vertices,[],faces)
    assert not data.validate(), name
    bm=bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
    bm.to_mesh(data)
    bm.free()
    assert len(data.polygons)==len(info)
    counts=Counter()
    for p,label in zip(data.polygons,labels):
        counts[label]+=len(p.vertices)-2
    print('RIGID',name,len(data.loop_triangles),counts.most_common(8),flush=True)
    ob=bpy.data.objects.new(name,data)
    ob.location=origins[key]-origins['Hull']
    data.transform(Matrix.Translation(-origins[key]))
    scene.collection.objects.link(ob)
    data.uv_layers.new(name='Occlusion')
    finish=data.uv_layers.new(name='Finish',do_init=False)
    for face,(index,bevel) in zip(data.polygons,info):
        for i in face.loop_indices:
            finish.data[i].uv=((index+.5)/16, (1+bevel) if not level else 0)
    data.uv_layers.active_index=0
    return ob

def select_only(objects):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]

targets = []
for level,g in groups.items():
    g.hide_viewport=False
    bpy.context.view_layer.update()
    layer=[combine(level,key) for key in origins]
    targets.extend(layer)
    g.hide_viewport=g.hide_render=True
    print('Detail',level,sum(len(o.data.loop_triangles) for o in layer),flush=True)
for c in scene.collection.children:
    c.hide_render=True

if 'export' in args:
    near=targets[:4]
    select_only(near)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=radians(56),island_margin=.002,area_weight=.3,
                             margin_method='FRACTION',scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    print('UV islands ready',flush=True)
    tex=bpy.data.images.new('Linebacker AO',width=2048,height=2048,alpha=False)
    tex.colorspace_settings.name='Non-Color'
    mat=bpy.data.materials.new('AO')
    if not mat.node_tree:
        mat.use_nodes=True
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    ao=nodes.new('ShaderNodeAmbientOcclusion')
    ao.inputs['Distance'].default_value=.245
    ao.samples=16
    emission=nodes.new('ShaderNodeEmission')
    links.new(ao.outputs['Color'],emission.inputs['Color'])
    links.new(emission.outputs[0],nodes['Material Output'].inputs[0])
    target=nodes.new('ShaderNodeTexImage')
    target.image=tex
    nodes.active=target
    for ob in targets:
        ob.hide_render = ob not in near
        ob.data.materials.append(mat)
    scene.cycles.samples=4
    bpy.ops.object.bake(type='EMIT',margin=4,margin_type='EXTEND',use_clear=True)
    tex.filepath_raw=str(OUTPUT/'LinebackerAO.png')
    tex.file_format='PNG'
    tex.save()
    print('Baked',tex.filepath_raw,flush=True)
    for ob in targets:
        ob.data.materials.clear()
        ob.hide_render=False
        assert ob.data.uv_layers[1].name=='Finish'
    select_only(targets)
    fbx=str(OUTPUT/'Linebacker.fbx')
    bpy.ops.export_scene.fbx(filepath=fbx,use_selection=True,object_types={'MESH'},
        axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,
        use_mesh_modifiers=False,use_triangles=True,bake_anim=False,add_leaf_bones=False)
    expected={ob.name:len(ob.data.loop_triangles) for ob in targets}
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx)
    actual={}
    for ob in bpy.context.scene.objects:
        assert ob.type=='MESH' and ob.parent is None
        data=ob.data
        actual[ob.name]=len(data.loop_triangles)
        assert len(data.uv_layers)==2 and all(n.vector.length>.98 for n in data.corner_normals)
        assert all(f.area>1e-10 for f in data.polygons)
        print('CHECK',ob.name,tuple(round(v,4) for v in ob.dimensions),tuple(round(v,4) for v in ob.location))
    assert actual==expected
    print('FBX pass',actual)
