"""Side-loading Atlas transports. Independent bays, rotor hubs, angled main windows and landing shoes."""
from airframe import *
from fleet import FREIGHT, transfer, blades

def pivots(code):
    w,front,rear,x,centers,d,g=FREIGHT[code]
    out=[('Hull',None,(0,0,.514))]
    for k,s,y in blades(code):out.append(('Fan'+k,'Hull',(s*x,y,.721)))
    for k,s,y in transfer(code):
        out.extend([('Gate'+k,'Hull',(s*w*.497,y,.361)),
                    ('Crane'+k,'Hull',(s*.294,y,.476)),
                    ('Guide'+k,'Crane'+k,(s*.319,y,.443)),
                    ('Hook'+k,'Guide'+k,(s*.319,y,.255))])
    if g is not None:
        for k,s in SIDES:
            out.extend([('Mount'+k,'Hull',(s*x,g,.37)),('Gimbal'+k,'Mount'+k,(s*x,g,.37)),
                        ('Tube'+k,'Gimbal'+k,(s*x,g-.076,.37))])
    if code==139:out.append(('Indicator','Hull',(0,-.099,.951)))
    return out

def build(code,l):
    w,f,b,x,centers,d,g=FREIGHT[code]
    part('Hull')
    marker('Center',(0,0,.514))
    marker('Keel',(0,0,0))
    marker('Wreck',(0,.196,.399))
    marker('Service',(0,b,.437))
    if l==2:return tactical(code)
    # Only the spine occupies the hold. Shutters open to genuine recesses on each side.
    box('Spine',IRON,0,(f+b)/2,.454,.332,b-f-.27,.544,.077,.011,True)
    box('Upper deck',GREY,0,(f+b)/2,.712,w-.103,b-f-.234,.291,.093,.016,True)
    box('Sill',DARK,0,(f+b)/2,.161,w-.141,b-f-.262,.083,.046,.01,True)
    if l<2:
        box('Rear coaming',DARK,0,b-.08,.45,w-.117,.181,.597,.056,.01,True)
        face('Pressure panel',IRON,0,b+.012,.443,w-.197,.426,.067,False)
        face('Latch bar',TEAM,0,b+.014,.269,w-.25,.049,.009,False)
        face('Hatch lock',GOLD,0,b+.018,.439,.151,.101,.013,False)
        if not l:
            for j in range(4):
                face('Cooling',GUN,0,b+.017,.546+j*.037,w-.343,.019,0,False)
            under_hatch(0,.138,.1195,w*.41,b-f-1.043)
    for k,s in SIDES:
        part('Hull')
        landing(code,s,k,l)
        half=w*.5
        stations=sorted([y for _,side,y in transfer(code) if side==s])
        intervals=[f+.482]+[v for y in stations for v in (y-.284,y+.284)]+[b-.101]
        for start,end in zip(intervals[::2],intervals[1::2]):
            if end<=start:continue
            q=(start+end)/2
            box('Load frame',DARK,s*(half-.154),q,.401,.256,end-start,.493,
                0 if l else min(.049,.29*(end-start)),.01,True)
            if end-start>.29 and l!=2:
                box('Cargo rib',GREY,s*(half-.062),q,.382,.132,end-start-.052,.369,.031,.007,True)
                label_side('Identification',GUN,s*(half+.006),q,.369,end-start-.118,.191,.034)
                if not l:stencil(code,s*(half+.009),q,.378,min(.114,(end-start-.149)/2.3))
                label_side('Cargo stripe',TEAM,s*(half+.006),q,.517,end-start-.119,.037)
        if l<2:
            face('Tall lamp',TAIL,s*(w/2-.116),b+.018,.468,.049,.221,.01,False)
            if not l:
                for j in range(4):
                    box('Rear grab',ALLOY,s*(w/2-.199),b+.021,.383+j*.059,.08,.039,.026,.007)
        # Long tail rails delineate the rear platform in top view.
        body('Return rail',IRON,s*(half-.119),[(b-.518,.131,.694,.801),
            (b-.298,.197,.678,.941),(b+.017,.158,.611,.873)],.007)
        if l!=2:
            face('Thruster',GUN,s*(half-.119),b+.019,.759,.123,.168,.021,False)
            face('Thrust light',TEAM,s*(half-.119),b+.021,.755,.079,.071,.013,False)
        if g is not None:
            platform(code,s,x,g,l)
    part('Hull')
    cockpit(code,l)
    rooftop(code,l)
    for key,s,y in blades(code):
        part('Hull')
        pod(code,key,s,x,y,d,l)
    for key,s,y in transfer(code):hoist(key,w,s,y,l)
    if g is not None:
        for key,s in SIDES:sidearm(code,key,s*x,g,l)
    if code==139:shield(l)

