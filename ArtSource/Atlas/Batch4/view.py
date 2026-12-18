"""Blender lighting, pose and framing shared by all review versions."""
import bpy
from mathutils import Vector
from math import radians,asin,cos,sin
import foundry as f

def focus(o,target):
    o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()

def setup(sc):
    sc.render.engine='CYCLES'
    sc.cycles.use_denoising=True
    sc.cycles.samples=12
    sc.cycles.max_bounces=4
    sc.world=bpy.data.worlds.new('Hangar')
    sc.world.color=(.185,.23,.31)
    sc.view_settings.view_transform='AgX'
    sc.view_settings.look='AgX - Medium High Contrast'
    sc.view_settings.exposure=-.33
    sc.render.image_settings.file_format='PNG'
    sc.render.resolution_percentage=100
    stage=bpy.data.collections.new('04 • Presentation — omit from export')
    sc.collection.children.link(stage)
    def add(name,data,p):
        ob=bpy.data.objects.new(name,data)
        stage.objects.link(ob)
        ob.location=p
        return ob
    plane=bpy.data.meshes.new('Studio floor')
    plane.from_pydata([(-240,-240,-.008),(240,-240,-.008),(240,240,-.008),(-240,240,-.008)],[],[(0,1,2,3)])
    plane.materials.append(f.pigment('Floor',f.swatch('AtlasHullBase').lerp(f.swatch('WreckageNeutral'),.30),.08,.73))
    add('Studio floor',plane,(0,0,0))
    for name,pos,power,size,tint in [
        ('Key',(-12,-14,22),8650,13,(1,.93,.83)),
        ('Fill',(15,-8,12),4720,12,(.72,.85,1)),
        ('Gantry',(-5,14,15),10300,10,(.58,.8,1)),
        ('Rim',(-15,1,7),1960,7,(.83,.94,1))]:
        light=bpy.data.lights.new(name,'AREA')
        light.energy,light.shape,light.size,light.color=power,'DISK',size,tint
        focus(add(name,light,pos),(0,0,2.1))
    sc.camera=add('Presentation',bpy.data.cameras.new('Atlas 122'),(0,0,0))
    stage.hide_select=True
    sc.camera.data.type='ORTHO'
    for screen in bpy.data.screens:
        for a in screen.areas:
            if a.type=='VIEW_3D':
                sp=a.spaces.active
                sp.overlay.show_overlays=False
                sp.shading.color_type='MATERIAL'
                sp.shading.show_cavity=True
                sp.region_3d.view_location=(0,0,3)
                sp.region_3d.view_distance=19
                sp.region_3d.view_rotation=Vector((-4,5,-3)).to_track_quat('-Z','Y')

def gpu(sc):
    prefs=bpy.context.preferences.addons['cycles'].preferences
    try:
        prefs.compute_device_type='OPTIX'
        prefs.refresh_devices()
        for dev in prefs.devices:
            dev.use=dev.type=='OPTIX'
            if dev.use: sc.cycles.device='GPU'
    except TypeError:
        sc.cycles.device='CPU'

def pose(sc,name):
    mounts={o['role']:o for o in sc.objects if 'role' in o}
    for o in mounts.values():
        o.rotation_euler=(0,0,0)
        o.location=o['rest']
    if name!='rest':
        wet=name=='wet'
        main=[(0,0),(0,0),(180,0),(180,0)] if wet else [(-18,9),(9,5),(-116,12),(77,8)]
        for k,(z,p) in zip(['FL','FR','RL','RR'],main):
            mounts['Ring'+k].rotation_euler.z=radians(z)
            mounts['Pitch'+k].rotation_euler.x=-radians(p)
        twins='AAL' in mounts
        aa=[(0,0),(0,0)] if wet else [(-47,38),(111,36)]
        if not twins:aa=[(0,0),(180,0)] if wet else [(-36,33),(141,45)]
        for k,(z,p) in zip('LR' if twins else 'FR',aa):
            mounts['AA'+k].rotation_euler.z=radians(z)
            mounts['Flak'+k].rotation_euler.x=-radians(p)
        if not wet:
            mounts['Ramp'].rotation_euler.x=-radians(100.5 if 'LeafL' in mounts else 100.94)
            mounts['Hatch'].rotation_euler.x=-radians(90)
            if 'LeafL' in mounts:
                for k,s in zip('LR',[-1,1]):
                    mounts['Leaf'+k].location.x+=s*.866
                mounts['Crane'].location.y+=1.12
    bpy.context.view_layer.update()

def camera(sc,eye,target,width,res=(1440,1080)):
    cam=sc.camera
    cam.location=eye
    focus(cam,target)
    cam.data.ortho_scale=width
    sc.render.resolution_x,sc.render.resolution_y=res
    bpy.context.view_layer.update()

def still(sc,path,samples=12):
    assert not path.exists(),path
    sc.cycles.samples=samples
    sc.render.filepath=str(path)
    bpy.ops.render.render(write_still=True)
    assert path.is_file()
