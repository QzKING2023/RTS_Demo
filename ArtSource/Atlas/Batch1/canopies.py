"""116 Flakguard and 127 Canopy. A low twin flak mount and two compact hybrid wings."""
from motor import *

def stations(code):
    if code==116:return [('Flak',(0,.194,1.15),25)]
    return [(k,(x,.159,1.192),angle) for k,x,angle in
            [('PairL',-.377,19),('PairR',.377,19),('PodL',-.638,12),('PodR',.638,12)]]

def pivots(code):
    mounts=BASE+[('Crown','Hull',(0,.143,.781))]+[(k,'Crown',p) for k,p,_ in stations(code)]
    if code==116:
        mounts.extend(('Tube'+k,'Flak',(x,.194,1.15)) for k,x in PAIR)
    return mounts

PAIR=(('L',-.14),('R',.14))

def pose(code):
    rig.mounts[0,'Crown'].rotation_euler.z=radians(22)
    for k,_,_ in stations(code):
        rig.mounts[0,k].rotation_euler.x=radians(-15 if k.startswith('Pod') else -26)
def chassis(code,l,big):
    b=1.166 if big else 1.156
    x=.736 if big else .662
    w=.447 if big else .394
    edge=x+.5*w
    trackbed(code,b,edge-.033,w-.055,6)
    bow(b)
    shoulder(code,b,w,x,-.169)
    if l==2:
        box('Intake',IRON,0,-.557,.673,.671,.318,.141)
        label_top('Marker',TEAM,0,-.541,.746,.326,.078)
        if big:
            for s in SIGNS:box('Return',GREY,s*.953,.446,.526,.133,.741,.249)
        return
    # Isolated dark V grooves on a short flat nose.
    box('Basin',GUN,0,-.472,.694,.668,.281,.066,.043,.008)
    for s in SIGNS:
        for j in range(3):
            mark('Wind row',TEAM if j==0 else GREY,[(s*u,-.518+.058*j+v,.729)
                 for u,v in [(.013,0),(.239,-.044),(.239,-.011),(.013,.033)]],(0,0,1))
        box('Rear fender',IRON,s*(edge-.055),.182,.579,.137,.538,.288,.044,.009)
        box('Bridge',GUN,s*(edge+.007),.169,.519,.102,.524,.222,.026,.011,True)
        label_side('Wing marker',TEAM,s*(edge+.061),.17,.457,.335,.027)
        if not l:
            stencil(code,s*(edge+.062),.155,.546,.088)
            label_side('Tag',GOLD,s*(edge+.063),.289,.546,.022,.064)
            for j in range(3):
                label_side('Vent',RUB,s*(edge+.004),.492+j*.057,.551,.024,.13)
        if big:
            plate('Flank panel',GREY,s*.933,[(.32,.187,.423,.919,.057),(.506,.205,.413,.976,.049),
                  (.655,.173,.494,.918,.044)],.01,True)
            label_side('Key',GUN,s*1.038,.68,.51,.334,.112,.024)
            label_side('Key',TEAM,s*1.041,.687,.518,.267,.061,.013)
            if not l:
                for j in range(4):label_top('Return vents',DARK,s*.938,.58+j*.072,.658,.089,.039)
        if not l:
            for j in range(3):label_top('Rear duct',GUN,s*.196,.796+j*.053,.659,.237,.028)
            box('Wake lamp',IRON,s*.358,b-.087,.669,.173,.117,.063,.026,.006)

def bearing(l,big):
    plinth(.143,.357 if big else .374,.804,l)
    if l==2:
        box('Seat',DARK,0,.163,.834,.729 if big else .945,.718,.084)
    else:
        plate('Seat',DARK,0,[(.794,.715,-.168,.483,.09),(.83,.792 if big else 1.023,-.236,.582,.083),
              (.871,.749 if big else .962,-.191,.527,.071)],.007,True)
    if big:optic(l)
    else:shields(l)

