"""Blender T1 workshop. Dimensions in chassis radii. Forward -Y, contact plane Z=0.
All shapes start in model space. Pivot parents are established when objects are made.
"""
from pathlib import Path
import re
from math import pi, sin, cos, radians, atan2, hypot, sqrt
import bpy
import bmesh
from mathutils import Vector, Matrix

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
WORK = ROOT / "Logs/AtlasT1"
PRESENTATION = ROOT / "Assets/RtsDemo/Presentation"
RUB, GUN, DARK, GREY, SILVER, WHITE, CHALK, TEAM, GOLD, LED, ION, TAIL, IRON, ALLOY = range(14)
paints = []
palette = dict(re.findall(r'PaletteToken\.(\w+) => Rgba\(0x(\w{6})\w\w\)', (ROOT/"Assets/RtsDemo/Core/Palette.cs").read_text()))
def swatch(k):
    return Vector([v/255 for v in bytes.fromhex(palette[k])])

def linear(tint):
    return tuple((v/12.92 if v<.04045 else ((v+.055)/1.055)**2.4) for v in tint)+(1,)

def pigment(name,tint,metal=.28,rough=.41,emit=0):
    m = bpy.data.materials.new(name)
    if not m.node_tree:
        m.use_nodes=True
    shader=m.node_tree.nodes.get("Principled BSDF")
    m.diffuse_color=linear(tint)
    for k,v in [("Base Color",m.diffuse_color),("Metallic",metal),("Roughness",rough),
                ("Emission Color",m.diffuse_color),("Emission Strength",emit)]:
        shader.inputs[k].default_value=v
    return m

def finishes():
    ink,base,steel,rim,ice=[swatch(k) for k in ("UnitInkOutline","AtlasHullBase","WreckageNeutral","CoastRim","TurretHighlight")]
    amber=swatch("AlertDanger").lerp(swatch("EnergyAccent"),.71)
    # Keep the same numeric order as LinebackerFinish.cs / Paints.asset.
    specs=[
        ("Gaskets",ink,.1,.59),("Manganese",base,.58,.35),("Basalt",base.lerp(steel,.47)),
        ("Slate",steel),("Brushed rim",rim,.7,.26),("Frost",rim.lerp(ice,.54),.21,.33),
        ("Porcelain",ice,.1,.38),("Seat",swatch("SeatA1")*.88,.23,.38,.12),
        ("Inspection",amber,.19,.4),("LED",swatch("CoastFoam"),.03,.2,3.2),
        ("Ion",swatch("SeatA1"),.06,.24,2.2),("Tail",amber,.04,.28,1.45),
        ("Cast iron",base.lerp(steel,.24),.64,.38),("Nickel",steel.lerp(rim,.6),.53,.31)]
    paints.clear()
    for i,spec in enumerate(specs):
        m=pigment(f"{i+1:02} / "+spec[0],*spec[1:])
        m["paint"]=i
        m.use_fake_user=True
        paints.append(m)

def recolor(token):
    for index in (TEAM, ION):
        m=paints[index]
        m.diffuse_color=linear(swatch(token)*(.88 if index==TEAM else 1))
        p=m.node_tree.nodes["Principled BSDF"]
        for name in ("Base Color","Emission Color"):
            p.inputs[name].default_value=m.diffuse_color

class Rig:
    def __init__(self):
        self.layers={}
        self.mounts={}
        self.collections={}
        self.level=0
        self.key=None
        self.space=Matrix.Identity(4)
    def start(self,level,pivots):
        self.level=level
        shell=bpy.data.collections.new(["01 • Workbench","02 • Distance","03 • Tactical"][level])
        self.layers[level]=shell
        bpy.context.scene.collection.children.link(shell)
        shell["detail"]=level
        for name,parent,location in pivots:
            c=bpy.data.collections.new("%d / %s"%(level,name))
            shell.children.link(c)
            self.collections[level,name]=c
            mount=bpy.data.objects.new(name+" pivot "+str(level),None)
            c.objects.link(mount)
            mount["role"]=name
            mount["detail"]=level
            mount.empty_display_size=.075
            self.mounts[level,name]=mount
            if parent:
                mount.parent=self.mounts[level,parent]
            mount.location=Vector(location)-(self.origin(parent) if parent else Vector())
        self.key=pivots[0][0]
    def origin(self,key):
        obj=self.mounts[self.level,key]
        v=obj.location.copy()
        while obj.parent:
            obj=obj.parent
            v+=obj.location
        return v
    def end(self):
        l=self.layers[self.level]
        l.hide_viewport=l.hide_render=self.level!=0
        bpy.context.view_layer.update()

