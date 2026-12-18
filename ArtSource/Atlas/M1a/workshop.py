"""Blender 5 · M1a. See README for source, export and isolated render passes."""
import sys
from pathlib import Path
from importlib import import_module
sys.dont_write_bytecode = True
folder = Path(__file__).resolve().parent
sys.path[:0] = [str(folder), str(folder.parent/'T1')]
from architecture import *


def aim(ob, target):
    ob.rotation_euler=(Vector(target)-ob.location).to_track_quat('-Z','Y').to_euler()


def lighting(scene, scale=1, center=(0,0,.55)):
    scene.world=bpy.data.worlds.new("Light tent")
    scene.world.color=(.174,.221,.288)
    scene.render.engine="CYCLES"
    scene.cycles.use_denoising=True
    scene.cycles.max_bounces=5
    scene.cycles.denoising_use_gpu=False
    scene.view_settings.view_transform='AgX'
    scene.view_settings.look='AgX - Medium High Contrast'
    scene.view_settings.exposure=-.47
    scene.render.image_settings.file_format="PNG"
    scene.render.resolution_percentage=100
    stage=bpy.data.collections.new("04 • Studio / excluded from FBX")
    scene.collection.children.link(stage)
    def add(label, mesh, pos):
        ob=bpy.data.objects.new(label,mesh)
        ob.location=pos
        stage.objects.link(ob)
        return ob
    floor=bpy.data.meshes.new("Backdrop")
    floor.from_pydata([(-160,-160,-.002),(160,-160,-.002),(160,160,-.002),(-160,160,-.002)],[],[(0,1,2,3)])
    floor.materials.append(pigment("Slate",swatch("AtlasHullBase").lerp(swatch("WreckageNeutral"),.18),.07,.68))
    add("Slate",floor,(0,0,0))
    for label, p, power, size, color in [
        ('Key',(-3.5,-4.1,6.5),746,4.6,(1,.91,.79)),
        ('Sky',(4.4,-2.3,3.5),328,4.1,(.68,.826,1)),
        ('Rear',(-.95,4.51,4.35),804,3.76,(.575,.802,1)),
        ('Strip',(-4,.7,2.04),140,2.6,(.81,.92,1))]:
        lamp=bpy.data.lights.new(label,'AREA')
        lamp.energy,lamp.shape,lamp.size,lamp.color=power*scale**2,'DISK',size*scale,color
        aim(add(label,lamp,Vector(p)*scale),center)
    scene.camera=add("Studio",bpy.data.cameras.new("Presentation lens"),(0,0,0))
    stage.hide_select=True
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active
            space.overlay.show_overlays=False
            space.shading.color_type='MATERIAL'
            space.shading.show_cavity=True
            space.region_3d.view_location=center
            space.region_3d.view_distance=4.3*scale
            space.region_3d.view_rotation=Vector((-3.9,5.62,-3.38)).to_track_quat('-Z','Y')


def equipment(scene, args):
    scene.cycles.device="CPU"
    scene.render.threads_mode="FIXED"
    scene.render.threads=8
    if "cpu" not in args and "pack" not in args:
        prefs=bpy.context.preferences.addons["cycles"].preferences
        try:
            prefs.compute_device_type='OPTIX'
            prefs.refresh_devices()
            for dev in prefs.devices:
                dev.use=dev.type=='OPTIX'
                if dev.use:
                    print("OptiX",dev.name,flush=True)
                    scene.cycles.device="GPU"
        except TypeError:
            print("OptiX unavailable, using CPU")
    scene.cycles.samples=64 if "full" in args else 8


def load_source(path):
    bpy.ops.wm.open_mainfile(filepath=str(path))
    scene=bpy.context.scene
    for c in scene.collection.children:
        if 'detail' not in c:continue
        l=c['detail']
        rig.layers[l]=c
        for ob in c.all_objects:
            if 'role' in ob:rig.mounts[l,ob['role']]=ob
    assert set(rig.layers)=={0,1,2}
    paints.extend(sorted([m for m in bpy.data.materials if 'paint' in m],key=lambda m:m['paint']))
    assert len(paints)==14
    assert not [p for p in bpy.utils.blend_paths(absolute=True) if p and not Path(p).exists()]
    print("REOPEN",path,"bevels",sum(len(o.modifiers) for o in rig.layers[0].all_objects if o.type=='MESH'), flush=True)
    return scene


def main(args):
    unit=int(args[0])
    name=NAMES[unit]
    design=import_module(name.lower())
    path=ART/name/(name+'.blend')
    work=LOG/name
    work.mkdir(parents=True,exist_ok=True)
    full="full" in args
    if 'export' in args: assert 'load' in args
    if 'load' in args:
        assert 'source' not in args
        scene=load_source(path)
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version=0
        scene=bpy.context.scene
        finishes()
        for l in range(3):
            rig.start(l,design.pivots)
            design.build(l)
            normalize(rig.layers[l],CELLS[unit]/getattr(design,'fit',1))
            rig.end()
        lighting(scene,center=(0,0,design.focus_z))
        scene["unit_id"]=unit
        scene["cells"]=CELLS[unit]
    equipment(scene,args)
    for l in range(3):
        layer=rig.layers[l]
        layer.hide_viewport=False
        bpy.context.view_layer.update()
        pts=[o.matrix_world @ v.co for o in layer.all_objects if o.type=='MESH' for v in o.data.vertices]
        bounds=[(round(min(k),5),round(max(k),5)) for k in zip(*pts)]
        print("ENVELOPE",l,bounds,flush=True)
        for key in ('Foundation','Upper'):
            center=rig.mounts[l,key].matrix_world.translation
            assert (center-Vector((0,0,1))).length<.00001, (key,l,center)
        assert abs(bounds[2][0])<.0001 and all(max(abs(a),abs(b))<=1.001 for a,b in bounds[:2])
        layer.hide_viewport=layer.hide_render=l!=0
    if 'export' in args or 'pack' in args:
        import packing
        packing.run(name,PRESENTATION/name,'export' in args)
        return
    cam=scene.camera
    scene.render.resolution_x,scene.render.resolution_y=(2560,1920) if full else (1024,768)
    def shot(key, pos, scale=None, height=None):
        frame=Vector((0,0,design.focus_z if height is None else height))
        cam.location=Vector(pos)+frame
        aim(cam,frame)
        cam.data.type="ORTHO" if scale else "PERSP"
        cam.data.ortho_scale=scale or 3.65
        cam.data.lens=71 * design.magnification
        scene.render.filepath=str(work/(key+'.png'))
        if 'source' in args and key=='hero':
            path.parent.mkdir(exist_ok=True)
            scene.render.filepath="//"+name+"-preview.png"
            bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
            scene.render.filepath=str(work/(key+'.png'))
        if 'render' in args and ('only' not in args or key in args[args.index('only')+1:]):
            bpy.ops.render.render(write_still=True)
            print("VIEW",unit,key,flush=True)
    shot("hero",(3.93,-5.48,3.80))
    if 'views' in args:
        shot("front",(0,-7,0),3.06,design.profile_z)
        shot("side",(7,0,0),3.06,design.profile_z)
        shot("plan",(0,0,7),3.13)
        shot("rear",(-4.18,5.43,3.45))
        recolor("SeatB1")
        design.pose()
        shot("turn",(-3.21,-6.44,2.47))


if __name__=="__main__":
    main(sys.argv[sys.argv.index("--")+1:])
