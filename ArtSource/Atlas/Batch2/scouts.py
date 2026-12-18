"""Optical drone, yawing planar array and open-ring strategic radar."""
from systems import *
TABS={130:(.888,.348,.221,.391),134:(.843,.737,.273,.469),121:(1.149,.83,.292,.308)}

def pivots(code):
    result=[('Hull',None,(0,0,.214)),('Optic','Hull',(0,-1.032,.129))]
    if code!=130:
        origin=(0,.067,.694)
        result.extend([('Radar','Hull',origin),('Indicator','Radar',origin)])
    x,y,z,_=TABS[code]
    for k,s in SIDES:result.append(('Tab'+k,'Hull',(s*x,y,z)))
    return result

def build(code,l):
    part('Hull')
    marker('Keel',(0,-1.032,0))
    marker('Center',(0,0,.214))
    marker('Wreck',(0,.033,.241))
    if code==130:drone(l)
    else:
        if code==134:relay(l)
        else:observatory(l)
        array(code,l,code==121)
    for k,s in SIDES:
        part('Tab'+k)
        x,y,z,w=TABS[code]
        if l==2:
            box('Tab',GREY,s*x,y+.052,z,w,.173,.043)
        else:
            deck('Control fin',GREY,s,[(x-w*.5,y),(x+w*.5,y),(x+w*.5,y+.086),
                (x+w*.317,y+.149),(x-w*.411,y+.11)],z+.022,.044,.004)
            label_top('Index',TEAM,s*x,y+.054,z+.023,w*.67,.043)
            for i in (-1,1):disc('Pivot',IRON,(s*(x+i*w*.293),y,z),[(-.025,.041),(.025,.041)],'X',8)
    part('Optic')
    optics(l)

def optics(l):
    y=-1.032
    marker('Sight',(0,y-.186,.101))
    # Z pivot sweeps below the nose, preserving a gap even in the far silhouette.
    if l==2:
        box('Optic',DARK,0,y,.106,.231,.264,.212)
        face('Glass',ION,0,y-.135,.104,.164,.099)
        return
    disc('Gimbal',[GUN,ALLOY,IRON,DARK],(0,y,0),[(.193,.084),(.221,.104),(.264,.092)],n=12)
    cover('Sensor',IRON,0,y,.105,.283,.236,.21,.062,.008,True)
    disc('Objective',[GREY,GUN,ALLOY,DARK,IRON,RUB],(0,y,.106),
         [(.065,.102),(.124,.103),(.147,.094),(.173,.094),(.181,.079)],'Y',10 if l else 16)
    dot('Glass',TEAM,(0,y-.183,.106),.066,'Y',12)
    dot('Spot',ION,(0,y-.184,.106),.039,'Y',10)
    if not l:
        dot('Catchlight',LED,(.018,y-.185,.136),.014,'Y',8)
        for s in (-1,1):
            disc('Trunnion',ALLOY,(0,y,.107),[(s*.115,.072),(s*.158,.069)],'X',10)
            dot('Axis',GUN,(s*.159,y,.107),.046,'X',8,s)
            dot('Nut',GOLD,(s*.16,y,.107),.027,'X',6,s)


def array(code,l,big):
    ctr=(0,.067,0)
    for s in (-1,1):
        if l==2:
            box('Truss',GREY,s*.123,.061,.501,.084,.251,.269)
            continue
        side('Truss',GREY,s*.123,.081,[(-.308,.376),(.365,.346),(.229,.544),
            (.178,.648),(-.045,.648),(-.071,.514)],.009,True)
        if not l:
            rod('Brace',ALLOY,(s*.157,-.187,.431),(s*.157,.052,.587),.026)
            rod('Brace',ALLOY,(s*.157,.279,.418),(s*.157,.15,.582),.026)
            dot('Bearing nut',GOLD,(s*.169,.098,.599),.032,'X',8,s)
    disc('Bearing',IRON,ctr,[(.568,.163),(.664,.167)],n=8 if l==2 else 16)
    if l!=2:
        disc('Seal',ALLOY,ctr,[(.608,.18),(.642,.18)],n=12)
        for j in (-1,1):
            label_side('Feed',GOLD,j*.176,.088,.638,.079,.028)
    part('Radar')
    marker('Survey',(0,.067,.913))
    disc('Carrier',GREY,ctr,[(.656,.139),(.705,.174)],n=8 if l else 16)
    if big:orbit(l,ctr)
    else:wideband(l,ctr)