rig=Rig()

def part(key):
    rig.key=key
    rig.space=Matrix.Identity(4)

def local(origin,angle=0,axis="X"):
    rig.space=Matrix.Translation(origin) @ Matrix.Rotation(radians(angle),4,axis)

def marker(label,p):
    ob=bpy.data.objects.new(label+" "+str(rig.level),None)
    rig.collections[rig.level,rig.key].objects.link(ob)
    ob.parent=rig.mounts[rig.level,rig.key]
    ob.location=rig.space @ Vector(p)-rig.origin(rig.key)
    ob["socket"]=label
    ob.empty_display_type='ARROWS'
    ob.empty_display_size=.09

def geo(label,paint,verts,faces,b=0,keep=False):
    pts=[rig.space @ Vector(p) for p in verts]
    origin=sum(pts,Vector())/len(pts)
    data=bpy.data.meshes.new(label)
    data.from_pydata([p-origin for p in pts],[],faces)
    if len(faces)>1:
        bm=bmesh.new()
        bm.from_mesh(data)
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
        bm.to_mesh(data)
        bm.free()
    slots=paint if isinstance(paint,list) else [paint]
    unique=list(dict.fromkeys(slots))
    for i in unique:
        data.materials.append(paints[i])
    if len(slots)>1:
        assert len(slots)==len(faces)
        for face,i in zip(data.polygons,slots):
            face.material_index=unique.index(i)
    o=bpy.data.objects.new(label,data)
    rig.collections[rig.level,rig.key].objects.link(o)
    o.parent=rig.mounts[rig.level,rig.key]
    o.location=origin-rig.origin(rig.key)
    if b and not rig.level:
        mod=o.modifiers.new("Rolled edge","BEVEL")
        mod.width=b
        mod.segments=1
        mod.limit_method='ANGLE'
        mod.angle_limit=radians(27)
        mod.harden_normals=True
        data.materials.append(paints[slots[0]])
        mod.material=len(unique)
        o["rolled"]=len(unique)
        o["keep"]=int(keep)
    return o

def loft(label,paint,rings,b=0,keep=False,caps=True):
    n=len(rings[0])
    assert all(len(r)==n for r in rings)
    fs=[]
    for r in range(len(rings)-1):
        for i in range(n):
            a,d=n*r+i,n*r+(i+1)%n
            fs.append((a,d,d+n,a+n))
    if caps:
        fs.extend([tuple(reversed(range(n))),tuple(range((len(rings)-1)*n,len(rings)*n))])
    if isinstance(paint,list):
        assert len(paint)==len(rings)-1+(2 if caps else 0),label
        paint=[k for k in paint[:len(rings)-1] for _ in range(n)]+(paint[-2:] if caps else [])
    return geo(label,paint,sum(rings,[]),fs,b,keep)

def octagon(w,h,c):
    x,y=w*.5,h*.5
    if not c:
        return [(-x,-y),(x,-y),(x,y),(-x,y)]
    assert 0<c<min(x,y),(w,h,c)
    return [(-x+c,-y),(x-c,-y),(x,-y+c),(x,y-c),(x-c,y),(-x+c,y),(-x,y-c),(-x,-y+c)]

def box(label,paint,x,y,z,w,d,h,c=0,b=0,keep=False):
    return loft(label,paint,[[(x+i,y+j,k) for i,j in octagon(w,d,c)] for k in (z-h/2,z+h/2)],b,keep)

def plate(label,paint,x,rings,b=0,keep=False):
    # height, width, fore, aft, corner, optional transverse offset
    return loft(label,paint,[[(x+i+(dx[0] if dx else 0),(f+a)/2+j,z)
        for i,j in octagon(w,a-f,c)] for z,w,f,a,c,*dx in rings],b,keep)

def side(label,paint,x,w,yz,b=0,keep=False):
    return loft(label,paint,[[(u,y,z) for y,z in yz] for u in (x-w*.5,x+w*.5)],b,keep)

def cross(label,paint,y,d,xz,b=0,keep=False):
    return loft(label,paint,[[(x,v,z) for x,z in xz] for v in (y-d*.5,y+d*.5)],b,keep)

