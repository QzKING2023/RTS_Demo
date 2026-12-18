"""Short delta, swept twin tail, and a long arrow interceptor."""
from airframe import *

def pivots(code):
    if code!=105:
        h=code==137
        x,y,z=(.805,1.159,.255) if h else (.737,1.069,.245)
        return [('Hull',None,(0,0,.254))]+[('Elevon'+k,'Hull',(s*x,y,z)) for k,s in SIDES]+(
            [('Cannon'+k,'Hull',(s*.082,-1.48,.203)) for k,s in SIDES] if h else
            [('Cannon','Hull',(0,-1.233,.219))])
    out=[('Hull',None,(0,0,.24))]
    for suffix,s in SIDES:
        out.append(('Elevon'+suffix,'Hull',(s*.832,.777,.25)))
    out.append(('Cannon','Hull',(0,-1.337,.213)))
    return out

def build(code,l):
    if code!=105:return interceptor(code,l)
    part('Hull')
    marker('Wreck',(0,0,.24))
    marker('Center',(0,0,.24))
    marker('Keel',(0,0,0))
    # The chin and the intakes leave a single continuous delta in plan.
    if l==2:
        body('Monocoque',GREY,0,[(-1.468,.147,.159,.306),(-.472,.525,0,.452),(.887,.523,0,.447),(1.18,.293,.086,.372)],0)
    else:
        body('Chine',DARK,0,[(-1.41,.164,.125,.278),(-.837,.422,.064,.321),
            (-.375,.564,0,.329),(.557,.595,0,.322),(1.023,.402,.061,.336)])
        body('Upper skin',GREY,0,[(-1.462,.163,.142,.273),(-.868,.361,.175,.412),
            (-.552,.469,.148,.464),(.426,.651,.151,.481),(.766,.543,.116,.455),
            (.988,.412,.082,.404)])
        body('Radome',IRON,0,[(-1.47,.163,.139,.277),(-1.07,.324,.113,.376)],.004)
        body('Dorsal spine',WHITE,0,[(-.289,.343,.343,.532),(.104,.416,.382,.566),
              (.637,.309,.32,.482),(.842,.186,.323,.421)])
        badge(0,-1.05,.375,-.834,.427,.164)
        label_top('Stripe',TEAM,0,-.071,.561,.165,.073)
        if not l:
            for s in (-1,1):
                rod('Intake rail',ALLOY,(s*.136,-1.04,.252),(s*.249,-.42,.271),.021)
                for j in range(3):
                    y=-1.35+j*.042
                    dot('Fastener',SILVER,(s*(.1+j*.009),y,.237),.008,'X',6,s)
            for j in range(5):
                y=-.245+j*.119
                mark('Keel panel',IRON,[(x,y+t,-.00065) for x,t in octagon(.27,.094,.024)],(0,0,-1))
    pane(0,-.883,.408,.323,.777,.244)
    fin(code,0,.188,.423,1.076,.516)
    exhaust(0,1.284,.239,.211)
    for key,s in SIDES:
        part('Hull')
        delta(s,l)
        intake(s,l)
        part('Elevon'+key)
        deck('Elevon',DARK,s,[(.554,.772),(1.136,.772),(1.177,.862),(.61,.91),(.554,.891)],.283,.066,.008)
        if l<2:
            decal('Trailing edge',ALLOY,s,[(.609,.799),(1.108,.799),(1.133,.843),(.626,.879)],.285)
            for u in (.618,1.049):
                disc('Bushing',GUN,(s*u,.779,.25),[(-.043,.045),(.043,.045)],'X',8)
    part('Cannon')
    marker('Muzzle',(0,-1.571,.213))
    if l==2:
        box('Muzzle',GUN,0,-1.47,.213,.103,.196,.103)
    else:
        disc('Cannon sleeve',[GUN,ALLOY,IRON,GUN,RUB],(0,-1.413,.213),
             [(0,.066),(.066,.066),(.084,.052),(.158,.053)],'Y',10)
        dot('Bore',ALLOY,(0,-1.573,.213),.038,'Y',10)
        dot('Bore',RUB,(0,-1.575,.213),.027,'Y',10)

def delta(s,l):
    deck('Delta spar',DARK,s,[(.119,-.807),(1.29,.477),(1.29,.707),(1.213,.758),(.221,.758)],.297,.115,.012)
    skin=[(.289,-.543),(1.243,.501),(1.243,.68),(1.184,.733),(.317,.733)]
    deck('Wing skin',WHITE,s,skin,.333,.057,.008)
    wing_id(s,.692,.981,lambda x:1.09*x-.84,lambda x:.702,.333)
    marker('Trail'+('L' if s<0 else 'R'),(s*1.266,.737,.249))
    if l==2:return
    deck('Leading edge',ALLOY,s,[(.344,-.582),(1.303,.471),(1.276,.528),(.324,-.48)],.312,.084,.004)
    deck('Tip rail',GUN,s,[(1.222,.395),(1.292,.46),(1.303,.751),(1.228,.775)],.337,.164,.009)
    label_top('Formation lamp',ION,s*1.26,.578,.34,.041,.151,.011)
    decal('Control plate',GREY,s,[(1.019,.347),(1.186,.52),(1.186,.691),(1.019,.691)],.335)
    if l:return
    for a in (.568,.61):
        decal('Walkway',DARK,s,[(a,1.084*a-.833),(a+.021,1.084*(a+.021)-.833),
             (a+.021,.689),(a,.689)],.335)
    for a in (.667,1.024,1.182):
        for b in (1.09*a-.774,.66):
            dot('Flush stud',IRON,(s*a,b,.338),.012,n=6)
    for i in range(3):
        label_top('Lift relief',GUN,s*1.113,.523+i*.056,.338,.087,.022)
    label_side('Tip light',TAIL,s*1.302,.703,.256,.076,.042)
    decal('Belly stripe',TEAM,s,[(.716,-.024),(.867,.151),(.867,.694),(.716,.694)],.18,-1)