def drone(l):
    # Single camera occupies the entire chin. Swept stabilisers turn up at the tips.
    body('Needle',GUN,0,[(-1.168,.143,.251,.357),(-.872,.351,.224,.381),
        (-.679,.459,.13,.422),(-.311,.481,.051,.396),(.31,.362,.077,.314),
        (.647,.201,.139,.296)],.006)
    body('Monocoque',WHITE,0,[(-1.16,.172,.291,.381),(-.721,.428,.269,.452),
        (-.387,.488,.212,.456),(-.092,.436,.26,.456),(.423,.254,.211,.367)])
    if l!=2:
        badge(0,-.993,.411,-.793,.444,.186)
        slotted(0,-.521,.457,.236,.241,4)
        box('Spinal ridge',DARK,0,-.092,.436,.298,.366,.093,.046,.009)
        label_top('Spinal cell',TEAM,0,-.096,.484,.146,.246,.027)
        label_top('Flight relay',ION,0,-.121,.485,.046,.132,.01)
        cover('Laser bezel',IRON,0,-1.146,.304,.174,.137,.097,.027,.005)
        face('Laser',ION,0,-1.217,.312,.094,.034,.006)
        if not l:
            for s in (-1,1):
                rod('Whisker',ALLOY,(s*.092,-1.115,.321),(s*.163,-.723,.381),.01,6)
                rod('Guide needle',GOLD,(s*.091,-1.122,.322),(s*.117,-1.291,.323),.008,6)
    slot(0,.725,.228,.227,.148,'Jet')
    for k,s in SIDES:
        marker('Trail'+k,(s*1.457,.553,.271))
        wingblade(s,[(.126,-.674,.111),(.492,-.451,.221),(.641,-.267,.319),
            (1.132,.066,.319),(1.441,.294,.536),(1.531,.398,.54)],.296,.126,WHITE,False)
        if l==2:
            label_top('Stripe',TEAM,s*.802,.146,.298,.234,.207)
        else:
            wing_id(s,.65,.943,lambda x:.678*x-.617,lambda x:.259,.297)
            deck('Flange',GREY,s,[(.227,-.508),(.462,-.347),(.518,.117),
                (.289,.067)],.34,.077,.005)
            rail(s,.319,-.394,.39,.063,.027,.343,DARK)
            rail(s,1.187,.213,1.399,.365,.017,.301,TEAM)
            if not l:
                for x in (.258,.514,1.144,1.192):
                    dot('Lug',DARK,(s*x,.185 if x>1 else -.088,.302),.013,n=6)
                label_top('Emitter',GOLD,s*1.101,.227,.298,.061,.026)
                for i in range(3):
                    label_top('Edge notch',IRON,s*.575,-.141+.052*i,.298,.079,.029)
        short_fin(s,1.311,.26,.255,.432,.244,37)
        if l!=2:
            body('Outboard blister',DARK,s*.246,[(-.279,.165,.144,.277),
                (.038,.191,.143,.345),(.411,.117,.168,.261),(.581,.057,.193,.242)])
            face('Navigation',TAIL,s*.246,.583,.212,.043,.019,.006,False)
            if not l:bolts(s*1.235,.289,.3,.104,.071,.008)


