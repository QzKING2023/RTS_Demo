"""v01 → v02. Update only named actors on the open source. Do not rebuild the hull."""
import bpy, sys, math
from mathutils import Vector,Matrix
from math import pi,sin,cos,radians
import foundry as f
from colossus import at,cyl,TRUCKS,S,DECK,HINGE
from foundry import (rig,part,box,side,plate,cover,disc,rod,dot,mark,face,label_side,label_top,
    CHALK,GREY,WHITE,GUN,RUB,IRON,ALLOY,SILVER,DARK,LED,TEAM,GOLD,ION,TAIL)
import view
from links122 import *
sc=bpy.context.scene
assert sc['version']=='v01' and (WORK.parent/'v01.blend').is_file()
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

# Narrow the obstruction at the exact height of each gun. Keep all four main pivots in place.
for o in actors('Spire','Main hydraulic','Gantry thrust strut'):
    remap(o,lambda x,y,z:(x*.855,y*.882,z))
for o in actors('Spire','Factory keep'):
    remap(o,lambda x,y,z:(x*.934,y*.938,z))
for o in actors('Spire','Coolant loop','Lock nut'):
    remap(o,lambda x,y,z:(x*.98,y*.959,z))
for o in actors('Spire','Observation deck'):
    remap(o,lambda x,y,z:(x,y,z+.106*max(0,(4.914-z)/.406)))
for o in actors('Plant','Stator'):o.location.x-=math.copysign(.086,o.location.x)
for o in actors('Plant','Fender'):
    remap(o,lambda x,y,z:(x,y,z-max(0,z-2.978)*.617))
# Preserve AA hinge relationships and the whole director. Shift both bearings together.
for k,j in zip('FR',S):
    axis=root('AA'+k)
    axis.location.y+=j*.354
    axis['rest']=tuple(axis.location)
for o in actors('Spire','Flak platform','Flak seating'):
    o.location.y+=math.copysign(.354,o.location.y)
part('Spire')
for j in S:
    y=j*1.924
    plate('AA apron',DARK,0,[(5.037,1.205,y-.541,y+.541,.243),
        (5.214,1.329,y-.638,y+.638,.255)],.014)
    # Visible armour scales over the end of the central works.
    for i in range(3):
        cover('Bridge shutter',DARK,0,j*(1.409-.028*i),3.532+i*.202,.633,.088,.169,.037,.009)
        face('Bridge vent',IRON,0,j*(1.456-.028*i),3.532+i*.202,.5,.079,.011,j<0)

# Replace the planar sole with a tapered ramp so it can reach the ground without clipping through it.
remove(actors('Ramp'))
part('Ramp')
with at((0,HINGE,DECK)):
    def b(z):return .186-.119*z
    side('Drop ramp',DARK,0,2.647,[(0,.002),(b(.002),.002),(b(1.472),1.472),(0,1.472)])
    for s in S:
        face('Tread channel',IRON,s*.78,-.0015,.735,.872,1.387,.052)
        for j in range(8):
            face('Cleat',ALLOY,s*.78,-.004,.108+j*.178,.748,.049,.011)
        face('Ramp guide',GOLD,s*1.235,-.003,.735,.065,1.353)
        for j in range(5):
            u=.162+j*.269
            # A genuine, tapered pressure door seen in the water configuration.
            mark('Seal plate',GREY,[(s*.64+x,b(z)+.0018,z) for x,w in
                f.octagon(1.14,.252,.046) for z in [u+w]],(0,1,.12))
            for a,t in ((.11,.176),(.323,.093)):
                mark('Sealed ID',TEAM,[(s*(.645+a)+x,b(z)+.004,z) for x,w in
                    f.octagon(t,.234,0) for z in [u+w]],(0,1,.12))
        cyl('Ramp hinge',GUN,(s*1.385,0,0),.105,.114,'X',10)
        dot('Hinge boss',GOLD,(s*1.445,0,0),.077,'X',8,s)
    for j in range(3):
        z=.432+j*.261
        mark('Egress arrow',ALLOY,[(x,-.005,z+h) for x,h in
            [(-.239,-.116),(0,.038),(.239,-.116),(.239,-.024),(0,.147),(-.239,-.024)]],(0,-1,0))
