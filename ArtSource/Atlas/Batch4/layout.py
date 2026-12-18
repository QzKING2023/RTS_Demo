"""V03 chassis in world units. The original v01/v02 definitions are retained in colossus.py."""
from math import cos,sin,pi
import math
from foundry import (rig,part,geo,box,side,cover,plate,disc,label_top,label_side,face,mark,dot,rod,
                     RUB,GUN,DARK,GREY,WHITE,TEAM,GOLD,ALLOY,LED,ION,TAIL,IRON,CHALK,SILVER)
from colossus import at,cyl,S
from mathutils import Matrix,Vector
import skipper

TRACK_CENTER=4.20
EXTEND=.42
MOVE=TRACK_CENTER-2.86
END=MOVE+EXTEND
HINGE=4.81+END
SHOES=44
STRAIGHT=3.24+2*EXTEND
R=.575
PERIMETER=2*STRAIGHT+2*pi*R
PITCH=PERIMETER/SHOES
Z0=-.623
AA_X=3.35
AA_Z=2.907
AA_SCALE=.747
FLAK_Z=AA_Z+(1.209-.866)*AA_SCALE
HEIGHT=5.72
TRUCKS=[(ax+hand,s,3.02*s,TRACK_CENTER*j) for ax,j in [('F',-1),('R',1)] for hand,s in [('L',-1),('R',1)]]
def point(index,offset=0):
    u=(index*PITCH+offset)%PERIMETER
    if u<=STRAIGHT:return u-STRAIGHT/2,Z0,0
    if u<=STRAIGHT+pi*R:
        a=(u-STRAIGHT)/R
        return STRAIGHT/2+R*sin(a),Z0+R*(1-cos(a)),a
    if u<=2*STRAIGHT+pi*R:return STRAIGHT/2-(u-STRAIGHT-pi*R),Z0+2*R,pi
    a=(u-2*STRAIGHT-pi*R)/R
    return -STRAIGHT/2-R*sin(a),Z0+R*(1+cos(a)),pi+a

def belt(k,s,x,y,level):
    part('Drive'+k)
    with at((x,y,0)):
        if level==0:
            side('Suspension beam',GUN,0,1.33,[(-2.08,.38),(2.08,.38),(2.541,.8),(2.415,1.53),(-2.415,1.53),(-2.541,.8)])
        elif level==1:
            side('Bogie plate',IRON,0,1.716,[(-2.028,.172),(2.028,.172),(2.556,.526),(2.556,1.339),(-2.556,1.339),(-2.556,.526)])
        else:
            box('Rocker',IRON,0,0,.936,2.071,4.601,1.064)
        if level<2:
            for j in range(-4,5):
                u=j*.545
                z=.52 if abs(j)<4 else .684
                r=.265 if abs(j)<4 else .278
                if not level:
                    cyl('Road wheel',RUB,(0,u,z),r,1.764,'X',14)
                    disc('Forged rim',[GREY,DARK,ALLOY,DARK,IRON],(0,u,z),
                         [(s*.874,r*.84),(s*.91,r*.84),(s*.932,r*.63),(s*.938,r*.5)],'X',12)
                    cyl('Bearing',GUN,(s*.95,u,z),r*.36,.036,'X',8)
                    dot('Drive key',GOLD if abs(j)==4 else SILVER,(s*.971,u,z),r*.19,'X',6,s)
                    rod('Rocker',DARK,(s*.81,u,z),(s*.81,u+.16,1.28),.076,6)
                else:
                    cyl('Wheel',RUB,(s*.872,u,z),r,.105,'X',8)
                    dot('Hub',GREY,(s*.929,u,z),.143,'X',8,s)
            if not level:
                for j in S:
                    cyl('Idler',IRON,(0,j*2.412,.886),.165,1.8,'X',10)
                    dot('Idler hub',GREY,(s*.91,j*2.412,.886),.094,'X',8,s)
                for dy in [-1.518,-.518,.518,1.518]:
                    cyl('Return',IRON,(s*.895,dy,.933),.116,.079,'X',10)
                    dot('Roller pin',ALLOY,(s*.941,dy,.933),.063,'X',8,s)
                ring=[point(i) for i in range(SHOES)]
                vs=[(t,u+sin(a)*r,.72+z-cos(a)*r) for t in (-.89,.89) for r in (.014,-.112) for u,z,a in ring]
                fs=[]
                for i in range(SHOES):
                    j=(i+1)%SHOES
                    for a,b in [(0,1),(1,3),(3,2),(2,0)]:
                        fs.append((i+a*SHOES,j+a*SHOES,j+b*SHOES,i+b*SHOES))
                geo('Continuous liner',RUB,vs,fs)
            else:box('Belt liner',RUB,0,0,.119,1.746,4.08,.238)
    part('Tread'+k)
    if level==2:
        side('Crawler',RUB,x,1.93,[(y-2.06,0),(y+2.06,0),(y+2.634,.47),(y+2.634,1.348),(y-2.634,1.348),(y-2.634,.47)])
        return
    with at((x,y,.72)):
        for j in range(SHOES):
            u,z,a=point(j)
            with at((0,u,z),math.degrees(a),'X'):
                if level==1:
                    o=box('Tread bar',DARK,0,0,-.009,1.932,PITCH*.764,.164)
                    o['shoe']=j
                else:
                    link=box('Shoe',IRON,0,0,0,1.93,PITCH*.804,.148,.041)
                    link['shoe']=j
                    bar=side('Grouser',DARK,0,1.771,[(-.064,-.054),(-.064,-.089),(0,-.097),(.064,-.089),(.064,-.054)])
                    bar['shoe']=j
                    pin=mark('Pin',ALLOY,[(s*.969,.048*cos(b*pi/3),.048*sin(b*pi/3)) for b in range(6)],(s,0,0))
                    pin['shoe']=j

