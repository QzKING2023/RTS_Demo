"""Atlas motor pool. Use T1's material indices, boot geometry, and bladed intakes."""
from foundry import *

SIGNS=(-1,1)
BASE=[('Frame',None,(0,0,1)),('Hull','Frame',(0,0,1))]

def stencil(code,x,y,z,h=.10):
    if rig.level: return
    s=1 if x>0 else -1
    shapes=['abcdef','bc','abged','abgcd','fgbc','afgcd','afgecd','abc','abcdefg','abcdfg']
    bars={'a':(0,.42,.56,.155),'b':(.205,.21,.156,.25),'c':(.205,-.21,.156,.25),
          'd':(0,-.42,.56,.155),'e':(-.205,-.21,.156,.25),'f':(-.205,.21,.156,.25),'g':(0,0,.56,.155)}
    for j,k in enumerate(str(code)):
        mid=y+s*(j-1)*.72*h
        if k=='1':
            mark('Fleet number',CHALK,[(x,mid+s*u*h,z+v*h) for u,v in
                [(-.25,.17),(.03,.5),(.19,.5),(.19,-.5),(-.047,-.5),(-.047,.191),(-.25,.002)]],(s,0,0))
        else:
            for b in shapes[int(k)]:
                u,v,w,t=bars[b]
                label_side('Fleet number',CHALK,x,mid+s*u*h,z+v*h,w*h,t*h)

def trackbed(code,length=1.16,width=.955,track=.414,n=6):
    l=rig.level
    part('Frame')
    b=length
    inner=width-track
    y=b-.284
    outline=[(-y,0),(y-.036,0),(b-.053,.181),(b-.053,.37),(b-.146,.461),
             (-b+.147,.461),(-b+.043,.372),(-b+.043,.184)]
    if l==2:
        box('Keel',GUN,0,0,.33,inner*2+.1,2*b-.31,.406)
    else:
        plate('Keel',GUN,0,[(.133,inner*2+.041,-b+.307,b-.304,.115),
              (.359,inner*2+.254,-b+.047,b-.064,.096),(.502,inner*2+.198,-b+.102,b-.097,.086)],.014)
        if not l:
            for i in range(4):
                box('Underside rib',IRON,0,(i-1.5)*.391,.133,inner*1.9,.098,.041,.028,.008)
    marker('Ground',(0,0,0))
    for s in SIGNS:
        crawler(s,width-track*.5,track,outline,n,z=.218,r=min(.156,(y-.09)/(n-1)*.93))
        marker('TrailL' if s<0 else 'TrailR',(s*(width-track*.5),y,.028))
    part('Hull')
    marker('Wreck',(0,0,.493))
    if l==2:
        box('Bed',DARK,0,0,.543,1.57,b*2-.121,.254)
        return
    plate('Flanged bed',DARK,0,[(.383,1.456,-b+.041,b-.058,.121),(.527,min(1.744,width*2),-b+.075,b-.038,.073),
              (.657,1.438,-b+.246,b-.159,.092)],.012,True)
    cover('Return grille',GUN,0,b-.043,.427,1.064,.131,.37,.062,.009)
    face('Air slot',RUB,0,b+.025,.449,.781,.222,.028,False)
    for i in range(3 if l else 5):
        face('Slat',GREY,0,b+.028,.364+i*(.085 if l else .042),.714,.023,0,False)
    for s in SIGNS:
        box('Track guard',IRON,s*(width-track*.5),0,.465,track+.058,2*b-.134,.117,.044,.009)
        if not l:
            for j in (-1,1):
                dot('Chassis stud',ALLOY,(s*.457,b+.029,.45+j*.075),.023,'Y',6,-1)
            for i in range(3):
                cover('Guard hinge',GREY,s*.71,(i-1)*.69,.405,.226,.097,.102,.023,.004)

def bow(length):
    l=rig.level
    b=length
    if l==2:
        side('Bow',GREY,0,1.013,[(-b-.037,.331),(-b+.56,.331),(-b+.56,.685),(-b+.264,.685),(-b-.037,.481)])
        face('Running line',TEAM,0,-b-.04,.41,.711,.061)
        return
    cover('Bumper',GUN,0,-b+.031,.347,1.074,.194,.19,.051,.01)
    face('Running line',TEAM,0,-b-.068,.334,.606,.041,.009)
    plate('Overlapping prow',IRON,0,[(.412,1.104,-b-.047,-b+.647,.134),
          (.506,1.148,-b+.038,-b+.675,.133),(.651,1.01,-b+.309,-b+.704,.113)],.014,True)
    plate('Oblique glacis',GREY,0,[(.474,.872,-b-.075,-b+.588,.099),
          (.697,.918,-b+.251,-b+.68,.07)],.012,True)
    badge(0,-b-.075,.474,-b+.251,.697,.392)
    for s in SIGNS:
        side('Bow runner',GUN,s*.413,.058,[(-b-.039,.47),(-b+.27,.691),(-b+.58,.691),(-b+.542,.619)],.007)
        disc('Tow boss',GOLD,(s*.402,-b-.061,.343),[(0,.044),(.029,.041)],'Y',8)
        if not l:
            dot('Cap',IRON,(s*.402,-b-.092,.343),.023,'Y',6)
            for j in range(3):
                mark('Prow lines',DARK,[(s*.279+x,-b-.077+.326*t,.477+.223*t)
                    for x,t in [(-.047,.24+j*.135),(.047,.24+j*.135),(.047,.303+j*.135),(-.047,.303+j*.135)]],(0,-1,1))
            box('Sill',ALLOY,s*.356,-b+.413,.701,.046,.199,.032,.013,.004)
    if not l:
        cover('Travel glass',GUN,0,-b+.431,.718,.469,.212,.092,.027,.009)
        face('Tint',ION,0,-b+.323,.719,.362,.032,.006)
        label_top('Inset',DARK,0,-b+.421,.766,.344,.114,.021)

