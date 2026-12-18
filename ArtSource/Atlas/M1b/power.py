"""Independent T2 and T3 stations. Readable as three chimneys or one annular hall."""
from industrial import *

def focus(unit,tier):return .687 if unit==170 else .595
def profile(unit,tier):return .817 if unit==170 else .736
def lens(unit,tier):return 71 if unit==170 else 73

# Rotor name, centre, height of the outlet rim, outer radius and handedness.
PLANTS = {
    170: [('Peak',0,.91,3.22,.901,1),('West',-1.203,-.275,2.382,.654,-1),
          ('East',1.203,-.275,2.382,.654,1)],
    171: [('WestFore',-2.061,-1.857,2.701,.743,1),('EastFore',2.061,-1.857,2.701,.743,-1),
          ('WestAft',-2.061,1.857,2.701,.743,-1),('EastAft',2.061,1.857,2.701,.743,1)]
}


def pivots(unit):
    c=unit-168
    parts=[('Foundation',None,(0,0,c)),('Upper','Foundation',(0,0,c))]
    for key,x,y,h,r,spin in PLANTS[unit]:
        parts.append((key,'Upper',(x,y,h-r*.125)))
    if unit==171:
        parts += [('Rotor','Upper',(0,.131,4.031)),('Inductor','Upper',(0,.131,3.31))]
    return parts


def build(unit,l):
    c=unit-168
    bed(c,l,unit)
    marker('Bus',(0,-.956*c,.137*c))
    part('Upper')
    if unit==170: delta(l)
    else: crown(l)
    for row in PLANTS[unit]:tower(l,*row)


def delta(l):
    plate('Machine hall',DARK,0,[(.694,3.647,-1.762,1.798,.342),
        (.984,3.647,-1.697,1.798,.342),(1.207,3.351,-1.437,1.711,.26)],.037,True)
    if l!=2:
        box('Expansion joint',GUN,0,.192,1.219,3.24,2.64,.172,.239,.027)
        box('Rear bus',GREY,0,1.44,1.314,2.571,.759,.477,.119,.036)
        lamps(0,1.843,1.345,1.41,.231,LED,True)
    # A sharp foredeck and two low fan houses under a single high flared stack.
    console(1,-1.811,1.016,1.066,.828,1.41,2)
    for s in SIGNS:
        x=1.27*s
        if l==2:
            box('Return shroud',WHITE,x,1.111,1.499,.787,1.115,.604)
            label_top('Seat',TEAM,x,1.379,1.81,.429,.431)
            continue
        box('Capacitor',IRON,x,1.104,1.372,.805,1.275,.513,.124,.032,True)
        plate('Return shroud',WHITE,x,[(1.398,.859,.539,1.776,.142),
            (1.682,.859,.539,1.776,.142),(1.811,.726,.69,1.671,.083)],.031,True)
        stripes(x,1.379,1.811,.487,.48)
        coolant(x,.933,1.811,.511,.345,.085,4)
        x=s*1.379
        plate('Switch bank',GREY,x,[(.782,.819,-1.826,-.814,.152),
            (1.171,.819,-1.826,-.814,.152),(1.379,.641,-1.495,-.826,.092)],.021)
        coolant(x,-1.241,1.376,.417,.445,.084,4)
        lamps(x,-1.843,.967,.623,.166,LED)
        box('Side heat sink',GUN,s*1.798,.372,1.061,.148,1.241,.526,.054,.026)
        label_side('Intake',RUB,s*1.879,.372,1.073,1.06,.373,.05)
        if l==0:
            for j in range(8):
                box('Gills',ALLOY,1.884*s,-.053+j*.12,1.082,.042,.054,.291)
            for dy,paint in [(0,GOLD),(.149,ALLOY)]:
                pipe([(s*1.655,.91+dy,1.544),(s*1.821,.91+dy,1.544),
                      (s*1.912,.752+dy,1.385),(s*1.912,.662+dy,.801),
                      (s*1.817,.573+dy,.706)],.047,paint)
            pipe([(1.107*s,-1.145,1.345),(1.043*s,-1.087,1.424),
                  (.745*s,-.759,1.58),(.536*s,-.335,1.827),(.419*s,.404,1.827)],.061,GOLD)
            for j in range(4):
                face('Relief',ALLOY,s*(1.211+j*.078),1.804,.898,.042,.145,front=False)
            beacon(s*1.484,1.578,1.817,.048,.197)
            warning(s*1.828,-1.193,.832,4,.064)
            label_side('Seat',TEAM,s*1.708,1.184,1.538,.563,.077)
            box('Cable shield',DARK,s*.827,-.07,1.497,.411,1.507,.483,.168,.044)
    if not l:
        box('Collector spine',IRON,0,-.155,1.598,1.039,.726,.451,.114,.029)
        coolant(0,-.354,1.82,.651,.392,.091,5)


