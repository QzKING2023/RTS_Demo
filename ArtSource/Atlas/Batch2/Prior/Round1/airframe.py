"""Atlas aircraft tooling. Blender -Y is forward. One unit = one review radius."""
from foundry import *
from motor import stencil

SIDES=(('L',-1),('R',1))

def body(name,m,x,stations,b=.006):
    # Longitudinal octagonal loft. Independent lower and upper rails at each former.
    rings=[]
    for y,w,lo,hi,*rest in stations:
        k=rest[0] if rest else .23
        w2=w/2
        dz=(hi-lo)*k
        lip=w2*(1-k*1.34)
        rings.append([(x+u,y,h) for u,h in [(-lip,lo),(lip,lo),(w2,lo+dz),(w2,hi-dz),
                                            (lip,hi),(-lip,hi),(-w2,hi-dz),(-w2,lo+dz)]])
    return loft(name,m,rings,b,True)

def deck(name,m,s,xy,top,thickness=.032,b=.004):
    return loft(name,m,[[(s*x,y,z) for x,y in xy] for z in (top-thickness,top)],b,True)

def decal(name,m,s,xy,z,up=1):
    return mark(name,m,[(s*x,y,z) for x,y in xy],(0,0,up))

def pane(x,y,z,w,d,h):
    # Recessed, faceted pressure canopy. A single windscreen leads into the spine.
    l=rig.level
    def ring(t,a,b,c):return (y+t*d,w*a,z+h*b,z+h*c)
    if l==2:
        side('Glass',GUN,x,w*.84,[(y,z),(y+d,z),(y+.79*d,z+h),(y+.41*d,z+h)])
        return
    body('Canopy sill',IRON,x,[ring(-.065,.44,-.29,.042),ring(.265,1.13,-.34,.255),
         ring(.786,1.18,-.32,.30),ring(1.111,.814,-.3,.22)])
    body('Smoked glazing',RUB,x,[ring(0,.296,-.04,.051),ring(.337,.949,.036,.887),
         ring(.571,1,.033,1),ring(.797,.997,.035,.975),ring(1.,.75,.018,.411)],.003)
    body('Head rest',GREY,x,[ring(.812,1.034,.103,.988),ring(.86,1.052,.121,1.015),
          ring(1.17,.697,.036,.361)],.005)
    for s in (-1,1):
        def p(u,t):
            v=t/.337
            return (x+s*u*w*(.296+v*.653),y+t*d-.002,z+h*(.051+.836*v)+.002)
        for m,a,f in [(DARK,.042,.308),(TEAM,.09,.131)]:
            mark('Armoured windshield',m,[p(u,t) for u,t in [(.009,a),(.308,a),(.308,f),(.009,f)]],(0,-1,1))
        if l:continue
        mark('Side pane',DARK,[(x+s*w*a,y+d*t,z+h*k) for a,t,k in
             [(.502,.584,.345),(.501,.764,.378),(.501,.764,.716),(.502,.584,.744)]],(s,0,0))
        mark('Sky glint',SILVER,[(x+s*w*a,y+d*t,z+h*k) for a,t,k in
             [(.476,.349,.571),(.476,.349,.646),(.502,.556,.746),(.502,.556,.712)]],(s,0,0))
    if not l:
        body('Glass hoop',ALLOY,x,[ring(.539,1.01,.12,1.007),ring(.575,1.01,.115,1.019)],0)
        for s in (-1,1):
            rod('Boarding rail',GOLD,(x+s*.572*w,y+.317*d,z+.163*h),
                (x+s*.58*w,y+.747*d,z+.241*h),.012,6)

