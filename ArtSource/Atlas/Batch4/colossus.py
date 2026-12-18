"""122 Colossus. Working in world units, forward -Y, ground 0. Construct once for v01."""
from foundry import *
from math import ceil
from contextlib import contextmanager
S=(-1,1)
TRUCKS=[(ax+hand,s,3.02*s,2.86*e) for ax,e in [('F',-1),('R',1)] for hand,s in [('L',-1),('R',1)]]
AA=[('F',-1.57),('R',1.57)]
PITCH=3.78
HINGE=4.81
DECK=.28
@contextmanager
def at(p,a=0,axis='Z'):
    old=rig.space
    rig.space=old @ Matrix.Translation(p) @ Matrix.Rotation(radians(a),4,axis)
    try: yield
    finally: rig.space=old

def pivots():
    v=[('Hull',None,(0,0,4)),('Plant','Hull',(0,0,DECK)),('Spire','Plant',(0,0,3.2)),
       ('Ramp','Plant',(0,HINGE,DECK)),('Hatch','Plant',(0,HINGE,2.65)),
       ('Crane','Plant',(0,2.05,2.62))]
    for sidecode,s in zip('LR',S):
        v.extend([('Tool'+sidecode,'Crane',(s*1.02,2.05,2.54)),
                  ('Wrist'+sidecode,'Tool'+sidecode,(s*.48,2.05,2.54))])
    for k,s,x,y in TRUCKS:
        v.extend([('Drive'+k,'Hull',(x,y,.72)),('Tread'+k,'Drive'+k,(x,y,.72)),
                  ('Ring'+k,'Hull',(x,y,2.90)),('Pitch'+k,'Ring'+k,(x,y-.29,PITCH)),
                  ('Bore'+k,'Pitch'+k,(x,y-.29,PITCH))])
    for k,y in AA:
        v.extend([('AA'+k,'Spire',(0,y,5.44)),('Flak'+k,'AA'+k,(0,y-.09,5.83))])
    return v

def cyl(label,m,xyz,r,d,axis='Z',n=12):
    return disc(label,m,xyz,[(-d/2,r),(d/2,r)],axis,n)

def vents(x,y,z,w,d,n=6):
    box("Heat sink • rim",IRON,x,y,z+.026,w,d,.068,min(.06,d*.19))
    label_top("Heat sink • cavity",RUB,x,y,z+.063,w-.05,d-.04,.023)
    for j in range(n):
        u=y+((j+.5)/n-.5)*(d-.04)
        box("Heat sink • blade",ALLOY,x,u,z+.072,w-.115,(d-.04)*.49/n,.04)

def ident(x,y,z,h):
    # 122 stencils on the outer face of a shoulder or magazine.
    s=1 if x>0 else -1
    for j in range(3):
        cy=y+s*(j-1)*.76*h
        if j==0:
            mark('Serial 1',CHALK,[(x,cy+s*u*h,z+v*h) for u,v in
                 [(-.28,.21),(.015,.5),(.2,.5),(.2,-.5),(-.03,-.5),(-.03,.19),(-.22,.025)]],(s,0,0))
        else:
            for u,v,w,t in [(0,.42,.57,.16),(0,-.42,.57,.16),(0,0,.57,.16),(.20,.21,.17,.26),(-.20,-.21,.17,.26)]:
                label_side('Serial 2',CHALK,x,cy+s*u*h,z+v*h,w*h,t*h)

