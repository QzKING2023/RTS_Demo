"""Sealed power units. Shared hardware uses the Atlas shoulder stripes, dark core and ceramic skin."""
from airframe import *

def spar(name,paint,x,stations):
    """Low-detail closed loft for the load-bearing structure at tactical range."""
    return loft(name,paint,[[(x+u*w,y,z) for u,z in [(-.5,a),(.5,a),(.5,b),(-.5,b)]]
        for y,w,a,b in stations])

def sight(x,front,z,w,h,k='Optics',twin=True):
    # Black optical band around one central aperture or two offset apertures.
    l=rig.level
    cover(k,RUB,x,front+.06,z,w,.126,h,min(w,h)*.23 if l!=2 else 0,.005,True)
    if l!=2:
        face('Window recess',IRON,x,front-.004,z,w*.903,h*.795,h*.172)
        face('Optical glass',GUN,x,front-.006,z,w*.858,h*.695,h*.122)
    if twin:
        for s in (-1,1):
            face('Coupled aperture',ION,x+s*.207*w,front-.009,z,w*.378,h*.296,h*.051 if l!=2 else 0)
    else:
        face('Aperture',ION,x,front-.009,z,w*.772,h*.316,h*.052 if l!=2 else 0)
    if l==0:
        for s in (-1,1):
            dot('Laser',LED,(x+s*.291*w,front-.011,z),h*.089,'Y',8)
            face('Inset',SILVER,x+s*.35*w,front-.008,z+.249*h,.11*w,.041*h)
    if l==2:return
    face('Optical underline',TEAM,x,front-.008,z-.313*h,w*.399,.064*h)

def slot(x,back,z,w,h,key=None):
    """Positive Y exhaust: an inset throat between two opposed ceramic lips."""
    if key:marker(key,(x,back,z))
    l=rig.level
    if l==2:
        cover('Vector outlet',IRON,x,back-.092,z,w,.184,h,0)
        face('Jet',ION,x,back+.002,z,w*.767,h*.419,0,False)
        return
    cs=[(-1,1,.94),(-.78,1.043,1.066),(-.626,1.045,1.05),(-.02,.94,.778),
        (0,.9,.653),(-.008,.812,.427),(-.141,.744,.384)]
    loft('Ceramic exhaust',[GUN,ALLOY,IRON,ALLOY,DARK,RUB],
        [[(x+u,back+d*h,z+v) for u,v in octagon(w*a,h*b,h*b*.201)] for d,a,b in cs],
        caps=False)
    face('Throat',ION,x,back-.129*h,z,w*.747,h*.387,h*.067,False)
    if not l:
        face('Core exhaust',LED,x,back-.121*h,z,w*.588,h*.139,h*.033,False)
        for t in (-.219,.219):
            box('Vector fin',GUN,x+t*w,back-.061*h,z,.013,.157*h,h*.639,0,.002)
        for s in (-1,1):
            label_top('Linear index',GOLD,x+s*.39*w,back-.701*h,z+.536*h,.036*w,.113*h)

def spine(x,y,z,w,d,n=5):
    l=rig.level
    if l==2:
        label_top('Power strip',TEAM,x,y,z+.002,w*.8,d)
        return
    box('Armoured saddle',IRON,x,y,z+.021,w,d,.059,.041,.006)
    label_top('Channel',RUB,x,y,z+.052,w*.836,d*.945,.029)
    label_top('Power rail',ION,x,y,z+.054,w*.37,d*.893,.023)
    for s in (-1,1):
        if not l:
            box('Bus rail',ALLOY,x+s*.436*w,y,z+.053,w*.05,d*.84,.018)
            label_top('Coolant',TEAM,x+s*.311*w,y,z+.054,w*.067,d*.787)
    for j in range(n):
        v=y+((j+.5)/n-.5)*d*.813
        cover('Armour bridge',SILVER if j not in (0,n-1) else GREY,x,v,z+.066,w*.832,d*.565/n,.048,.012 if not l else 0,.003)
        if not l:
            label_top('Step',GUN,x,v,z+.091,w*.42,d*.181/n)
            if j==0 or j==n-1:
                for s in (-1,1):label_top('Marker',GOLD,x+s*w*.315,v,z+.091,w*.12,d*.313/n)

