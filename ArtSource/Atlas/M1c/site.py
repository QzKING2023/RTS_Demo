"""Linked Atlas M1c scale plates. All dimensions in layout cells; all water planes are illustrative."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from studio import *
from layouts import PLANS, FILES, ALL, validate as check_layouts


def sheet(label,z,polys,tint,rough=.68):
    stage=bpy.data.objects['Slate'].users_collection[0]
    mesh=bpy.data.meshes.new(label)
    pts=[]
    faces=[]
    for poly in polys:
        n=len(pts)
        pts.extend((x*CELL,y*CELL,z) for x,y in poly)
        faces.append(tuple(range(n,len(pts))))
    if not pts:return
    mesh.from_pydata(pts,[],faces)
    mesh.materials.append(pigment(label,tint,.07,rough))
    stage.objects.link(bpy.data.objects.new(label,mesh))


def ground(plan):
    def rect(x,y,w,h):
        return [(x,y),(x+w,y),(x+w,y+h),(x,y+h)]
    sea=swatch('CoastChannel').lerp(swatch('CoastLagoon'),.32)
    light=swatch('CoastFoam')
    ink=swatch('AtlasHullBase')
    edge=plan['edge']
    if edge is not None:
        x=-64 if edge==50 else edge
        sheet('Sea',-.00145,[rect(x,-64,118,128)],sea,.43)
        if edge!=50:
            sheet('Shelf',-.00126,[rect(x,-64,.238,128)],sea.lerp(light,.19),.48)
            sheet('Shore',-.00104,[rect(x,-64,.057,128)],sea.lerp(light,.63))
            sheet('Ripples',-.00091,[rect(x+.266,i*.469,.022,.294) for i in range(-34,34)],sea.lerp(light,.42))
    if not plan['grid']:return
    stakes=[]
    for i in range(-15,16):
        for j in range(-15,16):
            x,y=i+.5,j+.5
            stakes.extend([rect(x-.075,y-.006,.15,.012),rect(x-.006,y-.075,.012,.15)])
    sheet('Cell centres',-.00075,stakes,swatch('CoastRim').lerp(ink,.67))
    corners=[]
    for record in plan['items']:
        side=ALL[record['id']][1]
        if not side:continue
        for a in SIGNS:
            for b in SIGNS:
                x=record['x']+a*side*.5
                y=record['y']+b*side*.5
                corners.extend([rect(x-.012,y if b<0 else y-.203,.024,.203),
                               rect(x if a<0 else x-.203,y-.012,.203,.024)])
    sheet('Corners',-.00026,corners,swatch('CoastRim').lerp(ink,.25))


def build(key,plan):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    lighting(scene,plan['width']*.331,(0,0,1))
    ground(plan)
    assembly=bpy.data.collections.new('01 • Atlas M1c / '+key)
    scene.collection.children.link(assembly)
    library={}
    def link(name):
        if name not in library:
            with bpy.data.libraries.load(str(ART/name/(name+'.blend')),link=True) as (data,loaded):
                loaded.collections=[next(x for x in data.collections if x.startswith('01 '))]
            library[name]=loaded.collections[0]
        return library[name]
    for row in plan['items']:
        id=row['id']
        name,cells=ALL[id]
        col=link(name)
        group=bpy.data.objects.new(f'{id} / {name}',None)
        assembly.objects.link(group)
        group.empty_display_size=.096
        group['unit_id']=id
        group['water']=row['water']
        group.scale=(cells*CELL/2 if cells else .6,)*3
        group.location=Vector((row['x']*CELL,row['y']*CELL,0))
        group.rotation_euler.z=radians(row['yaw'])
        hide=set()
        extras=[]
        if row['form']=='core':
            hide.update(('Mast','WestDoor','EastDoor'))
            extras+=['BridgeWings','BridgeFins','SealedBay','Aerial','Scanner']
        if row['off']:hide.add('Beacon')
        if row['water']:
            if id in WATER:group.location.z-=DRAFT*group.scale.z
            else:
                group.location.z-=.087*group.scale.z
                extras.append('Float')
        if hide:
            subset=bpy.data.collections.new(name+' / installed')
            for ob in col.all_objects:
                if ob.type=='MESH' and ob.parent.get('role') in hide:continue
                subset.objects.link(ob)
            col=subset
        for role in [None]+extras:
            ob=bpy.data.objects.new(str(id)+' / '+(role or 'Primary'),None)
            assembly.objects.link(ob)
            ob.parent=group
            ob.instance_type='COLLECTION'
            ob.empty_display_size=.072
            if role:
                fitting=link('AtlasRefit').children['0 / '+role]
                base=next(p for p in fitting.objects if 'role' in p)
                ob.location=-Vector(base['rack'])
                ob.instance_collection=fitting
            else:ob.instance_collection=col
            if 'Float' in extras and role!='Float':ob.location.z+=.2965
    scene['plan']=key
    bpy.context.view_layer.update()
    return scene


def frame(scene,label,plan,az,el,aspect,full,save,render):
    cam=scene.camera
    cam.data.type='ORTHO'
    a,b=radians(az),radians(el)
    direction=Vector((sin(a)*cos(b),-cos(a)*cos(b),sin(b)))
    cam.location=direction*40
    aim(cam,(0,0,0))
    rotation=cam.rotation_euler.to_matrix()
    right,up=rotation.col[0],rotation.col[1]
    graph=bpy.context.evaluated_depsgraph_get()
    pts=[o.matrix_world@v.co for o in graph.object_instances if o.is_instance and o.object.type=='MESH'
         for v in o.object.data.vertices]
    assert pts,label
    axes=[[p.dot(k) for p in pts] for k in (right,up,direction)]
    center=sum((k*((max(ps)+min(ps))/2) for k,ps in zip((right,up,direction),axes)),Vector())
    span=max((max(axes[i])-min(axes[i]))*ratio for i,ratio in enumerate([1,aspect]))
    cam.data.ortho_scale=span*1.114
    cam.location=center+direction*48
    bpy.context.view_layer.update()
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            view=area.spaces.active.region_3d
            view.view_location=center
            view.view_distance=span*1.139
            view.view_rotation=cam.rotation_euler.to_quaternion()
            view.view_perspective='ORTHO'
    horizontal=3584 if full else 1300
    if len(plan['items'])<5 and full:horizontal=3000
    scene.render.resolution_x=horizontal
    scene.render.resolution_y=round(horizontal/aspect)
    if save:
        path=ART/FILES[label]
        if path.exists() and 'replace' not in args:raise FileExistsError(path)
        scene.render.filepath='//'+label+'.png'
        bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True,relative_remap=True)
        bpy.ops.file.make_paths_relative()
        bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
        print('SAVED',path,flush=True)
    if render:
        path=OUT/'Site'/(label+'.png')
        path.parent.mkdir(exist_ok=True,parents=True)
        scene.render.filepath=str(path)
        bpy.ops.render.render(write_still=True)
        print('VIEW',label,len(pts),'vertices',round(span,4),flush=True)


if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:]
    check_layouts()
    key=args[0]
    plan=PLANS[key]
    if 'load' in args:
        assert 'source' not in args
        bpy.ops.wm.open_mainfile(filepath=str(ART/FILES[key]))
        scene=bpy.context.scene
        assert scene['plan']==key
    else:scene=build(key,plan)
    full='full' in args
    equipment(scene,args)
    scene.cycles.samples=32 if full else 6
    scene.cycles.use_auto_tile=True
    scene.cycles.tile_size=1024
    frame(scene,key,plan,plan['az'],plan['el'],plan['aspect'],full,'source' in args,'render' in args)
    if 'views' in args:
        frame(scene,key+'-plan',plan,0,90,1.455 if key in FILES else plan['aspect'],full,False,'render' in args)