def truck(k,s,x,y):
    part('Tread'+k)
    with at((x,y,0)):
        # Endless shoe chain. Two matching polygon rings joined around each pod.
        path=[(-1.60,.097),(1.60,.097),(1.99,.30),(2.202,.63),(2.202,.98),(1.96,1.26),
              (-1.96,1.26),(-2.202,.98),(-2.202,.63),(-1.99,.30)]
        for u,w,color in [(0,1.78,RUB),(s*.81,.23,GUN)]:
            outer=[(v*.994,.68+(h-.68)*.985) for v,h in path]
            inner=[(v*.936,.68+(h-.68)*.781) for v,h in path]
            vs=[(a,v,h) for a in (u-w/2,u+w/2) for ring in [outer,inner] for v,h in ring]
            faces=[]
            for i in range(10):
                j=(i+1)%10
                for a,b in [(0,10),(10,30),(30,20),(20,0)]:
                    faces.append((i+a,j+a,j+b,i+b))
            geo('Flexible belt',color,vs,faces)
        for i,(v,h) in enumerate(path):
            v2,h2=path[(i+1)%len(path)]
            length=hypot(v2-v,h2-h)
            count=max(1,round(length/.293))
            for j in range(count):
                t=(j+.5)/count
                with at((0,v+(v2-v)*t,h+(h2-h)*t),atan2(h2-h,v2-v)*180/pi,'X'):
                    box('Forged shoe',IRON,0,0,0,1.93,length/count*.924,.151,.046)
                    box('Traction bar',DARK,0,0,-.071,1.78,length/count*.44,.052)
                    if i!=5:
                        dot('Pin',ALLOY,(.969*s,0,0),.049,'X',6,s)
    part('Drive'+k)
    marker('Trail'+k,(x,y+1.67,.02))
    with at((x,y,0)):
        side('Suspension beam',GUN,0,1.33,[(-1.65,.38),(1.65,.38),(2.1,.8),(2,1.53),(-2,1.53),(-2.1,.8)])
        for j in range(7):
            u=(j-3)*.59
            z=.54 if j not in (0,6) else .70
            r=.288 if j not in (0,6) else .318
            cyl('Road wheel',RUB,(0,u,z),r,1.764,'X',14)
            disc('Forged rim',[GREY,DARK,ALLOY,DARK,IRON],(0,u,z),
                 [(s*.874,r*.84),(s*.91,r*.84),(s*.932,r*.63),(s*.938,r*.5)],'X',12)
            cyl('Bearing',GUN,(s*.95,u,z),r*.36,.036,'X',8)
            dot('Drive key',GOLD if j in (0,6) else SILVER,(s*.971,u,z),r*.19,'X',6,s)
            rod('Rocker',DARK,(s*.81,u,z),(s*.81,u+.16,1.28),.076,6)
        for j in S:
            cyl('Idler',IRON,(0,j*1.979,.875),.19,1.8,'X',10)
            dot('Idler hub',GREY,(s*.91,j*1.979,.875),.115,'X',8,s)
    part('Hull')
    with at((x,y,0)):
        plate('Track guard',DARK,0,[(1.28,2.08,-2.03,2.03,.17),(1.44,2.32,-2.29,2.29,.19),
               (1.66,2.32,-2.29,2.29,.19)],.023)
        plate('Load bed',[IRON,GUN,DARK,IRON],0,[(1.64,2.22,-2.18,2.18,.19),
              (2.02,2.40,-2.20,2.20,.24),(2.48,2.25,-1.94,1.94,.27)],.033)
        for j in (-1,0,1):
            u=j*1.2
            side('Axle skirt',GREY if j else DARK,s*1.085,.23,
                 [(u-.551,1.17),(u-.38,.981),(u+.43,.981),(u+.563,1.18),(u+.563,1.69),(u-.551,1.69)],.021)
            for d in S:
                dot('Skirt bolt',GUN,(s*1.206,u+d*.4,1.466),.049,'X',6,s)
            if not j: warning(s*1.208,u,1.228,5,.114)
            else:
                for a in (-.17,0,.17):
                    label_side('Drain',GUN,s*1.207,u+a,1.26,.081,.262,.031)
        for j in S:
            u=j*1.61
            box('Shoulder clutch',GUN,0,u,2.36,2.25,1.12,.45,.165)
            plate('Glacis',WHITE,0,[(1.63,2.28,u-.615,u+.615,.145),
                    (2.13,2.43,u-.615,u+.615,.16),(2.74,2.18,u-.42,u+.42,.124)],.033,True)
            wrap(s*.6,u,2.745,.876,.516,.01)
            vents(-s*.51,u,2.744,.795,.531,5)
            cover('Navigation cage',GUN,0,j*2.248,1.893,1.84,.16,.351,.085,.018)
            face('Lamp strip',LED if j==-1 else TAIL,0,j*2.331,1.903,1.37,.102,.032,j==-1)
            for t in S:
                face('Lens stop',DARK,.59*t,j*2.337,1.90,.052,.16,0,j==-1)
            for t in S:
                dot('Tow eye',GOLD,(t*.98,j*2.282,1.528),.097,'Y',8,-j)
                dot('Tow recess',RUB,(t*.98,j*2.285,1.528),.047,'Y',8,-j)
            side('End cheek',ALLOY,s*1.133,.182,[(u-.414,1.73),(u+.414,1.73),(u+.414,2.239),
                (u+.216,2.478),(u-.242,2.478),(u-.414,2.239)],.014)
            for a,w in [(-.147,.176),(.119,.105)]:
                label_side('Paired ID',TEAM,s*1.229,u+a,2.108,w,.645)
        side('Sponson cheek',DARK,s*1.155,.201,[(-1.115,1.793),(1.115,1.793),(1.115,2.438),
             (.912,2.692),(-.912,2.692),(-1.115,2.438)],.028)
        label_side('Unit panel',IRON,s*1.258,0,2.208,1.81,.571,.088)
        ident(s*1.263,-.43,2.219,.336)
        for i in range(5):
            label_side('Vented slot',RUB,s*1.265,.186+i*.139,2.199,.075,.343,.024)
        label_side('Blue line',TEAM,s*1.266,0,1.929,1.54,.041)
        disc('Armoured turntable',[DARK,ALLOY,GUN,IRON,GUN,DARK],(0,0,0),
             [(2.39,1.18),(2.62,1.23),(2.75,1.135),(2.827,1.135),(2.923,.99)],'Z',20)
        for j in range(14):
            a=j*2*pi/14
            with at((0,0,0),a*180/pi):
                box('Ring clasp',GREY,0,-1.123,2.731,.189,.112,.212,.02)

