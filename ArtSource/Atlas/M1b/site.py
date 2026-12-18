"""Scale plates and linked 02B site. Coordinates are building cells."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from studio import *
import layouts

args=sys.argv[sys.argv.index('--')+1:]
key=args[0]
scenes={
    'district': ([(f'175-{t}'+form,6*(t-2),y) for t in (1,2,3)
                    for form,y in [('',-3),('-fort',3),('-scan',9)]]+
                 [(f'108-{t}'+module,4*(t-2),-8) for t,module in [(1,''),(2,'-air'),(3,'-sea')]]+
                 [(f'107-{t}',2*(t-2),-11) for t in (1,2,3)],
              9,48,34.432,(0,0,2.421),(1632,1424)),
    'site': ([(170,-3.5,1.5),(171,0,2),(174,3.5,1.5),
         ('107-3',-3,-2),('172-3',-4,-2),('172-3',-2,-2),('172-3',-3,-1),('172-3',-3,-3),
         ('173-3',0,-1),('173-2',2,-1),(173,4,-1),(109,0,-3),(106,2.24,-2.81,-32)],
         14,42,15.84,(0,0,.731),(1616,1112)),
    'mine': ([(107,-1.375,0),('107-2',0,0),('107-3',1.375,0)],
             16,38,6.093,(0,0,.398),(1488,661)),
    'quad': ([('107-3',0,0)]+[('172-3',a,b) for a,b in [(1,0),(-1,0),(0,1),(0,-1)]],
             26,51,5.261,(0,0,.41),(1168,909)),
    'factory': ([(108,-3.72,0),('108-2-air',0,0),('108-3-sea',3.72,0)],
                14,37,16.72,(0,0,1.284),(1776,841)),
    'modules': ([(108,-4.232,0,-51),('108-1-air',0,0,-51),('108-1-sea',4.232,0,-51)],
                3,27,17.357,(0,0,1.263),(1680,767)),
    'core': ([(175,-5.936,0),('175-2-fort',0,0),('175-3-scan',5.936,0)],
             14,33,26.362,(0,0,2.421),(1760,842)),
    'bridges': ([(175,-5.897,0),('175-2',0,0),('175-3',5.897,0)],
             12,34,26.426,(0,0,1.899),(1760,817)),
    'keeps': ([('175-1-fort',-5.897,0),('175-2-fort',0,0),('175-3-fort',5.897,0)],
             12,34,26.426,(0,0,2.031),(1760,817)),
    'arrays': ([('175-1-scan',-5.897,0),('175-2-scan',0,0),('175-3-scan',5.897,0)],
             12,31,26.426,(0,0,2.813),(1760,817)),
    'offshore': ([('109-1-water',-3,-1),('172-2-water',-1,-1),('173-3-water',1,-1),
                  ('170-2-water',-2.5,1.5),('174-3-water',2.5,1.5),('171-3-water',0,4)],
                13,29,13.23,(0,1.624,1.753),(1548,1061)),
    'airborne': ([('175-3-scan-fly',-2.594,0),('108-3-air-fly',2.815,0)],
              17,-16,15.737,(0,0,4.916),(1472,951)),
    'cruise': ([('175-3-scan-fly',-2.594,0),('108-3-air-fly',2.815,0)],
              15,27,15.737,(0,0,5.364),(1472,951)),
    'storage': ([(172,-1.333,-.851),('172-2',0,-.851),('172-3',1.333,-.851),
                 (173,-1.333,.851),('173-2',0,.851),('173-3',1.333,.851)],
                14,38,6.143,(0,0,.389),(1312,962)),
    'pair': ([(109,-1.266,0),(170,.626,0)], 18,34,6.19,(0,0,.793),(1180,762)),
    'power': ([(109,-3,0),(170,-1.124,0),(171,1.784,0)], 13,34,11.42,(0,0,1.041),(1584,794)),
}
scenes.update({field['name']:layouts.stage(field) for field in layouts.FIELDS})
names={**NAMES,106:'Engineer',111:'Linebacker',**{k:v[0] for k,v in MODELS.items()}}
cells={**CELLS,**{k:v[1] for k,v in MODELS.items()}}
grid=4/3
placements,az,el,width,center,dimensions=scenes[key]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
work=OUT/'Site'
work.mkdir(parents=True,exist_ok=True)
lighting(scene,width*.333,center)
survey=next((f for f in layouts.FIELDS if f['name']==key),None)
if survey:layouts.survey(bpy,survey,grid,pigment,swatch)
equipment(scene,args)
full='full' in args
scene.cycles.samples=32 if full else 8
scene.cycles.use_auto_tile=True
scene.cycles.tile_size=1024
cam=scene.camera
cam.data.type='ORTHO'
assembly=bpy.data.collections.new('01 • Expansion / 02B proportions')
scene.collection.children.link(assembly)
library={}
def link(name):
    if name not in library:
        src=ART/name/(name+'.blend')
        with bpy.data.libraries.load(str(src),link=True,relative=False) as (data,result):
            result.collections=[next(x for x in data.collections if x.startswith('01 '))]
        library[name]=result.collections[0]
    return library[name]


def variant(tag):
    u,*flags=str(tag).split('-')
    u=int(u)
    tier=int(flags[0]) if flags else MODELS.get(u,('',0,1))[2]
    base=f'{u}-{tier}' if u in (172,173) and tier>1 else u
    extra=[]
    hide=set()
    if u==107:
        assert 'water' not in flags
        if tier>1:extra.append('MineLift')
        if tier>2:extra.append('MineCrown')
    if u==108:
        if tier>1:extra.append('DockLift')
        if tier>2:extra.append('DockSpine')
        if 'air' in flags or 'sea' in flags:
            hide.add('Gantry')
            extra.append('AirDeck' if 'air' in flags else 'Slipway')
    if u==175:
        if tier>1:extra.append('BridgeWings')
        if tier>2:extra.append('BridgeFins')
        if 'fort' in flags or 'scan' in flags:
            hide.update(('Mast','WestDoor','EastDoor'))
            extra.append('SealedBay')
            extra.extend(('Bastion','Keep') if 'fort' in flags else
                         ('Aerial','Parked' if 'fly' in flags else 'Scanner'))
    if 'fly' in flags:
        assert u in (175,108)
        hide.add('Foundation')
        hide.add('Mast')
        if u==108:hide.update(('Rail','Trolley','Hoist'))
        extra.append('CoreHull' if u==175 else 'DockHull')
    if 'water' in flags:extra.append('Float')
    return u,base,extra,hide


for tag,i,j,*yaw in placements:
    unit,base,extra,hide=variant(tag)
    source=link(names[base])
    if hide:
        subset=bpy.data.collections.new(str(tag)+' / exposed')
        for ob in source.all_objects:
            if ob.type=='MESH' and ob.parent.get('role') in hide:continue
            subset.objects.link(ob)
        source=subset
    group=bpy.data.objects.new(f'{tag}   {names[base]}',None)
    assembly.objects.link(group)
    group.empty_display_size=.16
    group.scale=(cells[base]*grid/2 if base in cells else .6,)*3
    group.location=(i*grid,j*grid,3.033 if 'fly' in str(tag) else 0)
    if survey and 'Float' in extra:group.location.z-=.087*group.scale.z
    group.rotation_euler.z=radians(yaw[0]) if yaw else 0
    group['unit_id']=unit
    group['variant']=str(tag)
    for role in [None]+extra:
        ob=bpy.data.objects.new(str(tag)+' / '+(role or names[base]),None)
        assembly.objects.link(ob)
        ob.parent=group
        ob.instance_type='COLLECTION'
        ob.empty_display_size=.097
        if role:
            col=link('AtlasRefit').children['0 / '+role]
            root=next(p for p in col.objects if 'role' in p)
            ob.location=-Vector(root['rack'])
            ob.instance_collection=col
        else:ob.instance_collection=source
        if 'Float' in extra and role!='Float':ob.location.z+=.2965
if key=='airborne':
    bpy.data.objects['Slate'].hide_render=True
    scene.world.color=(.137,.216,.293)
    fill=bpy.data.lights.new('Belly fill','AREA')
    fill.energy,fill.size,fill.color=2887,11,(.677,.821,1)
    lamp=bpy.data.objects.new('Belly fill',fill)
    scene.collection.objects.link(lamp)
    lamp.location=(0,-4,-6)
    aim(lamp,center)


def shoot(label,azimuth,elevation,scale,focus,resolution):
    factor=2 if full else 1
    scene.render.resolution_x,scene.render.resolution_y=[d*factor for d in resolution]
    cam.data.ortho_scale=scale
    a,b=radians(azimuth),radians(elevation)
    cam.location=Vector(focus)+Vector((sin(a)*cos(b),-cos(a)*cos(b),sin(b)))*40
    aim(cam,focus)
    bpy.context.view_layer.update()
    if label in ('site','district') and 'source' in args:
        filename='AtlasM1b' if label=='site' else 'AtlasM1bUpgrades'
        scene.render.filepath='//'+filename+'.png'
        bpy.ops.wm.save_as_mainfile(filepath=str(ART/(filename+'.blend')),compress=True,relative_remap=True)
        bpy.ops.file.make_paths_relative()
        bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath,compress=True)
    if 'render' in args:
        scene.render.filepath=str(work/(label+'.png'))
        bpy.ops.render.render(write_still=True)
        print('SHEET',label,flush=True)


shoot(key,az,el,width,center,dimensions)
if 'views' in args:
    shoot(key+'-plan',0,90,width,(0,0,0),dimensions)
    if key!='site':shoot(key+'-profile',0,4,width,(0,0,center[2]*1.1),dimensions)
