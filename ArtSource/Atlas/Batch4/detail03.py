"""Keep the v03 armoured visor backed, and allow clearance at full depression."""
import bpy, sys, math
from mathutils import Vector,Matrix
from math import pi,sin,cos,radians
import foundry as f
from colossus import at,cyl,TRUCKS,S,DECK,HINGE
from foundry import (rig,part,box,side,plate,cover,disc,rod,dot,mark,face,label_side,label_top,
    CHALK,GREY,WHITE,GUN,RUB,IRON,ALLOY,SILVER,DARK,LED,TEAM,GOLD,ION,TAIL)
import view
import importlib
importlib.reload(view)
sc=bpy.context.scene
assert sc['version']=='v03' and (BUILD/'Studio/fit-v03.blend').is_file() and not (WORK.parent/'v03.blend').exists()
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


remove(actors('Spire','Command pip','Side optic','Commander lamp','Docking band','Rear louvre'))
for o in actors('Spire','Observation deck','Overlook fascia','Twin wrap','Hangar eye','Armored window','Bulkhead frame'):
    remap(o,lambda x,y,z:(x,y*.966,z))
part('Spire')
for s in S:
    box('Transceiver',IRON,s*.8,-.264,5.027,.106,1.296,.212,.036,.009)
    label_side('Side optic',ION,s*.857,-.432,5.036,.81,.08,.018)
    label_side('Commander lamp',TAIL,s*.857,.162,5.032,.14,.098,.021)
    label_top('Docking band',GOLD,s*.376,1.205,4.831,.099,.215,.023)
    for q in S:
        dot('Roof screw',ALLOY,(s*.832,q*.752-.165,5.262),.042,n=8)
for i in range(3):
    label_top('Rear louvre',ALLOY,0,1.155+i*.092,4.831,.501,.05,.009)
# Warning marking and two recessed grooves on the slope below the front strip.
for i in (-1,0,1):
    x=i*.273
    mark('Prow rib',GUN,[(x+t,-1.653+.393*u-.009,4.419+.406*u+.009)
        for t,u in f.octagon(.146,.136,.02) for u in (u+.4,)],(0,-1,1))
    mark('Prow guide',GOLD,[(x+t,-1.653+.393*u-.012,4.419+.406*u+.012)
        for t,u in f.octagon(.09,.064,.011) for u in (u+.4,)],(0,-1,1))
view.pose(sc,'battery')
view.camera(sc,(17.2,-20.4,14.6),(0,0,2.55),19.62,(1728,1248))
result={'v':sc['version'],'parts':len(rig.mounts)}