def intake(s,l):
    x=s*.373
    if l==2:
        box('Shoulder',GREY,x,.105,.291,.224,1.284,.306)
        face('Intake',GUN,x,-.54,.298,.193,.192)
        return
    body('Ram intake',DARK,x,[(-.584,.201,.132,.419),(-.196,.32,.07,.473),
         (.549,.305,.084,.495),(.967,.219,.115,.383)])
    cover('Lip',ALLOY,x,-.541,.278,.235,.11,.282,.045,.007,True)
    face('Duct well',RUB,x,-.598,.276,.186,.246,.032)
    for j in range(3):
        face('Ramp',IRON,x,-.601,.216+j*.061,.15,.016)
    body('Shoulder shield',WHITE,x,[(-.493,.256,.319,.401),(-.294,.331,.318,.506),
        (.19,.329,.339,.506),(.371,.261,.349,.465)])
    wrap(x,-.046,.506,.268,.233,0)
    body('Tail spar',GREY,x,[(.287,.239,.175,.455),(.537,.31,.11,.527),
        (.894,.246,.138,.466),(1.042,.167,.161,.376)])
    if l:return
    for j in range(4):
        y=.589+j*.062
        mark('Compressor vent',GUN,[(x+u,y+v,.531-(y+v-.537)*.171) for u,v in octagon(.16,.033,.008)],(0,0,1))
    for j in range(3):
        label_top('Drain slots',DARK,x,-.273+j*.035,.508,.133,.017)
    label_top('Latch',GOLD,x,.126,.509,.079,.032)
    for j in (-1,1):
        box('Piercing light',LED,x+j*.057,-.601,.378,.063,.014,.022,.005)
    label_side('Latch rail',IRON,s*.522,.442,.164,.291,.056)
    warning(s*.524,.439,.166,3,.044)
    cover('Tail block',GUN,x,1.035,.256,.163,.095,.133,.025,.003)
    face('Tail line',TEAM,x,1.085,.246,.112,.043,.006,False)