def console(scale,y,z,run,rise,w,tier):
    l=rig.level
    aft=y+run
    deck=z+rise
    if l==2:
        side('Transformer',GREY,0,w*1.234,[(y,z-.34*scale),(y,z),(aft,deck),(aft+.176,deck),(aft+.176,z-.34*scale)])
        strike(0,y,z,run,rise,w*.603)
        for s in SIGNS:
            rake(s*w*.486,y,z+.016,aft,deck+.018,.307*scale,-s*.101*scale)
        return
    plate('Transformer cover',GREY,0,[(z-.339*scale,w,y,aft+.153,.098),
          (z,w,y,aft+.153,.098),(deck,w*.836,aft,aft+.167,.058)],.022,True)
    strike(0,y,z,run,rise,w*.603)
    lamps(0,y-.012,z-.101*scale,w*.716,.187*scale)
    for s in SIGNS:
        x=s*w*.486
        dx=-s*.101*scale
        width=.463*scale
        plate('Transformer shoulder',WHITE,x,[(z-.342*scale,width,y-.042,aft+.122,.083),
              (z+.028,width,y-.042,aft+.122,.083),
              (deck+.052,width,aft-.02,aft+.154,.048,dx)],.021,True)
        rake(x,y-.042,z+.028,aft-.02,deck+.052,.288*scale,dx)
        if not l:
            label_top('Inspection',IRON,x+dx,aft+.072,deck+.055,width*.674,.091)
            for i in range(tier):
                label_top('Level',GOLD,x+dx+(i-(tier-1)/2)*.104,aft+.072,deck+.058,.063,.06)
            for j in range(3):face('Breather',GUN,x+(j-1)*.094*scale,y-.046,z-.118*scale,.052*scale,.105*scale)


def tower(l,key,x,y,h,r,spin):
    part('Upper')
    c=(x,y,0)
    b=h-1.89*r
    n=(20,10,8)[l]
    if l==2:
        disc('Stack',[GUN,WHITE,TEAM,WHITE,IRON,GUN,GUN],c,
            [(b-.42*r,r*.915),(b+.76*r,r*.824),(b+.978*r,r*.731),
             (b+1.328*r,r*.756),(h-r*.21,r),(h-r*.122,r)],n=8)
    elif l==1:
        disc('Stack',[DARK,TAIL,IRON,WHITE,GUN,TEAM,GUN,WHITE,DARK,SILVER,GUN,GUN],c,
            [(b+t*r,k*r) for t,k in [(-.52,.861),(.148,.934),(.698,.773),(.789,.854),
             (.931,.763),(.98,.75),(1.226,.73),(1.272,.728),(1.595,.906),(1.675,1),(1.78,.995)]],n=n)
        ring('Flare',[IRON,ALLOY,SILVER,IRON],(x,y,h),
             [(.697*r,-.126*r),(1.004*r,-.136*r),(.957*r,0),(.755*r,0)],n)
        for j in range(8):
            local((x,y,b),45*j,'Z')
            mark('Gills',IRON,[(r*(.94-.155*t),u*r,r*(.148+.55*t)) for u,t in
                 [(-.143,0),(.143,0),(.143,1),(-.143,1)]],(1,0,.3))
    else:
        disc('Collector',[IRON,DARK,ALLOY,DARK,GUN],c,
            [(b-.521*r,.827*r),(b-.139*r,r),(b+.083*r,r),(b+.142*r,.866*r)],n=n)
        disc('Heater',[GUN,TAIL,DARK,GUN,GUN],c,
            [(b+.119*r,.789*r),(b+.227*r,.804*r),(b+.69*r,.664*r),(b+.831*r,.629*r)],n=n)
        for i in range(n):
            local((x,y,b),i*360/n,'Z')
            cross('Heat exchanger',IRON,0,r*.142,
                  [(r*u,r*v) for u,v in [(.735,.058),(.961,.058),(.768,.781),(.576,.781)]],.007)
            if not l:
                mark('Edge',ALLOY,[(r*(.963-.193*t),r*u,r*(.058+.723*t))
                     for u,t in [(-.031,.146),(.031,.146),(.031,.892),(-.031,.892)]],(1,0,.32))
        part('Upper')
        disc('Abutment',[DARK,IRON,ALLOY,DARK,GUN,GUN],c,[(b+a*r,k*r) for a,k in
             [(.678,.767),(.711,.872),(.763,.872),(.807,.829),(.866,.795)]],n=n)
        disc('Cooling tower',[WHITE,WHITE,WHITE,GREY,IRON,GUN],c,[(b+t*r,k*r) for t,k in
             [(.771,.843),(.984,.733),(1.272,.695),(1.587,.894),(1.679,.958)]],n=n)
        disc('Livery',[GUN,TEAM,GUN,TEAM,GUN,GUN,GUN],c,[(b+t*r,k*r) for t,k in
             [(.937,.776),(.981,.761),(1.102,.746),(1.148,.741),(1.229,.736),(1.273,.735)]],n=n)
        disc('Lip',[DARK,GUN,IRON,GUN],c,[(h-.277*r,.916*r),(h-.203*r,r),(h-.119*r,r)],n=n)
        ring('Flare',[IRON,ALLOY,SILVER,IRON],(x,y,h),
             [(.694*r,-.127*r),(1.004*r,-.136*r),(.957*r,0),(.755*r,0)],n)
        if not l:
            for j in range(10):
                a=j*pi/5
                dot('Counterbore',IRON,(x+.868*r*cos(a),y+.868*r*sin(a),h+.004),r*.036,n=6)
            for j in range(4):
                local((x,y,b),90*j,'Z')
                for i in (-1,0,1):
                    mark('Louvre',GUN,[(r*(.694+.198*t),r*(u+i*.132),r*(1.272+.315*t))
                         for u,t in [(-.033,.23),(.033,.23),(.033,.83),(-.033,.83)]],(1,0,1))
    part(key)
    impeller(x,y,h-r*(.125 if l!=2 else .099),r*(.739 if l!=2 else .875),10,spin<0)
    marker('Exhaust'+key,(x,y,h+.037))
    part('Upper')


