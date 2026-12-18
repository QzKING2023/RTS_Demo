"""Studio comparison of two sets of linked Atlas sources. No source scenes are modified."""
from pathlib import Path
import sys
sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from foundry import *

args = sys.argv[sys.argv.index("--")+1:]
before = Path(args[0]).resolve()
after = HERE.parent
assert before.is_dir() and before != after
full = 'full' in args
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.world = bpy.data.worlds.new("Daylight")
scene.world.color = (.185, .242, .315)
scene.render.engine = 'CYCLES'
scene.render.threads_mode = 'FIXED'
scene.render.threads = 6 if full else 4
scene.cycles.samples = 48 if full else 6
scene.cycles.max_bounces = 5
scene.cycles.use_auto_tile = True
scene.cycles.tile_size = 1024
scene.cycles.use_denoising = True
scene.cycles.denoising_use_gpu = False
scene.view_settings.view_transform = 'AgX'
scene.view_settings.look = 'AgX - Medium High Contrast'
scene.view_settings.exposure = -.43
scene.render.image_settings.file_format = 'PNG'
scene.render.resolution_percentage = 100
scene.render.resolution_x = 3300 if full else 1100
scene.render.resolution_y = 2784 if full else 928
angle = radians(16)

def add(label, data, loc):
    o = bpy.data.objects.new(label, data)
    scene.collection.objects.link(o)
    o.location = loc
    return o

def point(o, target):
    o.rotation_euler = (Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()

def light(label, center, offset, power, size, tint):
    pos = Vector(center)+Vector(offset)
    d = bpy.data.lights.new(label, 'AREA')
    d.energy, d.shape, d.size, d.color = power, 'DISK', size, tint
    point(add(label,d,pos),center)

def rectangle(label, center, w, h, surface):
    shape = bpy.data.meshes.new(label)
    shape.from_pydata([(-w/2,-h/2,0),(w/2,-h/2,0),(w/2,h/2,0),(-w/2,h/2,0)], [], [(0,1,2,3)])
    shape.materials.append(surface)
    return add(label,shape,center)

surface = pigment("Stage", swatch("AtlasHullBase").lerp(swatch("WreckageNeutral"),.108), .09, .74)
rectangle("Ground", (0,0,-.003), 180,180,surface)
scene.camera = add('Matched viewpoint', bpy.data.cameras.new("Comparison"), (0,-26*cos(angle),26*sin(angle)))
scene.camera.data.type = 'ORTHO'
scene.camera.data.ortho_scale = 7.72
point(scene.camera,(0,0,0))

for row,(number,name,height) in enumerate([(123,"Lobber",.272), (124,"Skipper",-2.434)]):
    y = height / sin(angle)
    # Both versions of one vehicle share the same horizontal sightline and floor.
    for j,path in enumerate([before,after]):
        file = path/name/(name+".blend")
        with bpy.data.libraries.load(str(file), link=True) as (src, dest):
            dest.collections = [next(c for c in src.collections if c.startswith("01 "))]
        x = (-1.929 if not j else 1.929)+.125
        ob = add(str(number)+" "+("After" if j else "Before"),None,(x,y,0))
        ob.instance_type = 'COLLECTION'
        ob.instance_collection = dest.collections[0]
        ob.rotation_euler.z = radians(-72)
        assert not ob.instance_collection.library.is_missing
        center = (x,y,.74)
        light("Key",center,(-2.05,-3.4,5.1),485,4.1,(1,.948,.89))
        light("Rim",center,(.8,3.65,3.7),554,3.9,(.63,.815,1))
    light("Sky", (0,y,.7), (0,-.78,6.2),512,5.6,(.76,.88,1))

# In-camera annotations remain flat and cast no shadows on the models.
def pigment_unlit(label, rgb):
    mat = bpy.data.materials.new(label)
    if not mat.node_tree: mat.use_nodes=True
    node = mat.node_tree.nodes.new('ShaderNodeEmission')
    node.inputs['Color'].default_value = (*rgb,1)
    mat.node_tree.links.new(node.outputs[0], mat.node_tree.nodes["Material Output"].inputs[0])
    return mat

letter = pigment_unlit("White", (2.5,3.12,3.59))
tint = pigment_unlit("Aqua", (.18,2.65,3.1))
line = pigment_unlit("Cool gray", (.28,.42,.52))
bar = pigment_unlit("Strip", (.012,.025,.044))

def flat(ob):
    ob.parent = scene.camera
    ob.visible_shadow = ob.visible_diffuse = ob.visible_glossy = False
    return ob

def strip(x,y,w,h,mat):
    flat(rectangle('Index',(x,y,-3.05),w,h,mat))

font_file = Path("C:/Windows/Fonts/msyhbd.ttc")
font = bpy.data.fonts.load(str(font_file)) if font_file.is_file() else None

def words(title,x,y,size,mat,cn=False):
    curve = bpy.data.curves.new(title,type='FONT')
    curve.body = title
    curve.align_x=curve.align_y='CENTER'
    curve.size = size
    curve.space_character = 1.09
    if cn and font: curve.font = font
    curve.materials.append(mat)
    flat(add(title,curve,(x,y,-3)))

strip(0,2.977,7.85,.564,bar)
strip(0,.014,.005,5.065,line)
for x,mat,cn,en in [(-1.929,letter,"调整前","BEFORE"),(1.929,tint,"调整后","AFTER")]:
    words(cn if font else en,x,2.977,.288 if font else .187,mat,True)
    for dx in (-1.12,1.12):
        strip(x+dx,2.981,.84,.008,mat if mat==tint else line)
    for y,name in [(-.277,"123   /   LOBBER"),(-3.005,"124   /   SKIPPER")]:
        words(name,x,y,.126,letter)
        for s in (-1,1):
            strip(x+.884*s,y,.158,.008,mat)
assert len(scene.objects)>4
scene.render.filepath = str(WORK / ("proportions.png" if full else "compare-draft.png"))
bpy.ops.render.render(write_still=True)
print("DONE",scene.render.filepath)