def cover(label,paint,x,y,z,w,d,h,c,b=0,keep=False):
    return cross(label,paint,y,d,[(x+u,z+v) for u,v in octagon(w,h,c)],b,keep)

def axispoint(axis,u,v,t):
    # positive Y axial distance points towards the front of the vehicle
    return (t,u,v) if axis=="X" else ((u,-t,v) if axis=="Y" else (u,v,t))

def disc(label,paint,xyz,rings,axis="Z",n=12,phase=.5):
    return loft(label,paint,[[Vector(xyz)+Vector(axispoint(axis,r*cos((i+phase)*2*pi/n),r*sin((i+phase)*2*pi/n),a))
        for i in range(n)] for a,r in rings])

def mark(label,paint,vs,normal):
    a,b,c=map(Vector,vs[:3])
    if (b-a).cross(c-a).dot(Vector(normal))<0:
        vs=list(reversed(vs))
    return geo(label,paint,vs,[tuple(range(len(vs)))])

def label_top(label,paint,x,y,z,w,d,c=0):
    return mark(label,paint,[(x+i,y+j,z) for i,j in octagon(w,d,c)],(0,0,1))

def label_side(label,paint,x,y,z,d,h,c=0):
    return mark(label,paint,[(x,y+i,z+j) for i,j in octagon(d,h,c)],(x,0,0))

def face(label,paint,x,y,z,w,h,c=0,front=True):
    return mark(label,paint,[(x+i,y,z+j) for i,j in octagon(w,h,c)],(0,-1 if front else 1,0))

def dot(label,paint,xyz,r,axis="Z",n=8,sign=1):
    vs=[Vector(xyz)+Vector(axispoint(axis,r*cos((i+.5)*2*pi/n),r*sin((i+.5)*2*pi/n),0)) for i in range(n)]
    return mark(label,paint,vs,axispoint(axis,0,0,sign))

def bolts(x,y,z,w,d,r=.018):
    if rig.level: return
    for i in (-1,1):
        for j in (-1,1):
            dot("Allen seat",GUN,(x+i*w*.5,y+j*d*.5,z+.002),r,n=6)
            dot("Allen plug",ALLOY,(x+i*w*.5,y+j*d*.5,z+.003),r*.57,n=6)

def badge(x,fore,z0,aft,z1,w):
    # Atlas split slant and triangle on a sloping plane.
    if rig.level==2:return
    for paint,poly in [(CHALK,[(-.33,.2),(-.12,.2),(.17,.82),(-.04,.82)]),
                       (CHALK,[(.02,.2),(.43,.2),(.24,.69)]),
                       (GOLD,[(-.58,.2),(-.47,.2),(-.24,.70),(-.35,.70)])]:
        mark("Foundry mark",paint,[(x+u*w,fore+(aft-fore)*t-.002,z0+(z1-z0)*t+.003) for u,t in poly],(0,-1,1))

def wrap(x,y,z,w,d,h,edge=0):
    # The top stripes flow over the outboard shoulder facet.
    s=1 if x>0 else -1
    for offset,size,color in [(0,1,GUN),(-.205,.47,TEAM),(.28,.295,TEAM)]:
        gap=.004 if color==TEAM else .002
        a=x+s*(w*.5+gap)
        lines=[(x-s*(w*.5-edge-.009),z+gap),(a-s*edge,z+gap)]
        if edge: lines.append((a,z-edge))
        if h>edge: lines.append((a,z-h))
        for (u,v),(r,t) in zip(lines,lines[1:]):
            mark("Twin wrap",color,[(q,y+d*(offset+f*size),zz) for q,zz,f in
                 [(u,v,-.5),(u,v,.5),(r,t,.5),(r,t,-.5)]],(s,0,1))

def grille(x,y,z,w,d,n=5):
    if rig.level==2: return
    box("Duct frame",GUN,x,y,z+.013,w,d,.032,min(.036,w*.12),.005)
    label_top("Intake",RUB,x,y,z+.031,w-.037,d-.036,.018)
    if rig.level==0:
        step=(d-.05)/n
        for j in range(n):
            q=y-d*.5+.025+step*(j+.5)
            side("Intake blade",GREY,x,w-.062,[(q-step*.4,z+.031),(q+step*.37,z+.031),
                 (q+step*.37,z+.063),(q-step*.1,z+.061)])
    else:
        for j in range(3):
            label_top("Slats",GREY,x,y+(j-1)*d*.265,z+.033,w-.05,d*.088)