def short_fin(s,x,y,z,dy,h,cant=28):
    l=rig.level
    local((s*x,y,z),s*cant,'Y')
    poly=[(0,0),(.54*dy,h),(dy,h),(dy*.855,0)]
    side('Stabilator',IRON,0,.063,poly,.005,True)
    for a in (-1,1):
        def apply(m,points,offset):
            mark('Stabilator ID',m,[(a*(.0315+offset),t*dy,j*h) for t,j in points],(a,0,0))
        if l!=2:
            apply(WHITE,[(.144,.138),(.425,.668),(.899,.668),(.824,.138)],.002)
            apply(DARK,[(.576,.159),(.671,.608),(.859,.608),(.795,.159)],.004)
        apply(TEAM,[(.453,.734),(.556,.924),(.958,.924),(.929,.734)],.002)
    if not l:box('Formation light',TAIL,0,dy*.728,h,.038,dy*.272,.017,.006)
    rig.space=Matrix.Identity(4)

def rail(s,a,b,c,d,width,z,paint=ION):
    """An embossed light or stripe traced between two points of a panel."""
    dx,dy=c-a,d-b
    inv=width*.5/hypot(dx,dy)
    tx,ty=dy*inv,-dx*inv
    decal('Embedded rail',paint,s,[(a-tx,b-ty),(c-tx,d-ty),(c+tx,d+ty),(a+tx,b+ty)],z)