def battery(k,s,x,y):
    part('Ring'+k)
    with at((x,y,0)):
        cyl('Traverse',IRON,(0,0,2.99),.99,.163,'Z',20)
        disc('Race lip',ALLOY,(0,0,0),[(3.064,.94),(3.158,1.035)],n=20)
        plate('Turret shell',[DARK,GREY,DARK,DARK,GREY],0,[(3.08,1.85,-.603,1.006,.29),
              (3.34,2.18,-.403,1.149,.313),(3.859,2.12,-.103,1.119,.345),
              (4.099,1.67,-.124,.954,.197)],.019)
        # Recess cut by separate cheeks, rigid mantlet nested inside.
        cover('Magazine',IRON,0,1.084,3.588,1.453,.318,.674,.115,.023)
        face('Magazine inset',RUB,0,1.245,3.584,1.209,.377,.07,False)
        for j in range(3):
            face('Louvre',GREY,0,1.25,3.467+.115*j,1.054,.049,0,False)
        for t in S:
            side('Turret shoulder',WHITE,t*.899,.462,[(-1.01,3.365),(-.836,3.235),(.575,3.235),
                (.858,3.523),(.797,3.925),(.551,4.208),(-.266,4.208),(-.985,3.867)],.035,True)
            wrap(t*.898,.211,4.21,.441,.549,.75,.027)
            cyl('Pitch bearing',GUN,(t*1.134,-.359,PITCH),.29,.098,'X',14)
            disc('Pivot pin',ALLOY,(0,-.359,PITCH),[(t*1.175,.232),(t*1.225,.195)],'X',12)
            dot('Bearing seal',IRON,(t*1.228,-.359,PITCH),.155,'X',10,t)
            dot('Bearing key',TEAM,(t*1.233,-.359,PITCH),.084,'X',6,t)
            dot('Locating pin',CHALK,(t*1.234,-.359,PITCH),.036,'X',6,t)
            label_side('Ejector',GUN,t*1.136,.565,3.626,.209,.262,.025)
            label_side('Ejector lamp',GOLD,t*1.142,.57,3.665,.083,.194)
            cover('Cheek sensor',GUN,t*.891,-.966,3.571,.355,.11,.208,.034)
            face('Rangefinder',LED,t*.891,-1.024,3.591,.247,.061,.018)
        box('Access plate',DARK,0,.414,4.116,1.313,1.045,.126,.102,.021)
        vents(0,.66,4.178,1.095,.427,4)
        cover('Optic hood',GUN,0,.098,4.242,.923,.419,.206,.053,.013)
        face('Paired optic',ION,0,-.114,4.254,.736,.065,.01)
        label_top('Hatch',GREY,0,.106,4.348,.794,.269,.034)
        label_top('Index',GOLD,0,.072,4.353,.344,.047)
    part('Pitch'+k)
    with at((x,y,PITCH)):
        cover('Mantlet',GUN,0,-.610,0,1.446,.898,.676,.146,.028)
        for i in (-1,0,1):
            u=i*.419
            cyl('Gun jacket',DARK,(u,-1.115,0),.207,.326,'Y',10)
            cyl('Dust lip',ALLOY,(u,-1.259,0),.185,.094,'Y',10)
            cyl('Barrel seat',RUB,(u,-1.321,0),.157,.077,'Y',10)
    part('Bore'+k)
    with at((x,y,PITCH)):
        for i in (-1,0,1):
            u=i*.419
            disc('Tungsten bore',[GREY,ALLOY,GUN,DARK,GUN,GUN],(u,0,0),
                 [(1.036,.147),(1.537,.147),(1.627,.123),(2.218,.12),(2.266,.144)],'Y',10)
            cyl('Recoil stripe',TEAM,(u,-1.485,0),.152,.081,'Y',10)
            disc('Muzzle brake',[DARK,IRON,DARK,GUN,GUN],(u,0,0),
                 [(2.179,.133),(2.224,.163),(2.548,.163),(2.589,.129)],'Y',8)
            dot('Aperture',RUB,(u,-2.594,0),.095,'Y',10)
            for b in S:
                for a in (2.302,2.409):
                    mark('Brake slot',RUB,[(u+b*.152,-a+q,r) for q,r in
                         [(-.026,-.051),(.026,-.051),(.026,.051),(-.026,.051)]],(b,0,0))
            marker('Muzzle'+k+str(i+2),(u,-2.596,0))
        marker('Breech'+k,(0,-1.18,0))