def fin(code,x,y,z,d,h,w=.067,tag=True):
    l=rig.level
    # Swept leading edge with clipped peak and inset rudder.
    def profile(poly):return [(y+a*d,z+b*h) for a,b in poly]
    side('Vertical stabiliser',GREY,x,w,profile([(0,0),(.937,0),(1,.94),(.957,1),(.573,1),(.067,.183)]),.007,True)
    for s in (-1,1):
        def splash(m,poly,b):
            mark('Rudder panel',m,[(x+s*(w/2+b),j,k) for j,k in profile(poly)],(s,0,0))
        splash(TEAM,[(.518,.811),(.99,.811),(.999,.929),(.587,.929)],.002)
        if l==2:continue
        splash(GUN,[(.337,.244),(.883,.244),(.918,.748),(.49,.748),(.287,.403)],.002)
        splash(WHITE,[(.242,.482),(.477,.863),(.534,.863),(.286,.452)],.003)
        splash(IRON,[(.913,.136),(.94,.136),(.971,.767),(.942,.767)],.003)
        if tag and not l:stencil(code,x+s*(w/2+.005),y+.651*d,z+.478*h,min(h*.282,d*.19))
    if not l:box('Position light',TAIL,x,y+.877*d,z+h,.042,.082,.025,.01,.004)

def exhaust(x,y,z,r,key='Engine'):
    # Nozzle throat has a true concave section. End point y is the nozzle rim.
    marker(key,(x,y,z))
    l=rig.level
    ctr=(x,y,z)
    if l==2:
        disc('Nozzle',GUN,ctr,[(r*.91,r),(0,r*.836)],'Y',8)
        dot('Flame',TEAM,(x,y+.002,z),r*.536,'Y',6,-1)
        return
    n=10 if l else 14
    disc('Shroud',[IRON,ALLOY,DARK,ALLOY,RUB,IRON,GUN,RUB],ctr,[(1.43*r,.91*r),
        (1.11*r,1.051*r),(.937*r,1.051*r),(.076*r,.934*r),(.012*r,.883*r),
        (.022*r,.787*r),(.486*r,.673*r)],'Y',n)
    dot('Jet',ION,(x,y-.48*r,z),.626*r,'Y',n,-1)
    if l:return
    disc('Plug',[DARK,IRON,GUN,TEAM],ctr,[(.516*r,.352*r),(.35*r,.322*r),(.193*r,.162*r)],'Y',10)
    for i in range(n):
        a=2*pi*i/n
        def p(t,k,b):return x+cos(a+t)*r*k,y-r*b,z+sin(a+t)*r*k
        mark('Petal joint',GUN,[p(t,k,b) for t,k,b in [(-.025,1.03,.803),(.025,1.03,.803),
            (.042,.93,.189),(-.042,.93,.189)]],(cos(a),0,sin(a)))

def wing_id(s,a,b,front,back,z):
    # A broad stripe and a narrow one with equal edge reveals.
    for m,f,t,e in [(GUN,0,1,.0015),(TEAM,.046,.592,.0035),(TEAM,.685,.953,.0035)]:
        u=a+(b-a)*f
        v=a+(b-a)*t
        decal('Service stripes',m,s,[(u,front(u)),(v,front(v)),(v,back(v)),(u,back(u))],z+e)


def slotted(x,y,z,w,d,n=4,paint=GUN):
    """Recess, alternate dark lip and nickel vanes. Pure panel in the middle detail."""
    if rig.level==2:return
    label_top('Perforated strip',paint,x,y,z+.002,w,d,min(.018,.16*w))
    if rig.level==0:
        for j in range(n):
            v=y+((j+.5)/n-.5)*d
            box('Reed',ALLOY,x,v,z+.004,w*.77,d*.36/n,.009)

def aero_light(s,x,y,z,d=.26,w=.07):
    x*=s
    if rig.level==2:
        label_top('Light',TEAM,x,y,z,w,d)
        return
    body('Tip cap',IRON,x,[(y-d*.66,.37*w,z-.071,z-.021),(y-.26*d,w,z-.114,z),
        (y+.444*d,w,z-.096,z),(y+.62*d,.64*w,z-.081,z-.02)],.005)
    label_top('Beacon',ION,x,y,z+.002,w*.608,d*.581,.009)
    if not rig.level:
        face('Tip lamp',TAIL,x,y+.62*d+.002,z-.055,w*.406,.029,.005,False)