def crown(l):
    # The condenser ring rises above a square switchyard. A deep shadow joint
    # under the four porcelain clamps separates the hall from the corner stacks.
    plate('Switchyard',DARK,0,[(1.029,5.476,-2.632,2.688,.379),
        (1.293,5.476,-2.519,2.688,.379),(1.492,5.091,-2.208,2.559,.389)],.046,True)
    console(1.399,-2.786,1.439,1.133,1.031,1.993,3)
    for s in SIGNS:
        x=s*2.213
        if l==2:
            box('Outboard breaker',WHITE,x,0,1.733,1.111,1.871,.904)
            label_top('Seat',TEAM,x,0,2.191,.991,.687)
            label_side('Seat',TEAM,s*2.775,0,1.901,.687,.567)
            continue
        plate('Outboard breaker',WHITE,x,[(1.272,1.182,-.954,.954,.161),
              (1.8835,1.182,-.954,.954,.161),(2.171,.823,-.837,.837,.127,-s*.108)],.039,True)
        wrap(s*2.389,0,2.171,.83,.697,.517,.2875)
        if l!=2:
            for t in SIGNS:
                coolant(x-s*.097,t*.581,2.172,.556,.336,.109,4)
                box('Service cover',GREY,s*1.873,t*1.713,1.361,1.727,1.82,.483,.267,.035)
                box('Clamping plate',IRON,s*1.937,t*1.738,1.573,1.531,1.519,.261,.228,.029)
                if not l:
                    label_side('Inspection',IRON,s*2.809,t*.591,1.636,.322,.239,.043)
                    for j in range(3):
                        label_side('Air relief',SILVER,s*2.816,t*.591,1.563+j*.071,.239,.032)
                    warning(s*2.744,t*1.627,1.201,6,.101)
                    if t<0:lamps(s*1.994,-2.636,1.366,.841,.219,LED)
                    pipe([(s*2.38,t*.829,1.743),(s*2.668,t*1.037,1.693),
                          (s*2.747,t*1.208,1.469),(s*2.618,t*1.462,1.428)],.073,GOLD)
                    dot('Inspection cap',IRON,(s*1.318,t*2.392,1.609),.154,n=8)
                    dot('Service',GOLD,(s*1.318,t*2.392,1.611),.093,n=6)
            box('Armoured return',GREY,s*.587,2.191,1.71,1.106,1.071,1.019,.173,.03)
            coolant(.578*s,2.314,2.213,.732,.527,.114,6)
            lamps(.591*s,2.743,1.896,.747,.181,LED,True)
            if not l:
                pipe([(s*1.298,-2.435,1.601),(s*1.005,-2.218,1.943),
                      (s*1.032,-1.687,2.122),(s*.861,-1.117,2.231)],.068,ALLOY)
                beacon(.955*s,2.457,2.221,.063,.264)
                for j in range(3):
                    face('Pressure vent',IRON,s*.591,2.731,1.366+.112*j,.632,.057,front=False)
    c=(0,.131,0)
    n=(32,16,10)[l]
    if l==2:
        disc('Drum',[IRON,GOLD,GUN,WHITE,TEAM,WHITE,DARK,GUN,GUN],c,
             [(1.262,1.75),(2.352,1.583),(2.96,1.279),(3.493,1.285),(3.597,1.517),
              (3.761,1.527),(3.92,1.649),(4.012,1.623)],n=12)
    else:
        disc('Drum',[DARK,IRON,GREY,IRON,GUN,GUN],c,[(1.311,1.89),(1.747,1.82),
            (1.936,1.782),(2.17,1.625),(2.31,1.625)],n=n)
        disc('Hot core',[DARK,TAIL,GUN,IRON,TAIL,GUN,GUN],c,
             [(2.133,1.479),(2.269,1.48),(2.712,1.322),(2.785,1.292),
              (3.241,1.283),(3.5,1.428)],n=n)
        ring('Condenser band',[GUN,SILVER,DARK,IRON],c,
             [(1.198,2.703),(1.492,2.703),(1.45,2.863),(1.199,2.863)],n)
        for j in range(n):
            local(c,360*j/n,'Z')
            cross('Collector slats',IRON,0,.158 if not l else .233,
                  [(1.342,2.196),(1.69,2.196),(1.444,2.792),(1.261,2.792)],.016)
            if not l:
                mark('Collector fillet',ALLOY,[(1.692-.246*t,u,2.196+.596*t)
                     for u,t in [(-.032,.141),(.032,.141),(.032,.843),(-.032,.843)]],(1,0,.42))
        part('Upper')
        disc('Diverter',[WHITE,TEAM,GUN,TEAM,WHITE,IRON,DARK,GUN,GUN],c,
             [(3.409,1.364),(3.555,1.541),(3.691,1.561),(3.75,1.571),
              (3.833,1.59),(3.963,1.707),(4.023,1.673),(4.035,1.273)],n=n)
        ring('Top sill',[IRON,DARK,ALLOY,DARK,GUN],c,
             [(1.283,4.011),(1.627,4.011),(1.621,4.116),(1.557,4.171),(1.321,4.171)],n)
    # Four fixed clamps rise beside the moving induction drum.
    for a in range(4):
        local(c,45+90*a,'Z')
        if l==2:
            cross('Yoke',WHITE,0,.728,[(1.478,1.735),(1.929,1.733),(1.696,4.242),
                  (1.322,4.242),(1.322,4.069),(1.503,3.827)])
            label_top('Seat',TEAM,1.499,0,4.252,.313,.514)
            continue
        cross('Clamp heel',GUN,0,.666,[(1.496,1.501),(1.947,1.496),(1.681,3.681),(1.496,3.719)],.048,True)
        cross('Yoke',WHITE,0,.736,[(1.414,1.799),(1.966,1.789),
              (1.863,2.752),(1.829,3.782),(1.684,4.242),(1.321,4.242),
              (1.321,4.074),(1.573,3.984)],.036,True)
        stripes(1.495,0,4.242,.323,.545,True)
        if l!=2:
            cross('Anvil',DARK,0,.544,[(1.69,2.334),(1.964,2.334),(1.903,3.63),(1.717,3.63)],.026)
            for y in (-.103,.103):
                mark('Live rail',TAIL,[(1.969-.061*t,y+u,2.334+1.296*t)
                     for u,t in [(-.044,.092),(.044,.092),(.044,.897),(-.044,.897)]],(1,0,.045))
            for j in range(5 if not l else 2):
                angle=(j-2)*.193 if not l else (j-.5)*.603
                dot('Lock',GUN,(1.437*cos(angle+pi/4),1.437*sin(angle+pi/4),4.176),.043,n=6)
    part('Inductor')
    ring('Inductor',[GUN,GREY,DARK,IRON],c,[(1.217,2.971),(1.389,2.971),(1.39,3.32),(1.217,3.32)],n)
    for j in range(16 if not l else 8):
        local(c,360*j/(16 if not l else 8),'Z')
        if not l:
            box('Rotating shoe',IRON,1.382,0,3.144,.121,.317,.353,.036,.016)
        label_side('Coil',GOLD,1.446 if not l else 1.402,0,3.14,.213 if not l else .44,.228)
    part('Inductor')
    marker('Phase',(1.452,.131,3.148))
    part('Rotor')
    impeller(0,.131,4.041,1.286,14,True)
    marker('CrownVent',(0,.131,4.276))


def pose(unit):
    for key,x,y,h,r,spin in PLANTS[unit]:rig.mounts[0,key].rotation_euler.z=spin*1.43
    if unit==171:
        rig.mounts[0,'Rotor'].rotation_euler.z=-1.29
        rig.mounts[0,'Inductor'].rotation_euler.z=.52
