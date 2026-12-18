"""Light tandem escort and heavy missile carrier. Articulated vectored lift and chin guns."""
from systems import *
from fleet import vectors

def pivots(code):
    h=code==140
    out=[('Hull',None,(0,0,.491))]
    for k,s,x,y,z,*_ in vectors(code):out.append(('Vector'+k,'Hull',(s*x,y,z)))
    if h:
        for k,s in SIDES:out.append(('Pod'+k,'Hull',(s*.749,-.961,.603)))
    out.extend([('Crown','Hull',(0,-.794,.198)),('Pitch','Crown',(0,-.794,.167))])
    for k,s in SIDES if h else [('',0)]:out.append(('Tube'+k,'Pitch',(s*.081,-.903,.167)))
    return out

def build(code,l):
    part('Hull')
    marker('Center',(0,0,.491))
    marker('Keel',(0,-.794,0))
    marker('Wreck',(0,0,.415))
    h=code==140
    if h:bastion(l)
    else:outrider(l)
    for key,s in SIDES:
        part('Hull')
        # The skids are set behind the chin assembly and clear its yaw arc.
        x=s*.318
        box('Keel shoe',IRON,x,.425,.044,.133,.718,.088,.039 if l!=2 else 0,.006,True)
        marker('Foot'+key,(x,.425,0))
        for sign in (-1,1):
            y=.417+sign*.244
            if l==2:
                box('Brace',DARK,x,y,.177,.097,.089,.315)
            else:
                rod('Skid stay',ALLOY,(x,y,.061),(s*.174,y-sign*.116,.317),.048,8)
                if not l:
                    rod('Hydraulic sleeve',IRON,(x,y,.068),(s*.25,y-sign*.063,.185),.059)
                    dot('Index',GOLD,(x+s*.068,y,.043),.023,'X',8,s)
    for station in vectors(code):thrust_unit(*station)
    gun(l,h)

def gun(l,h):
    part('Hull')
    y=-.794
    half=.177 if h else .098
    disc('Thrust race',DARK,(0,y,0),[(.265,.208),(.337,.212)],n=[18,12,8][l])
    part('Crown')
    marker('Yaw',(0,y,.198))
    if l==2:
        box('Traverse',IRON,0,y,.275,.387,.351,.122)
    else:
        disc('Yaw box',[IRON,GUN,ALLOY,GUN],(0,y,0),[(.228,.206),(.258,.243),(.296,.221)],n=16 if not l else 10)
        if not l:
            for j in range(10):
                a=j*pi/5
                dot('Ring bolt',ALLOY,(.172*cos(a),y+.172*sin(a),.227),.013,n=6,sign=-1)
    for s in (-1,1):
        box('Yoke',GREY,s*(half+.038),y,.172,.097,.219,.27,0 if l==2 else .022,.009,True)
        # The broad heel is the reference plane for all three levels.
        box('Stop',IRON,s*(half+.038),y,.033,.109,.163,.066)
        if l!=2:
            disc('Feed bin',DARK,(0,y,.148),[(s*(half+.042),.127),(s*(half+.151),.137)],'X',12 if not l else 8)
            dot('Drum',ALLOY,(s*(half+.153),y,.148),.102,'X',12,s)
            dot('Disc',GUN,(s*(half+.155),y,.148),.071,'X',10,s)
            dot('Clamp',GOLD,(s*(half+.157),y,.148),.034,'X',8,s)
            if not l:
                for j in range(6):
                    a=j*pi/3
                    dot('Lug',DARK,(s*(half+.155),y+.086*cos(a),.148+.086*sin(a)),.013,'X',6,s)
    part('Pitch')
    marker('Aim',(0,y-.167,.167))
    cover('Gun cradle',IRON,0,y-.013,.167,2*half-.021,.299,.147,0 if l==2 else .036,.009,True)
    if l!=2:
        face('IR sight',TEAM,0,y-.166,.216,half*1.483,.044,.009)
        if not l:
            box('Shell chute',GUN,0,y+.071,.107,half*1.464,.136,.092,.019,.003)
            for j in range(3):
                mark('Slots',GREY,[(x,y-.007+.034*j+q,.058) for x,q in octagon(half*1.182,.024,.005)],(0,0,-1))
    for k,s in SIDES if h else [('',0)]:
        part('Tube'+k)
        barrel(s*.081,y-.132,.167,.622 if h else .57,.046 if h else .049,'Muzzle'+k)