def canted_fin(code,s,x,y,z,d,h,angle=13,tag=True):
    rig.space=Matrix.Translation(Vector((s*x,y,z)))@Matrix.Rotation(s*radians(angle),4,'Y')
    fin(code,0,0,0,d,h,.065,tag)
    rig.space=Matrix.Identity(4)

def under_hatch(x,y,z,w,d):
    if rig.level==2:return
    def panel(m,xx,yy,zz,ww,dd,k=.018):
        if z<=.001:zz=(zz-z)*.23
        decal('Ventral plates',m,1,[(xx+a,yy+b) for a,b in octagon(ww,dd,k)],zz,-1)
    panel(GUN,x,y,z-.001,w,d)
    if not rig.level:
        panel(GREY,x,y,z-.002,w*.87,d*.906)
        panel(IRON,x,y,z-.003,w*.71,d*.72)
        panel(GOLD,x,y-.25*d,z-.004,w*.31,d*.068,0)
        for s in (-1,1):
            for t in (-.35,.35):
                dot('Panel lock',SILVER,(x+s*.297*w,y+t*d,z-.004 if z>.001 else -.00092),.011,'Z',6,-1)

def turbine(x,front,rear,z,r,marker_name,cap=WHITE):
    """A nacelle with a recessed intake, vaned fore fan and tapered exhaust."""
    l=rig.level
    span=rear-front
    y=front+span*.43
    if l==2:
        body('Jet',cap,x,[(front,1.6*r,z-.83*r,z+.81*r),(y,r*2,z-r,z+r),
              (rear-r*.45,r*1.44,z-.66*r,z+.66*r)],0)
        face('Mouth',RUB,x,front-.001,z,r*1.31,r*1.126)
    else:
        n=10 if l else 16
        body('Nacelle',DARK,x,[(front+.47*r,1.9*r,z-.934*r,z+.915*r),
             (y,2.24*r,z-r,z+r),(rear-1.07*r,1.79*r,z-.856*r,z+.82*r),
             (rear-.54*r,1.25*r,z-.5*r,z+.49*r)])
        disc('Intake lip',[GUN,ALLOY,cap,IRON,GUN,RUB,GUN],(x,front,z),
             [(-1.32*r,.996*r),(-.34*r,1.045*r),(-.08*r,r),(0,.911*r),
              (-.003*r,.748*r),(-.386*r,.634*r)],'Y',n)
        dot('Core',RUB,(x,front+.359*r,z),.63*r,'Y',n)
        disc('Cone',GREY,(x,front,z),[(-.38*r,.231*r),(-.077*r,.144*r)],'Y',8)
        dot('Cone end',SILVER,(x,front+.065*r,z),.084*r,'Y',8)
        if not l:
            for i in range(12):
                a=i*pi/6
                mark('Inlet vane',IRON if i%2 else GREY,[(x+r*q*cos(a+t),front+b*r,z+r*q*sin(a+t))
                    for q,t,b in [(.19,0,.282),(.627,.239,.292),(.63,.464,.309),(.215,.369,.329)]],(0,-1,0))
        box('Service cover',cap,x,y-.025,z+.84*r,1.581*r,span*.47,r*.557,.054,.007,True)
        wrap(x,y-.11*span,z+1.1185*r,1.531*r,span*.164,0)
        slotted(x,y+.063*span,z+1.1185*r,r*.948,.144*span)
        if not l:
            for s in (-1,1):
                rod('Tie rod',ALLOY,(x+s*r*.835,y,z+.49*r),(x+s*r*.791,rear-1.3*r,z+.331*r),r*.076)
            bolts(x,y-.11*span,z+1.1185*r,1.17*r,.221*span,.011)
    exhaust(x,rear,z,r*.879,marker_name)

