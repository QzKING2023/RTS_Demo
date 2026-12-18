"""Use the v02 workpiece. Retain the complete main batteries, hangar and identity panels."""
import bpy, sys, math
from mathutils import Vector,Matrix
from math import pi,sin,cos,radians
import foundry as f
from colossus import at,cyl,TRUCKS,S,DECK,HINGE
from foundry import (rig,part,box,side,plate,cover,disc,rod,dot,mark,face,label_side,label_top,
    CHALK,GREY,WHITE,GUN,RUB,IRON,ALLOY,SILVER,DARK,LED,TEAM,GOLD,ION,TAIL)
import view
import layout,importlib
importlib.reload(view)
importlib.reload(layout)
from layout import MOVE,END,EXTEND,HEIGHT,SHOES,AA_Z,AA_X,FLAK_Z,AA_SCALE
sc=bpy.context.scene
assert sc['version']=='v02' and (WORK.parent/'v02.blend').is_file()
view.pose(sc,'rest')
near=next(g for g in sc.collection.children if g.get('detail')==0)
rig.level=0
rig.layers={0:near}
rig.mounts={(0,o['role']):o for o in near.all_objects if 'role' in o}
rig.collections={k:o.users_collection[0] for k,o in rig.mounts.items()}
f.paints[:]=sorted([m for m in bpy.data.materials if 'paint' in m and not m.library],key=lambda m:m['paint'])
assert len(f.paints)==14
def root(key):return rig.mounts[0,key]
def actors(role,*labels):
    return [o for o in root(role).children if o.type=='MESH' and (not labels or o.name.split('.')[0] in labels)]
def add_role(key,parent,loc):
    c=bpy.data.collections.new('0 / '+key)
    near.children.link(c)
    o=bpy.data.objects.new(key+' pivot 0',None)
    c.objects.link(o)
    o['role']=key
    o['detail']=0
    o.empty_display_size=.075
    o.parent=root(parent)
    o.location=Vector(loc)-rig.origin(parent)
    o['rest']=tuple(o.location)
    rig.mounts[0,key]=o
    rig.collections[0,key]=c
    return o
def remap(o,fn):
    world=o.matrix_world.copy()
    inv=world.inverted()
    for v in o.data.vertices:
        v.co=inv@Vector(fn(*(world@v.co)))
    o.data.update()
def remove(items):
    for ob in items: bpy.data.objects.remove(ob,do_unlink=True)


def shift(key,delta):
    o=root(key)
    o.location.y+=delta
    o['rest']=tuple(o.location)
def stretch(v):
    return min(1.,max(-1.,v))
def sockets(key):
    return {o['socket']:o for o in root(key).children if 'socket' in o}
def clear(key):
    col=rig.collections.pop((0,key))
    role=rig.mounts.pop((0,key))
    remove(list(role.children))
    remove([role])
    assert len(col.objects)==0
    bpy.data.collections.remove(col)

for k in 'FR':
    clear('Flak'+k)
    clear('AA'+k)

# Lengthen the chassis where the rectangular panels meet. Protect type and circular bearings.
scrap={'Accumulator','Hydraulic piston','Coupling block','Main ram','Main joint','Step',
       'Step stanchion','Mid shoulder'}
rigid={'Armoured turntable','Ring clasp','Suspension arm','Unit panel','Serial 1','Serial 2',
       'Vented slot','Blue line','Bogie cap','Chevron'}
for o in actors('Hull'):
    name=o.name.split('.')[0]
    cy=o.matrix_world.translation.y
    if name in scrap or (name.startswith('Heat sink') and abs(cy)<.54):
        remove([o])
    elif name=='Frame girder':
        remap(o,lambda x,y,z:(x,y+END*stretch(y/1.68),z))
    else:
        j=1 if cy>0 else -1
        if name in rigid:o.location.y+=j*MOVE
        elif name in ('Axle skirt','Skirt bolt','Drain'):
            o.location.y+=j*MOVE+math.copysign(.278,cy-j*2.86)
        else:remap(o,lambda x,y,z:(x,y+j*MOVE+EXTEND*stretch((y-j*2.86)/1.04),z))
