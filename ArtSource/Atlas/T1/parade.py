"""Link the five approved/candidate sources at 1:1. No changes to linked assets."""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
sys.dont_write_bytecode=True
from foundry import *
args=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
full="full" in args
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
scene.world=bpy.data.worlds.new('Softbox')
scene.world.color=(.178,.229,.31)
scene.render.engine='CYCLES'
scene.cycles.samples=48 if full else 8
scene.cycles.use_denoising=True
scene.cycles.use_auto_tile=True
scene.cycles.tile_size=1024
scene.cycles.denoising_use_gpu=False
scene.cycles.max_bounces=5
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.view_settings.exposure=-.415
scene.render.image_settings.file_format='PNG'
scene.render.resolution_percentage=100
if 'cpu' in args:
    scene.render.threads_mode='FIXED'
    scene.render.threads=8
else:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX'
    prefs.refresh_devices()
    for dev in prefs.devices:
        dev.use=dev.type=='OPTIX'
        if dev.use:scene.cycles.device='GPU'
directory=WORK/"Parade"
directory.mkdir(exist_ok=True)
def add(label,data,loc,parent=None):
    ob=bpy.data.objects.new(label,data)
    (parent if parent else scene.collection).objects.link(ob)
    ob.location=loc
    return ob
order={113:"Surveyor",123:"Lobber",111:"Linebacker",124:"Skipper",106:"Engineer"}
units={}
for ident,title in order.items():
    f=HERE.parent/title/(title+".blend")
    with bpy.data.libraries.load(str(f),link=True,relative=False) as (src,dest):
        dest.collections=[next(c for c in src.collections if c.startswith("01 "))]
    o=add(f"{ident}  {title}",None,(0,0,0))
    o.instance_type="COLLECTION"
    o.instance_collection=dest.collections[0]
    o.empty_display_size=.145
    units[ident]=o

def focus(ob,target):
    ob.rotation_euler=(Vector(target)-ob.location).to_track_quat('-Z','Y').to_euler()
def light(label,pos,power,size,tint,target):
    l=bpy.data.lights.new(label,'AREA')
    l.energy,l.shape,l.size,l.color=power,'DISK',size,tint
    focus(add(label,l,pos),target)
for x in (-4.35,4.35):
    light("Front bank",(x-2,-5.6,7.9),1220,6.2,(1,.94,.86),(x*.72,-.5,.46))
    light("Rim",(x,5.9,5.1),1120,5.5,(.58,.79,1),(x*.82,0,.5))
    light("Ribbon",(x*1.62,-2.4,3),480,4,(.71,.86,1),(x*.86,0,.6))
scene.camera=add("Stand",bpy.data.cameras.new("Matched lens"),(0,-14,9.6))
scene.camera.data.type="ORTHO"
floor=pigment("Slate",swatch("AtlasHullBase").lerp(swatch("WreckageNeutral"),.13),.14,.705)
faint=pigment("Score",swatch("AtlasHullBase").lerp(swatch("WreckageNeutral"),.465),.19,.57)
ink=pigment("Stencil",swatch("CoastRim"),.19,.42)
signal=pigment("Signal",swatch("SeatA1")*.8,.09,.5,.18)
def rect(name,x,y,w,h,z,mat,parent=None):
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([(-w*.5,-h*.5,z), (w*.5,-h*.5,z),(w*.5,h*.5,z),(-w*.5,h*.5,z)],[],[(0,1,2,3)])
    mesh.materials.append(mat)
    add(name,mesh,(x,y,0),parent)
rect("Stage",0,0,180,180,-.003,floor)
graphics=bpy.data.collections.new("Index")
scene.collection.children.link(graphics)
for i in range(5):
    x=(i-2)*3.126
    item=list(order)[i]
    curve=bpy.data.curves.new("Number",type="FONT")
    curve.body=f"{item}   /   {order[item].upper()}"
    curve.align_x="CENTER"
    curve.align_y="CENTER"
    curve.size=.158
    curve.space_character=1.113
    curve.materials.append(ink)
    add(str(item),curve,(x,-1.993,-.001),graphics)
    for s in (-1,1):
        rect("Index",x+s*1.278,-1.976,.195,.018,-.001,faint,graphics)
        rect("Index",x+s*1.424,1.688,.148,.016,-.001,faint,graphics)
        rect("Index",x+s*1.489,1.611,.018,.138,-.001,faint,graphics)
    rect("Slot",x,-1.717,.397,.024,-.001,signal,graphics)
for area in bpy.context.screen.areas:
    if area.type=="VIEW_3D":
        space=area.spaces.active
        space.overlay.show_overlays=False
        space.shading.color_type="MATERIAL"
        space.shading.show_cavity=True
        space.region_3d.view_location=(0,0,.78)
        space.region_3d.view_distance=12
        space.region_3d.view_rotation=Vector((0,14,-10)).to_track_quat("-Z","Y")
def record(label,dims,scale,angle,target):
    scene.render.resolution_x,scene.render.resolution_y=[d*(3 if full else 1) for d in dims]
    scene.camera.data.ortho_scale=scale
    scene.camera.location=Vector(target)+Vector((0,-cos(radians(angle)),sin(radians(angle))))*18
    focus(scene.camera,target)
    scene.render.filepath=str(directory/(label+".png"))
    bpy.context.view_layer.update()
    if label=="squad" and "source" in args:
        bpy.ops.wm.save_as_mainfile(filepath=str(HERE.parent/"AtlasT1.blend"),compress=True,relative_remap=True)
        bpy.ops.file.make_paths_relative()
        bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath,compress=True)
    if "render" in args and ("profile-only" not in args or label=="profile"):
        bpy.ops.render.render(write_still=True)
        print("PARADE",label,flush=True)
graphics.hide_viewport=graphics.hide_render=True
for key,x,y,angle in [(113,-3.093,-1.176,-29),(111,0,-1.642,-29),(106,3.104,-1.175,-29),
                      (123,-1.518,1.793,-29),(124,1.663,1.792,-29)]:
    units[key].location=(x,y,0)
    units[key].rotation_euler.z=radians(angle)
record("squad",(1360,840),9.95,43,(0,.064,.651))
if "views" in args:
    graphics.hide_viewport=graphics.hide_render=False
    for i,o in enumerate(units.values()):
        o.location=((i-2)*3.126,0,0)
        o.rotation_euler.z=radians(-31)
    for o in graphics.objects:
        if o.type=="FONT":o.scale.y=1.39
    record("row",(1540,480),16.08,39,(0,-.311,.49))
    for o in units.values():o.rotation_euler.z=0
    for o in graphics.objects:
        if o.location.y<0:o.location.y-=.35
        if o.type=="FONT":o.scale.y=1
    record("plan",(1540,504),16.08,90,(0,-.34,.43))
    for o in units.values():o.rotation_euler.z=radians(-90)
    bright=pigment("Profile letters",swatch("CoastRim"),.05,.65,2.55)
    for o in graphics.objects:
        if o.type=="FONT":
            o.data.materials[0]=bright
            o.scale.y=1.08
            o.location.y=-3.763
            o.rotation_euler.x=radians(77)
            o.location.z=.112
            o.visible_shadow=False
        elif o.location.y<0:
            o.location.y-=.733
            o.scale.y=2.6
        else:
            o.hide_render=True
    record("profile",(1540,413),16.08,13,(0,0,.741))

