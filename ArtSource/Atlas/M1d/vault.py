"""Twin low-profile studies. A split octagon for 162, a segmented medallion for 163."""
from castings import *

def pivots(t):
    z=.556 if t==2 else .669
    return ROOTS+[('West','Upper',(-.217,0,z)),('East','Upper',(.217,0,z)),('Beacon','Upper',(0,0,z))]

def half(poly,s,cut=.007):
    """Clip the painted motif as well as its substrate. No bridge across the parting line."""
    result=[]
    for a,b in zip(poly,poly[1:]+poly[:1]):
        u,v=a[0]*s-cut,b[0]*s-cut
        if (u<0)!=(v<0):
            result.append((s*cut,a[1]+(b[1]-a[1])*u/(u-v)))
        if v>=0: result.append(b)
    return result

def cap(s,z,t,l):
    big=t==3
    part('East' if s>0 else 'West')
    def shape(radius):
        if big:
            n=[32,20,12][l]
            return [(radius*cos(2*pi*(i+.5)/n),radius*sin(2*pi*(i+.5)/n)) for i in range(n)]
        return octagon(radius*2,radius*2,radius*.36)
    profile=[(.442,.009),(.442,.088),(.411,.118)]
    if l==2:profile=[profile[0],profile[-1]]
    loft('Split leaf',[IRON,ALLOY,GUN,WHITE] if l!=2 else [GREY,GUN,WHITE],
        [[(x,y,z+h) for x,y in half(shape(r),s)] for r,h in profile],.006,True)
    def paint(name,c,poly,h):
        pts=half(poly,s,.011)
        if len(pts)>2:mark(name,c,[(x,y,z+h) for x,y in pts],(0,0,1))
    paint('Enamel',GUN,shape(.326),.121)
    if l!=2:
        paint('Inlay',DARK,shape(.295),.124)
        for i in range(5 if big else 3):
            angle=(i-(2 if big else 1))*(pi/6 if big else pi/4)
            x,y=(.37*s*cos(angle),.37*sin(angle)) if big else (.37*s,(i-1)*.167)
            dot('Inset',IRON,(x,y,z+.121),.019,n=6)
            if not l:dot('Rivet',SILVER,(x,y,z+.124),.009,n=6)
    if big:
        for i in range(3):
            a=2*pi*i/3
            paint('Threefold seal',GOLD,[(r*cos(a+v),r*sin(a+v)) for r,v in
                 [(.098,-.25),(.244,-.25),(.244,.22),(.244,.69),(.244,1.09),(.097,.623)]],.128)
        paint('Keystone',CHALK,[(.07*cos(i*pi/3),.07*sin(i*pi/3)) for i in range(6)],.129)
    else:
        for i in (-.106,.075):
            paint('Twin chevron',GOLD,[(-.22,i+.108),(0,i-.026),(.22,i+.108),(.22,i+.003),
                  (0,i-.134),(-.22,i+.003)],.128)
    if not l:
        for k in SIGNS:
            side0=.36 if big else .367
            label_top('Joint',GUN,s*.095,k*side0,z+.121,.102,.033)
    marker('LeafR' if s>0 else 'LeafL',(s*.438,0,z+.058))

