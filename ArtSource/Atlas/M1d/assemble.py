"""Link only the LOD0 assemblies. Keep lighting, cell marks and cameras out of FBX."""
import sys, importlib.util
from pathlib import Path
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
from layouts import ALL, PLANS, FILES, validate as check
from make import *
# Reuse the ortho fitter, stage and lighting from the preceding review.
spec=importlib.util.spec_from_file_location('stage',here.parent/'M1c/site.py')
stage=importlib.util.module_from_spec(spec)
spec.loader.exec_module(stage)

def build(key,plan):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    lighting(scene,plan['width']*.331,(0,0,1))
    stage.ground(plan)
    assembly=bpy.data.collections.new('01 • Atlas M1d / '+key)
    scene.collection.children.link(assembly)
    for row in plan['items']:
        code=row['id']
        name,cells=ALL[code]
        with bpy.data.libraries.load(str(ART/name/(name+'.blend')),link=True) as (data,loaded):
            loaded.collections=[next(x for x in data.collections if x.startswith('01 '))]
        group=bpy.data.objects.new(f'{code} / {name}',None)
        assembly.objects.link(group)
        group.empty_display_size=.08
        group['unit_id']=code
        group.scale=(cells*CELL/2 if cells else .6,)*3
        group.location=Vector((row['x']*CELL,row['y']*CELL,0))
        group.rotation_euler.z=radians(row['yaw'])
        group.instance_type='COLLECTION'
        group.instance_collection=loaded.collections[0]
    scene['plan']=key
    bpy.context.view_layer.update()
    return scene

if __name__=='__main__':
    args=stage.args=sys.argv[sys.argv.index('--')+1:]
    check()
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
    scene.cycles.samples=32 if full else 8
    scene.cycles.use_auto_tile=True
    scene.cycles.tile_size=1024
    stage.frame(scene,key,plan,plan['az'],plan['el'],plan['aspect'],full,'source' in args,'render' in args)
    if 'views' in args:
        stage.frame(scene,key+'-plan',plan,0,90,1.78,full,False,'render' in args)