def defence(k,y):
    part('AA'+k)
    with at((0,y,0)):
        cyl('Flak traverse',IRON,(0,0,5.49),.501,.185,'Z',16)
        plate('Flak housing',GREY,0,[(5.527,.791,-.384,.472,.104),
              (5.672,.961,-.457,.51,.121),(5.989,.794,-.188,.387,.143)],.02)
        for s in S:
            side('AA yoke',WHITE,s*.383,.314,[(-.5,5.636),(.36,5.636),(.36,5.922),(.196,6.098),
                 (-.218,6.098),(-.5,5.916)],.019)
            wrap(s*.386,.045,6.103,.286,.256,.242,.019)
            cyl('AA trunnion',GUN,(s*.533,-.176,5.824),.144,.07,'X',10)
            dot('AA hub',GOLD,(s*.571,-.176,5.824),.078,'X',8,s)
        cover('AA director',GUN,0,.222,6.034,.444,.315,.226,.041,.013)
        face('Eye',LED,0,.061,6.052,.32,.074,.018)
    part('Flak'+k)
    with at((0,y,5.83)):
        cover('AA block',DARK,0,-.297,0,.456,.491,.322,.046,.012)
        disc('Flak tube',[ALLOY,IRON,DARK,IRON,GUN,RUB],(0,0,0),
             [(.339,.114),(.62,.114),(.69,.078),(.967,.078),(1.064,.105)],'Y',10)
        cyl('Flash suppressor',GUN,(0,-1.115,0),.107,.172,'Y',10)
        dot('AA bore',RUB,(0,-1.205,0),.063,'Y',10)
        marker('MuzzleAA'+k,(0,-1.206,0))