# The upper leaf overlaps the pressure stop only when closed.
part('Plant')
for s in S:
    box('Ramp jamb',GUN,s*1.395,4.829,.288,.152,.237,.245,.057,.01)
    box('Warning bezel',GUN,s*1.608,4.977,2.504,.396,.072,.192,.028,.011)
    face('Egress lamp',LED,s*1.608,5.018,2.503,.272,.072,.021,False)

# Sliding roof cutaway above the assembly bridge. Outer shelves house the leaves while open.
remove(actors('Plant','Roof','Maintenance walk','Hood stripe','Ejector hood'))
remove([o for o in actors('Plant','Foundry mark') if o.location.y>0])
box('Front roof',GUN,0,.634,2.753,3.614,3.241,.193,.062)
box('Rear roof',GUN,0,4.706,2.742,3.614,.414,.169,.053)
for s in S:
    box('Outboard trunk',GUN,s*1.331,3.375,2.748,.948,2.253,.17)
    for o in actors('Plant','Power spine','Heat sink • rim','Heat sink • cavity','Heat sink • blade','Tail ID'):
        if o.location.y>1.62 and o.location.x*s>0:o.location.z+=.136
    code='L' if s<0 else 'R'
    part('Plant')
    box('Roof slide rail',IRON,s*.907,3.376,3.062,.102,2.242,.193,.031,.009)
    for j in range(7):
        label_top('Aperture guard',GOLD,s*.908,2.493+j*.299,3.163,.071,.159)
    add_role('Leaf'+code,'Plant',(s*.433,3.375,2.895))
    part('Leaf'+code)
    box('Hangar door',DARK,s*.434,3.375,2.89,.859,2.219,.083,.037)
    for j in range(3):
        u=2.647+j*.73
        label_top('Hatch leaf',GREY,s*.435,u,2.935,.746,.636,.069)
        label_top('Track stamp',IRON,s*.702,u,2.939,.093,.451)
        for h in S:
            dot('Rail pin',IRON,(s*.191,u+h*.217,2.94),.042,'Z',6)
    label_top('Tail stripe',TEAM,s*.092,3.38,2.94,.07,1.884)
    part('Plant')
# The paired carriage travels under the rails. Joint and work-light stay outside the stowed stack.
for j in S:
    x=j*.619
    face('Track datum',GOLD,x,5.04,2.824,.1,.07,0,False)
for k,s in zip('LR',S):
    part('Tool'+k)
    cyl('Elbow ring',GOLD,(s*.975,2.05,2.537),.081,.311,'Y',10)
    part('Wrist'+k)
    box('Torch',GUN,s*.282,2.05,2.513,.092,.139,.124,.024)
    box('Torch pilot',LED,s*.282,2.05,2.456,.062,.094,.029,.011)