def shields(l):
    # Shields stop to either side of the open sightline. The top is deliberately split.
    for s in SIGNS:
        local((s*.121,0,0))
        q=s*.29
        if l==2:
            side('Half shield',WHITE,q,.222,[(-.223,.854),(.489,.854),(.407,1.282),(-.113,1.307)])
            label_top('Band',TEAM,q,.009,1.307,.197,.102)
            dot('Hinge',DARK,(s*.403,.194,1.15),.103,'X',8,s)
            continue
        side('Tripod',IRON,q,.202,[(-.212,.912),(-.171,.834),(.457,.834),(.547,.97),(.261,1.238),
             (.048,1.221)],.009,True)
        side('Split mantle',WHITE,q,.256,[(-.305,1.055),(-.197,.951),(.161,.944),(.356,1.176),
             (.284,1.313),(-.115,1.313),(-.305,1.226)],.014,True)
        label_top('Recess',GUN,q,.003,1.314,.229,.191)
        for y,d in [(-.038,.08),(.049,.048)]:label_top('Sash',TEAM,q,y,1.316,.221,d)
        cover('Front lip',GUN,q,-.287,1.142,.204,.058,.098,.025,.005)
        face('Running strip',ION,q,-.319,1.147,.153,.027,.006)
        disc('Cast bearing',[DARK,ALLOY,GUN,IRON,GUN],(s*.399,.194,1.15),
             [(s*-.057,.133),(s*.039,.133),(s*.056,.116),(s*.057,.091)],'X',14 if not l else 10)
        dot('Band',TEAM,(s*.458,.194,1.15),.074,'X',10,s)
        dot('Cover',IRON,(s*.459,.194,1.15),.052,'X',8,s)
        cover('Retainer',GREY,q,.434,.959,.231,.357,.194,.026,.009)
        if not l:
            dot('Lock',GOLD,(s*.461,.194,1.15),.018,'X',6,s)
            for i in range(4):
                label_side('Grate',IRON,s*.419,-.151+i*.046,1.101,.026,.082)
            grille(q,.437,1.056,.152,.21,4)
            face('Taillight',TAIL,q,.616,.961,.147,.031,.008,False)
            for j in SIGNS:dot('Seat stud',GUN,(q+s*j*.075,.173,1.315),.014,n=6)
    if l<2:
        local((.121,0,0))
        # An offset observation scope, balanced by a serial plate.
        box('Sight housing',DARK,.298,.198,1.336,.173,.178,.118,.029,.009)
        face('Glass pocket',GUN,.298,.107,1.348,.147,.067,.014)
        face('Glint',ION,.298,.105,1.346,.105,.028,.008)
        label_top('Lens hood',GREY,.298,.198,1.397,.136,.134,.025)
        label_top('Lock',GOLD,-.532,.186,1.315,.089,.056)

def flak(l,key,p,tilt):
    # Both receivers sit in a single compact elevating yoke. Only the tubes reciprocate.
    part(key)
    local(p,-tilt)
    tip=1.58
    disc('Cross shaft',IRON,(0,0,0),[(-.371,.083),(.371,.083)],'X',12 if not l else 8)
    if l==2:
        box('Twin saddle',IRON,0,-.071,0,.52,.605,.198)
    else:
        cover('Cradle',DARK,0,-.053,-.021,.51,.572,.175,.035,.009)
        cover('Stiffener',IRON,0,-.232,-.012,.488,.119,.255,.026,.006)
        cover('Drive',GUN,0,.083,.064,.057,.258,.147,.022,.006)
        face('Index',TEAM,0,.22,.076,.042,.048,.006,False)
    for suffix,x in PAIR:
        part(key)
        local(p,-tilt)
        if l==2:
            box('Feed tab',GOLD,x,-.017,.139,.136,.176,.119)
            disc('Breech',GREY,(x,0,0),[(.316,.11),(.578,.087)],'Y',7)
        else:
            cover('Receiver',GREY,x,-.066,.01,.237,.566,.215,.031,.009)
            face('Back plate',GUN,x,.219,.006,.196,.145,.021,False)
            face('Clip',TEAM,x,.221,.014,.101,.035,.005,False)
            box('Guide',GUN,x,-.013,.132,.189,.257,.074,.016,.005)
            for i in range(4):
                box('Feed tabs',GOLD,x,-.101+.056*i,.177,.128,.034,.089,.006,.004)
            cover('Oil channel',IRON,x,-.244,.101,.182,.16,.065,.013,.005)
            label_top('Stripe',TEAM,x,-.232,.135,.118,.045)
            disc('Sleeve',[IRON,GREY,TEAM,GUN,IRON,IRON],(x,0,0),
                 [(.282,.118),(.438,.111),(.521,.099),(.573,.097),(.62,.082)],'Y',12 if not l else 8)
        part('Tube'+suffix)
        local((x,p[1],p[2]),-tilt)
        marker('Pulse',(0,-tip-.003,0))
        if l==2:
            disc('Tube',[GUN,IRON,DARK,TEAM,GUN,RUB],(0,0,0),
                 [(.524,.074),(.706,.057),(tip-.154,.046),(tip-.07,.079),(tip,.079)],'Y',7)
            continue
        n=14 if not l else 9
        disc('Barrel',[DARK,ALLOY,GUN,IRON,GUN,RUB],(0,0,0),
             [(.51,.067),(.711,.066),(.741,.057),(tip-.211,.042),(tip-.112,.045)],'Y',n)
        disc('Flared rim',[IRON,ALLOY,TEAM,IRON,GUN,RUB],(0,0,0),
             [(tip-.194,.046),(tip-.078,.074),(tip-.063,.076),(tip-.034,.076),(tip,.081)],'Y',n)
        dot('Rim',ALLOY,(0,-tip-.001,0),.067,'Y',n)
        dot('Bore',RUB,(0,-tip-.003,0),.045,'Y',n)
        if not l:
            for j in range(5):
                d=.778+j*.045
                disc('Cooling rib',DARK,(0,0,0),[(d,.063),(d+.018,.063)],'Y',10)