def factory():
    part('Hull')
    marker('Ground',(0,0,0))
    marker('Wreck',(0,0,2.55))
    # Continuous torsion beams under the two sponson pairs. Room for the production well.
    for s in S:
        box('Frame girder',GUN,s*1.657,0,1.543,.577,8.936,1.99,.19,.041)
        for j in S:
            cover('Suspension arm',IRON,s*2.199,j*2.86,1.808,1.437,2.538,.883,.174)
            for i in (1.016,1.311):
                cyl('Accumulator',DARK,(s*3.666,j*1.23,i),.126,2.224,'Y',10)
                cyl('Hydraulic piston',ALLOY,(s*3.666,0,i),.095,1.916,'Y',10)
        # Midship cutaway exposes a pair of high pressure cylinders and a maintenance ladder.
        box('Coupling block',IRON,s*2.57,0,1.897,1.764,1.682,1.306,.305,.043)
        for z in (1.655,2.01):
            cyl('Main ram',GOLD,(s*3.489,0,z),.145,.981,'Y',10)
            for j in S:
                cyl('Main joint',GUN,(s*3.489,j*.47,z),.169,.136,'Y',10)
        for i in range(4):
            box('Step',ALLOY,s*3.599,0,2.165+i*.189,.201,.522,.049)
        for j in S:
            box('Step stanchion',DARK,s*3.565,j*.233,2.415,.15,.048,.674)
        box('Mid shoulder',GREY,s*2.351,0,2.47,1.815,1.127,.535,.174,.025)
        vents(s*2.511,0,2.745,1.161,.745,6)
    part('Plant')
    # The floor and roof have no hidden solid through the assembly or egress space.
    plate('Yard floor',IRON,0,[(.097,2.903,-.827,4.608,.166),(.193,3.285,-1.144,4.801,.11),
          (.276,3.285,-1.144,4.801,.11)])
    marker('BayOrigin',(0,2.407,DECK))
    marker('Exit',(0,HINGE,DECK))
    marker('Assembly',(0,2.12,1.055))
    for s in S:
        box('Conveyor',GUN,s*.831,1.991,.274,.708,5.577,.012)
        for i in range(20):
            label_top('Roller',GREY,s*.831,-.698+i*.28,.282,.601,.047)
        label_top('Caution line',GOLD,s*1.265,2,.282,.062,5.573)
        box('Lock wall',DARK,s*1.575,2,1.463,.431,5.709,2.449,.048)
        for i in range(6):
            u=-.384+i*.872
            box('Inner rib',IRON,s*1.359,u,1.412,.064,.175,2.199)
            box('Service strip',ION,s*1.32,u,2.078,.014,.087,.469)
        box('Egress jamb',ALLOY,s*1.594,4.743,1.48,.494,.433,2.598,.059,.018)
        face('Sill lamp',TAIL,s*1.597,4.967,1.005,.09,1.07,.038,False)
        for z in [1.83,2.031,2.232]:
            face('Lock lug',GUN,s*1.597,4.968,z,.256,.108,.017,False)
        box('Crown rail',IRON,s*1.227,1.896,2.598,.178,5.11,.157,.027)
        box('Running light',LED,s*.897,2.044,2.638,.071,5.021,.053)
    cover('Bulkhead',DARK,0,-.777,1.47,2.841,.289,2.508,.208,.016)
    face('Chamber seam',IRON,0,-.621,1.484,2.404,1.967,.203,False)
    for s in S:
        face('Working lamp',ION,s*.655,-.609,1.661,.119,1.308,.025,False)
    box('Roof',GUN,0,1.955,2.751,3.613,5.904,.191,.09)
    cover('Overhead lintel',IRON,0,4.806,2.851,3.755,.459,.386,.078,.014)
    for i in range(-4,5):
        face('Caution',GOLD,i*.297,5.04,2.847,.172,.142,.02,False)
    for s in S:
        box('Power spine',GREY,s*1.258,2.877,2.936,.749,3.457,.203,.084,.017)
        vents(s*1.238,3.083,3.035,.618,1.58,9)
        for u,w in [(4.01,.117),(4.277,.221)]:
            label_top('Tail ID',TEAM,s*1.254,u,3.043,.593,w)
    box('Maintenance walk',DARK,0,3.207,2.873,1.681,3.183,.182,.103,.021)
    for i in range(3):
        box('Ejector hood',GREY,0,2.691+i*.755,2.981,1.457,.676,.093,.079,.014)
        for s in S:
            label_top('Hood stripe',ALLOY,s*.549,2.691+i*.755,3.031,.102,.452)
    badge(0,3.833,3.035,4.531,3.035,.946)
    # The armored ramp turns down from its stowed local Z direction. Its face is the hatch skin.
    part('Ramp')
    with at((0,HINGE,DECK)):
        cover('Ribbed ramp',DARK,0,.086,.735,2.65,.172,1.47,.073,.015)
        for s in S:
            face('Non-skid tread',IRON,s*.773,-.002,.737,.883,1.348,.061)
            for j in range(7):
                face('Cleat',GREY,s*.772,-.008,.146+j*.193,.773,.061,.014)
            face('Ramp guide',GOLD,s*1.246,-.004,.733,.053,1.221)
            cover('Flood seal',GREY,s*.651,.187,.732,1.177,.074,1.248,.121,.016)
            face('Seal ID',TEAM,s*.813,.227,.807,.151,.873,0,False)
            cyl('Sill bearing',GUN,(s*1.175,0,0),.097,.256,'X',10)
    part('Hatch')
    with at((0,HINGE,2.65)):
        cover('Upper visor',GREY,0,.071,-.448,2.644,.142,.893,.063,.014)
        face('Pressure panel',DARK,0,.145,-.447,2.327,.605,.082,False)
        face('Seal lamp',TAIL,0,.151,-.446,1.305,.08,.021,False)
        for s in S:
            cyl('Hinge',GUN,(s*1.216,0,0),.076,.198,'X')
    part('Crane')
    box('Overhead trolley',GOLD,0,2.05,2.601,2.528,.535,.083,.026)
    for c,s in zip('LR',S):
        part('Tool'+c)
        box('Arm link',ALLOY,s*.752,2.05,2.541,.601,.232,.101,.035)
        cyl('Servo',DARK,(s*1.02,2.05,2.54),.098,.297,'Y')
        part('Wrist'+c)
        box('Manipulator',GOLD,s*.404,2.05,2.537,.291,.226,.119,.032)
        cyl('Knuckle',GUN,(s*.48,2.05,2.54),.068,.278,'Y')
        marker('Welder'+c,(s*.26,2.05,2.521))