def relay(l):
    # A forward optical gondola hangs under a hammer-shaped shoulder. Two
    # vertical outside tips stand well clear of the rotating radar plank.
    if l==2:
        spar('Cabin',WHITE,0,[(-1.217,.251,.262,.39),(-.83,.482,.24,.438),
            (-.435,.667,.076,.476),(.321,.635,.109,.475),(.886,.301,.147,.34)])
        face('Headlight',ION,0,-1.218,.32,.178,.037)
        for k,s in SIDES:
            marker('Trail'+k,(s*1.246,1.097,.326))
            deck('Shoulder',WHITE,s,[(.204,-.312),(.57,-.254),(1.382,-.463),
                 (1.428,.102),(1.124,.701),(.214,.687)],.413,.192)
            label_top('Stripe',TEAM,s*.844,.088,.415,.263,.51)
            spar('Receiver',DARK,s*1.213,[(-.647,.164,.256,.362),(-.328,.301,.14,.494),
                 (1.128,.129,.253,.344)])
            short_fin(s,1.196,.382,.31,.711,.428,-12)
        slot(0,1.046,.251,.35,.197,'Jet')
        return
    body('Sling',IRON,0,[(-1.216,.264,.26,.352),(-.86,.486,.231,.429),
        (-.703,.617,.134,.412),(.172,.697,.076,.476),(.521,.506,.119,.428),(.883,.334,.137,.337)],.009)
    body('Casing',WHITE,0,[(-1.228,.21,.316,.392),(-.946,.444,.296,.458),
        (-.637,.593,.234,.466),(-.327,.672,.292,.473),(.329,.642,.311,.478),
        (.812,.288,.239,.355)],.009)
    cover('Sight brow',GUN,0,-1.182,.316,.26,.171,.103,0 if l==2 else .021,.004)
    face('Headlight',ION,0,-1.269,.317,.173,.031)
    if l!=2:
        badge(0,-1.185,.405,-.987,.454,.198)
        body('Scanner blister',RUB,0,[(-.915,.239,.411,.488),(-.716,.353,.406,.564),
            (-.534,.391,.433,.557),(-.377,.316,.388,.474)])
        mark('Night lens',DARK,[(x,y,.492+(y+.915)*.3819) for x,y in
            [(-.088,-.887),(.088,-.887),(.119,-.736),(-.119,-.736)]],(0,-1,1))
        label_top('Antenna line',TEAM,0,-.695,.566,.204,.033,.008)
        under_hatch(0,.008,.074,.354,.373)
        if not l:
            for s in (-1,1):
                box('Belly array',DARK,s*.198,-.233,.167,.124,.577,.113,.032,.009)
                label_side('Pulse',TEAM,s*.26,-.254,.162,.283,.033)
    for k,s in SIDES:
        marker('Trail'+k,(s*1.246,1.097,.326))
        wingblade(s,[(.134,-.318,.696),(.628,-.282,.703),(1.122,-.451,.703),
            (1.388,-.466,.371),(1.439,-.387,.021)],.368,.172,GREY,False)
        deck('Survey wing',WHITE,s,[(.357,-.236),(.598,-.222),(1.333,-.387),
            (1.304,.132),(1.113,.47),(.553,.454),(.369,.231)],.414,.073,.007)
        wing_id(s,.681,.978,lambda v:-.032-.203*v,lambda v:.376,.414)
        # Swept-over vertical vanes aft of the sensors. Both ends lie behind the aerial sweep.
        x=s*1.213
        body('Tip receiver',DARK,x,[(-.647,.146,.262,.375),(-.357,.294,.131,.491),
            (.084,.273,.164,.443),(.865,.176,.229,.368),(1.13,.119,.255,.341)],.007)
        if l!=2:
            body('Radome',WHITE,x,[(-.579,.158,.303,.404),(-.437,.226,.316,.494),
                (-.101,.258,.367,.507),(.214,.226,.281,.443)])
            sight(x,-.697,.324,.168,.107,'Tip pulse',False)
            for j in (-1,1):
                label_top('Calibration',TEAM,x,-.288+j*.064,.509,.131,.085)
            face('Tail pulse',TAIL,x,1.132,.305,.062,.027,.006,False)
            rail(s,.415,-.112,.532,.313,.038,.417,DARK)
            label_top('Receiver',DARK,s*.493,.454,.372,.233,.296,.033)
            if not l:
                for j in range(4):
                    label_top('Spar plates',ALLOY,s*.494,.372+.053*j,.375,.197,.026)
                rod('Guard rail',ALLOY,(x-s*.121,-.057,.446),(x-s*.073,.593,.412),.012)
                label_top('Probe',GOLD,s*.472,-.079,.419,.054,.116,.012)
        canted_fin(134,s,1.196,.382,.31,.711,.428,-12)
    slot(0,1.046,.251,.35,.197,'Jet')

def wideband(l,ctr):
    # Pivoted short phased array, faceted protective end shoes and a luminous centreline.
    cover('Array core',DARK,0,.067,.776,1.331,.221,.197,.037 if l!=2 else 0,.005,True)
    if l!=2:
        box('Scanner lid',WHITE,0,.067,.877,1.168,.262,.068,.051,.007,True)
        label_top('Median',DARK,0,.067,.913,.329,.244,.041)
        for s in (-1,1):
            box('End shoe',GREY,s*.613,.067,.79,.143,.329,.231,.043,.007,True)
            label_top('Contact',TEAM,s*.614,.067,.906,.074,.213,.034)
            face('White',ALLOY,s*.611,-.1,.764,.083,.117,.017)
            label_top('Band',TEAM,s*.326,.067,.913,.181,.209,.016)
            face('Tiles',RUB,0,.067+s*.112,.774,1.048,.133,.027,s<0)
            if not l:
                for j in range(10):
                    face('Module',IRON,(j-4.5)*.101,.067+s*.114,.781,.086,.116,.01,s<0)
                for j in [-1,1]:dot('Contact',GOLD,(s*.469,.067+j*.071,.914),.019,n=8)
    else:
        label_top('Band',TEAM,0,.067,.878,.541,.188)
    part('Indicator')
    face('Sweep',ION,0,-.052,.782,.99,.036)
    label_top('Light',ION,0,.067,.914 if l!=2 else .884,.235,.073,.016)