for k,s,x,y in TRUCKS:
    for role in ('Ring','Drive'):shift(role+k,math.copysign(MOVE,y))
    remove(actors('Drive'+k)+actors('Tread'+k))
    sockets('Drive'+k)['Trail'+k].location.y+=EXTEND
for k,s,x,y in layout.TRUCKS:
    layout.belt(k,s,x,y,0)

# Keep the pressure doors and their rail pockets, floor and all the vehicle sockets registered.
for o in actors('Plant'):
    name=o.name.split('.')[0]
    if name in ('Ram sill','Prow'):
        remap(o,lambda x,y,z:(x,y+END*stretch(y/1.74),z))
    elif name in ('Roller','Inner rib','Service strip'):
        o.location.y+=END*stretch(o.location.y/1.38)
    else:remap(o,lambda x,y,z:(x,y+END*stretch(y/1.08),z))
for key in ('Ramp','Hatch','LeafL','LeafR','Crane'):shift(key,END)
for o in sockets('Plant').values():o.location.y+=END
part('Plant')
for s in S:
    # Heat exchangers and buffer tanks occupy the space aft of the prow.
    x=s*1.346
    side('Transfer duct',DARK,x,.556,[(-3.568,3.037),(-3.423,3.245),(-2.081,3.245),
            (-1.254,3.493),(-1.163,2.758),(-3.512,2.751)],.021)
    for i in range(5):
        label_top('Duct rib',ALLOY,x,-3.294+i*.232,3.25,.386,.09,.013)
    for i in range(2):
        u=s*(.35+i*.266)
        cyl('Distributor',IRON,(u,-2.574,3.072),.119,2.657,'Y',10)
        cyl('Fuel sleeve',GOLD if i else ALLOY,(u,-2.458,3.073),.14,1.53,'Y',10)
        for j in S:
            cyl('Fuel collar',GUN,(u,-2.458+j*.65,3.073),.157,.118,'Y',10)
    box('Rear gallery',DARK,s*1.366,2.738,2.927,.615,1.789,.348,.108,.019)
    for j in range(5):
        label_top('Gallery slot',IRON,s*1.366,2.296+j*.227,3.106,.493,.121,.024)
    box('Service lid',DARK,s*.455,2.941,2.952,.839,1.804,.237,.099,.018)
    label_top('Access plate',GREY,s*.45,3.007,3.076,.666,1.327,.087)
    label_top('Access stripe',TEAM,s*.188,3.01,3.082,.067,1.098,.012)
    for i in range(2):
        label_top('Lift hook',GUN,s*.588,2.596+i*.82,3.082,.131,.162,.02)
    for j in (-1,1):
        rod('Underfloor ram',IRON,(s*1.982,j*.51,2.423),(s*1.982,j*2.478,2.423),.166,10)
        rod('Underfloor band',GOLD,(s*1.982,j*.874,2.423),(s*1.982,j*2.048,2.423),.172,10)

# The central observation deck remains recognisable. It now sits just over the side guns.
old={'Flak platform','Flak seating','AA apron','Sensor base','Whip','Tip','Sensor blade',
     'Range mast','Upper receiver','Optical slit','Mast beacon','Mast light','Commander lamp',
     'Crown guard','Conning tower','Conning cap','Conning ID','Window strut','Glass',
     'Optical shield','Command spine'}
lower={'Factory keep','Coolant bank','Exchanger vane','Balustrade','Coolant loop','Lock nut',
       'Gantry thrust strut','Main hydraulic','Bridge shutter','Bridge vent','Lifting brace',
       'Bow sensor housing','Range pulse'}