def bastion(l):
    # A compact armoured attack deck and separate traversing chin, with no tail boom.
    body('Keel',GUN,0,[(-1.281,.428,.374,.516),(-1.016,.687,.314,.583),
        (-.534,.802,.305,.715),(.017,.858,.209,.677),(.726,.783,.219,.589),
        (1.188,.618,.404,.558)],.01)
    body('Citadel',GREY,0,[(-1.307,.401,.423,.617),(-1.079,.665,.479,.701),
        (-.398,.814,.49,.87),(.354,.934,.339,.864),(.784,.784,.348,.74),
        (1.109,.554,.416,.614)],.009)
    sight(0,-1.359,.516,.443,.154,twin=False)
    body('Slope armour',WHITE,0,[(-1.307,.369,.579,.656),(-1.17,.569,.611,.701),
        (-.637,.64,.652,.812)],.007)
    pane(0,-1.169,.689,.522,.737,.251)
    if l!=2:
        body('Carapace',WHITE,0,[(-.559,.526,.634,.863),(-.383,.571,.743,.969),
             (.263,.571,.753,.969),(.656,.46,.576,.828),(.92,.363,.643,.697)])
        badge(0,-1.302,.66,-1.175,.705,.173)
        spine(0,-.063,.97,.318,.569,5)
        box('Belly heat sink',IRON,0,.246,.242,.419,.839,.14,.042,.01)
        under_hatch(0,.261,.172,.37,.751)
        if not l:
            for j in range(5):
                v=.367+.049*j
                mark('Cooling',DARK,[(x,y+v,.974-(y+v-.263)*.359) for x,y in octagon(.224,.023,.007)],(0,1,1))
    for k,s in SIDES:
        part('Hull')
        # Forward trunnion. Only the shaft enters the cradle's swept profile.
        x=s*.749
        if l!=2:
            disc('Pod spindle',ALLOY,(x,-.961,.603),[(-s*.481,.107),(-s*.222,.117)],'X',10)
            body('Cockpit cheek',WHITE,s*.348,[(-1.117,.106,.502,.649),
                (-.872,.179,.427,.746),(-.451,.193,.462,.819),(-.267,.151,.413,.749)])
        else:box('Pod pin',GREY,s*.394,-.961,.603,.235,.156,.149)
        # Swept rear deck connecting each pair of tilting wing-end jets.
        deck('Spar',IRON,s,[(.221,-.39),(1.058,-.475),(1.083,-.394),(1.083,.033),
             (.664,.189),(.474,.156),(.468,.794),(.224,.789)],.74,.246,.012)
        deck('Pauldrons',WHITE,s,[(.319,-.38),(.998,-.427),(1.043,-.339),
            (1.043,-.116),(.752,.144),(.509,.129),(.486,.543),(.336,.671)],.797,.144,.012)
        deck('Rear hinge plate',IRON,s,[(.198,.416),(.483,.523),(.483,.897),
            (.371,1.03),(.196,1.043)],.836,.214,.006)
        if l!=2:
            wing_id(s,.695,.949,lambda a:-.373,lambda a:.784-a*.941,.797)
            box('Armoured cable vault',DARK,s*.42,.203,.811,.219,.774,.208,.047,.009,True)
            box('Wing root fairing',GREY,s*.422,.156,.917,.201,.485,.083,.043,.006,True)
            slotted(s*.422,.172,.96,.145,.294,6)
            if not l:
                label_top('Hazard',GOLD,s*.422,-.04,.962,.114,.031)
                for j in range(4):
                    label_top('Step',IRON,s*.317,.406+j*.051,.919,.047,.02)
                label_top('Indicator',TEAM,s*.427,.466,.917,.092,.135,.018)
                box('Chin guard',DARK,s*.276,-1.067,.493,.07,.214,.183,.024,.004)
                face('Range finder',GOLD,s*.275,-1.178,.531,.042,.023,.004)
        else:label_top('Wing ID',TEAM,s*.814,-.244,.8,.234,.183)
        short_fin(s,.327,.754,.792,.472,.249,15)
        slot(s*.168,1.221,.487,.271,.147,'Jet'+k)
        rockets(k,s,l)