# Uniform shoe pitch for runtime travel. The rubber carcass stays on the suspension.
for k,s,x,y in TRUCKS:
    remove(actors('Tread'+k))
    part('Drive'+k)
    with at((x,y,.72)):
        ring=[]
        for j in range(SHOES):
            u,z,a=point(j)
            ring.append((u,z,sin(a),-cos(a)))
        vs=[(t,u+dy*r,z+dz*r) for t in (-.89,.89) for r in (.014,-.112) for u,z,dy,dz in ring]
        fs=[]
        for i in range(SHOES):
            j=(i+1)%SHOES
            for a,b in [(0,1),(1,3),(3,2),(2,0)]:
                fs.append((i+a*SHOES,j+a*SHOES,j+b*SHOES,i+b*SHOES))
        f.geo('Continuous liner',RUB,vs,fs)
    part('Tread'+k)
    with at((x,y,.72)):
        for j in range(SHOES):
            u,z,a=point(j)
            with at((0,u,z),math.degrees(a),'X'):
                w=PITCH*.804
                link=box('Shoe',IRON,0,0,0,1.93,w,.148,.041)
                link['shoe']=j
                bar=side('Grouser',DARK,0,1.771,[(-.064,-.054),(-.064,-.089),(0,-.097),
                     (.064,-.089),(.064,-.054)])
                bar['shoe']=j
                pin=mark('Pin',ALLOY,[(s*.969,.048*cos(b*pi/3),.048*sin(b*pi/3)) for b in range(6)],(s,0,0))
                pin['shoe']=j
    part('Drive'+k)
    # Mounting bolts, guide shoes and small return rollers.
    with at((x,y,0)):
        for dy in [-1.024,-.393,.393,1.024]:
            cyl('Return',IRON,(s*.895,dy,.942),.119,.079,'X',10)
            dot('Roller pin',ALLOY,(s*.941,dy,.942),.064,'X',8,s)
    # Preserve the graphic hierarchy. Add wear guards along the shoulder, a recess at the breach.
    part('Hull')
    with at((x,y,0)):
        for j in S:
            for i in S:
                dot('Guard fastener',DARK,(s*.604+i*.321,j*1.61+.329,2.749),.042,n=6)
            for i in range(3):
                face('Cooler cut',IRON,s*.663,j*2.235,2.122,.091,.052,.007,j<0)
        for j in S:
            for a in (-.095,.095):
                label_side('Bogie cap',ALLOY,s*1.258,j*.93+a,2.142,.061,.256,.012)
    part('Ring'+k)
    with at((x,y,0)):
        for j in S:
            dot('Brace retainer',DARK,(j*.921,-.167,4.212),.055,n=8)
            face('Magazine lock',ALLOY,j*.663,1.248,3.598,.074,.272,.019,False)
            label_top('Lock cover',GREY,j*.353,.932,4.186,.303,.12,.024)
        for j in range(3):
            label_top('Breech indicator',GOLD,(j-1)*.113,.288,4.351,.061,.023)
part('Plant')
# Climb rails and fastening points on the front couch.
for s in S:
    x=s*.536
    for a in S:
        dot('Registration socket',GUN,(s*1.588,-3.731+a*.063,3.058),.032,n=6)
    for i in range(3):
        y=-5.096+i*.093
        z=2.058+i*.095
        mark('Recess',DARK,[(s*.89+a,y+b-.008,z+b+.009) for a,b in
             [(-.085,0),(.085,0),(.085,.043),(-.085,.043)]],(0,-1,1))
part('Spire')
# Cross-ribs support the rear working berth and create a legible division between bridge and hangar.
for s in S:
    x=s*.301
    rod('Lifting brace',IRON,(x,1.275,3.231),(x,1.687,4.656),.069,8)
    for j in S:
        box('Crown guard',IRON,s*.856,j*.178,6.255,.126,.124,.369,.041)
        box('Commander lamp',TAIL,s*.832,j*.271,6.305,.082,.09,.084,.013)
    box('Bow sensor housing',IRON,s*.385,-1.343,3.351,.164,.141,.211,.04)
    face('Range pulse',LED,s*.385,-1.419,3.39,.103,.057,.012)
sc['version']='v02'
sc['source_review']='v01'
sc['clearance_pitch']=(-3.,17.,0.,65.)
sc['shoe_count']=SHOES
view.pose(sc,'battery')
view.camera(sc,(13.8,-18.6,14.7),(0,0,2.96),16.64)
trial=BUILD/'Studio'/'fit-v02.blend'
bpy.ops.wm.save_as_mainfile(filepath=str(trial),copy=True,compress=True,relative_remap=True)
result=dict(meshes=sum(o.type=='MESH' for o in near.all_objects),parts=len(rig.mounts),snapshot=str(trial))