def landing(code,s,k,l):
    w,f,b,*_=FREIGHT[code]
    x=s*(w*.5-.134)
    for tag,y in [('Fore',f+.469),('Aft',b-.321)]:
        marker('Foot'+tag+k,(x,y,0))
        box('Shoe',RUB,x,y,.036,.193,.411,.072,.042,.007,True)
        if l==2:
            box('Brace',GREY,x,y,.132,.114,.27,.141)
            continue
        box('Sole',IRON,x,y,.081,.199,.369,.067,.033,.005)
        for d in (-1,1):
            side('Shock',GREY,x,.125,[(y+d*.049,.074),(y+d*.129,.086),
                (y+d*.188,.174),(y+d*.064,.193)],.009)
            if not l:
                dot('Hinge',GOLD,(x+.064*s,y+d*.116,.136),.026,'X',8,s)
                dot('Inner nut',GUN,(x+.065*s,y+d*.116,.136),.012,'X',6,s)
                box('Buffer',DARK,x+s*.021,y+d*.083,.035,.168,.072,.061,.014)
    if not l:
        side('Keel guard',IRON,x,.12,[(f+.552,.129),(b-.392,.129),(b-.528,.088),(f+.679,.088)],.004)

def cockpit(code,l):
    w,f,b,*_=FREIGHT[code]
    # Armoured panoramic nose. The narrow landing slit looks down over the rim of the deck.
    t=.933 if code==129 else .965
    plate('Forward chin',GREY,0,[(.186,w*.768,f+.126,f+.572,.076),(.369,w*.963,f-.069,f+.66,.076),
          (.571,w*.942,f-.057,f+.674,.099)],.014,True)
    plate('Overlook',GUN,0,[(.534,w*.967,f-.072,f+.593,.088),
        (.838,w*.886,f+.117,f+.641,.078)],.009,True)
    plate('Pilot roof',WHITE,0,[(.787,w*.983,f+.061,f+.61,.079),
        (t,w*.824,f+.189,f+.651,.078)],.011,True)
    if l==2:
        face('Landing visor',TEAM,0,f-.074,.463,w*.654,.081)
        label_top('Flight number bar',TEAM,0,f+.361,t+.002,w*.512,.171)
        return
    cover('Sensor bar',GUN,0,f-.051,.413,w*.677,.174,.157,.035,.006,True)
    face('Position reference',TEAM,0,f-.141,.426,w*.545,.047,.014)
    for s in (-1,1):
        outer=w*.366
        for m,d,u,a in [(RUB,.003,.07,.806),(DARK,.005,.164,.692),(TEAM,.007,.206,.272)]:
            mark('Forward screen',m,[(s*(k if k==.017 else k-.024*v),f-.072+.189*v-d,.534+.304*v)
                 for k,v in [(.017,u),(outer,u),(outer,a),(.017,a)]],(0,-1,1))
        label_top('Cab marking',GUN,s*.226,f+.419,t+.002,.117,.328,.012)
        label_top('Cab sash',TEAM,s*.226,f+.418,t+.004,.083,.281,.009)
        box('Beacon well',DARK,s*(w*.5-.085),f+.033,.43,.147,.189,.173,.034,.009)
        face('Light',LED,s*(w*.5-.085),f-.064,.458,.082,.052,.008)
        if not l:
            face('Low light',GOLD,s*(w*.5-.085),f-.064,.389,.084,.033,.006)
            for j in range(4):face('Breather',IRON,s*(.061+j*.048),f-.143,.373,.029,.024)
            for j in (0,1):
                mark('Cab side light',DARK,[(s*(w*(.4835-.0405*v)+.006),f+u+j*.172,.534+.304*v)
                    for u,v in [(.16,.173),(.301,.173),(.319,.757),(.207,.757)]],(s,0,0))
            dot('Tow point',GOLD,(s*.194,f+.002,.317),.043,'Y',8)
    box('Nose shield',GREY,0,f+.427,t+.019,.267,.308,.047,.036,.004,True)
    badge(0,f+.297,t+.0425,f+.539,t+.0425,.229)

