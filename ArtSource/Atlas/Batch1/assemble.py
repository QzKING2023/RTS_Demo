"""Relative links only. Reuse the M1c orthographic camera and studio backdrop."""
import importlib.util,sys
from pathlib import Path
from math import radians
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
from make import lighting,equipment,bpy,Vector
sys.path.insert(0,str(here))
from plans import *

spec=importlib.util.spec_from_file_location('stage',ART/'M1c/site.py')
stage=importlib.util.module_from_spec(spec)
spec.loader.exec_module(stage)
stage.ART,stage.FILES,stage.OUT=ART,FILES,OUT
stage.ALL={i:(MODEL[i],cells(i)) for i in ALL}

def revisions():
    # The two static rows are stowed, so the vehicles can stand closer together.
    items=[dict(item(i,x,3.58 if earlier else -3.58,-26),earlier=earlier)
           for earlier in [True,False]
           for i,x in zip((115,126,116,127,118),(-6.87,-3.17,.39,3.35,7.53))]
    return plan('五款修订对照',items,39,1.92,18.41,0,True)

REVIEW={
    'mech-update':(118,4.96,-37,21,2.04),
    'mech-side':(118,5.42,90,3,2.31),
    'flak-update':(116,2.18,-28,22,2.32),
    'flak-front':(116,1.86,0,4,2.32)
}

def compare(key):
    # One orthographic camera for both generations. The current study is on the right.
    code,gap,angle,el,aspect=REVIEW[key]
    items=[dict(item(code,s*gap/2,0,angle),prior=s<0) for s in (-1,1)]
    return plan(str(code)+' 复审',items,el,aspect,2*gap)

def build(key,plan):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    lighting(scene,max(1,plan['width']*.276),(0,0,.87))
    stage.ground(plan)
    assembly=bpy.data.collections.new('01 • Atlas / '+key)
    scene.collection.children.link(assembly)
    for row in plan['items']:
        code=row['id']
        path=here/'Before'/(MODEL[code]+'.blend') if row.get('earlier') else source(code)
        # The five-model historical plates end at v3 / v4, even after a re-render.
        historical=key in ('revisions','profiles') and not row.get('earlier') and code in (116,118)
        if row.get('prior') or historical:path=here/'Prior'/(MODEL[code]+'.blend')
        with bpy.data.libraries.load(str(path),link=True) as (data,loaded):
            loaded.collections=[next(x for x in data.collections if x.startswith('01 '))]
        group=bpy.data.objects.new(f'{code} / {MODEL[code]}',None)
        assembly.objects.link(group)
        group.empty_display_size=.08
        group['unit_id']=code
        group.scale=(radius(code),)*3
        group.location=(row['x']*CELL,row['y']*CELL,0)
        group.rotation_euler.z=radians(row['yaw'])
        group.instance_type='COLLECTION'
        group.instance_collection=loaded.collections[0]
    scene['plan']=key
    bpy.context.view_layer.update()
    return scene

def profiles(args):
    """Two orthographic renders with an identical ground line and pixel scale."""
    import subprocess
    from math import cos, sin
    from workshop import aim
    destination=OUT/'Site'
    destination.mkdir(parents=True,exist_ok=True)
    positions=lineup(dict(items=revisions()['items'][:5]),True)
    full='full' in args
    old,new=(destination/('profile-'+name+'.png') for name in ('before','after'))
    for previous,file in [(True,old),(False,new)]:
        shots=plan('侧面对照',[dict(p,earlier=previous) for p in positions],3,3.84,21.8)
        scene=build('profiles',shots)
        equipment(scene,args)
        scene.cycles.samples=32 if full else 10
        scene.render.resolution_x,scene.render.resolution_y=(3840,1000) if full else (1536,400)
        cam=scene.camera
        cam.data.type='ORTHO'
        cam.data.ortho_scale=shots['width']
        center=Vector((0,0,2))
        elevation=radians(shots['el'])
        cam.location=center+Vector((0,-cos(elevation),sin(elevation)))*48
        aim(cam,center)
        bpy.context.view_layer.update()
        camera_space=cam.matrix_world.inverted()
        for obj in bpy.context.evaluated_depsgraph_get().object_instances:
            if not obj.is_instance or obj.object.type!='MESH':continue
            matrix=camera_space@obj.matrix_world
            for v in obj.object.data.vertices:
                p=matrix@v.co
                assert max(abs(p.x),abs(p.y)*shots['aspect'])<shots['width']*.49
        scene.render.filepath=str(file)
        bpy.ops.render.render(write_still=True)
    result=destination/'profiles.png'
    subprocess.run(['ffmpeg','-y','-hide_banner','-loglevel','error','-i',str(old),'-i',str(new),
                    '-filter_complex','vstack=inputs=2','-frames:v','1',str(result)],check=True)
    print('VIEW profiles',result,flush=True)

if __name__=='__main__':
    args=stage.args=sys.argv[sys.argv.index('--')+1:]
    key=args[0]
    if key=='profiles':
        profiles(args)
        sys.exit(0)
    plan=compare(key) if key in REVIEW else revisions() if key=='revisions' else PLANS[key]
    if 'load' in args:
        assert 'source' not in args
        bpy.ops.wm.open_mainfile(filepath=str(ART/FILES[key]))
        scene=bpy.context.scene
        assert scene['plan']==key
    else:scene=build(key,plan)
    full='full' in args
    equipment(scene,args)
    scene.cycles.samples=30 if full else 9
    scene.cycles.use_auto_tile=True
    scene.cycles.tile_size=1024
    stage.frame(scene,key,plan,plan['az'],plan['el'],plan['aspect'],full,'source' in args,'render' in args)
    if 'views' in args:
        for o in scene.objects:
            if 'unit_id' in o:o.rotation_euler.z=0
        bpy.context.view_layer.update()
        stage.frame(scene,key+'-plan',plan,0,90,1.62 if key in FILES else plan['aspect'],full,False,'render' in args)
