"""Produce three authored detail levels from a recorded 122 snapshot. Never mutate the design copy."""
import sys, os, bpy, json, hashlib
from pathlib import Path
from math import pi, cos, sin
from mathutils import Vector, Matrix
sys.dont_write_bytecode=True
BASE=Path(__file__).resolve().parent
sys.path[:0]=[str(BASE),str(BASE.parent/'T1')]
from foundry import (rig,part,paints,box,side,cover,disc,label_top,label_side,face,mark,dot,marker,
                      RUB,GUN,DARK,GREY,WHITE,TEAM,GOLD,ALLOY,LED,ION,TAIL,IRON,CHALK,SILVER,rod)
from links122 import point,SHOES,PITCH
from colossus import at,TRUCKS,S,cyl,HINGE
import view
import math

ROOT=BASE.parents[2]
ART=BASE.parent/'Colossus'
MODEL=ART/'Colossus.blend'
OUT=ROOT/'Builds/AtlasBatch4/Production'
OUT.mkdir(parents=True,exist_ok=True)
NEAR_SOURCE=BASE/'Design/122/v02.blend'
def hashfile(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def attach(scene):
    rig.mounts.clear()
    rig.collections.clear()
    rig.layers.clear()
    paints[:]=sorted([m for m in bpy.data.materials if 'paint' in m and not m.library],key=lambda m:m['paint'])
    assert len(paints)==14,len(paints)
    for g in scene.collection.children:
        if 'detail' not in g:continue
        level=g['detail']
        rig.layers[level]=g
        for m in g.all_objects:
            if 'role' in m:
                key=level,m['role']
                rig.mounts[key]=m
                rig.collections[key]=m.users_collection[0]

def binding():
    # Ordered parent-first for AtlasModelBuilder. Keep every artist-authored local pivot.
    out=[]
    def descend(obj):
        out.append((obj['role'],obj.parent['role'] if obj.parent else None,tuple(obj.matrix_world.translation)))
        for o in sorted(obj.children,key=lambda x:x.name):
            if 'role' in o:descend(o)
    descend(rig.mounts[0,'Hull'])
    assert len(out)==36
    return out

def copy_component(o):
    stripped=o.copy()
    stripped.modifiers.clear()
    stripped.data=o.data.copy()
    stripped.parent=rig.mounts[rig.level,rig.key]
    stripped.location=o.location
    if 'rolled' in stripped:del stripped['rolled']
    rig.collections[rig.level,rig.key].objects.link(stripped)
    return stripped

def near():
    # No remodelling. Break up long structural spans with seam plates and supporting rails.
    rig.level=0
    for ob in rig.mounts[0,'Plant'].children:
        if ob.name.split('.')[0]=='Warning bezel':
            # Keep the short edge non-degenerate through FBX triangulation.
            ob.modifiers['Rolled edge'].width=.005
    part('Hull')
    for k,s,x,y in TRUCKS:
        with at((x,y,0)):
            for j in S:
                # Coupling cap and service eyes on the return guards.
                for q in S:
                    cyl('Plug',DARK,(q*.935,j*2.263,1.498),.065,.04,'Y',8)
                for u in (-.868,0,.868):
                    box('Keel support',DARK,u,j*.932,1.165,.119,.639,.256,.037,.012)
                for i in S:
                    v=j*(1.61+i*.267)
                    for t in S:
                        dot('Shoulder screw',IRON,(s*.612+t*.282,v,2.752),.039,n=6)
                        dot('Shoulder pin',ALLOY,(s*.612+t*.282,v,2.756),.015,n=6)
        part('Ring'+k)
        with at((x,y,0)):
            for j in S:
                for i in range(6):
                    a=pi*(i+.5)/3
                    p=(j*1.194,-.359+.204*cos(a),3.78+.204*sin(a))
                    dot('Head bolt',GUN,p,.022,'X',6,j)
                for u in (-.244,.555):
                    dot('Shroud stop',DARK,(j*.936,u,4.214),.032,n=6)
                # Recessed magazine-release keys.
                box('Feed catch',DARK,j*.49,1.212,3.803,.174,.091,.117,.023,.007)
                face('Catch tab',GOLD,j*.49,1.261,3.819,.091,.042,0,False)
            for i in range(12):
                with at((0,0,0),i*30):
                    box('Race stud',GUN,0,-.97,3.021,.113,.077,.122,.019)
        part('Hull')
    part('Plant')
    for s in S:
        # Additional guides on the inside of the chamber, outside the working volume.
        for i in range(5):
            y=.08+i*.869
            box('Wall vent',GUN,s*1.344,y,1.354,.05,.583,.585,.021)
            for j in range(4):
                box('Wall gill',DARK,s*1.327,y,1.133+j*.133,.04,.477,.059)
        for u in (-.57,-.032,.514):
            rod('Oil line',IRON,(s*1.915,u,1.23),(s*2.849,u,1.55),.057,8)
        for j in range(6):
            label_top('Cell guide',ALLOY,s*.327,1.29+j*.526,.279,.093,.196,.027)
    part('Spire')
    for s in S:
        for k in S:
            dot('Conning bolt',IRON,(s*.754,k*.318,6.69),.037,n=6)
            for i in range(3):
                label_side('Signal rake',GUN,s*.871,k*(.032+i*.116),6.331,.044,.116)
        for y in [-.461,.461]:
            dot('Heat sink end',DARK,(s*1.651,y,4.133),.032,'X',6,s)

def middle():
    # Flat details are saved where they matter. Narrow slots and repeating hardware are merged.
    skip={'Skirt bolt','Tow recess','Pin','Lock nut','Strut rivet','Shoulder screw','Shoulder pin',
          'Bogie cap','Guard fastener','Drain','Cooler cut','Lens stop','Plug','Keel support','Oil line',
          'Ring clasp','Skirt stud','Drain plug','Guard hinge','Face pin','Heat sink • blade','Crown guard',
          'Inner rib','Hinge boss','Ramp hinge','Track datum','Rail pin','Track stamp','Roller','Shroud stop',
          'Cleat','Sealed ID','Wall vent','Wall gill','Feed catch','Catch tab','Head bolt','Brace retainer',
          'Aperture guard','Main hydraulic','Magazine lock','Range pulse','Bulkhead frame','AA hub',
          'Magazine inset','Louvre','Main joint','Ejector','Ejector lamp','Lock cover','Race stud',
          'Heat sink end','Exchanger vane','Breech indicator','Conning bolt','Lifting brace','Window strut',
          'Bridge vent','Bridge shutter','Signal rake','Cell guide','Bearing key','Locating pin',
          'Warning bezel','Lock lug','Fender bolt','Registration socket','Brake slot','Divider',
          'AA trunnion','Servo','Elbow ring','Knuckle','Recess','Inlet blade','Gantry thrust strut',
          'Heat sink • cavity','Breech','Caution','Under rib','Sill lamp','Step','Step stanchion',
          'Grip','Optical slit','Aperture guard','Coolant loop','Hinge','Torch','Torch pilot','Heat sink • rim'}
    for (level,key),mount in list(rig.mounts.items()):
        if level!=0:continue
        part(key)
        if key.startswith(('Tread','Drive','Bore','Pitch')):continue
        for o in mount.children:
            if o.type!='MESH' or o.hide_render: continue
            name=o.name.split('.')[0]
            if name in skip:continue
            if name=='Heat sink • rim':continue
            if name in {'Twin wrap','Serial 1','Serial 2','Paired ID','Vent slot','Chevron','Unit panel'}:
                copy_component(o)
                continue
            if name in {'Turntable','Armoured turntable','Traverse','Race lip','Pitch bearing','Pivot pin',
                'Track guard','Load bed','Flak platform','Flak seating','Coolant bank','Overhead lintel',
                'Mid shoulder','Hydraulic piston','Accumulator'}:continue
            copy_component(o)
    for k,s,x,y in TRUCKS:
        part('Hull')
        with at((x,y,0)):
            box('Intermediate sponson',GUN,0,0,1.924,2.28,4.50,1.212,.224)
            cyl('Ring base',DARK,(0,0,2.71),1.19,.46,'Z',12)
            for i in S:
                box('Cooling mat',DARK,-s*.51,i*1.61,2.771,.794,.532,.067)
                for j in S:label_top('Cooling slit',ALLOY,-s*.51,i*1.61+j*.111,2.809,.702,.071)
        part('Drive'+k)
        with at((x,y,0)):
            side('Bogies',IRON,0,1.71,[(-1.68,.172),(1.68,.172),(2.183,.526),(2.183,1.34),(-2.183,1.34),(-2.183,.526)])
            for j in range(7):
                u=(j-3)*.59
                z=.54 if j not in (0,6) else .70
                cyl('Wheel',RUB,(s*.872,u,z),.277,.105,'X',8)
                dot('Hub',GREY,(s*.929,u,z),.153,'X',8,s)
        part('Tread'+k)
        with at((x,y,.72)):
            for j in range(SHOES):
                u,z,a=point(j)
                with at((0,u,z),math.degrees(a),'X'):
                    o=box('Tread bar',DARK,0,0,-.009,1.932,PITCH*.764,.164)
                    o['shoe']=j
        part('Ring'+k)
        with at((x,y,0)):
            cyl('Race',GUN,(0,0,3.031),.973,.251,'Z',12)
            for t in S:
                cyl('Trunnion',GUN,(t*1.142,-.359,3.78),.269,.126,'X',8)
                dot('Key',TEAM,(t*1.21,-.359,3.78),.145,'X',8,t)
        part('Pitch'+k)
        cover('Mantlet',GUN,x,y-.759,3.78,1.447,1.143,.654,.113)
        part('Bore'+k)
        for i in [-1,0,1]:
            u=x+i*.419
            disc('Gun',[GREY,GUN,IRON,GUN,RUB],(u,y,3.78),[(.979,.147),(2.179,.121),(2.25,.164),(2.59,.164)],'Y',8)
            cyl('Band',TEAM,(u,y-1.485,3.78),.161,.08,'Y',8)
    part('Spire')
    for s in S:
        cyl('Platform',DARK,(0,s*1.924,5.27),.678,.32,'Z',10)
        box('Coolant bank',GUN,s*1.30,0,3.911,.438,1.106,1.964,.143)
        for i in range(4):
            label_side('Vent',SILVER,s*1.524,0,3.32+i*.263,.85,.094)
        box('Heat exchanger',DARK,s*1.06,0,5.765,.597,1.25,.097)
    part('Plant')
    for s in S:
        label_top('Exhaust',IRON,s*1.2,3.083,3.181,.56,1.56)
        label_top('Cartridge',GUN,s*.91,-2.77,3.061,.91,1.26)
    # The middle silhouette still touches the ground. A narrow pad keeps the sole while moving.
    for k,s,x,y in TRUCKS:
        part('Drive'+k)
        box('Belt liner',RUB,x,y,.119,1.744,3.228,.238)

def tactical():
    # Independent silhouette meshes keep the open corridor and every mechanical pivot.
    part('Hull')
    for s in S:
        box('Main beam',GUN,s*1.84,0,1.53,.889,8.526,1.651)
        box('Coupling',DARK,s*2.766,0,1.93,1.91,1.837,1.19,.22)
        label_side('Ram',GOLD,s*3.728,0,1.867,.894,.237)
    for k,s,x,y in TRUCKS:
        part('Hull')
        with at((x,y,0)):
            box('Bed',DARK,0,0,1.939,2.46,4.512,1.338,.248)
            cyl('Ring',IRON,(0,0,2.713),1.169,.429,'Z',8)
            for j in S:
                box('Fender',WHITE,0,j*1.633,2.118,2.281,1.063,1.215,.139)
                for a,b in ((-.139,.193),(.126,.115)):
                    label_top('Stripe',TEAM,s*.519,j*1.633+a,2.731,.94,b)
                    label_side('Stripe',TEAM,s*1.145,j*1.633+a,2.314,b,.76)
                face('Lights',LED if j<0 else TAIL,0,j*2.263,1.873,1.65,.15,0,j<0)
                label_top('Cooler',GUN,-s*.514,j*1.633,2.734,.734,.515)
        part('Drive'+k)
        box('Rocker',IRON,x,y,.936,2.071,3.763,1.064)
        part('Tread'+k)
        side('Tank track',RUB,x,1.924,[(y-1.651,0),(y+1.651,0),(y+2.214,.47),
            (y+2.214,1.348),(y-2.214,1.348),(y-2.214,.47)])
        part('Ring'+k)
        with at((x,y,0)):
            box('Turret',GUN,0,.137,3.516,2.159,1.99,1.015,.289)
            for t in S:
                box('Mantle',WHITE,t*.887,-.076,3.797,.469,1.531,.798,.141)
                label_top('Stripe',TEAM,t*.887,.188,4.201,.435,.421)
                label_side('Stripe',TEAM,t*1.127,.188,3.92,.421,.486)
            box('Optic',DARK,0,.098,4.12,.924,.439,.362)
            face('Glow',ION,0,-.126,4.147,.808,.131)
        part('Pitch'+k)
        box('Mantlet',IRON,x,y-.835,3.78,1.44,1.184,.602)
        part('Bore'+k)
        for i in (-1,0,1):
            u=x+i*.419
            box('Barrel',GREY,u,y-1.795,3.78,.246,1.584,.246)
            box('Muzzle',GUN,u,y-2.412,3.78,.313,.362,.313)
    part('Plant')
    box('Yard floor',IRON,0,2.023,.196,3.466,5.555,.168)
    box('Arsenal',DARK,0,-2.704,1.713,3.494,4.996,2.541,.271)
    side('Bow',GREY,0,2.411,[(-5.261,1.427),(-5.261,2.212),(-4.395,3.142),(-3.711,3.142),(-3.711,1.427)])
    face('Eyes',LED,0,-5.268,1.835,1.654,.173)
    box('Fore deck',GUN,0,.548,2.708,3.436,3.426,.302)
    box('Rear deck',DARK,0,4.716,2.819,3.629,.413,.343)
    for s in S:
        box('Wall',GREY,s*1.58,2.016,1.511,.461,5.725,2.586)
        box('Shoulder',GREY,s*1.19,3.34,3.038,.728,2.484,.135)
        box('Rail',IRON,s*1.335,3.248,2.673,.783,2.511,.366)
        face('Tail lamp',TAIL,s*1.587,4.892,1.321,.152,1.211,0,False)
        label_top('Blue shoulder',TEAM,s*1.19,4.029,3.113,.659,.342)
        box('Head guard',WHITE,s*1.389,-4.423,2.31,.608,1.73,1.467,.131)
        label_top('Front strip',TEAM,s*1.389,-4.661,3.049,.565,.45)
    part('Ramp')
    side('Drop ramp',DARK,0,2.647,[(HINGE,.28),(HINGE+.184,.28),(HINGE+.01,1.752),(HINGE,1.752)])
    part('Hatch')
    box('Seal',GREY,0,HINGE+.071,2.205,2.644,.137,.878)
    part('Crane')
    box('Crossbar',GOLD,0,2.05,2.601,2.512,.511,.083)
    for code,s in zip('LR',S):
        part('Leaf'+code)
        box('Slider',GREY,s*.434,3.375,2.89,.859,2.219,.083)
        label_top('Rail',TEAM,s*.12,3.375,2.937,.15,1.957)
        part('Tool'+code)
        box('Arm',IRON,s*.752,2.05,2.54,.608,.239,.152)
        part('Wrist'+code)
        box('Tool',GOLD,s*.404,2.05,2.537,.304,.211,.116)
    part('Spire')
    box('Core',DARK,0,0,3.819,2.812,2.52,2.091,.779)
    box('Gallery',GREY,0,0,5.108,2.655,4.666,.553,.383)
    box('Bridge',GUN,0,0,5.897,1.402,.726,1.425)
    box('Optic',DARK,0,0,6.288,1.795,.768,.729,.102)
    box('Roof cap',WHITE,0,0,6.626,1.853,.885,.142,.119)
    box('Sensor',GREY,0,0,7.223,.421,.385,1.337)
    box('Finder',GUN,0,.05,7.696,.78,.5,.372)
    box('Mast light',TAIL,0,.067,7.936,.196,.193,.128)
    for s in S:
        box('Bank',WHITE,s*1.083,0,5.321,.638,3.723,.427,.169)
        face('Bridge',ION,0,s*.389,6.293,1.357,.144,0,s<0)
        for j in S: label_top('Stripe',TEAM,s*1.079,j*1.365,5.539,.594,.49)
    for k,s in zip('FR',S):
        y=s*1.924
        cyl('AA pad',GUN,(0,y,5.344),.62,.265,'Z',8)
        part('AA'+k)
        box('Director',GREY,0,y,5.782,.875,.767,.687,.103)
        for i in S:
            box('Cheek',WHITE,i*.388,y,5.859,.308,.822,.509)
            label_top('Key',TEAM,i*.388,y,6.119,.245,.297)
        part('Flak'+k)
        box('Flak',GUN,0,y-.689,5.83,.179,1.031,.179)

def normalize(scene):
    # Scale the geometry itself. All object scales stay at 1 and the FBX mesh pivot is normalized.
    for ob in scene.objects:
        ob.location*=.25
        if ob.type=='MESH':
            ob.data.transform(Matrix.Scale(.25,4))
            for m in ob.modifiers:
                if m.type=='BEVEL':m.width*=.25
        if ob.type=='LIGHT':
            ob.data.energy*=.0625
            ob.data.size*=.25
        if ob.type=='CAMERA': ob.data.ortho_scale*=.25
        if ob.type=='EMPTY':
            ob.empty_display_size*=.25
            if 'role' in ob:ob['rest']=tuple(ob.location)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=='VIEW_3D':
                sp=area.spaces.active
                sp.region_3d.view_location=(0,0,.742)
                sp.region_3d.view_distance=4.8
    bpy.context.view_layer.update()

def finish(scene):
    assert Path(bpy.data.filepath)==NEAR_SOURCE and scene['version']=='v02'
    assert not MODEL.exists(),MODEL
    bpy.context.preferences.filepaths.save_version=0
    attach(scene)
    assert set(rig.layers)=={0}
    view.pose(scene,'rest')
    order=binding()
    near()
    rig.end()
    for level,author in [(1,middle),(2,tactical)]:
        rig.start(level,order)
        for name,_,_ in order:
            part(name)
            for o in rig.mounts[0,name].children:
                if 'socket' in o:marker(o['socket'],o.matrix_world.translation)
        author()
        rig.end()
    scene['unit_id']=122
    scene['tier']=4
    scene['review_radius']=4.
    scene['design_hash']=hashfile(NEAR_SOURCE)
    scene['finish']='v02-p01'
    scene['work_units']='1 chassis radius = 4 world units'
    scene.render.filepath='//Colossus-preview.png'
    normalize(scene)
    for level,g in rig.layers.items():
        g.hide_viewport=False
        bpy.context.view_layer.update()
        dg=bpy.context.evaluated_depsgraph_get()
        objects=[o.evaluated_get(dg) for o in g.all_objects if o.type=='MESH' and not o.hide_render]
        bounds=[(round(min(a),6),round(max(a),6)) for a in zip(*(o.matrix_world@v.co for o in objects for v in o.data.vertices))]
        print('BUDGET',level,len(objects),sum(len(o.data.loop_triangles) for o in objects),bounds,flush=True)
        assert abs(bounds[2][0])<.0011 and abs(bounds[2][1]-2)<.0011
        assert all(any(child.type=='MESH' and not child.hide_render for child in rig.mounts[level,key].children) for key,_,_ in order)
        g.hide_viewport=g.hide_render=level!=0
    scene['part_order']=' '.join(k for k,_,_ in order)
    ART.mkdir(parents=True,exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(MODEL),compress=True,relative_remap=True)
    print('SAVED',MODEL,hashfile(MODEL),flush=True)

if __name__=='__main__':finish(bpy.context.scene)