def optic(l):
    # A thin wrap-around window marks an optical head. No radar mast or sensor change.
    if l==2:
        box('Elbow',DARK,0,.159,1.178,1.307,.131,.122)
        side('Pilot',GREY,0,.417,[(-.178,.842),(.556,.842),(.392,1.423),(-.07,1.37)])
        box('Lens',GUN,0,.093,1.377,.461,.349,.141)
        face('Glass',ION,0,-.083,1.374,.329,.049)
        box('Hood',WHITE,0,.099,1.454,.48,.417,.061)
        return
    disc('Shoulder stock',DARK,(0,.159,1.192),[(-.677,.077),(.677,.077)],'X',12)
    plate('Flared plinth',GUN,0,[(.855,.617,-.166,.531,.073),(.958,.422,-.206,.604,.048),
          (1.19,.383,-.236,.487,.043)],.011,True)
    side('Spine',GREY,0,.401,[(-.328,.961),(.411,.933),(.556,1.112),(.352,1.362),
         (-.043,1.364),(-.328,1.108)],.01,True)
    cover('Chin',IRON,0,-.324,1.035,.334,.064,.119,.023,.006)
    face('Signal',TEAM,0,-.358,1.041,.201,.036,.006)
    plate('Lens',GUN,0,[(1.304,.391,-.093,.341,.05),(1.357,.494,-.132,.37,.081),
          (1.427,.487,-.131,.377,.084)],.006)
    face('Optical strip',ION,0,-.135,1.39,.296,.031,.008)
    for s in SIGNS:
        mark('Lens return',TEAM,[(s*u,v,w) for u,v,w in
             [(.167,-.134,1.374),(.227,-.073,1.374),(.227,-.073,1.402),(.167,-.134,1.402)]],(s,-1,0))
    plate('Visor',WHITE,0,[(1.425,.508,-.149,.392,.092),
          (1.476,.426,-.071,.33,.077)],.008,True)
    label_top('Scope seam',GUN,0,.053,1.477,.301,.097,.023)
    label_top('Centre',TEAM,0,.053,1.479,.239,.044,.01)
    if not l:
        for s in SIGNS:
            box('Socket',DARK,s*.143,.481,1.085,.072,.246,.243,.017,.005)
            face('Tail signal',TAIL,s*.143,.606,1.122,.043,.069,.008,False)
            dot('Screw',GUN,(s*.117,.196,1.478),.019,n=6)
        for j in range(4):
            label_top('Top slits',IRON,0,.135+j*.043,1.478,.117,.02)
            mark('Chin vent',DARK,[(u,-.331+t*.285,1.111+t*.256)
                for u,t in [(-.103,.142+.153*j),(.103,.142+.153*j),(.103,.224+.153*j),(-.103,.224+.153*j)]],(0,-1,1))