def rooftop(code,l):
    w,f,b,*_=FREIGHT[code]
    if code!=139:
        length=1.014 if code==129 else 1.49
        m=(f+.682+b-.12)*.5
        box('Cargo fairing',DARK,0,m,.864,w-.216,length,.073,.056,.006,True)
        for j in range(2 if code==129 else 3):
            y=m-length/2+.256+j*.488
            box('Load module',GREY if j==0 else WHITE,0,y,.896,w-.269,.446,.125,.049,.008,True)
            if not l:
                bolts(0,y,.959,w-.396,.359,.014)
                for s in (-1,1):
                    label_top('Guide',GUN,s*(w/2-.196),y,.96,.038,.249,.009)
            if j==0:
                label_top('Address field',GUN,0,y,.961,.232,.248,.044)
                if l!=2:badge(0,y-.104,.961,y+.104,.961,.195)
            else:slotted(0,y,.959,.263,.266,5)
    else:
        box('Shield cradle',GREY,0,-.099,.848,.752,.874,.111,.115,.009,True)
        for y in (-.68,.493,.917):
            box('Utility bay',DARK,0,y,.875,.581,.303,.097,.037,.006,True)
            slotted(0,y,.924,.401,.216,4)
        if not l:
            for s in (-1,1):
                for j in range(2):
                    rod('Conduit',GOLD if not j else IRON,(s*(.33+.048*j),-.763,.834),(s*(.33+.048*j),1.063,.853),.026)


def pod(code,key,s,x,y,d,l):
    w=FREIGHT[code][0]
    u=s*x
    r=.298 if code==129 else .268 if code==133 else .243
    span=r*2+.147
    z=.721
    center=x-span/2
    # Broad rectangular outriggers distinguish a freight pod from the gunships' circular annuli.
    # Run two bridge members around the vertical shutter well.
    lanes=[q for _,side,q in transfer(code) if side==s and abs(q-y)<.23]
    for v in ([lanes[0]-.302,lanes[0]+.302] if lanes else [y]):
        width=.112 if lanes else d*.686
        box('Wing stub',IRON,s*((center+w*.37)*.5),v,.726,center-w*.37+.11,width,.234,0 if l else .027,.009,True)
        if not l:box('Pylon fairing',WHITE,s*((center+.048+w*.349)*.5),v,.842,center+.048-w*.349+.04,width,.101,.031,.009,True)
    marker('Thrust'+key,(u,y,.536))
    if l==2:
        box('Lift',GREY,u,y,z,span,d,.329,.093)
        dot('Duct',GUN,(u,y,z+.167),r,n=10)
        label_top('Pylon stripes',TEAM,u,y-d*.391,z+.167,span*.807,d*.108)
    else:
        # Open clipped square housing. Matched 16 point outer and inner rings.
        def outer(k,h):
            a,b=span*.5*k,d*.5*k
            return [(u+i,y+j,h) for i,j in [(-a+.11,-b),(-a*.39,-b),(0,-b),(a*.39,-b),
                   (a-.11,-b),(a,-b+.11),(a,0),(a,b-.11),(a-.11,b),(a*.39,b),(0,b),
                   (-a*.39,b),(-a+.11,b),(-a,b-.11),(-a,0),(-a,-b+.11)]]
        def inner(k,h):
            return [(u+r*k*cos(pi*(j-6)/8),y+r*k*sin(pi*(j-6)/8),h) for j in range(16)]
        foot=outer(.868,.544)
        if l:
            loft('Lift well',[DARK,WHITE,WHITE,RUB,IRON],
                 [ring[::2] for ring in [outer(1,.544),outer(1,.791),outer(.925,.903),inner(.935,.903),
                  inner(.905,.544),outer(1,.544)]],caps=False)
        else:
            loft('Lift well',[IRON,DARK,WHITE,WHITE,ALLOY,GUN,ALLOY,IRON],
                 [foot,outer(1,.623),outer(1,.791),outer(.925,.903),inner(1,.903),
                  inner(.891,.864),inner(.878,.611),inner(.973,.544),foot],caps=False)
        # The lower arms are stationary. The fan rotates in clear air above them.
        for a in range(3 if not l else 2):
            angle=2*pi*a/(3 if not l else 2)
            rod('Axial brace',ALLOY,(u,y,.599),(u+r*cos(angle),y+r*sin(angle),.608),.027,6)
        disc('Stator',DARK,(u,y,0),[(.527,r*.269),(.687,r*.23)],n=10)
        dot('Power',ION,(u,y,.526),r*.194,n=8,sign=-1)
        width=span*.641
        wrap(u,y-d*.383,.903,width,d*.129,0)
        # Vertical ownership bars wrap around the outer side of each bay.
        out=s*(x+span*.5+.002)
        label_side('Identification',GUN,out,y,.709,d*.497,.158)
        for a in (-1,1):
            label_side('Strap',TEAM,out+s*.002,y+a*.103*d,.709,d*.156,.139)
        if not l:
            for a in (-1,1):
                face('Sensor bezel',IRON,u,y+a*d*.503,.713,span*.583,.123,.019,a<0)
                face('Flight lamp',TAIL if a>0 else LED,u,y+a*d*.507,.724,span*.395,.039,.007,a<0)
                for j in range(2):
                    label_top('Shutter',GUN,u+s*(span/2-.071),y+a*(.187+j*.046),.905,.047,.032)
                    label_side('Fold latch',GOLD,out,y+a*(d*.341+j*.036),.69,.018,.081)
                dot('Pin',IRON,(u+a*.173,y+d*.346,.906),.022,n=6)
            for j in range(4):
                label_top('Vanes',DARK,u,y+.309+j*.029 if code==129 else y+d*(.345+.025*j),.905,.24,.013)
    part('Fan'+key)
    rotor(u,y,z if l!=2 else .897,r*.779,9 if code==129 else 8)