def defence(code,s,level):
    """Reuse Skipper's actual gun pods. One gun elevation yoke and two independent slides per side."""
    x=AA_X*s
    part('AA'+code)
    if level==2:
        cyl('Race',IRON,(x,0,AA_Z),.444,.203,'Z',8)
        box('Wedge',WHITE,x,.014,AA_Z+.199,.459,.799,.441,.088)
        label_top('Band',TEAM,x,.033,AA_Z+.427,.222,.429)
        face('Eye',ION,x,-.391,AA_Z+.199,.354,.083)
    else:
        # The 124 reference crown starts at 0.594, and sits on a +.072 offset.
        rig.space=Matrix.Translation((x,0,AA_Z))@Matrix.Scale(AA_SCALE,4)@Matrix.Translation((0,-.146,.072-.866))
        skipper.crown(level)
        rig.space=Matrix.Identity(4)
    for m,b in enumerate(S,1):
        px=x+b*.517*AA_SCALE
        part('Flak'+code)
        if level==2:
            box('Twin cradle',DARK,px,-.102,FLAK_Z,.24,.704,.237)
        else:
            # Keep the two original carriages fixed on the elevation trunnion.
            import foundry
            from types import FunctionType
            slide='Auto'+code+str(m)
            fixed='Flak'+code
            def route(fn):
                def wrapped(label,*a,**kw):
                    state=rig.key
                    rig.key=slide if label in ('Line','Edge','Edge trim','Center','Line trim') else fixed
                    try:return fn(label,*a,**kw)
                    finally:rig.key=state
                return wrapped
            env=dict(skipper.wing.__globals__)
            for fn in ['disc','dot']:env[fn]=route(getattr(foundry,fn))
            rig.space=Matrix.Translation((px,0,FLAK_Z))@Matrix.Scale(AA_SCALE,4)
            FunctionType(skipper.wing.__code__,env)(level,b)
            rig.space=Matrix.Identity(4)
        part('Auto'+code+str(m))
        if level==2:
            box('Small bore',IRON,px,-.878,FLAK_Z,.098,.913,.098)
            box('Muzzle',TEAM,px,-1.228,FLAK_Z,.12,.105,.12)
        if level==0:
            import foundry
            foundry.marker('MuzzleAA'+code+str(m),(px,-1.789*AA_SCALE,FLAK_Z))

def saddle(s,level):
    part('Hull')
    x=s*3.079
    box('Connecting bridge',GUN,x,0,1.678,1.952,3.986,1.484,.198,.035)
    box('Wing deck',DARK,x,0,2.38,2.265,3.229,.416,.203,.031)
    box('AA plinth',GREY,s*AA_X,0,2.622,1.55,1.492,.244,.259,.019)
    cyl('AA seat',GUN,(s*AA_X,0,2.733),.64,.132,'Z',16 if not level else 8)
    cyl('AA lip',ALLOY,(s*AA_X,0,2.807),.531,.079,'Z',16 if not level else 8)
    for j in S:
        y=j*1.173
        box('Link arm',ALLOY,s*2.95,y,2.546,2.129,.658,.375,.117,.023)
        label_top('Safety ID',GOLD,s*3.509,y,2.738,.514,.166)
        if level!=2:
            label_top('Catch',GUN,s*2.58,y,2.74,.728,.419,.055)
            for i in (-1,0,1):
                label_top('Latch',GREY,s*2.58+i*.173,y,2.745,.087,.278)
            rod('Servo rod',ALLOY,(s*4.013,j*.086,1.496),(s*4.014,j*1.563,1.496),.102,8)
            rod('Hydraulic drum',GOLD,(s*4.016,j*.613,1.496),(s*4.017,j*1.292,1.496),.168,10)
            box('Piston seat',GUN,s*4.013,j*1.46,1.526,.275,.29,.466,.043)
        if level==0:
            for i in S:
                dot('Link pin',IRON,(s*3.525,y+i*.195,2.74),.065,n=8)
            side('Hanger plate',GREY,s*4.135,.167,[(y-.303,1.839),(y+.303,1.839),(y+.303,2.19),
                (y+.191,2.299),(y-.191,2.299),(y-.303,2.19)],.013)
            for i in (-1,0,1):
                label_side('Notch',GUN,s*4.222,y+.125*i,2.062,.064,.208,.019)
    for z in [1.967,2.191]:
        box('Stirrup',GUN,s*4.062,0,z,.217,1.495,.162,.065)
        label_side('Twin paint',TEAM,s*4.174,0,z,1.233,.074)
    for j in S:
        box('Transom',IRON,s*2.136,j*.728,1.721,1.157,1.593,1.132,.146)
        if level==0:
            cyl('Recessed ram',IRON,(s*1.892,j*.691,2.668),.108,.976,'Y',10)