def twin(l,key,p,tilt):
    part(key)
    local(p,-tilt)
    s=1 if p[0]>0 else -1
    tip=1.314
    if l==2:
        box('Pair body',DARK,0,-.065,0,.201,.567,.294)
        box('Pair cap',GREY,0,-.079,.144,.203,.387,.054)
    else:
        cover('Pair body',DARK,0,-.058,0,.217,.536,.294,.037,.007,True)
        cover('Bridge',GREY,0,-.303,0,.211,.243,.27,.042,.005)
        side('Wing cap',WHITE,0,.215,[(-.272,.115),(.221,.092),(.177,.18),(-.173,.18)],.007,True)
        label_top('Key',TEAM,0,-.04,.183,.189,.099)
        if not l:
            for j in range(3):label_top('Relief',IRON,0,.053+j*.037,.183,.127,.022)
            label_side('Orange key',GOLD,s*.111,-.214,.058,.062,.026)
            face('Return',GUN,0,.217,-.018,.143,.142,.019,False)
            face('Check',ALLOY,0,.22,-.018,.082,.082,.018,False)
    for j in SIGNS:
        # Stagger the upper and lower lines slightly in plan so the two pairs read in tactical view.
        x=s*j*.047
        z=.067*j
        marker('PulseHigh' if j>0 else 'PulseLow',(x,-tip-.002,z))
        n=[10,8,5][l]
        if l==2:
            disc('Paired rod',[IRON,GUN,DARK,RUB],(x,0,z),[(.291,.053),(.529,.041),(tip,.033)],'Y',n)
        else:
            disc('Clamp',[IRON,DARK,TEAM,IRON,GUN],(x,0,z),[(.337,.057),(.49,.057),
                 (.531,.056),(.569,.047)],'Y',n)
            disc('Tube',[ALLOY,GUN,IRON,DARK,GUN,RUB],(x,0,z),[(.521,.041),(.602,.04),
                 (tip-.171,.028),(tip-.081,.041),(tip,.041)],'Y',n)
            dot('Tip',ALLOY,(x,-tip-.001,z),.033,'Y',n)
            dot('Centre',RUB,(x,-tip-.002,z),.022,'Y',n)
            if not l:
                for i in range(3):
                    d=.644+i*.044
                    disc('Notch',IRON,(x,0,z),[(d,.042),(d+.02,.042)],'Y',8)

def pod(l,key,p,tilt):
    part(key)
    local(p,-tilt)
    s=1 if p[0]>0 else -1
    if l==2:
        box('Pack',WHITE,0,-.078,0,.246,.779,.354)
        label_top('Seat',TEAM,0,-.167,.178,.24,.187)
        face('Face',GUN,0,-.47,0,.225,.343)
    else:
        cover('Silo',GUN,0,-.072,0,.242,.763,.367,.038,.009,True)
        cover('Magazine',WHITE,0,-.036,0,.254,.658,.388,.043,.009,True)
        cover('Clip',IRON,0,.243,0,.273,.083,.401,.044,.008,True)
        cover('Hood',GREY,0,-.37,0,.259,.084,.39,.042,.007)
        label_top('Collar',GUN,0,-.174,.196,.158,.199)
        label_top('Seat stripe',TEAM,0,-.208,.198,.154,.091)
        label_top('Seat stripe',TEAM,0,-.123,.198,.154,.046)
        label_side('Inset',GUN,s*.129,-.072,0,.419,.214,.039)
        label_side('Sash',TEAM,s*.131,-.093,.064,.334,.042,.008)
        warning(s*.132,-.121,-.032,3,.06)
        if not l:
            for i in range(3):label_top('Port',IRON,0,.041+i*.048,.196,.14,.026)
            for i in SIGNS:
                dot('Rear cap',IRON,(0,.297,i*.086),.069,'Y',8,-1)
                dot('Amber index',TAIL,(0,.3,i*.086),.035,'Y',8,-1)
            for j in SIGNS:
                dot('Brake rivet',GREY,(s*.139,.243,j*.092),.022,'X',6,s)
    for j in SIGNS:
        z=j*.088
        marker('RocketHigh' if j>0 else 'RocketLow',(0,-.494,z))
        if l==2:
            disc('End',[IRON,GUN,GOLD],(0,0,z),[(.46,.074),(.494,.052)],'Y',6)
        else:
            disc('Canister',[ALLOY,GUN,RUB,DARK,GUN],(0,0,z),
                 [(.417,.085),(.462,.085),(.489,.067),(.491,.06)],'Y',10 if not l else 8)
            dot('Tip',GOLD,(0,-.493,z),.048,'Y',8)
            dot('Roundel',DARK,(0,-.494,z),.031,'Y',8)
            if not l:dot('Centre',ALLOY,(0,-.495,z),.018,'Y',8)
def build(code,l):
    big=code==127
    chassis(code,l,big)
    bearing(l,big)
    for key,p,angle in stations(code):
        (flak if not big else pod if key.startswith('Pod') else twin)(l,key,p,angle)