def rockets(k,s,l):
    # Six individual visual launch origins per side. The volley does not change the simulation.
    part('Pod'+k)
    x=s*.749
    y=-.961
    z=.603
    local((x,y,z))
    if l==2:
        cover('Rocket magazine',IRON,0,-.082,0,.547,.884,.396,0)
        face('Six cells',RUB,0,-.525,0,.522,.358)
        label_top('Roof',WHITE,0,-.015,.2,.542,.651)
        label_top('ID',TEAM,0,-.119,.204,.409,.177)
    else:
        cover('Rocket magazine',IRON,0,-.021,0,.547,.764,.396,.063,.009,True)
        cover('Ablative bezel',GREY,0,-.347,0,.598,.19,.438,.064,.007,True)
        face('Honeycomb',RUB,0,-.444,0,.559,.395,.059)
        box('Blast plate',WHITE,0,-.022,.191,.546,.606,.119,.061,.009,True)
        box('Feed plate',DARK,0,.311,.068,.502,.136,.279,.032,.007)
        face('Reload',ALLOY,0,.381,.041,.381,.139,.023,False)
        wrap(s*.002,-.094,.251,.522,.192,.049)
        slotted(0,.142,.252,.266,.153,3)
        disc('Side lock',GUN,(0,0,0),[(s*.235,.159),(s*.291,.167)],'X',10)
        for n,(m,a) in enumerate([(ALLOY,.129),(DARK,.104),(TEAM,.053)]):
            dot('Stop',m,(s*(.293+.002*n),0,0),a,'X',10,s)
        if not l:
            bolts(0,-.111,.252,.446,.291,.011)
            label_side('Lanyard',GOLD,s*.275,.223,-.034,.073,.16,.015)
    for j in range(6):
        a=(j%3-1)*.169
        b=(j//3-.5)*.174
        marker('Rocket'+k+str(j+1),(a,-.527,b))
        if l==2:
            dot('Round',GOLD,(a,-.527,b),.059,'Y',6)
            continue
        if l==1:
            dot('Protective ring',ALLOY,(a,-.447,b),.072,'Y',8)
            disc('Rocket tip',GOLD,(a,-.446,b),[(0,.055),(.081,.022)],'Y',6)
            continue
        n=10
        disc('Tube rim',[ALLOY,IRON,GUN,RUB],(a,-.443,b),[(0,.078),(.027,.081),(.031,.064)],'Y',n)
        disc('Rocket nose',[DARK,GOLD,TAIL,GUN,GOLD],(a,-.465,b),
             [(-.014,.054),(.019,.055),(.053,.028),(.062,.024)],'Y',n)
        if not l:dot('Fuse',LED,(a,-.528,b),.014,'Y',6)
    rig.space=Matrix.Identity(4)


def outrider(l):
    # A tandem two-seat airframe perched under a raised pair of short swept wings.
    body('Hull liner',DARK,0,[(-1.214,.263,.367,.506),(-.856,.528,.307,.61),
        (-.268,.612,.289,.696),(.369,.447,.204,.539),
        (.746,.256,.303,.561),(1.507,.118,.522,.645)],.007)
    body('Tandem shell',GREY,0,[(-1.214,.264,.477,.591),(-.741,.496,.427,.708),
        (-.319,.692,.416,.815),(.168,.578,.387,.816),
        (.561,.381,.387,.688),(1.417,.145,.562,.663)],.009)
    sight(0,-1.264,.492,.289,.139)
    pane(0,-1.118,.631,.372,.591,.183)
    pane(0,-.625,.79,.407,.517,.202)
    if l!=2:
        body('Cheek cap',WHITE,0,[(-1.21,.302,.491,.629),(-.895,.436,.503,.704),(-.571,.463,.529,.728)])
        body('Crew bridge',WHITE,0,[(-.179,.328,.701,.917),(-.079,.435,.75,.961),
             (.111,.459,.729,.963),(.473,.328,.603,.778),(.627,.216,.521,.731)],.008)
        label_top('Downlink',GUN,0,.016,.964,.286,.124,.027)
        label_top('Emitter',ION,0,.018,.966,.218,.052,.021)
        if not l:
            for k in range(5):
                v=.187+.042*k
                mark('Heat bypass',DARK,[(x,y+v,.969-(y+v-.111)*.511) for x,y in octagon(.254,.023,.007)],(0,1,1))
            under_hatch(0,.302,.196,.211,.377)
        box('Tail collar',GUN,0,.632,.486,.267,.213,.271,.033,.005)
        box('Tail strip',TEAM,0,.628,.627,.182,.079,.039,.016,.003)
    for k,s in SIDES:
        deck('High wing',IRON,s,[(.127,-.512),(.827,-.088),(.827,.299),(.159,.403)],.719,.181,.009)
        deck('Brace panel',WHITE,s,[(.191,-.431),(.754,-.085),(.793,.222),(.221,.325)],.774,.09,.007)
        wing_id(s,.436,.677,lambda x:.628*x-.472,lambda x:.32-.14*x,.774)
        if l!=2:
            body('Ammunition bin',WHITE,s*.291,[(-.93,.09,.434,.543),(-.716,.197,.383,.66),
                (-.42,.196,.427,.72),(-.156,.141,.503,.704)])
            cover('Tracking head',GUN,s*.304,-.807,.518,.116,.247,.153,.023,.006)
            face('Track',ION,s*.304,-.934,.51,.073,.043,.011)
            if not l:
                for i in range(3):
                    y=-.598+.048*i
                    mark('Access',IRON,[(s*.289+x,v+y,.665+.202*(v+y+.716)) for x,v in octagon(.092,.025,.007)],(0,-1,1))
                rail(s,.326,-.302,.703,-.071,.018,.778,DARK)
                for j in (0,1):
                    label_top('Fastener',GOLD,s*(.724-j*.047),.151,.779,.027,.047)
                rod('Pylon',ALLOY,(s*.174,.453,.493),(s*.736,.264,.666),.033)
        # Tail plane forks around a single hot aperture.
        deck('V stabiliser',GREY,s,[(.018,.846),(.543,1.394),(.569,1.543),(.419,1.571),
            (.044,1.331)],.643,.091,.005)
        if l!=2:
            rail(s,.185,1.144,.461,1.427,.067,.646,WHITE)
            rail(s,.363,1.341,.473,1.481,.049,.649,TEAM)
            rail(s,.073,.824,.074,1.291,.023,.677,TEAM)
            body('Tail shield',WHITE,s*.084,[(.524,.148,.54,.713),(.707,.12,.547,.742),(1.264,.064,.565,.666)])
    fin(135,0,.746,.592,.763,.528)
    slot(0,1.584,.579,.206,.151,'Jet')