def hoist(key,w,s,y,l):
    half=w*.5
    part('Hull')
    marker('Transfer'+key,(s*half,y,.355))
    # The carriage passes below the wing stub and through the aperture.
    for j in (-1,1):
        box('Roller track',IRON,s*(half-.041),y+j*.259,.499,.091,.058,.643,0 if l else .017,.004)
        if not l:
            label_side('Guide line',ALLOY,s*(half+.006),y+j*.259,.481,.018,.497)
            dot('Track lock',GOLD,(s*(half+.007),y+j*.259,.659),.026,'X',8,s)
    box('Cross head',DARK,s*(half-.104),y,.55,.181,.519,.057,.022,.005)
    box('Shutter well',IRON,s*(half+.05),y,.716,.023,.469,.371,0,.004)
    for t in (-1,1):
        box('Guide shoe',IRON,s*(half-.123),y+t*.146,.481,.241,.047,.057,0 if l else .006,.003)
    # Shutter lifts above the hanging fork before its horizontal travel starts.
    part('Gate'+key)
    x=s*(half+.017)
    box('Shutter',GREY,x,y,.361,.034,.459,.321,0,.006,True)
    if l!=2:
        label_side('Door seal',GUN,x+s*.019,y,.349,.405,.245,.027)
        label_side('Safety',GOLD,x+s*.021,y,.255,.384,.048)
        if not l:
            mark('Arrow',TEAM,[(x+s*.021,y+i,.362+v) for i,v in
                 [(-.119,.065),(.119,.065),(.119,.018),(0,-.064),(-.119,.018)]],(s,0,0))
            for j in range(5):
                mark('Hazard',GUN,[(x+s*.023,y+.071*(j-2)+i,.255+v) for i,v in
                   [(-.027,-.024),(.007,-.024),(.034,.024),(0,.024)]],(s,0,0))
    part('Crane'+key)
    box('Transfer rail',ALLOY,s*.269,y,.469,.244,.314,.058,.025,.005,True)
    if not l:
        box('Winch',IRON,s*.339,y,.438,.09,.252,.069,.021,.004)
        for t in (-1,1):
            box('Arm',GOLD,s*.208,y+t*.117,.476,.349,.044,.05,.012,.005)
            if not l:
                dot('Pin',DARK,(s*.391,y+t*.117,.474),.017,'X',6,s)
    part('Guide'+key)
    for t in (-1,1):
        box('Ram',ALLOY,s*.319,y+t*.084,.358,.054,.059,.23)
    part('Hook'+key)
    marker('HookEnd'+key,(s*.319,y,.21))
    box('Lifting saddle',GOLD,s*.319,y,.252,.108,.352,.069,.021,.006,True)
    for t in (-1,1):
        box('Plunger',IRON,s*.319,y+t*.084,.354,.031,.035,.215)
        if not l:
            box('Fork',ALLOY,s*.286,y+t*.137,.236,.13,.043,.059,.009,.003)
            label_side('Tab',GUN,s*.375,y+t*.091,.25,.05,.045)


