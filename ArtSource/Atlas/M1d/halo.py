"""166/167. Open segmented halo with an inner luminous rotor held by two cast shoulders."""
from castings import *

TILT=59
def size(t):return (1.283,.785,.509) if t==2 else (1.43,.9,.55)
def pivots(t):
    z,_,_=size(t)
    return ROOTS+[('Halo','Upper',(0,0,z)),('Beacon','Halo',(0,0,z))]

def sector(name,paint,mid,span,lo,hi,back,front,bevel=0):
    def points(a):
        return [(r*cos(a),r*sin(a),z) for r,z in ((lo,back),(hi,back),(hi,front),(lo,front))]
    loft(name,paint,[points(mid-span/2),points(mid+span/2)],bevel,True)

def panel(t,l):
    # A shield-shaped enamel inlay on the inclined front face, legible with power off.
    local((0,-.921,.428),46)
    scale=1.09 if t==3 else 1
    box('Sigil base',GREY,0,.208,0,.526*scale,.465,.046,.048,.012)
    outline=[(-.174,.34),(0,.399),(.174,.34),(.153,.183),(.089,.103),(0,.044),(-.089,.103),(-.153,.183)]
    for factor,z,c in ((1,.027,GUN),(.839,.03,WHITE),(.653,.033,TEAM)):
        mark('Shield',c,[(x*scale*factor,.226+(y-.226)*factor,z) for x,y in outline],(0,0,1))
    if not l:
        mark('Facet',ALLOY,[(x*scale*.65,.226+(y-.226)*.65,.035) for x,y in outline[1:6]],(0,0,1))
        rivets(0,.21,.026,.431*scale,.364,.013)
    local((0,0,0))