def interceptor(code,l):
    heavy=code==137
    f=-1.573 if heavy else -1.375
    part('Hull')
    marker('Wreck',(0,0,.228))
    marker('Center',(0,0,.254))
    marker('Keel',(0,.033,0))
    if l==2:
        body('Fuselage',GREY,0,[(f,.263 if heavy else .116,.119,.31),(-.507,.53,0,.437),
             (.625,.942,0,.457),(1.05,.434,.132,.369)],0)
    else:
        body('Load keel',IRON,0,[(f+.065,.148,.108,.311),(-.713,.418,.064,.291),
             (-.348,.611,0,.363),(.623,.846,0,.319),(.972,.423,.085,.313)])
        body('Dorsal armour',GREY,0,[(f,.235 if heavy else .141,.129,.302),(f+.251,.322,.096,.364),
             (-.731,.399,.189,.419),(-.271,.53,.124,.45),(.367,.852,.171,.516),
             (.787,.733,.102,.422),(1.164,.198,.18,.343)])
        body('Radar cover',GUN,0,[(f-.012,.237 if heavy else .146,.133,.3),
            (f+.225,.324,.095,.366)],.004)
        badge(0,f+.246,.361,-.894 if heavy else -.858,.417,.163)
        body('Spine',WHITE,0,[(-.149,.333,.306,.578),(.071,.424,.312,.582),(.486,.376,.364,.554),
             (.948,.226,.288,.433),(1.179,.116,.22,.354)])
        slotted(0,.174,.579,.174,.177,4)
        box('Recessed spine',DARK,0,.459,.543,.252,.262,.061,.038,.009,True)
        label_top('Flight colour',TEAM,0,.435,.576,.184,.117,.016)
        if not l:
            bolts(0,.459,.574,.156,.207,.012)
            for j in range(3):
                y=.673+j*.063
                mark('Air brake',GUN,[(u,y+v,.56-(y+v-.486)*.262) for u,v in octagon(.134,.037,.008)],(0,0,1))
            under_hatch(0,.113,.001,.329,.692)
            for s in (-1,1):
                box('Tail seam',IRON,s*.12,.799,.289,.115,.503,.169,.03,.008)
                rod('Brake cylinder',SILVER,(s*.216,.428,.219),(s*.138,1.087,.274),.026,8)

    pane(0,-.892 if heavy else -.83,.415,.363 if heavy else .33,.839 if heavy else .718,.239)
    for suffix,s in SIDES:
        part('Hull')
        if heavy:
            stations=[(.136,-.373,.99),(.56,-.351,1.003),(.984,.261,1.082),(1.31,.864,1.403)]
            wingblade(s,stations,.298,.146,GREY,False)
            # Arrowhead wing. Forward strakes sit high on the sides of the cockpit.
            if l!=2:
                deck('Sweep fairing',WHITE,s,[(.539,-.329),(1.266,.913),(1.219,1.123),
                     (1.089,1.056),(.577,.053)],.334,.059,.008)
                for m,lo,hi in [(GUN,0,1),(TEAM,.052,.58),(TEAM,.676,.939)]:
                    decal('Arrowhead sash',m,s,[(.665+.372*t+u,-.042+.687*t) for t,u in [(lo,0),(hi,0),(hi,-.068),(lo,-.068)]],.336+(.002 if m==TEAM else 0))
                deck('Inner vane',IRON,s,[(.542,.096),(.926,.944),(.593,.93)],.321,.048)
                for j in range(4):
                    x=.628+j*.039
                    label_top('Slit',GUN,s*x,.773,.323,.022,.196-.034*j)
            else:
                decal('Chine band',TEAM,s,[(.473,-.447),(.919,.332),(.873,.495),(.491,-.204)],.301)
            deck('Canard',WHITE,s,[(.131,-1.046),(.518,-.726),(.527,-.61),(.173,-.669)],.25,.069,.006)
            if l<2:decal('Canard code',TEAM,s,[(.348,-.854),(.452,-.763),(.452,-.636),(.348,-.655)],.252)
            aero_light(s,1.288,1.192,.336,.411)
            marker('Trail'+suffix,(s*1.29,1.425,.27))
            x=.39
            turbine(x*s,-.519,1.288,.246,.211,'Jet'+suffix)
            canted_fin(code,s,.371,.339,.433,.923,.389,34)
            x0,y,z,w,d=.639,1.159,.255,.304,.237
            # The elevon is attached to its own bearing at the end of a recessed triangular socket.
            deck('Wing glove',DARK,s,[(.532,.843),(.915,.867),(.987,1.136),(.617,1.136)],.283,.073,.007)
            # The control surface sits inboard of the return cut in the arrow.
            if not l:
                for j in range(3):
                    label_top('Drag slot',ALLOY,s*(.723+j*.069),1.069,.3,.043,.086)
        else:
            stations=[(.158,-.446,.123),(1.448,.443,.846)]
            wingblade(s,stations,.312,.137)
            aero_light(s,1.423,.646,.356,.453,.092)
            marker('Trail'+suffix,(s*1.415,.925,.287))
            turbine(s*.363,-.58,1.256,.233,.213,'Jet'+suffix)
            canted_fin(code,s,.327,.226,.424,.956,.512,13)
            deck('Tail plane',GREY,s,[(.228,.529),(.915,.889),(.97,1.048),(.276,1.048)],.296,.116,.008)
            if l!=2:
                decal('Rudder plate',WHITE,s,[(.554,.776),(.871,.926),(.907,1.024),(.553,1.024)],.299)
                decal('Return',TEAM,s,[(.699,.866),(.785,.907),(.812,1.018),(.729,1.018)],.301)
            x0,y,z,w,d=.56,1.069,.245,.354,.167
        if l!=2:
            # Chamfered cheek rails and hardpoint with recessed aft handle.
            deck('Cheek',ALLOY,s,[(.122,-.958),(.221,-.672),(.224,-.47),(.158,-.419)],.313,.138,.006)
            if not l:
                for j in range(2):
                    label_side('Service tag',GOLD if not j else IRON,s*.224,-.655+j*.045,.233,.025,.072)
                box('Oil cooler',IRON,s*.387,-.322,.431,.157,.086,.049,.018,.004)
                label_top('Cooling line',GUN,s*.387,-.322,.457,.109,.046,.013)
                box('Belly blister',DARK,s*.357,-.061,.113,.23,.763,.161,.05,.006,True)
                under_hatch(s*.357,-.061,.0325,.187,.544)
                rod('Aerial',GUN,(s*.223,.631,.112),(s*.235,1.04,.096),.02)
        part('Elevon'+suffix)
        piston(s,x0,y,z,w,d)
    for suffix,s in SIDES if heavy else [('',0)]:
        part('Cannon'+suffix)
        x,z=s*.074,.211
        marker('Muzzle'+suffix,(x,f-.194,z))
        if l==2:
            box('Barrel',GUN,x,f-.046,z,.111,.296,.104)
        else:
            disc('Muzzle shroud',[IRON,GUN,ALLOY,GUN,DARK,IRON,RUB],(x,f,z),
                [(-.093,.066),(.036,.066),(.055,.058),(.137,.047),(.152,.058),(.194,.053)],'Y',10)
            dot('Exit ring',SILVER,(x,f-.195,z),.036,'Y',10)
            dot('Bore',RUB,(x,f-.196,z),.027,'Y',10)