def wingblade(s,stations,z,depth=.127,color=WHITE,accent=True):
    """Tapered load-bearing wing and a recessed trailing edge.
    Stations run root to tip as (span station, leading edge, trailing edge).
    """
    l=rig.level
    n=len(stations)-1
    outline=[(x,a) for x,a,b in stations]+[(x,b) for x,a,b in stations[::-1]]
    if l==2:
        deck('Airfoil',color,s,outline,z,depth)
    else:
        deck('Wing box',DARK,s,outline,z-.022,depth-.022,.007)
        for j,((x,a,b),(u,c,d)) in enumerate(zip(stations,stations[1:])):
            gap=.011 if u-x>.16 else .003
            def at(t,f,g):return f+(g-f)*(t-x)/(u-x)
            def panel(u1,u2,fo,af):
                return [(u1,at(u1,a,c)+fo),(u2,at(u2,a,c)+fo),
                        (u2,at(u2,b,d)-af),(u1,at(u1,b,d)-af)]
            # Kept separate at each kink in the sweep, including the last tip station.
            deck('Main wing panel',color,s,panel(x+gap,u-gap,.058,.033),z,.049,.004)
            deck('De-icing strip',ALLOY,s,[(x,a),(u,c),(u,c+.049),(x,a+.049)],z-.012,depth*.71,.003)
            if not l and u-x>.18:
                for r in (x+.052,u-.052):
                    for v in [at(r,a,c)+.107,at(r,b,d)-.074]:
                        dot('Quick release',IRON,(s*r,v,z+.002),.011,n=6)
                decal('Spar',IRON,s,panel(x+.041,x+.066,.092,.06),z+.001)
                decal('Spar',IRON,s,panel(u-.066,u-.041,.092,.06),z+.001)
    j=max(range(n),key=lambda k:stations[k+1][0]-stations[k][0])
    (x,a,b),(u,c,d)=stations[j:j+2]
    if accent:
        left=x+(u-x)*.411
        right=x+(u-x)*.776
        f=lambda v:a+(c-a)*(v-x)/(u-x)+.076
        g=lambda v:b+(d-b)*(v-x)/(u-x)-.052
        wing_id(s,left,right,f,g,z)
        if not l:decal('Underside code',TEAM,s,[(left,f(left)),(right,f(right)),
                 (right,g(right)),(left,g(left))],z-depth-.002,-1)

def piston(s,x,y,z,w,d,colour=GREY):
    """Control plane with bearings at the front, free space behind the hinge line."""
    l=rig.level
    shape=[(x,y),(x+w,y),(x+w+.03,y+.61*d),(x+w-.073,y+d),(x+.054,y+d),(x,y+.69*d)]
    deck('Control surface',colour,s,shape,z+.031,.062,.006)
    if l==2:return
    for u in [x+.065,x+w-.071]:
        disc('Actuator boss',IRON,(s*u,y,z),[(-.046,.049),(.046,.049)],'X',8)
        if not l:
            disc('Barrel',ALLOY,(s*u,y,z),[(-.021,.053),(.021,.053)],'X',8)
    label_top('Index stripe',TEAM,s*(x+.48*w),y+d*.536,z+.033,w*.546,d*.233)
    if not l:
        for i in (-1,1):label_top('Hinge line',GUN,s*(x+w*(.484+i*.321)),y+.647*d,z+.034,.013,.355*d)