def thrust_unit(key,s,x,y,z,w,d,angle):
    """Sealed tilting nacelle. Variable width and chord, constant axial pivot."""
    part('Hull')
    u=s*x
    l=rig.level
    # Attach from inside to a trunnion on the nacelle. No link crosses the nozzle arc.
    if not l:
        disc('Fixed spindle',ALLOY,(u,y,z),[(-s*(w*.5+.152),.078),(-s*(w*.5-.03),.082)],'X',12 if not l else 8)
        disc('Cable collar',IRON,(u,y,z),[(-s*(w*.5+.077),.117),(-s*(w*.5+.029),.119)],'X',10)
    else:box('Pin',GUN,s*(x-w*.5-.06),y,z,.18,.132,.132)
    part('Vector'+key)
    local((u,y,z),-angle,'X')
    # The engine skin is watertight at the leading end. Cooling is through flush plates.
    h=w*.794
    marker('Thrust'+key,(0,.513*d,0))
    if l==2:
        loft('Closed motor',DARK,[[(v*w,b*d,c*h) for v,c in
            [(-.48,-.32),(.48,-.32),(.48,a),(-.48,a)]] for b,a in [(-.476,.172),(-.267,.454),(.512,.387)]])
        mark('Upper plate',WHITE,[(a*w,b*d,h*(.454-.067*(b+.267)/.779)+.001)
            for a,b in [(-.463,-.264),(.463,-.264),(.463,.288),(-.463,.288)]],(0,0,1))
        for a,b in [(-.232,-.114),(-.081,-.012)]:
            mark('Bars',TEAM,[(v*w,t*d,h*(.454-.067*(t+.267)/.779)+.003)
                for v,t in [(-.456,a),(.456,a),(.456,b),(-.456,b)]],(0,0,1))
        face('Exhaust',ION,0,.513*d,0,.673*w,.286*h,0,False)
        label_side('Tilt pivot',ALLOY,s*w*.483,0,0,.287*d,h*.424)
        rig.space=Matrix.Identity(4)
        return
    if l==1:
        # A single closed shell with a single recessed exhaust. Retain the
        # direction dial and the paired seat bands at intermediate distance.
        sections=[(-.506,.542,-.126,.216),(-.296,.972,-.461,.489),
                  (.027,.991,-.469,.489),(.347,.921,-.377,.317)]
        body('Power unit',GUN,0,[(a*d,b*w,c*h,e*h) for a,b,c,e in sections])
        spar('Thermal cap',WHITE,0,[(-.507*d,w*.558,.031*h,.21*h),
              (-.302*d,w*.911,.061*h,.495*h),(.051*d,w*.929,.141*h,.495*h)])
        for a,b in [(-.228,.098),(-.119,.057)]:
            label_top('Bars',TEAM,0,a*d,.496*h,w*.836,b*d)
        cover('Nozzle',IRON,0,.414*d,0,w*.855,d*.195,h*.637,h*.107)
        face('Jet',ION,0,.513*d,0,w*.629,h*.267,0,False)
        disc('Drive axle',IRON,(0,0,0),[(s*w*.396,h*.384),(s*w*.522,h*.396)],'X',8)
        dot('Dial',SILVER,(s*.523*w,0,0),h*.309,'X',8,s)
        dot('Drive pin',TEAM,(s*.526*w,0,0),h*.181,'X',8,s)
        rig.space=Matrix.Identity(4)
        return
    body('Thruster pressure case',GUN,0,[(-.448*d,w*.684,-.218*h,.265*h),(-.237*d,w*.903,-.489*h,.396*h),
        (.14*d,w,-.448*h,.368*h),(.378*d,.897*w,-.39*h,.307*h)],.007)
    body('Sealed cap',WHITE,0,[(-.506*d,w*.524,-.115*h,.195*h),
        (-.436*d,w*.856,-.137*h,.371*h),(-.291*d,w*.956,-.118*h,.49*h),
        (.051*d,w*.951,.132*h,.49*h),(.141*d,w*.914,.182*h,.424*h)],.009)
    wrap(s*w*.001,-.154*d,.491*h,w*.704,d*.188,0)
    # No front duct. A pair of flush position lights and a painted seam.
    face('Ceramic seam',GREY,0,-.507*d,.041*h,w*.388,.077*h,.01)
    for j in (-1,1):
        face('Position dot',TAIL,j*.159*w,-.508*d,.044*h,w*.047,.038*h)
    box('Heat sink',IRON,0,.221*d,.371*h,.698*w,d*.256,.109*h,.036,.005)
    label_top('Heat shield',GREY,0,.217*d,.428*h,.546*w,d*.203,.021)
    label_top('Drive stripe',TEAM,0,.213*d,.429*h,.141*w,d*.15,.011)
    slot(0,.513*d,0,.876*w,.672*h)
    # An orientation gauge on the outboard bearing makes the full sweep legible.
    xout=s*w*.515
    disc('Pivot housing',IRON,(0,0,0),[(s*w*.386,h*.38),(xout,h*.403)],'X',12 if not l else 8)
    dot('Ceramic clutch',SILVER,(xout+s*.001,0,0),h*.332,'X',12 if not l else 8,s)
    dot('Clutch seal',GUN,(xout+s*.003,0,0),h*.269,'X',10 if not l else 8,s)
    dot('Drive pin',TEAM,(xout+s*.005,0,0),h*.14,'X',8,s)
    if not l:
        dot('Centre',RUB,(xout+s*.007,0,0),h*.075,'X',6,s)
        for i in range(7):
            a=(i-3)*pi/7
            dot('Scale',GOLD if i==3 else IRON,(xout+s*.003,-cos(a)*h*.301,sin(a)*h*.301),.009,'X',6,s)
        for j in [-1,1]:
            label_side('Thermal break',ALLOY,s*w*.489,.193*d*j,.213*h,.047*d,.108*h)
            rod('Feed',ALLOY,(j*.198*w,-.328*d,-.226*h),(j*.198*w,.239*d,-.437*h),.016)
        for j in range(3):
            label_top('Capsule lock',GUN,0,(-.289+j*.029)*d,h*.493,.304*w,.014*d)
        bolts(0,-.127*d,h*.49,.531*w,.248*d,.011)
        badge(0,-.433*d,.375*h,-.302*d,.488*h,.34*w)
    rig.space=Matrix.Identity(4)