def platform(code,s,x,y,l):
    # Keep both the hinge and feed above the head's yaw sweep.
    box('Sponson',IRON,s*(x+.354)*.5,y,.683,x-.19,.184,.182,.043,.007,True)
    if l!=2:
        box('Pylon',WHITE,s*(x+.38)*.5,y,.781,x-.342,.16,.078,.037,.009)
        label_top('Identification',TEAM,s*.719,y,.822,.188,.126,.023)
        if not l:
            for j in (-1,1):dot('Cap',DARK,(s*(x+.021),y+j*.047,.777),.017,n=6)
    disc('Suspension',IRON,(s*x,y,0),[(.461,.091),(.541,.132),(.639,.098)],n=8 if l else 12)

def sidearm(code,key,x,y,l):
    heavy=code==139
    part('Mount'+key)
    disc('Yaw ring',GUN,(x,y,.37),[(.056,.141),(.109,.144),(.139,.118)],n=8 if l else 14)
    marker('Yaw'+key,(x,y,.37))
    for s in (-1,1):
        box('Fork',GREY,x+s*.109,y,.377,.061,.181,.197,0 if l else .023,.011)
        if not l:
            disc('Trunnion',ALLOY,(x,y,.37),[(s*.116,.071),(s*.158,.059)],'X',10)
            dot('Axle',IRON,(x+.16*s,y,.37),.039,'X',8,s)
            dot('Tab',TEAM,(x+.162*s,y,.37),.02,'X',6,s)
    part('Gimbal'+key)
    cover('Mantlet',WHITE,x,y-.021,.37,.149,.276,.144,.025,.006,True)
    if l!=2:
        face('Shroud',GUN,x,y-.161,.368,.118,.121,.024)
        label_top('Tab',TEAM,x,y-.109,.444,.082,.047)
    part('Tube'+key)
    barrel(x,y-.126,.37,.374 if heavy else .281,.044 if heavy else .031,'Muzzle'+key)

def shield(l):
    part('Hull')
    q=(0,-.099,.905)
    marker('Shield',(0,0,.514))
    marker('Emitter',(0,-.099,1.035))
    if l==2:
        disc('Generator',IRON,q,[(-.054,.378),(.089,.33)],n=10)
        dot('Emitter',TEAM,(0,-.099,1),.21,n=8)
    else:
        disc('Dish',[IRON,GUN,ALLOY,IRON,DARK,GUN],q,[(-.068,.345),(.014,.379),
             (.057,.342),(.092,.288),(.084,.217)],n=16)
        for j in range(6):
            rig.space=Matrix.Translation(q)@Matrix.Rotation(j*pi/3,4,'Z')
            deck('Shutter',WHITE,1,[(-.081,.218),(.081,.218),(.111,.316),(.064,.368),
                 (-.064,.368),(-.111,.316)],.102,.056,.005)
            if not l:
                label_top('Index',TEAM,0,.286,.105,.093,.089,.013)
                dot('Anchor',IRON,(0,.345,.105),.016,n=6)
            rig.space=Matrix.Identity(4)
        disc('Generator',GREY,q,[(.073,.212),(.098,.164),(.112,.143)],n=8)
        dot('Core',GUN,(0,-.099,1.019),.128,n=8)
    part('Indicator')
    disc('Shield lamp',ION,q,[(.109,.111),(.126,.088)],n=8)
    if not l:dot('Centre',LED,(0,-.099,1.033),.047,n=6)