def shoulder(code,b,w=.497,x=.742,split=-.14,armored=False):
    l=rig.level
    for s in SIGNS:
        q=s*x
        edge=x+w*.5
        center=(-b+split+.092)*.5
        stripe=center-.038
        if l==2:
            side('Ice shoulder',WHITE,q,w,[(-b,.386),(split,.386),(split,.714),(-b+.163,.714),(-b,.523)])
            wrap(q,stripe,.714,w,.37,.298)
            box('Saddle',DARK,q,(split+b)*.5,.55,w,b-split-.043,.318)
            label_top('Return',TEAM,q,b-.171,.711,w-.032,.128)
            continue
        plate('Forward spaulder',WHITE,q,[(.381,w,-b+.044,split-.021,.064),(.522,w,-b,split,.064),
             (.722,w,-b+.182,split-.024,.048)],.018,True)
        lamp(q,-b+.006,.499,.303)
        wrap(q,stripe,.722,w,.38,.327)
        plate('Aft well',DARK,q,[(.375,w,-.014+split,b-.046,.064),
             (.637,w,split+.027,b,.051),(.703,w-.048,split+.068,b-.082,.037)],.012,True)
        grille(q,b-.461,.704,w-.139,.426,6)
        box('Return sash',TEAM,q,b-.16,.709,w-.113,.088,.03,.012,.004)
        face('Tail',TAIL,q,b+.002,.536,w-.178,.047,.009,False)
        label_side('Waterline trim',TEAM,s*(edge+.003),b-.364,.444,.42,.049)
        if not l:
            bolts(q,stripe,.722,w-.144,.487)
            for i in range(3):
                label_top('Vanes',GUN,q,split-.108-.047*i,.724,w*.462,.021)
            box('Clevis',IRON,q,split+.009,.581,w-.058,.12,.179,.031,.009)
            for j in SIGNS:
                box('Clevis ear',ALLOY,q+j*.125,split+.022,.69,.062,.143,.069,.014,.006)
                box('Toe key',DARK,q+j*.158,-b+.047,.381,.068,.16,.078,.013,.007)
            box('Latch',GOLD,s*(edge+.007),split+.01,.53,.032,.071,.084,.009,.005)
            label_side('Running lamp',TAIL,s*(edge+.002),-b+.141,.511,.084,.038)
            warning(s*(edge+.004),b-.249,.554,3,.051)
            for j in range(4):
                label_side('Side relief',GUN,s*(edge+.004),-b+.217+j*.044,.552,.019,.095)
        # Extra depth on the outboard armour, with a short dark reveal under the belt.
        bay=b-.775-split
        if bay>.21:
            plate('Service door',GREY if armored else IRON,q,[(.646,w-.061,split+.101,b-.719,.045),
                    (.733,w-.095,split+.127,b-.751,.036)],.008,True)
            if not l:
                label_top('Door inset',DARK,q,split+.135+bay*.47,.735,w-.182,bay*.47,.023)
                label_top('Door key',GOLD,q,split+.135+bay*.47,.737,.108,.028)
            cover('Skirt plate',IRON,s*(edge-.012),split+.098+bay*.5,.492,.074,bay+.036,.257,.022,.008)
            if not l:
                for j in range(4):
                    label_side('Flutes',GREY,s*(edge+.028),split+.12+(j+1)*bay/6,.494,.031,.153)

def plinth(y,r,top,l):
    part('Crown')
    if l==2:
        disc('Ring',GUN,(0,y,0),[(.645,r), (top,r)],n=8)
    else:
        disc('Bearing',[GUN,ALLOY,IRON,DARK,GUN],(0,y,0),
            [(.635,r*.911),(.714,r),(.746,r), (top,r*.922)],n=20 if l==0 else 12)
        if not l:
            for i in range(12):
                a=i*pi/6
                x=r*.933*cos(a)
                dot('Fastener',DARK,(x,y+r*.933*sin(a),.752),.019,n=6)

def hatch(x,y,z,r,l):
    if l==2: return
    disc('Inspection seat',[GUN,ALLOY,DARK,GUN],(x,y,z),
         [(-.013,r),(.043,r),(.062,r*.863)],n=10 if not l else 8)
    if l: return
    dot('Circular gasket',GUN,(x,y,z+.063),r*.77,n=10)
    dot('Plug',GREY,(x,y,z+.066),r*.64,n=10)
    box('Handle',IRON,x,y,z+.085,r,.043,.05,.01,.005)
    for i in range(6):
        a=i*pi/3
        dot('Stud',ALLOY,(x+r*.722*cos(a),y+r*.722*sin(a),z+.068),r*.052,n=6)

def wand(x,y,z,h):
    if rig.level:return
    disc('Aerial seat',[IRON,ALLOY,GOLD,GUN,IRON],(x,y,z),[(-.01,.047),(.033,.044),(.061,.025),(.08,.025)],n=8)
    disc('Aerial',[GUN,SILVER,GUN,ALLOY],(x,y,z),[(.075,.014),(h-.035,.009),(h,.01)],n=6)