def bridge():
    part('Plant')
    # Nose. A broad chamfered glacis and two cheek assemblies flanking a recessed winch.
    plate('Ram sill',[IRON,GUN,IRON,GUN],0,[(.565,2.745,-4.485,-.895,.168),
          (.979,3.651,-5.151,-.756,.23),(1.881,3.671,-5.124,-.576,.204)],.042)
    plate('Prow',[DARK,ALLOY,DARK,GREY,GREY],0,[(1.569,3.584,-5.07,-.565,.213),
          (1.954,3.667,-5.19,-.621,.254),(2.849,3.496,-4.316,-.646,.224),
          (3.044,3.404,-3.94,-.682,.181)],.026)
    badge(0,-5.202,1.971,-4.324,2.873,1.607)
    cover('Bow recess',RUB,0,-5.145,1.39,2.565,.188,.524,.087,.023)
    face('Thermal inlet',GREY,0,-5.244,1.401,2.316,.297,.043)
    for i in range(-7,8):
        face('Inlet blade',RUB,i*.141,-5.25,1.396,.083,.241)
    cover('Lower ram',GUN,0,-5.03,.986,2.913,.556,.273,.092,.022)
    face('Safety strip',TEAM,0,-5.312,1.023,1.986,.093,.015)
    for s in S:
        x=s*1.375
        side('Fender',WHITE,x,.676,[(-5.293,1.622),(-5.293,2.22),(-4.583,2.958),
             (-3.758,3.167),(-3.218,3.115),(-3.246,1.644)],.041,True)
        for u,t in [(.026,.217),(.299,.148)]:
            z=2.22+(u+.19)*.738
            v=-5.293+(u+.19)*.71
            mark('Ram stripe',TEAM,[(x+a,v+b*.71-.006,z+b*.738+.006) for a,b in
                 [(-.289,0),(.289,0),(.289,t),(-.289,t)]],(0,-1,1))
        cover('Headlight',GUN,x,-5.3,2.019,.671,.183,.32,.06,.012)
        face('Headlight bezel',ALLOY,x,-5.396,2.027,.562,.19,.033)
        face('Headlight',LED,x,-5.399,2.027,.475,.093,.019)
        cyl('Tow point',GOLD,(x,-5.154,1.321),.159,.235,'Y',8)
        dot('Lock',GUN,(x,-5.275,1.321),.083,'Y',8)
        vents(s*.914,-2.776,3.05,.935,1.31,8)
        box('Stator',GREY,s*1.544,-2.506,3.058,.217,1.679,.148,.052)
    cover('Lookout brow',GUN,0,-3.932,3.012,1.87,.407,.418,.099,.015)
    face('Command strip',ION,0,-4.141,3.047,1.542,.121,.019)
    for s in S:
        face('Divider',GUN,s*.483,-4.152,3.04,.042,.198)
    box('Nose keel',GREY,0,-2.731,3.115,.594,1.758,.129,.072,.016)
    for j in range(3):
        label_top('Slip',GOLD,0,-3.309+j*.309,3.184,.276,.113)
    part('Spire')
    # Keep the core inside the inscribed gap between the four circles of traverse.
    plate('Factory keep',[IRON,DARK,GREY,GUN,DARK],0,[(2.71,3.26,-1.59,1.59,.778),
          (3.246,3.112,-1.487,1.487,.807),(4.338,2.777,-1.366,1.366,.791),
          (4.719,2.39,-1.194,1.194,.713)],.036)
    for s in S:
        x=s*1.255
        side('Coolant bank',GUN,x,.549,[(-.637,2.684),(.637,2.684),(.593,4.617),
                 (.399,4.944),(-.366,4.944),(-.603,4.481)],.026)
        for j in range(7):
            z=3.18+j*.189
            box('Exchanger vane',ALLOY,s*1.552,0,z,.186,.944,.099,.034)
        box('Balustrade',GREY,s*1.607,0,4.52,.231,1.013,.149,.066,.012)
        for j in S:
            cyl('Coolant loop',GOLD,(s*1.611,j*.512,3.571),.059,1.662,'Z',8)
            cyl('Lock nut',IRON,(s*1.611,j*.512,3.25),.089,.202,'Z',8)
        # Flared armored cheeks on the command deck.
        for j in S:
            side('Gantry thrust strut',ALLOY,s*.541,.31,[(j*.795,3.336),(j*1.382,3.584),
                   (j*2.096,4.869),(j*1.279,4.969)],.019)
    plate('Observation deck',[IRON,ALLOY,IRON,GREY],0,[(4.508,2.299,-1.235,1.235,.499),
          (4.914,2.669,-2.336,2.336,.451),(5.176,2.669,-2.336,2.336,.451)],.029)
    for j in S:
        y=j*1.573
        cover('Hangar eye',GUN,0,j*2.303,5.031,1.616,.252,.304,.065,.012)
        face('Armored window',ION,0,j*2.433,5.03,1.393,.136,.028,j<0)
        for a in (-.367,0,.367):
            face('Bulkhead frame',GUN,a,j*2.443,5.031,.055,.197,0,j<0)
        cyl('Flak platform',DARK,(0,y,5.276),.708,.227,'Z',16)
        cyl('Flak seating',ALLOY,(0,y,5.396),.596,.096,'Z',16)
    for s in S:
        side('Overlook fascia',WHITE,s*1.078,.657,[(-2.152,4.959),(2.152,4.959),
              (2.152,5.179),(1.756,5.479),(-1.756,5.479),(-2.152,5.179)],.03)
        for j in S:
            wrap(s*1.083,j*1.297,5.483,.628,.472,.439,.028)
        box('Reactor casing',GREY,s*1.014,.046,5.463,.821,1.77,.57,.147,.028)
        label_side('Manufacturer plate',GUN,s*1.428,0,5.433,1.424,.431,.063)
        ident(s*1.431,0,5.424,.287)
        vents(s*1.05,.067,5.751,.584,1.25,7)
        for j in S:
            rod('Main hydraulic',IRON,(s*.872,j*.588,4.118),(s*.862,j*1.698,4.868),.123)
    # Slotted conning tower, observation block, protected masts.
    plate('Command spine',GUN,0,[(5.112,1.424,-.618,.618,.153),
          (5.917,1.329,-.382,.432,.154),(6.111,1.543,-.379,.422,.123)],.016)
    cover('Conning tower',DARK,0,0,6.262,1.739,.825,.669,.126,.026)
    for j in S:
        face('Optical shield',GUN,0,j*.419,6.301,1.515,.337,.063,j<0)
        face('Glass',ION,0,j*.423,6.319,1.383,.124,.036,j<0)
        for i in (-.367,0,.367):
            face('Window strut',IRON,i,j*.426,6.296,.056,.278,0,j<0)
    box('Conning cap',WHITE,0,.014,6.616,1.866,.94,.142,.139,.015)
    for s in S:
        x=s*.608
        label_top('Conning ID',TEAM,x,.012,6.692,.195,.717)
        cyl('Sensor base',IRON,(x,.134,6.773),.124,.174,'Z',10)
        h=.968 if s==1 else .572
        cyl('Whip',ALLOY,(x,.134,6.827+h/2),.033,h,'Z',8)
        cyl('Tip',TAIL,(x,.134,6.837+h),.047,.062,'Z',8)
    box('Sensor blade',GUN,0,.077,6.99,.491,.393,.796,.068,.016)
    box('Range mast',GREY,0,.077,7.534,.332,.33,.742,.041,.015)
    cover('Upper receiver',DARK,0,.052,7.659,.768,.516,.308,.068,.018)
    for j in S:
        face('Optical slit',LED,0,.052+j*.262,7.666,.557,.064,.017,j<0)
    cyl('Mast beacon',GOLD,(0,.066,7.86),.124,.123,'Z',10)
    cyl('Mast light',TAIL,(0,.066,7.955),.091,.09,'Z',10)
    marker('Crown',(0,.066,8))

def create():
    finishes()
    rig.start(0,pivots())
    for k,s,x,y in TRUCKS:
        truck(k,s,x,y)
        battery(k,s,x,y)
    factory()
    bridge()
    for k,y in AA: defence(k,y)
    rig.end()
    sc=bpy.context.scene
    sc['unit']=122
    sc['radius']=4.
    sc['up']='+Z'
    sc['forward']='-Y'
    sc['work_units']='1 world unit'
    sc['exit_clear']=(2.60,2.15,3.8)
    for (level,key),o in rig.mounts.items():
        o['rest']=tuple(o.location)
    return sc
