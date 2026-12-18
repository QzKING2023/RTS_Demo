"""M1a scale plate. The saved page uses six linked collections with relative paths."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from workshop import *

args=sys.argv[sys.argv.index("--")+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
work=LOG/'Site'
work.mkdir(exist_ok=True,parents=True)
lighting(scene,5.14,(0,0,1.1))
equipment(scene,args)
full='full' in args
scene.cycles.samples=48 if full else 8
scene.cycles.use_auto_tile=True
scene.cycles.tile_size=1024
cam=scene.camera
cam.data.type='ORTHO'
assembly=bpy.data.collections.new('01 • Opening site / 02B proportions')
scene.collection.children.link(assembly)
models={}
names={**NAMES,106:'Engineer',111:'Linebacker'}
half={k:(CELLS[k]*2/3 if k in CELLS else .6) for k in names}
for unit,name in names.items():
    src=ART/name/(name+'.blend')
    with bpy.data.libraries.load(str(src),link=True,relative=False) as (data, result):
        result.collections=[next(x for x in data.collections if x.startswith("01 "))]
    ob=bpy.data.objects.new(f"{unit}   {name}",None)
    assembly.objects.link(ob)
    ob.instance_type="COLLECTION"
    ob.instance_collection=result.collections[0]
    ob.empty_display_size=.16
    ob.scale=(half[unit],)*3
    models[unit]=ob


def place(unit,x,y,angle=0):
    ob=models[unit]
    ob.location=(x,y,0)
    ob.rotation_euler.z=radians(angle)


# One grid cell is 4/3 world units. Keep all 1x1 sites aligned with the larger foundations.
cell=4/3
for unit,i,j in [(175,-2,1),(108,3,1),(107,0,-3),(109,2,-3)]:
    place(unit,i*cell,j*cell)
place(106,-2*cell,-3.65,-23)
place(111,3.25*cell,-2.577,-24)
guides=bpy.data.collections.new("02 • Layout ink")
scene.collection.children.link(guides)
steel=swatch("CoastRim")
ink=pigment("Mark",steel,.24,.59)
score=pigment("Seam",swatch("AtlasHullBase").lerp(swatch("WreckageNeutral"),.49),.15,.61)
signal=pigment("Locator",swatch("SeatA1")*.65,.11,.49,.21)
paint=pigment("Guide",swatch("CoastRim")*.78,.2,.58)


def dash(x,y,w,d,mat,z=-.0008,angle=0):
    data=bpy.data.meshes.new("Score")
    data.from_pydata([(-w/2,-d/2,z),(w/2,-d/2,z),(w/2,d/2,z),(-w/2,d/2,z)],[],[(0,1,2,3)])
    data.materials.append(mat)
    ob=bpy.data.objects.new("Guide",data)
    ob.location=(x,y,0)
    ob.rotation_euler.z=radians(angle)
    guides.objects.link(ob)


def caption(string,x,y,h=.143):
    curve=bpy.data.curves.new("Identification",type="FONT")
    curve.body=string
    curve.align_x="CENTER"
    curve.align_y="CENTER"
    curve.size=h
    curve.space_character=1.11
    curve.materials.append(ink)
    ob=bpy.data.objects.new(string,curve)
    guides.objects.link(ob)
    ob.location=(x,y,-.0001)
    ob.visible_shadow=False
    return ob


def shoot(key,azimuth,elevation,scale,center,dimensions):
    res=3 if full else 1
    scene.render.resolution_x,scene.render.resolution_y=[n*res for n in dimensions]
    cam.data.ortho_scale=scale
    a,b=radians(azimuth),radians(elevation)
    cam.location=Vector(center)+Vector((sin(a)*cos(b),-cos(a)*cos(b),sin(b)))*32
    aim(cam,center)
    bpy.context.view_layer.update()
    if key=="site" and "source" in args:
        scene.render.filepath="//M1a.png"
        bpy.ops.wm.save_as_mainfile(filepath=str(ART/'AtlasM1a.blend'),compress=True,relative_remap=True)
        bpy.ops.file.make_paths_relative()
        bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath,compress=True)
    if 'render' in args and ('only' not in args or key in args[args.index("only")+1:]):
        scene.render.filepath=str(work/(key+".png"))
        bpy.ops.render.render(write_still=True)
        print("SITE",key,flush=True)


for k in [175,108,107,109]:
    x,y,_=models[k].location
    r=half[k]+.095
    w=.38 if k in (175,108) else .173
    for s in SIGNS:
        for t in SIGNS:
            dash(x+s*(r-w/2),y+t*r,w,.021,paint)
            dash(x+s*r,y+t*(r-w/2),.021,w,paint)
    if k in (175,108):
        for t in SIGNS:
            for i in range(1,CELLS[k]):
                q=(i-CELLS[k]/2)*cell
                dash(x+q,y+t*r,.02,.097,score)
                dash(x+t*r,y+q,.097,.02,score)
        for s in SIGNS:
            for i in range(6):
                dash(x+s*.819,y-r-.152-i*.332,.036,.203,signal if i==0 else score)
for i in range(-4,6):
    for j in range(-3,4):
        x,y=cell*(i-.5),cell*(j-.5)
        dash(x,y,.12,.013,score,-.0016)
        dash(x,y,.013,.12,score,-.0016)

shoot("site",19,38,16.196,(0,-.243,1.205),(1440,1000))
if "views" in args:
    for k in names:
        models[k].rotation_euler.z=0
    for k in (175,108,107,109):
        x,y,_=models[k].location
        caption(str(k)+"   /   "+str(CELLS[k])+" x "+str(CELLS[k]),x,y+half[k]+.331)
    for k in (106,111):
        x,y,_=models[k].location
        caption(str(k)+"   /   "+names[k].upper(),x,y-1.383)
    shoot("plan",0,90,15.552,(0,.106,0),(1408,1056))
    guides.hide_viewport=guides.hide_render=True
    for unit,x in [(175,-6.674),(108,-.741),(107,2.585),(109,4.509),(106,6.664),(111,8.816)]:
        place(unit,x,0,-24 if unit in (106,111) else 0)
    shoot("profile",0,7,21.016,(-.194,0,2.139),(1740,492))
    shoot("line",0,43,21.016,(-.194,0,1.136),(1740,652))