def store(x,y,z,length,r,kind,tag='Release'):
    """Local origin at the travelling hardpoint. Separate fins, fuse and two lifting bands."""
    torp=kind=='torpedo'
    glide=kind=='glider'
    heavy=kind=='heavy'
    l=rig.level
    ctr=(x,y,z)
    marker(tag,ctr)
    n=(16,10,8)[l]
    # Flat shoulders in the barrel keep the minimum height stable across LODs.
    q=r/cos(pi/n) if n%4==0 else r
    if l==2:
        disc('Store',GREY,ctr,[(-.48*length,q*.61),(-.226*length,q),(.313*length,q),
                                (.458*length,.448*q)],'Y',8)
        disc('Nose',GOLD,ctr,[(.312*length,q),(.46*length,q*.551),(.5*length,.182*q)],'Y',8)
    else:
        # Split at the collars so the same silhouette reads under the airframe.
        disc('Body',[IRON,ALLOY,DARK,WHITE,TEAM,WHITE,GUN,GOLD,GOLD,IRON,IRON],ctr,
             [(-.48*length,q*.45),(-.32*length,q*.754),(-.285*length,q*.82),
              (-.184*length,q),(.142*length,q),(.188*length,q),(.304*length,q),
              (.323*length,.992*q),(.441*length,.743*q),(.492*length,.302*q)],'Y',n)
        disc('Fuse',DARK,ctr,[(.49*length,.315*q),(.508*length,.225*q)],'Y',8)
        dot('Pin',TAIL,(x,y-.509*length,z),q*.124,'Y',8)
        for t in [-.163,.085]:
            disc('Band',IRON,ctr,[(t*length-.012,q*1.01),(t*length+.012,q*1.01)],'Y',n)
        if torp:
            disc('Impeller shell',[ALLOY,IRON,RUB,DARK],ctr,[(-.425*length,q*.54),
                 (-.479*length,q*.615),(-.5*length,q*.515)],'Y',n)
            dot('Pump',GOLD,(x,y+.501*length,z),q*.192,'Y',8,-1)
        elif not l:
            disc('Drag collar',GOLD,ctr,[(-.445*length,.558*q),(-.471*length,.548*q)],'Y',10)
    for s in (-1,1):
        # Opposed horizontal fins always leave the doors of the heavy bay clear.
        reach=(1.24 if heavy else 1.68)*r
        u=s*x
        deck('Horizontal fin',IRON,s,[(u+.45*r,y+.219*length),(u+reach,y+.35*length),
             (u+reach,y+.477*length),(u+.385*r,y+.451*length)],z+.016,.032,.003)
        if glide:
            deck('Glide wing',WHITE,s,[(u+.41*r,y-.213*length),(u+r*2.71,y+.076*length),
                (u+r*2.67,y+.187*length),(u+.658*r,y+.044*length)],z+.03,.042,.004)
        side('Ventral fin',GOLD,x,.031,[(y+.235*length,z+s*.424*r),(y+.381*length,z+s*1.102*r),
            (y+.467*length,z+s*1.102*r),(y+.449*length,z+s*.421*r)])
        if l<2:
            if not l:
                for j in range(4):
                    dot('Service port',DARK,(x+s*r*1.008,y+(.21+j*.022)*length,z),.008,'X',6,s)

def rack(x,y,top,seat,d=.645):
    l=rig.level
    side('Pylon',DARK,x,.111,[(y-d*.444,seat),(y+d*.386,seat),
        (y+d*.568,top),(y-d*.569,top)],.007,True)
    if l==2:return
    cover('Hardpoint rail',ALLOY,x,y,seat+.021,.163,d*.912,.054,.016,.004)
    for a in (-1,1):
        box('Tie',IRON,x,y+a*d*.296,seat+.012,.21,.062,.083,.012,.005)
        face('Lock',GOLD,x,y+a*d*.296-.033,seat+.027,.153,.033)
        if not l:
            for s in (-1,1):
                dot('Ejector pin',GOLD,(x+s*.107,y+a*d*.296,seat+.01),.022,'X',8,s)