def tactical(code):
    # Hand-built silhouettes. Preserve all pivots and sockets, including the moving lifts.
    w,f,b,x,centers,d,g=FREIGHT[code]
    half=w*.5
    light=code==129
    t=.933 if light else .965
    side('Box',DARK,0,.332,[(f,.325),(f+.132,.131),(b-.078,.131),(b,.718),
         (b-.041,.875),(f+.091,.855),(f-.052,.522)])
    # Keep the shutter apertures all the way down to the silhouette mesh.
    box('Shoulders',DARK,0,(f+b)/2,.702,w*.913,b-f,.322)
    for k,s in SIDES:
        stops=sorted(q for _,sign,q in transfer(code) if sign==s)
        intervals=[f+.124]+[v for q in stops for v in (q-.248,q+.248)]+[b-.055]
        for start,end in zip(intervals[::2],intervals[1::2]):
            if end>start:
                box('Side frame',DARK,s*(half*.465+.079),(start+end)/2,.356,half*.93-.158,end-start,.45)
    side('Glass',RUB,0,w*.966,[(f-.072,.512),(f+.43,.512),(f+.43,.84),(f+.111,.84)])
    side('Roof',WHITE,0,w*.942,[(f+.061,.787),(f+.682,.787),(f+.607,t),(f+.14,t)])
    face('Visor',TEAM,0,f-.079,.473,w*.597,.087)
    label_top('Roof ID',TEAM,0,f+.356,t+.003,w*.599,.116)
    for i in range(len(centers)+1):
        q=f+.756+(b-f-.829)*(i+.5)/(len(centers)+1)
        box('Module',GREY,0,q,.898,w*.69,.309,.089)
        label_top('Intake',IRON,0,q,.944,w*.434,.162)
    for key,s in SIDES:
        for tag,y in [('Fore',f+.469),('Aft',b-.321)]:
            xx=s*(half-.134)
            marker('Foot'+tag+key,(xx,y,0))
            box('Shoe',IRON,xx,y,.101,.193,.411,.202)
        box('Rail',IRON,s*(half-.119),b-.212,.836,.159,.456,.187)
    for key,s,y in blades(code):
        part('Hull')
        r=.298 if light else .268 if code==133 else .243
        span=r*2+.147
        lanes=[q for _,side,q in transfer(code) if side==s and abs(q-y)<.23]
        for station in ([lanes[0]-.31,lanes[0]+.31] if lanes else [y]):
            box('Strut',GREY,s*(half+x-.5*span)*.5,station,.729,x-.5*span-half+.13,.13 if lanes else d*.451,.221)
        marker('Thrust'+key,(s*x,y,.536))
        box('Lift',DARK,s*x,y,.724,span,d,.349)
        label_top('Lid',WHITE,s*x,y,.9,span-.027,d-.025,.097)
        label_top('Stripe',TEAM,s*x,y-d*.388,.901,span*.721,d*.124)
        label_side('Band',TEAM,s*(x+span*.5+.002),y,.721,.344,.201)
        part('Fan'+key)
        dot('Well',GUN,(s*x,y,.903),r*.864,n=8)
        dot('Cap',ALLOY,(s*x,y,.909),r*.311,n=6)
    for key,s,y in transfer(code):
        part('Hull')
        marker('Transfer'+key,(s*half,y,.355))
        part('Gate'+key)
        box('Gate',GREY,s*(half+.017),y,.361,.034,.459,.321)
        label_side('Chevron',GOLD,s*(half+.035),y,.271,.371,.065)
        part('Crane'+key)
        box('Crane',ALLOY,s*.241,y,.467,.309,.248,.062)
        part('Guide'+key)
        box('Jack',ALLOY,s*.319,y,.358,.052,.154,.23)
        part('Hook'+key)
        marker('HookEnd'+key,(s*.319,y,.21))
        box('Link',DARK,s*.319,y,.361,.046,.081,.203)
        box('Saddle',GOLD,s*.319,y,.252,.097,.353,.069)
    if g is not None:
        for key,s in SIDES:
            part('Hull')
            box('Guard',GREY,s*((x+.394)*.5),g,.716,x-.244,.19,.134)
            box('Collar',GUN,s*x,g,.553,.139,.126,.253)
            part('Mount'+key)
            box('Gimbal',DARK,s*x,g,.402,.271,.18,.182)
            marker('Yaw'+key,(s*x,g,.37))
            part('Gimbal'+key)
            box('Socket',WHITE,s*x,g-.065,.37,.146,.228,.129)
            part('Tube'+key)
            barrel(s*x,g-.126,.37,.374 if code==139 else .281,.044 if code==139 else .031,'Muzzle'+key)
    if code==139:
        part('Hull')
        marker('Shield',(0,0,.514))
        marker('Emitter',(0,-.099,1.035))
        disc('Emitter',WHITE,(0,-.099,0),[(.895,.338),(1.004,.289)],n=8)
        dot('Band',DARK,(0,-.099,1.008),.216,n=8)
        part('Indicator')
        dot('On',ION,(0,-.099,1.018),.165,n=8)