def build(code,t,l):
    big=t==3
    z,r,aperture=size(t)
    plinth(code,l,t)
    part('Upper')
    plate('Skirt',[GUN,DARK,IRON,GREY],0,[(.257,1.844,-.931,.905,.217),
        (.392,1.818,-.916,.905,.217),(.561,1.631,-.662,.791,.217)],.014,True)
    box('Sill',IRON,0,-.884,.376,1.451,.128,.125,.053,.01)
    if l!=2:
        face('Lamp socket',RUB,0,-.952,.373,.662,.056,.013)
        face('Bar',SILVER,0,-.955,.373,.523,.019)
        for s in SIGNS:
            hazard(.506*s,-.954,.376,.264,.055,4)
    for s in SIGNS:
        x=s*.642
        plate('Abutment',[DARK,ALLOY,GUN,DARK],x,[(.404,.576,-.837,.529,.092),
            (.617,.547,-.759,.431,.095),(.845,.411,-.344,.279,.076)],.021,True)
        plate('Mantle',[GREY,WHITE,IRON,WHITE],x,[(.493,.507,-.875,.102,.069),
            (.614,.497,-.848,.09,.067),(.836,.446,-.431,.076,.064)],.015,True)
        rake(x,-.831,.623,-.447,.828,.277)
        if l!=2:
            face('Slot',GUN,x,-.867,.555,.301,.058,.011)
            face('Lamp',SILVER,x,-.871,.555,.214,.023)
            label_side('Gusset',DARK,s*.918,-.494,.523,.381,.123,.011)
            if not l:
                for j in range(5):
                    label_side('Louvre',ALLOY,s*.921,-.495+(j-2)*.065,.522,.032,.079)
        # Tall cheeks stay outside the projected clearance disc of the rotor.
        x=s*(.756 if big else .704)
        top=z+.13 if big else z-.043
        plate('Stanchion',IRON,x,[(.52,.371,-.346,.363,.086),
            (top-.232,.323,-.213,.222,.053),(top,.276,-.163,.173,.054)],.01,True)
        plate('Socket',[DARK,WHITE,GUN,WHITE],x,[(top-.42,.358,-.331,.285,.082),
            (top-.206,.37,-.277,.272,.072),(top+.035,.328,-.179,.189,.068)],.014,True)
        if l!=2:
            dial((abs(x)+.18)*s,-.014,top-.178,.153)
            rake(x,-.273,top-.198,-.185,top+.02,.216)
        stripes(x,.001,top+.035,.175,.286)
        if big:
            plate('Rear pod',GREY,s*.591,[(.404,.53,.374,.89,.108),(.688,.512,.354,.873,.109),
                (.817,.461,.43,.834,.105)],.014,True)
            if l!=2: impeller(s*.591,.629,.823,.188,8,s<0)
            else: dot('Fan',GUN,(s*.591,.629,.821),.172,n=8)
        elif l!=2:
            box('Heel',GREY,s*.567,.62,.591,.438,.368,.146,.04,.014)
            coolant(s*.567,.628,.658,.329,.252,.061)
    plate('Badge plinth',[IRON,GREY,IRON,DARK],0,[(.309,.764,-.926,-.409,.071),
        (.428,.752,-.919,-.386,.071),(.797,.628,-.564,-.321,.046)],.012,True)
    panel(t,l)
    if l!=2:
        pips(t,0,-.495,.798,.293,.081)
        box('Rear bar',GREY,0,.699,.613,.662,.375,.195,.061,.014)
        label_top('Nameplate',IRON,0,.692,.714,.491,.269,.036)
        badge(0,.576,.715,.804,.715,.37)
        if not l:
            for i in range(6):
                face('Fin',DARK,(i-2.5)*.088,.89,.613,.042,.104,front=False)
    marker('Deck',(0,0,.797))
    local((0,0,z),TILT)
    n=(32 if big else 24) if l==0 else (20 if l==1 else 16)
    # The inner edge is a regular polygon; leave room for every rotational phase.
    inner=aperture+.037
    ring('Rim',[GREY,IRON,DARK,IRON],(0,0,0),
         [(inner,-.108),(r,-.108),(r,.108),(inner,.108)],n)
    sections=16 if big else 12
    if l==2:
        ring('Outer frame',[GREY,WHITE,WHITE,ALLOY],(0,0,0),
             [(inner+.027,-.125),(r+.024,-.125),(r+.024,.126),(inner+.027,.126)],n)
    else:
        ring('Border',[GUN,SILVER,ALLOY,IRON],(0,0,0),
             [(inner,-.119),(inner+.04,-.119),(inner+.04,.122),(inner,.122)],n)
        for j in range(sections):
            a=2*pi*j/sections
            segment=2*pi/sections
            if j in (0,sections//2):continue
            sector('Ceramic tile',WHITE if j%4 else ALLOY,a,segment*.922,
                   inner+.049,r+.022,-.124,.131,.012)
            if not l:
                for h in (-.306,.306):
                    dot('Inset',GREY,((r-.028)*cos(a+h*segment),(r-.028)*sin(a+h*segment),.133),.011,n=6)
            if j%2:
                sector('Inlay',GUN,a,segment*.483,inner+.067,r-.021,.132,.135)
                sector('Identity',TEAM,a,segment*.336,inner+.076,r-.028,.136,.139)
            elif big:
                sector('Copper',GOLD,a,segment*.257,inner+.071,r-.053,.132,.135)
    if big:
        for sign in SIGNS:
            for k in SIGNS:
                a=pi/2+k*.777 if sign>0 else 3*pi/2+k*.777
                sector('Brace',DARK,a,.296,r-.039,r+.073,-.162,.164,.011)
                sector('Band',TEAM,a,.216,r-.016,r+.056,.165,.17)
    marker('Crest',(0,r+.039,0))
    part('Halo')
    local((0,0,z),TILT)
    ring('Inner track',[GUN,DARK,ALLOY,IRON],(0,0,0),[(aperture-.083,-.093),
         (aperture,-.093),(aperture,.093),(aperture-.083,.093)],n)
    for j in range(t*2):
        a=j*pi/t
        sector('Tick',GOLD,a,.163,aperture-.087,aperture+.005,-.104,.104)
    part('Beacon')
    local((0,0,z),TILT)
    # Off state hides this inlay alone. All supporting rim meshes remain present.
    for j in range(t*2):
        a=(j+.5)*pi/t
        span=pi/t-.211
        steps=6 if l==0 else 4
        for i in range(steps):
            sector('Flux',ION,a+span*((i+.5)/steps-.5),span/steps*.973,
                   aperture-.094,aperture-.024,-.098,.101)
        sector('Spark',LED,a,.125,aperture-.089,aperture-.033,.102,.106)
    marker('Glow',(0,aperture-.046,.106))