def observatory(l):
    # A high-aspect joined wing. Both openings are geometric all the way through LOD2.
    body('Centre spar',DARK,0,[(-1.295,.229,.239,.382),(-.831,.462,.237,.457),
        (-.683,.526,.126,.434),(.041,.619,.098,.432),(.629,.539,.122,.446),
        (1.206,.377,.198,.414),(1.464,.254,.256,.377)],.008)
    body('Astral deck',WHITE,0,[(-1.282,.239,.331,.413),(-1.058,.458,.309,.49),
        (-.508,.602,.332,.526),(.133,.611,.323,.507),(.659,.538,.307,.552),
        (1.141,.413,.316,.48),(1.497,.179,.291,.382)],.009)
    sight(0,-1.324,.309,.245,.101,twin=False)
    if l!=2:
        body('Bridge glass',GUN,0,[(-1.11,.283,.407,.517),(-.869,.497,.397,.636),
            (-.753,.497,.48,.639),(-.489,.316,.417,.526)])
        for s in (-1,1):
            mark('Navigator pane',DARK,[(s*x,y,.522+.49*(y+1.11)) for x,y in
                [(.017,-1.075),(.081,-1.075),(.159,-.889),(.017,-.889)]],(0,-1,1))
            mark('Shield line',TEAM,[(s*x,y,.525+.49*(y+1.11)) for x,y in
                [(.019,-1.023),(.104,-1.023),(.117,-.991),(.019,-.991)]],(0,-1,1))
        box('Aft heat shield',GREY,0,.963,.498,.297,.428,.096,.051,.007)
        slotted(0,.973,.547,.212,.317,6)
        badge(0,-1.269,.42,-1.115,.476,.171)
        face('Formation',TAIL,0,1.497,.357,.106,.036,.009,False)
        if not l:
            for j in range(3):
                y=.129+j*.153
                under_hatch(0,y,.105+j*.005,.311,.132)
    for k,s in SIDES:
        marker('Trail'+k,(s*1.94,.478,.288))
        # Narrow forward wing and a structural return spar form a continuous loop.
        wingblade(s,[(.152,-.917,-.128),(.751,-.813,-.333),(1.674,-.397,-.098),
            (2.071,-.184,.142),(2.171,-.066,.164)],.402,.149,WHITE,False)
        deck('Forward brace',IRON,s,[(.423,-.653),(.827,-.429),(.853,-.032),(.755,.153),
            (.514,.223)],.378,.204,.005)
        deck('Return wing',GREY,s,[(.143,.794),(.507,.567),(1.081,.466),(1.858,.219),
            (1.931,-.143),(2.169,.087),(2.1,.364),(1.418,.791),(.752,.799),(.272,1.232)],.369,.136,.008)
        deck('Wingtip shoe',DARK,s,[(1.873,-.203),(2.097,-.127),(2.151,.029),
             (2.084,.364),(1.883,.466),(1.816,.289)],.414,.212,.007)
        # Survey outriggers are fixed; the aperture remains visible between the two spars.
        x=s*.557
        if l==2:
            spar('Spline drive',IRON,x,[(-.629,.166,.197,.391),(-.423,.356,.093,.5),(.723,.217,.156,.331)])
        else:body('Spline drive',IRON,x,[(-.629,.166,.197,.371),(-.443,.384,.13,.486),
             (.101,.316,.085,.44),(.463,.263,.126,.376),(.723,.217,.156,.331)],.006)
        if l!=2:
            body('Outrigger casing',GREY,x,[(-.597,.184,.269,.424),(-.405,.271,.232,.535),
                (-.116,.314,.284,.531),(.163,.226,.287,.467),(.431,.194,.283,.407)])
            wrap(x,-.276,.536,.211,.176,0)
            wing_id(s,1.028,1.438,lambda a:.451*a-1.082,lambda a:.255*a-.563,.402)
            deck('Return foil',WHITE,s,[(.72,.581),(1.121,.513),(1.751,.315),(1.921,.386),
                (1.371,.72),(.739,.738)],.389,.052,.004)
            rail(s,1.168,.603,1.739,.419,.031,.392,IRON)
            rail(s,1.212,.642,1.511,.543,.019,.395,TEAM)
            deck('Tip cap',WHITE,s,[(1.914,-.136),(2.044,-.071),(2.084,.048),
                 (2.027,.34),(1.938,.371),(1.899,.272)],.468,.081,.006)
            rail(s,1.998,-.021,1.95,.25,.046,.471,ION)
            if not l:
                slotted(x,-.072,.523,.149,.123,4)
                for j in range(4):
                    rail(s,.85+j*.034,-.693+j*.015,.88+j*.034,-.461+j*.017,.012,.405,DARK)
                for j in range(3):
                    label_top('Inspection',GOLD,s*(1.613+j*.046),-.249+.024*j,.406,.021,.086)
        else:
            label_top('Line',TEAM,s*1.154,-.398,.406,.427,.187)
        slot(x,.868,.243,.229,.144,'Jet'+k)
        short_fin(s,.193,1.009,.397,.488,.277,41)


