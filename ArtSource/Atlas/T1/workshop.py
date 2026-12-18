"""Run from Blender with -- <ID> [render views full source pack export]."""
import sys
sys.dont_write_bytecode=True
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from foundry import *
from importlib import import_module

args=sys.argv[sys.argv.index("--")+1:]
unit=int(args[0])
names={113:"Surveyor",123:"Lobber",124:"Skipper",106:"Engineer"}
name=names[unit]
design=import_module(name.lower())
source=HERE.parent/name/(name+".blend")
work=WORK/name
work.mkdir(exist_ok=True,parents=True)
out=PRESENTATION/name
full='full' in args

def focus(obj,p):
    obj.rotation_euler=(Vector(p)-obj.location).to_track_quat('-Z','Y').to_euler()

def gpu(scene):
    prefs=bpy.context.preferences.addons['cycles'].preferences
    try:
        prefs.compute_device_type='OPTIX'
        prefs.refresh_devices()
        for dev in prefs.devices:
            dev.use=dev.type=='OPTIX'
            if dev.use:
                print("OptiX",dev.name,flush=True)
                scene.cycles.device='GPU'
    except TypeError:
        scene.cycles.device='CPU'

def studio(scene):
    scene.world=bpy.data.worlds.new('Stage')
    scene.world.color=(.18,.226,.301)
    scene.render.engine='CYCLES'
    scene.cycles.use_denoising=True
    scene.cycles.max_bounces=5
    scene.view_settings.view_transform='AgX'
    scene.view_settings.look='AgX - Medium High Contrast'
    scene.view_settings.exposure=-.41
    scene.render.image_settings.file_format='PNG'
    scene.render.resolution_percentage=100
    lights=bpy.data.collections.new("04 • Studio / not exported")
    scene.collection.children.link(lights)
    def add(label,data,p):
        obj=bpy.data.objects.new(label,data)
        obj.location=p
        lights.objects.link(obj)
        return obj
    plane=bpy.data.meshes.new("Sweep")
    plane.from_pydata([(-160,-160,-.003),(160,-160,-.003),(160,160,-.003),(-160,160,-.003)],[],[(0,1,2,3)])
    plane.materials.append(pigment("Stage",swatch("AtlasHullBase").lerp(swatch("WreckageNeutral"),.27),.05,.65))
    add("Stage",plane,(0,0,0))
    for label,pos,power,size,tint in [
        ('Key',(-3.5,-4,6.4),670,4.2,(1,.92,.8)),
        ('Soft',(4,-2.4,3),350,3.8,(.7,.84,1)),
        ('Edge',(-1,4,4),800,3,(.59,.8,1)),
        ('Strip',(-4,.5,1.8),140,2,(.85,.95,1))]:
        light=bpy.data.lights.new(label,'AREA')
        light.energy,light.shape,light.size,light.color=power,'DISK',size,tint
        focus(add(label,light,pos),(0,0,.5))
    scene.camera=add("Presentation",bpy.data.cameras.new("Studio lens"),(0,0,0))
    lights.hide_select=True
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            view=area.spaces.active
            view.overlay.show_overlays=False
            view.shading.color_type='MATERIAL'
            view.shading.show_cavity=True
            view.region_3d.view_location=(0,0,.77)
            view.region_3d.view_distance=4.6
            view.region_3d.view_rotation=Vector((-4,5,-3)).to_track_quat('-Z','Y')

def shoot(label,pos,target,lens,perspective=False):
    cam=scene.camera
    cam.location=pos
    focus(cam,target)
    cam.data.type='PERSP' if perspective else 'ORTHO'
    if perspective: cam.data.lens=lens
    else: cam.data.ortho_scale=lens
    scene.render.resolution_x,scene.render.resolution_y=(2400,1800) if full else (1024,768)
    scene.render.filepath=str(work/(label+".png"))
    if label=='hero' and 'source' in args:
        source.parent.mkdir(exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)
    if "render" in args:
        bpy.ops.render.render(write_still=True)
        print("VIEW",unit,label,flush=True)

if 'load' in args:
    assert 'source' not in args
    bpy.ops.wm.open_mainfile(filepath=str(source))
    scene=bpy.context.scene
    for layer in scene.collection.children:
        if "detail" not in layer:continue
        level=layer["detail"]
        rig.layers[level]=layer
        for obj in layer.all_objects:
            if 'role' in obj:
                rig.mounts[level,obj["role"]]=obj
    assert set(rig.layers)=={0,1,2}
    paints.extend(sorted([m for m in bpy.data.materials if 'paint' in m],key=lambda m:m['paint']))
    assert len(paints)==14
    assert not [p for p in bpy.utils.blend_paths(absolute=True) if p and not Path(p).exists()]
    print("REOPEN",name,"bevels",sum(len(o.modifiers) for o in rig.layers[0].all_objects if o.type=='MESH'))
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    finishes()
    for level in range(3):
        rig.start(level,design.pivots)
        design.build(level)
        rig.end()
    studio(scene)
if "cpu" in args or "pack" in args:
    scene.cycles.device="CPU"
    scene.render.threads_mode="FIXED"
    scene.render.threads=8
else:
    gpu(scene)
scene.cycles.samples=64 if full else 8
if 'pack' in args or 'export' in args:
    import packing
    packing.run(name,out,'export' in args)
else:
    x,y,z,lens=design.framing
    shoot("hero",getattr(design,"hero",(4.08,-5.35,3.76)),(x,y,z+getattr(design,"focus_offset",0)),lens,True)
    if 'views' in args:
        shoot("side",(6,y,z),(0,y,z),3.85)
        shoot("front",(0,-6,z),(0,0,z),getattr(design,"front_width",3.38))
        shoot("plan",(0,y,7),(0,y,0),4.08)
        shoot("rear",(-4.28,5.26,3.24),(x,y,z),lens+1,True)
        recolor("SeatB1")
        design.pose()
        shoot("turn",getattr(design,"turn_camera",(-4.9,-3.8,2.83)),(x,y,z),getattr(design,"turn_lens",lens-6),True)