def build(code,t,l):
    big=t==3
    z=.669 if big else .556
    n=[40,20,12][l]
    plinth(code,l,t)
    part('Upper')
    plate('Caisson',[DARK,GREY,GUN,DARK],0,[(.242,1.866,-.932,.932,.219),
          (.347,1.866,-.932,.932,.219),(z-.126,1.653,-.824,.824,.286)],.009,True)
    if big:
        disc('Blind recess',[IRON,GUN,IRON,RUB],(0,0,0),[(z-.154,.719),(z-.102,.718),(z-.075,.663)],n=n)
        ring('Raked annulus',[GUN,GREY,ALLOY,IRON],(0,0,z),[(.4,-.081),(.706,-.081),(.661,-.012),(.401,-.012)],n)
        if l!=2:
            for i in range(16):
                a=i*2*pi/16
                poly=[(r*cos(a+v),r*sin(a+v),z-.009) for r,v in
                      [(.469,-.17),(.647,-.179),(.647,.179),(.469,.17)]]
                mark('Segment',WHITE if i%4 else GREY,poly,(0,0,1))
                if l==0:
                    dot('Pin',GUN,(.588*cos(a),.588*sin(a),z-.005),.021,n=6)
                    dot('Lock',SILVER,(.588*cos(a),.588*sin(a),z-.002),.013,n=6)
    else:
        box('Octagonal apron',IRON,0,0,z-.081,1.403,1.393,.156,.289,.012,True)
        label_top('Brushed frame',ALLOY,0,0,z-.001,1.296,1.296,.266)
        label_top('Gasket',GUN,0,0,z+.001,1.021,1.021,.215)
        label_top('Dark glass',RUB,0,0,z+.003,.844,.844,.154)
    # Identical dark recess under every display pose. No inventory or progress indicators.
    if l!=2:
        dot('Lens',GUN,(0,0,z-.054 if big else z+.004),.342,n=n)
        dot('Glass',RUB,(0,0,z-.048 if big else z+.005),.30,n=n)
    for s in SIGNS:
        for k in SIGNS:
            x,v=.71*s,.697*k
            if not big:
                local((x,v,0),180 if k==1 else 0,'Z')
                plate('Cheek',[IRON,WHITE,GUN,WHITE],0,[
                    (.321,.465,-.241,.23,.067),(.468,.465,-.241,.23,.067),(.711,.422,-.084,.185,.074)],.014,True)
                rake(0,-.233,.48,-.092,.7,.246)
                stripes(0,.012,.711,.246,.165)
                if l!=2:
                    face('Inset',GUN,0,-.244,.404,.301,.088,.019)
                    face('Bar',SILVER,0,-.247,.404,.203,.033,.007)
                if not l:
                    for u in SIGNS:dot('Bolt',GREY,(u*.159,.014,.714),.017,n=6)
                local((0,0,0))
            else:
                disc('Tower foot',[GUN,DARK,IRON,GUN],(x,v,0),[(.282,.285),(.576,.29),(.694,.242)],n=8)
                plate('Bastion',[GREY,WHITE,IRON,WHITE],x,[
                    (.588,.468,v-.231,v+.231,.119),(.79,.477,v-.231,v+.231,.099),
                    (.867,.392,v-.181,v+.181,.078)],.015,True)
                stripes(x,v-.033,.867,.227,.218)
                if l!=2:
                    label_side('Scallop',GUN,s*.951,v,.724,.214,.086,.018)
                    label_side('Belt',TEAM,s*.954,v,.724,.167,.043,.009)
                    label_top('Chamfer',IRON,x,v+.118,.869,.191,.059,.012)
                    for j in range(3):
                        label_top('Tick',GOLD,x+(j-1)*.053,v+.118,.871,.032,.039)
                    face('Glass',GUN,x,k*.93,.717,.224,.096,.017,k<0)
                if not l:
                    for j in range(3):
                        face('Vent',ALLOY,x+(j-1)*.061,k*.934,.718,.029,.047,front=k<0)
                    label_side('Tank seal',GUN,s*.981,v,.487,.17,.092,.021)
                    for j in range(3):
                        label_side('Bars',ALLOY,s*.983,v+(j-1)*.046,.487,.023,.055)
        for k in SIGNS:
            box('Side seam',IRON,s*.816,k*.274,z-.098,.241,.237,.143,.037,.007)
            label_top('Grip',ALLOY,s*.814,k*.274,z-.024,.151,.123,.012)
            if l==0:slits(s*.815,k*.274,z-.023,.13,.094,3)
        box('Central flank',DARK,.825*s,0,z-.143,.243,.321,.262,.039,.011)
        if l!=2:
            label_side('Grille',GUN,.95*s,0,z-.154,.246,.111,.013)
            for j in range(4):label_side('Strut',ALLOY,.953*s,(j-1.5)*.055,z-.154,.021,.079)
        local((0,0,0),180 if s==1 else 0,'Z')
        plate('Throat',[GUN,ALLOY,IRON,GREY],0,[(.277,.867,-.958,-.68,.06),
               (.4,.867,-.958,-.68,.06),(z+.019,.819,-.83,-.686,.061)],.011,True)
        if l==0:
            face('Recess',RUB,0,-.96,.343,.601,.076,.014)
            hazard(0,-.964,.343,.539,.048,8)
            pips(t,0,-.76,z+.021,.211,.093)
        for k in SIGNS:
            rake(k*.281,-.95,.412,-.839,z+.005,.132)
            stripes(k*.281,-.757,z+.019,.132,.124)
        local((0,0,0))
    if not big and l!=2:
        for s in SIGNS:
            local((0,0,0),0 if s<0 else 180,'Z')
            label_top('Inlay',IRON,0,-.561,z+.003,.605,.103,.007)
            hazard(0,-.561,z+.005,.55,.074,8,True)
        local((0,0,0))
    marker('Deck',(0,0,z))
    marker('Crest',(0,0,z+.151))
    for s in SIGNS:cap(s,z,t,l)
    part('Beacon')
    for s in SIGNS:
        label_top('Lightbar',ION,s*.829,0,z-.01,.122,.186,.019)
        for k in SIGNS:
            label_top('Index',TAIL,s*.165,k*.754,z+.024,.045,.079,.008)
    marker('Glow',(.829,0,z-.007))