for o in actors('Spire'):
    name=o.name.split('.')[0]
    if name in old:remove([o])
    elif name in lower:remap(o,lambda x,y,z:(x,y*1.12,2.73+(z-2.73)*.56))
    else:remap(o,lambda x,y,z:(x,y*.97,z-.95))
sockets('Spire')['Crown'].location.z=HEIGHT-rig.origin('Spire').z
part('Spire')
plate('Command spine',[DARK,GUN,IRON,GREY],0,[(4.132,1.447,-1.904,1.909,.209),
      (4.419,1.358,-1.653,1.863,.234),(4.825,1.247,-1.26,1.424,.203)],.029)
plate('Conning tower',[GUN,DARK,GUN,IRON],0,[(4.706,1.436,-.904,1.063,.203),
      (4.956,1.543,-1.127,1.098,.229),(5.173,1.652,-1.127,.75,.216)],.021)
face('Optical shield',RUB,0,-1.136,5.034,1.231,.219,.048)
face('Glass',ION,0,-1.14,5.026,1.107,.089,.021)
for x in (-.331,0,.331):face('Window strut',GUN,x,-1.146,5.029,.041,.166)
plate('Conning cap',[GREY,WHITE,WHITE],0,[(5.141,1.873,-1.269,.871,.217),
    (5.257,1.827,-1.249,.824,.203)],.017)
for s in S:
    label_top('Conning ID',TEAM,s*.677,-.292,5.261,.165,1.674,.029)
    label_top('Conning ID',TEAM,s*.512,-.292,5.261,.071,1.674,.019)
    label_side('Side optic',ION,s*.778,-.34,5.036,.816,.08,.018)
    label_side('Commander lamp',TAIL,s*.781,.303,5.032,.14,.098,.021)
    face('Command pip',LED,s*.473,-1.575,4.435,.108,.042)
    cyl('Sensor base',GUN,(s*.644,.49,5.286),.094,.116,'Z',10)
    cyl('Whip',ALLOY,(s*.644,.49,5.471),.027,.291,'Z',8)
    cyl('Tip',TAIL,(s*.644,.49,5.641),.037,.059,'Z',8)
    label_top('Docking band',GOLD,s*.376,1.31,4.845,.099,.319,.023)
box('Optical keel',DARK,0,.186,5.328,.72,.85,.16,.108,.022)
cover('Upper receiver',GREY,0,.066,5.479,.671,.609,.218,.091,.013)
face('Optical slit',LED,0,-.241,5.504,.478,.071,.016)
cyl('Mast beacon',IRON,(0,.066,5.605),.117,.064,'Z',10)
cyl('Mast light',TAIL,(0,.066,HEIGHT-.049),.084,.098,'Z',10)
for i in range(3):
    label_top('Brow inset',GUN,0,-.994+i*.167,5.266,.61,.083,.019)
for i in range(4):
    label_top('Rear louvre',ALLOY,0,1.059+i*.098,4.831,.501,.067,.014)

for code,s in zip('LR',S):
    x=s*AA_X
    layout.saddle(s,0)
    add_role('AA'+code,'Hull',(x,0,AA_Z))
    add_role('Flak'+code,'AA'+code,(x,0,FLAK_Z))
    for m,b in enumerate(S,1):
        add_role('Auto'+code+str(m),'Flak'+code,(x+b*.517*AA_SCALE,0,FLAK_Z))
    layout.defence(code,s,0)

sc['version']='v03'
sc['source_review']='v02'
sc['shoe_count']=SHOES
sc['visual_height']=HEIGHT
sc['rule_height']=8.
assert len(rig.mounts)==40
view.pose(sc,'battery')
view.camera(sc,(17.2,-20.4,14.6),(0,0,2.55),19.62,(1728,1248))
trial=BUILD/'Studio'/'fit-v03.blend'
bpy.ops.wm.save_as_mainfile(filepath=str(trial),copy=True,compress=True,relative_remap=True)
result=dict(meshes=sum(o.type=='MESH' for o in near.all_objects),parts=len(rig.mounts),snapshot=str(trial))
