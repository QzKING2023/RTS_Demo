"""174 · T3 Mass Fabricator. A captive billet rising between split induction dies."""
from industrial import *

def focus(unit,tier):return .641
def profile(unit,tier):return .741
def lens(unit,tier):return 73

def pivots(unit):
    return [('Foundation',None,(0,0,2)),('Upper','Foundation',(0,0,2)),
            ('Collet','Upper',(0,0,1.402)),('Lift','Upper',(0,0,1.589)),
            ('DieL','Upper',(-1.212,0,2.255)),('DieR','Upper',(1.212,0,2.255))]


def build(unit,l):
    bed(2,l,unit)
    marker('Power',(0,1.849,.379))
    part('Upper')
    if l==2:
        tactical()
        return
    box('Skid',DARK,0,0,.831,3.567,3.639,.346,.362,.052,True)
    plate('Conversion plinth',GREY,0,[(.964,2.822,-1.637,1.633,.369),
             (1.093,2.78,-1.566,1.582,.339),(1.24,2.466,-1.348,1.352,.324)],.032)
    n=(28,14,10)[l]
    origin=(0,0,0)
    disc('Chamber',[GUN,ALLOY,IRON,DARK,GUN],origin,
         [(1.012,1.316),(1.132,1.34),(1.198,1.34),(1.288,1.271)],n=n)
    if l!=2:
        ring('Crucible',[IRON,ALLOY,WHITE,IRON,GUN],origin,
             [(1.075,1.229),(1.273,1.229),(1.273,1.301),(1.217,1.391),(1.073,1.391)],n)
    for t in SIGNS:
        lamps(0,t*1.812,.844,1.197,.224,ION,t>0)
        if l!=2:
            box('Feed port',IRON,0,1.522*t,1.071,1.086,.358,.285,.057,.018)
            label_top('Hatch',DARK,0,1.515*t,1.217,.846,.261,.032)
            if t<0:
                for s in SIGNS:
                    mark('Out',CHALK,[(s*u,-1.544+v,1.221) for u,v in
                      [(0,-.071),(.283,.051),(.283,.121),(0,.026)]],(0,0,1))
                hazard(0,-1.706,1.095,.837,.086,8)
            else:
                badge(0,1.382,1.221,1.64,1.221,.557)
            if not l:
                for j in range(7):
                    a=(j-3)*.171
                    dot('Lock',GUN,(1.156*sin(a),t*1.156*cos(a),1.396),.03,n=6)
        for s in SIGNS:
            x=s*1.228
            plate('Ballast',DARK,x,[(.767,1.105,t*1.253-.544,t*1.253+.544,.171),
                (1.218,1.105,t*1.253-.544,t*1.253+.544,.171),
                (1.372,.887,t*1.204-.444,t*1.204+.444,.119)],.035,True)
            if l==2:
                label_top('Seat',TEAM,x,t*1.314,1.377,.579,.392)
                continue
            box('Hatch',ALLOY,x,t*1.229,1.401,.805,.734,.154,.106,.027)
            coolant(x,t*1.241,1.475,.603,.516,.131,5)
            cover('Door',GREY,x,t*1.799,1.011,.789,.079,.341,.052,.018)
            face('Terminal',GUN,x,t*1.842,1.022,.57,.239,.032,t<0)
            face('Level',TEAM,x,t*1.846,1.022,.448,.069,.009,t<0)
            if not l:
                for j in range(3):
                    dot('Stud',GUN,(x+(j-1)*.166,t*1.531,1.482),.022,n=6)
                label_side('Heat sink',IRON,1.784*s,1.308*t,1.022,.557,.317,.044)
                for j in range(4):label_side('Nickel',ALLOY,1.79*s,1.293*t+.121*(j-1.5),1.018,.062,.239)
                pipe([(1.607*s,1.241*t,1.225),(1.87*s,1.122*t,1.278),
                      (1.87*s,.837*t,1.892),(1.601*s,.673*t,2.044)],.064,GOLD)
    for s in SIGNS:
        upright(s,l)
    part('Collet')
    ring('Induction band',[IRON,TAIL,IRON,DARK],origin,
         [(.729,1.249),(.992,1.249),(.992,1.574),(.729,1.574)],n)
    if l!=2:
        ring('Anvil ring',[DARK,ALLOY,IRON,GUN],origin,
             [(.713,1.543),(1.035,1.543),(1.041,1.61),(.713,1.61)],n)
    for j in range((16,10,6)[l]):
        local(origin,j*360/(16,10,6)[l],'Z')
        if l!=2:
            box('Coil guard',GUN,.97,0,1.467,.135,.165,.284,.033,.011)
        label_top('Warning band',GOLD,.872,0,1.618 if l!=2 else 1.578,.194,.109)
    part('Collet')
    marker('Charge',(0,-1.051,1.435))
    part('Lift')
    disc('Hydraulic table',[GUN,DARK,SILVER,GREY,GUN,IRON],origin,
         [(.981,.584),(1.373,.588),(1.558,.579),(1.611,.691),(1.671,.686)],n=(16,12,8)[l])
    # An embossed, cut-corner ingot sits on the moving table in every detail.
    box('Billet',WHITE,0,0,2.112,.894,.894,.892,.098,.048,True)
    for t in SIGNS:
        if l!=2:
            face('Panel',ALLOY,0,t*.451,2.117,.619,.661,.073,t<0)
            for j in range(3):face('Ingot stamp',IRON,(j-1)*.134,t*.457,2.117,.078,.303,.019,t<0)
            for z in (1.847,2.373):
                label_side('Grip',DARK,.45*t,0,z,.46,.091)
    label_top('Emboss',GUN,0,0,2.562,.683,.683,.085)
    ingot(0,0,2.568,.529)
    marker('Output',(0,0,2.577))


