"""Linked workbench plates. Fixed ortho scale per group, independent of the active detail."""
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
stage.ALL={i:(MODEL[i],3 if i==108 else 0) for i in ALL}

def build(key,plan):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    lighting(scene,max(1,plan['width']*.286),(0,0,.62))
    stage.ground(plan)
    assembly=bpy.data.collections.new('01 • Atlas flight line / '+key)
    scene.collection.children.link(assembly)
    for row in plan['items']:
        code=row['id']
        with bpy.data.libraries.load(str(source(code)),link=True) as (data,loaded):
            loaded.collections=[next(x for x in data.collections if x.startswith('01 '))]
        group=bpy.data.objects.new(f'{code} / {MODEL[code]}',None)
        assembly.objects.link(group)
        group.empty_display_size=.08
        group['unit_id']=code
        group.scale=(radius(code),)*3
        group.location=(row['x']*CELL,row['y']*CELL,row['h'])
        group.rotation_euler.z=radians(row['yaw'])
        group.instance_type='COLLECTION'
        group.instance_collection=loaded.collections[0]
    scene['plan']=key
    bpy.context.view_layer.update()
    return scene

if __name__=='__main__':
    args=stage.args=sys.argv[sys.argv.index('--')+1:]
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
    scene.cycles.samples=28 if full else 10
    scene.cycles.use_auto_tile=True
    scene.cycles.tile_size=1024
    stage.frame(scene,key,plan,plan['az'],plan['el'],plan['aspect'],full,'source' in args,'render' in args)
    if 'views' in args:
        for o in scene.objects:
            if 'unit_id' in o:o.rotation_euler.z=0
        bpy.context.view_layer.update()
        stage.frame(scene,key+'-plan',plan,0,90,1.62 if key in FILES else plan['aspect'],full,False,'render' in args)