def serial(number,x,y,z,h=.098):
    # Condensed stencil, with narrow gaps between strokes.
    if rig.level:return
    s=1 if x>0 else -1
    glyphs={"0":"abcdef","1":"bc","2":"abged","3":"abgcd","4":"fgbc","6":"afgecd"}
    strokes={"a":(0,.42,.576,.16),"b":(.207,.21,.165,.245),"c":(.207,-.21,.165,.245),
             "d":(0,-.42,.576,.16),"e":(-.207,-.21,.165,.245),"f":(-.207,.21,.165,.245),
             "g":(0,0,.576,.15)}
    for j,k in enumerate(str(number)):
        off=y+s*(j-1)*.74*h
        if k=="0":
            for u,v,w,t in [(-.206,0,.165,.706),(.206,0,.165,.706),
                            (0,-.43,.576,.14),(0,.43,.576,.14)]:
                label_side("Unit ID",CHALK,x,off+s*u*h,z+v*h,w*h,t*h)
        elif k=="1":
            mark("Unit ID",CHALK,[(x,off+s*u*h,z+v*h) for u,v in
                 [(-.22,.17),(.024,.5),(.206,.5),(.206,-.5),(-.033,-.5),(-.033,.207),(-.22,.005)]],(s,0,0))
        else:
            for stroke in glyphs[k]:
                u,v,w,t=strokes[stroke]
                label_side("Unit ID",CHALK,x,off+s*u*h,z+v*h,w*h,t*h)

def lamp(x,y,z,w):
    if rig.level==2: return
    cover("Headlamp",RUB,x,y,z,w,.084,.114,.024,.006)
    if not rig.level:
        face("Bezel",ALLOY,x,y-.043,z,w-.035,.075,.009)
    face("Running light",LED,x,y-.046,z,w-.061,.045,.008)

def warning(x,y,z,n=3,sz=.056):
    s=1 if x>0 else -1
    for j in range(n):
        mark("Chevron",GOLD,[(x,y+sz*(u+1.54*(j-(n-1)*.5)),z+sz*v)
            for u,v in [(-.576,-.62),(.11,-.62),(.576,.62),(-.11,.62)]],(s,0,0))

def rod(label,paint,p,q,r,n=8):
    a,b=Vector(p),Vector(q)
    v=(b-a).to_track_quat("Z","Y").to_matrix()
    return loft(label,paint,[[c+v@Vector((r*cos(2*pi*i/n),r*sin(2*pi*i/n),0)) for i in range(n)] for c in (a,b)])