def shroud(x,y,z,r,depth,casing=GREY,sides=24):
    """Annular duct, open on both ends. Return path is the inner guide wall."""
    sides=sides if not rig.level else 14 if rig.level==1 else 10
    start=(-depth/2,.96*r)
    section=[start,(depth/2,r),(depth/2,.796*r),(-depth/2,.788*r),start]
    paints=[casing,WHITE,IRON,GUN]
    if rig.level<2:
        section=[start,(-depth*.315,r),(.291*depth,r),(.49*depth,.931*r),
                 (.5*depth,.812*r),(.362*depth,.762*r),(-.34*depth,.768*r),(-.5*depth,.793*r),start]
        paints=[IRON,casing,casing,WHITE,ALLOY,RUB,IRON,ALLOY]
    loft('Bypass ring',paints,[[(x+rr*cos(t*2*pi/sides),y+rr*sin(t*2*pi/sides),z+h)
          for t in range(sides)] for h,rr in section],caps=False)
    if rig.level==2:return
    # Fixed stator and foot beneath the swept blades.
    for j in range(3):
        a=2*pi*j/3
        rod('Stator',(ALLOY if not rig.level else IRON),(x,y,z-depth*.319),
            (x+.827*r*cos(a),y+.827*r*sin(a),z-depth*.33),.065*r,6)
    disc('Stator base',DARK,(x,y,z),[(-depth*.506,r*.222),(-.011,r*.236)],n=10)

def rotor(x,y,z,r,n=8):
    l=rig.level
    if l==2:
        disc('Rotor blur',IRON,(x,y,z),[(-.011,.93*r),(.011,.93*r)],n=8)
        dot('Cap',ALLOY,(x,y,z+.012),r*.343,n=6)
        return
    # Each blade has a pitched flat root and swept, twisted tip. Centre to blade gap retained.
    count=n if not l else 6
    for i in range(count):
        a=2*pi*i/count
        def p(radial,skew,h):return (x+r*(radial*cos(a)-skew*sin(a)),y+r*(radial*sin(a)+skew*cos(a)),z+r*h)
        if not l:
            loft('Swept fan blade',GREY if i%2 else ALLOY,
                [[p(u,t,h) for t,h in profile] for u,profile in [
                (.184,[(-.063,-.032),(.051,.011),(.051,.063),(-.063,.026)]),
                (.598,[(-.076,-.026),(.127,-.005),(.13,.037),(-.076,.016)]),
                (.961,[(.042,-.037),(.234,-.025),(.232,.006),(.046,-.001)])]])
            if not i%2:mark('Tip index',GOLD,[p(t,u,.011) for t,u in
                       [(.838,.034),(.941,.055),(.941,.206),(.844,.179)]],(0,0,1))
        else:
            mark('Blade',GREY,[p(t,u,h) for t,u,h in
                 [(.15,-.046,-.02),(.97,-.054,-.02),(.931,.268,.038),(.171,.088,.048)]],(0,0,1))
    disc('Hub',[IRON,DARK,ALLOY,GUN,GREY],(x,y,z),[(-r*.116,r*.294),(.082*r,.321*r),(.193*r,.259*r),(.224*r,.163*r)],n=12 if not l else 8)
    dot('Spindle',GUN,(x,y,z+.229*r),.131*r,n=6)
    if not l:dot('Nut',GOLD,(x,y,z+.236*r),.079*r,n=6)

def barrel(x,y,z,length,r,key):
    marker(key,(x,y-length,z))
    if rig.level==2:
        box('Tube',IRON,x,y-length*.456,z,2*r,length*1.09,2*r)
        return
    n=10 if not rig.level else 8
    disc('Tube',[DARK,ALLOY,GUN,IRON,ALLOY,IRON,GUN,RUB],(x,y,z),
        [(-.031,1.49*r),(.25*length,1.49*r),(.29*length,r),(.771*length,r),
         (.793*length,1.36*r),(.947*length,1.34*r),(length,1.162*r)],'Y',n)
    dot('Muzzle rim',SILVER,(x,y-length-.001,z),.789*r,'Y',8)
    dot('Bore',RUB,(x,y-length-.002,z),.579*r,'Y',8)
    if not rig.level:
        disc('Travel band',GOLD,(x,y,z),[(.333*length,1.063*r),(.404*length,1.063*r)],'Y',10)