def upright(s,l):
    part('Upper')
    x=s*1.531
    cross('Trestle',IRON,0,1.461,[(s*a,b) for a,b in
        [(1.127,.834),(1.852,.828),(1.852,1.526),(1.716,2.804),
         (1.281,2.804),(1.148,2.151)]],.047,True)
    for t in SIGNS:
        plate('Riser',WHITE,x,[(1.063,.693,t*.644-.296,t*.644+.296,.076),
              (1.637,.689,t*.649-.241,t*.649+.241,.068),
              (2.679,.566,t*.571-.202,t*.571+.202,.063,-s*.137)],.032,True)
        for off,w,paint,d in [(0,.438,IRON,.004),(-.086,.209,TEAM,.009),(.123,.128,TEAM,.009)]:
            mark('Band',paint,[(x+off+u*w-s*.137*v,t*(.89-.117*v+d),1.637+v*1.042)
                  for u,v in [(-.5,0),(.5,0),(.5,.951),(-.5,.951)]],(0,t,1))
        if not l:
            rod('Socket',GUN,(s*1.277,t*.666,1.364),(s*1.107,t*.661,1.896),.103)
            rod('Guide',SILVER,(s*1.107,t*.661,1.829),(s*1.068,t*.561,2.477),.065)
            rod('Shoulder',ALLOY,(s*1.065,t*.562,2.33),(s*1.131,t*.562,2.637),.092)
    if l!=2:
        # The housing follows the slope of the outer frame.
        for w,paint,d in [(1.003,DARK,.018),(.862,GUN,.028)]:
            mark('Control panel',paint,[(s*(1.863-.136*v+d),u*w,1.548+v*1.251)
                 for u,v in [(-.5,.077),(.5,.077),(.5,.806),(-.5,.806)]],(s,0,.121))
        for j in range(6):
            a=.176+j*.111
            mark('Power bar',TAIL,[(s*(1.901-.136*(v+a)),u,1.548+(a+v)*1.251)
                for u,v in [(-.317,-.021),(.317,-.021),(.317,.021),(-.317,.021)]],(s,0,.12))
        if not l:
            for t in SIGNS:
                pipe([(1.655*s,.318*t,1.111),(1.902*s,.371*t,1.168),
                      (1.902*s,.371*t,1.47),(1.787*s,.371*t,1.628)],.053,ALLOY)
    box('Slide hood',WHITE,s*1.466,0,2.749,.813,1.604,.348,.175,.048,True)
    stripes(s*1.486,0,2.923,.567,1.204)
    if not l:
        rivets(s*1.476,0,2.929,.644,1.107,.034)
        slits(s*1.473,.681,2.925,.411,.141,2)
        slits(s*1.473,-.681,2.925,.411,.141,2)
    part('DieL' if s<0 else 'DieR')
    for t in SIGNS:
        disc('Slide',SILVER,(0,t*.277,2.289),[(s*.724,.133),(s*1.519,.133)],'X',n=8)
        if l!=2:
            disc('Collar',GUN,(0,t*.277,2.289),[(s*.904,.185),(s*1.069,.185)],'X',n=10)
    cross('Jaw',DARK,0,1.009,[(s*u,v) for u,v in
          [(.684,1.894),(.858,1.962),(.943,2.415),(.893,2.665),(.686,2.665)]],.037,True)
    box('Contact',TAIL,s*.653,0,2.261,.101,.812,.65,.042,.009)
    if l!=2:
        for j in range(4):
            label_top('Notch',GOLD,s*.786,(j-1.5)*.187,2.67,.112,.068)
    marker('DieContact'+('L' if s<0 else 'R'),(s*.602,0,2.258))


def tactical():
    box('Skid',DARK,0,0,.934,3.644,3.573,.531,.36)
    for s in SIGNS:
        cross('Trestle',WHITE,0,1.526,[(s*u,v) for u,v in
            [(1.104,1.041),(1.891,1.041),(1.818,2.921),(1.088,2.921)]])
        label_top('Ribbon',TEAM,s*1.462,0,2.927,.58,1.148)
        for t in SIGNS:
            face('Seat',TEAM,s*1.451,.771*t,2.19,.416,1.044,front=t<0)
            box('Cooler',GREY,s*1.211,1.25*t,1.344,.913,.813,.402)
    part('Collet')
    disc('Coil',[TAIL,IRON,GUN,GUN],(0,0,0),[(1.15,1.075),(1.521,1.043),(1.615,1.043)],n=12)
    for j in range(8):
        local((0,0,0),45*j,'Z')
        label_top('Live',GOLD,.864,0,1.622,.247,.245)
    part('Collet')
    marker('Charge',(0,-1.051,1.435))
    part('Lift')
    disc('Table',GUN,(0,0,0),[(1.312,.599),(1.659,.681)],n=8)
    box('Billet',WHITE,0,0,2.108,.883,.883,.916,.083)
    label_top('Emboss',GUN,0,0,2.572,.706,.706)
    ingot(0,0,2.578,.566)
    marker('Output',(0,0,2.577))
    for s in SIGNS:
        part('DieL' if s<0 else 'DieR')
        box('Slide',IRON,s*1.079,0,2.289,.628,.499,.392)
        box('Jaw',GUN,s*.806,0,2.268,.293,1.022,.79)
        box('Hotplate',TAIL,s*.646,0,2.262,.098,.856,.68)
        marker('DieContact'+('L' if s<0 else 'R'),(s*.602,0,2.258))


def pose(unit):
    rig.mounts[0,'Lift'].location.z+=.098
    rig.mounts[0,'Collet'].rotation_euler.z=.612
    rig.mounts[0,'DieL'].location.x+=.07
    rig.mounts[0,'DieR'].location.x-=.07