def wheel(s,x,y,r,w,studded=True):
    # One wheeled pair per axle. Keep the shoulders cut into the tyre, not floating rims.
    l=rig.level
    n=[16 if studded else 12,10,8][l]
    c=(x*s,y,r)
    a=w*.5
    r=r-.0015 if not l else r
    t=r/cos(pi/n)
    if l==2:
        disc("Tyre",RUB,c,[(-a*s,t),(a*s,t)],"X",n)
        dot("Hub",GREY,(s*(x+a+.003),y,r),r*.6,"X",6,s)
        return
    if l==1:
        disc("Tyre",RUB,c,[(-s*a,t),(s*a,t)],"X",n,phase=0)
        disc("Hub",DARK,c,[(s*(a-.01),r*.69),(s*(a+.023),r*.62)],"X",8)
        dot("Bearing",SILVER,(s*(x+a+.027),y,r),r*.27,"X",6,s)
        return
    disc("Rounded tyre",[RUB,RUB,RUB,RUB,GUN],c,[(s*-a,t*.84),(s*(-a+.044),t),
         (s*(a-.047),t),(s*a,t*.855)],"X",n)
    # Alternating directional tread faces wrap over the edge of the tyre.
    for i in range(n):
        angle=i*2*pi/n
        v1=Matrix.Rotation(angle,3,'X')
        def lug(u,v,h):
            return Vector(c)+v1@Vector((s*u,r+h,v*r))
        mark("Chevron tread",GUN,[lug(u,v,.0015) for u,v in
             [(-a+.052,-.16),(.012,-.16),(a-.046,-.034),(a-.046,.14),
              (.012,.024),(-a+.052,.024)]],v1@Vector((0,1,0)))
        mark("Shoulder lug",GUN,[lug(a-.046,-.034,.001),lug(a-.046,.14,.001),
             lug(a+.001,.11,-r*.146),lug(a+.001,-.055,-r*.146)],v1@Vector((s,.6,0)))
    if not studded:
        disc("Concave wheel",[DARK,IRON,GUN,GUN],c,
             [(s*(a-.004),r*.707),(s*(a+.032),r*.594),(s*(a+.032),r*.506)],"X",10)
        dot("Well",GUN,(s*(x+a+.035),y,r),r*.484,"X",10,s)
        dot("Hub",ALLOY,(s*(x+a+.038),y,r),r*.311,"X",8,s)
        dot("Center",DARK,(s*(x+a+.041),y,r),r*.165,"X",6,s)
        for j in range(5):
            b=2*pi*j/5
            dot("Wheel lug",GOLD if j==0 else GREY,(s*(x+a+.039),y+.391*r*cos(b),r+.391*r*sin(b)),.017,"X",6,s)
        return
    disc("Wheel well",[GUN,DARK,IRON,GUN,GUN],c,[(s*(a-.009),r*.71),(s*(a+.019),r*.71),
        (s*(a+.038),r*.617),(s*(a+.038),r*.52)],"X",12)
    disc("Axle boss",[GREY,ALLOY,DARK,GUN,DARK],c,[(s*(a+.034),r*.386),(s*(a+.058),r*.348),
        (s*(a+.063),r*.257),(s*(a+.072),r*.228)],"X",8)
    dot("Hex cap",SILVER,(s*(x+a+.075),y,r),r*.135,"X",6,s)
    for j in range(6):
        f=pi*j/3
        q=s*(x+a+.042)
        if studded:
            dot("Hub bolt",GOLD if j==0 else ALLOY,(q,y+.45*r*cos(f),r+.45*r*sin(f)),r*.049,"X",6,s)
        mark("Rim mask",IRON,[(q,y+u*r*cos(f+v),r+u*r*sin(f+v))
             for u,v in [(.54,-.17),(.61,-.19),(.61,.19),(.54,.17)]],(s,0,0))

def crawler(s,x,w,ys,count,z=.24,r=.15):
    l=rig.level
    x*=s
    profile=[(y,.027 if not l and h==0 else h) for y,h in ys]
    side("Rubber belt",RUB,x,w,profile)
    out=x+s*w*.5
    if l==2:return
    if l==0:
        side("Belt lining",IRON,x,w+.012,[(y*.972,z+(h-z)*.77) for y,h in profile])
        side("Bogie recess",RUB,x,w+.019,[(y*.943,z+(h-z)*.608) for y,h in profile])
        for (a,b),(c,d) in zip(profile,profile[1:]+profile[:1]):
            if min(b,d)>.37:continue
            length=hypot(c-a,d-b)
            u,v=(c-a)/length,(d-b)/length
            n=max(1,round(length/.151))
            for j in range(n):
                t=(j+.5)*length/n
                span=.443*length/n
                def pt(i,h):return (a+u*(t+i)+v*h,b+v*(t+i)-u*h)
                side("Shoe",DARK,x,w+.027,[pt(i,h) for i,h in
                     [(-span,-.016),(span,-.016),(span,.026),(-span,.026)]])
                mark("Tread",GUN,[(x+ww*w,*pt(i*span,.027)) for i,ww in
                     [(-.7,-.42),(.7,-.42),(.7,.42),(-.7,.42)]],(0,v,-u))
    for j in range(count):
        y=ys[0][0]+.07+(ys[1][0]-ys[0][0]-.14)*j/(count-1)
        if l:
            dot("Road wheel",DARK,(out+.002*s,y,z),r,"X",8,s)
            dot("Hub",ALLOY,(out+.005*s,y,z),r*.35,"X",6,s)
            continue
        disc("Road wheel",[IRON,DARK,IRON,GUN,DARK],(out,y,z),
             [(s*.004,r),(s*.027,r),(s*.04,r*.862),(s*.041,r*.696)],"X",10)
        dot("Outer socket",GUN,(out+s*.044,y,z),r*.67,"X",10,s)
        dot("Hub",ALLOY if j in [0,count-1] else GREY,(out+s*.047,y,z),r*.41,"X",8,s)
        dot("Lock",GUN,(out+s*.05,y,z),r*.205,"X",6,s)