def orbit(l,ctr):
    # An annular antenna carried by a four-arm yoke. Open arcs expose the spindle and the aircraft below.
    n=(40,24,14)[l]
    def point(rad,phi,z):return (rad*cos(phi),.067+rad*sin(phi),z)
    profile=[(.434,.729),(.572,.668),(.692,.721),(.692,.803),
         (.631,.861),(.512,.861),(.444,.804),(.434,.729)]
    if l==2:
        profile=[(.43,.722),(.685,.722),(.685,.84),(.43,.84),(.43,.722)]
        paints=[IRON,GUN,WHITE,DARK]
    else:paints=[DARK,GREY,GUN,ALLOY,WHITE,ALLOY,IRON]
    loft('Azimuth ring',paints,[[point(r,2*pi*j/n,z) for j in range(n)] for r,z in profile],caps=False)
    for i in range(4):
        rig.space=Matrix.Translation((0,.067,0))@Matrix.Rotation(i*pi/2,4,'Z')
        box('Truss',IRON,0,.309,.767,.126,.512,.107,0 if l==2 else .026,.006)
        if l!=2:
            box('Armour shoe',WHITE,0,.343,.818,.114,.34,.071,.019,.004)
            label_top('Pulse guide',TEAM,0,.34,.855,.062,.21,.018)
            if not l:
                for s in (-1,1):
                    rod('Stay',ALLOY,(s*.027,.217,.76),(s*.144,.449,.787),.022)
                    label_top('Latch',GOLD,s*.137,.552,.863,.074,.037,.01)
    rig.space=Matrix.Identity(4)
    disc('Hub',GREY,ctr,[(.681,.172),(.842,.212)],n=10 if l else 16)
    dot('Axis',GUN,(0,.067,.846),.167,n=12)
    if l!=2:
        disc('Hub cover',WHITE,ctr,[(.842,.147),(.881,.117)],n=12)
        if not l:
            for j in range(40):
                a=j*2*pi/40
                mark('Joint',DARK if not j%5 else GREY,
                    [point(r,a+da,.862) for da,r in [(-.012,.512),(.012,.512),(.014,.628),(-.014,.628)]],(0,0,1))
            for i in range(8):
                p=pi*(i+.5)/4
                dot('Set screw',DARK,point(.572,p,.864),.014,n=6)
    for j in range(2):
        rig.space=Matrix.Translation((0,.067,0))@Matrix.Rotation(j*pi,4,'Z')
        box('Tracking blade',DARK,0,.57,.851,.28,.129,.076,0 if l==2 else .021,.004)
        label_top('Scan index',TEAM,0,.57,.892,.219,.079,.017 if l!=2 else 0)
    rig.space=Matrix.Identity(4)
    part('Indicator')
    dot('Azimuth lamp',ION,(0,.067,.883 if l!=2 else .851),.091,n=10)
    for j in range(n):
        if j%(n//2)>=n//4:continue
        lo=j*2*pi/n+.004
        hi=(j+1)*2*pi/n-.004
        mark('Moving band',ION,[point(.696,a,z) for a,z in [(lo,.747),(hi,.747),(hi,.781),(lo,.781)]],
            (cos(lo),sin(lo),0))
        if l!=2:
            mark('Running strip',TEAM,[point(r,a,.865-.95*(r-.631)) for a,r in
                [(lo,.651),(hi,.651),(hi,.674),(lo,.674)]],(0,0,1))

