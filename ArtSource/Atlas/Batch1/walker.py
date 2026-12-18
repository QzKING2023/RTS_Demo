"""118 Taskmaster. Forward-swept armoured hull, offset siege arm and articulated split pads."""
from motor import *
SIDES=(('L',-1),('R',1))
waist=(0,.041,1.402)
chest=(0,.046,1.681)
def feet(s):return (.558*s,.156+.127*s,.215)
def knee(s):return (.558*s,-.342+.093*s,.785)
def hip(s):return (.558*s,.113,1.209)
def shoulder_axis(s):return (1.002*s,.108,2.238)
def elbow(s):return (1.002*s,.033 if s<0 else .079,1.705 if s<0 else 1.627)
def pivots(code):
    return BASE+[(role+suffix,parent+suffix if parent!='Frame' else parent,origin(s))
        for suffix,s in SIDES for role,parent,origin in
        [('Thigh','Frame',hip),('Shin','Thigh',knee),('Boot','Shin',feet)]]+[
        ('Crown','Hull',waist),('Body','Crown',chest),
        ('BraceL','Body',shoulder_axis(-1)),('BraceR','Body',shoulder_axis(1)),
        ('ForeL','BraceL',elbow(-1)),('ForeR','BraceR',elbow(1)),
        ('Beam','ForeL',elbow(-1)),('Hand','ForeR',(1.002,-.524,1.434))]

def pose(code):
    for k,a in [('Crown',-20),('Body',7),('BraceL',-9),('BraceR',-8),('ForeL',-5),('ForeR',-13),('Hand',17)]:
        setattr(rig.mounts[0,k].rotation_euler,'z' if k=='Crown' else 'x',radians(a))
    rig.mounts[0,'Beam'].location.y+=.096
def hub(x,y,z,r,l,accent=TEAM):
    s=1 if x>0 else -1
    if l==2:
        dot('Joint',GUN,(x+s*.002,y,z),r,'X',8,s)
        dot('Pivot',accent,(x+s*.005,y,z),r*.543,'X',6,s)
        return
    n=16 if not l else 10
    disc('Joint',[GUN,GREY,IRON,DARK,GUN],(x,y,z),
         [(s*-.074,r),(s*.013,r),(s*.043,r*.856),(s*.043,r*.739)],'X',n)
    disc('Key',[accent,ALLOY,IRON,GUN],(x,y,z),[(s*.038,.621*r),(s*.067,.621*r),(s*.073,.505*r)],'X',10)
    dot('Plug',DARK,(x+s*.076,y,z),r*.314,'X',8,s)
    if l:return
    for j in range(6):
        a=j*pi/3
        dot('Pin',SILVER,(x+s*.046,y+.797*r*cos(a),z+.797*r*sin(a)),r*.063,'X',6,s)
    dot('Index',GOLD,(x+s*.079,y,z),r*.146,'X',6,s)

def fairing(label,paint,x,rings,b=0):
    # Transverse sections from nose to tail. Keep the deck and the bevel separate
    # so a drawn stripe can follow the top facet without crossing an edge.
    return loft(label,paint,[[(x+dx,y,(lo+hi)*.5+dz) for dx,dz in octagon(w,hi-lo,c)]
                for y,w,lo,hi,c in rings],b,True)

def strip(label,paint,x,w,fore,low,aft,high,gap=.003):
    mark(label,paint,[(x+u*w,y,z+gap) for u,y,z in
        [(-.5,fore,low),(.5,fore,low),(.5,aft,high),(-.5,aft,high)]],(0,low-high,aft-fore))

def boot(l,suffix,s):
    x,y,z=feet(s)
    part('Boot'+suffix)
    marker('Sole'+suffix,(x,y-.145,0))
    marker('Heel'+suffix,(x,y+.33,0))
    # A low, separate heel and two splayed pads expose the ankle from the side.
    if l==2:
        side('Ankle',DARK,x,.458,[(y-.29,.034),(y+.396,.034),(y+.396,.147),
            (y+.091,.298),(y-.134,.298),(y-.342,.142)])
        box('Heel',IRON,x,y+.286,.046,.45,.24,.092)
    else:
        plate('Heel pad',RUB,x,[(0,.42,y+.106,y+.404,.061),(.094,.483,y+.06,y+.424,.077),
              (.133,.442,y+.074,y+.39,.059)],.008,True)
        fairing('Heel spur',IRON,x,[(y-.209,.398,.086,.259,.035),
              (y+.057,.458,.062,.309,.062),(y+.393,.446,.076,.182,.033)],.011)
        cover('Ankle',DARK,x,y,.196,.463,.355,.224,.059,.013,True)
        disc('Hinge',GUN,(x,y,z),[(-s*.226,.124),(s*.247,.124)],'X',12)
        hub(x+s*.227,y,z,.119,l,GOLD)
        box('Heel lock',GREY,x,y+.332,.178,.357,.104,.081,.021,.007)
        face('Heel stop',TEAM,x,y+.402,.136,.286,.04,.008,False)
        if not l:
            for q in SIGNS:
                rod('Clevis',ALLOY,(x+q*.153,y+.308,.182),(x+q*.153,y+.135,.285),.031,6)
                face('Heel tail',TAIL,x+q*.138,y+.391,.193,.054,.029,.006,False)
            for i in range(4):
                label_side('Tread',DARK,x+s*.24,y+.157+i*.053,.079,.025,.028)
    for j in SIGNS:
        q=x+j*.151
        tip=y-(.683 if j*s<0 else .605)
        if l==2:
            side('Toe',GREY,q,.242,[(tip,0),(y-.044,0),(y-.044,.198),(y-.29,.198),(tip,.098)])
            face('Pad',GUN,q,tip-.002,.037,.24,.074)
            continue
        plate('Toe pad',RUB,q,[(0,.228,tip,y-.051,.036),(.077,.264,tip-.027,y-.045,.044),
              (.107,.254,tip,y-.062,.042)],.007,True)
        fairing('Spade',DARK,q,[(tip-.018,.237,.067,.141,.026),
              (y-.274,.261,.065,.193,.041),(y-.091,.232,.074,.212,.033)],.009)
        fairing('Spat',GREY,q,[(tip+.013,.226,.102,.16,.014),
              (y-.284,.238,.134,.227,.024),(y-.162,.231,.122,.225,.02)],.006)
        label_top('Index',TEAM,q,y-.23,.229,.157,.052)
        if not l:
            for t in (.27,.49):
                dy=y-.284-tip-.013
                strip('Tread slot',IRON,q,.143,tip+.013+dy*t,.16+.067*t,
                      tip+.013+dy*(t+.1),.16+.067*(t+.1))
            for k in SIGNS:dot('Bolt',GUN,(q+k*.081,y-.191,.231),.012,n=6)
            face('Cap',IRON,q,tip-.022,.107,.154,.037,.006)

def leg(l,suffix,s):
    x,y,z=knee(s)
    a,b,c=feet(s)
    _,u,v=hip(s)
    part('Thigh'+suffix)
    side('Femur',IRON,x,.331,[(y-.089,z+.017),(y+.148,z-.052),
         (u+.173,v-.099),(u+.135,v+.082),(u-.065,v+.134),(y-.117,z+.147)],.015,True)
    if l==2:
        side('Thigh guard',GREY,x+s*.123,.187,[(y-.083,z+.047),(y+.143,z+.02),
            (u+.123,v+.065),(u-.152,v+.12)])
    else:
        disc('Swing',GUN,(x,u,v),[(-s*.258,.142),(s*.186,.142)],'X',12)
        plate('Thigh guard',GREY,x+s*.054,[(.896,.341,y-.069,y+.174,.057),
             (1.121,.382,u-.374,u+.048,.07),(1.303,.417,u-.188,u+.145,.048)],.012,True)
        side('Skirt',WHITE,x+s*.198,.112,[(y+.039,.946),(y+.188,.966),
             (u+.105,1.239),(u-.116,1.324),(u-.254,1.205)],.009,True)
        hub(x+s*.246,u,v,.159,l,GOLD)
        if not l:
            for j in SIGNS:
                rod('Knee drive',ALLOY,(x+j*.114,y+.046,z+.13),(x+j*.114,u-.164,v+.065),.037)
                rod('Seal',GUN,(x+j*.114,y+.046,z+.13),(x+j*.114,y+.139,z+.23),.054)
            rod('Hamstring',GUN,(x,y+.211,z+.039),(x,u+.186,v-.062),.082)
            rod('Ram',ALLOY,(x,y+.164,z+.009),(x,y+.354,z+.129),.056)
            label_side('Catch',GOLD,x+s*.256,u-.224,1.133,.064,.045)
    part('Shin'+suffix)
    # The load travels along a dogleg beam. A second, exposed line joins the heel.
    side('Tibia',DARK,x,.329,[(b-.136,c-.034),(b+.071,c-.014),(b+.082,c+.118),
          (y+.173,z+.012),(y-.024,z+.087),(y-.107,z-.098)],.014,True)
    if l==2:
        side('Knee',WHITE,x,.454,[(b-.272,c+.102),(y+.103,z-.061),(y+.082,z+.156),
             (y-.169,z+.131),(y-.238,z-.038),(y-.143,z-.176)],.011)
        rod('Heel ram',ALLOY,(x,b+.181,c+.015),(x,y+.16,z+.004),.066,5)
        hub(x+s*.228,y,z,.164,l)
        face('Stripe',TEAM,x,y-.241,z-.011,.322,.058)
    else:
        side('Shin guard',GREY,x,.398,[(b-.235,c+.033),(b-.071,c+.079),
            (y+.088,z+.04),(y-.145,z+.043),(y-.171,z-.127)],.011,True)
        plate('Knee cradle',IRON,x,[(z-.158,.39,y-.163,y+.193,.069),
              (z+.043,.467,y-.215,y+.158,.056),(z+.156,.415,y-.134,y+.063,.055)],.012,True)
        plate('Kneecap',WHITE,x,[(z-.194,.29,y-.136,y+.071,.062),
              (z-.078,.432,y-.238,y+.027,.072),(z+.06,.448,y-.242,y+.07,.076),
              (z+.219,.359,y-.107,y+.086,.045)],.013,True)
        # Keep the tracks of the knees visible without adding another luminous visor.
        face('Knee pad',DARK,x,y-.245,z-.008,.269,.089,.017)
        face('Knee stripe',TEAM,x,y-.248,z-.008,.222,.046,.006)
        disc('Pivot housing',GUN,(x,y,z),[(-s*.211,.169),(s*.235,.169)],'X',14)
        hub(x+s*.229,y,z,.168,l)
        for j in SIGNS:
            p=(x+j*.105,b+.191,c+.023)
            q=(x+j*.105,y+.177,z+.003)
            r=Vector(p).lerp(Vector(q),.43)
            rod('Heel piston',ALLOY,p,q,.036,8)
            rod('Heel boot',GUN,r,q,.058,8)
            if not l:
                rod('Gland',TEAM,r,Vector(p).lerp(Vector(q),.505),.063,8)
                rod('Trailing shackle',IRON,p,(x+j*.105,b+.056,c-.016),.059)
                rod('Knee shackle',DARK,q,(x+j*.105,y+.011,z+.019),.073)
                rod('Edge runner',IRON,(x+j*.152,b-.124,c+.019),(x+j*.152,y-.11,z-.133),.037)
        if not l:
            for i in range(3):
                t=.184+.21*i
                strip('Knee vent',DARK,x,.163,y-.242+.135*t,z+.06+.159*t,
                      y-.242+.135*(t+.099),z+.06+.159*(t+.099))
                label_side('Shin vanes',IRON,x+s*.202,y+.08+.044*i,.532,.023,.084)
    boot(l,suffix,s)

def chassis(l):
    part('Frame')
    marker('Ground',(0,0,0))
    marker('Seabed',(0,0,0))
    if l==2:
        box('Pelvis',IRON,0,.076,1.233,1.185,.554,.268)
    else:
        cover('Hip beam',GUN,0,.113,1.211,1.204,.397,.284,.077,.014,True)
        plate('Hips',DARK,0,[(1.046,.489,-.164,.264,.093),(1.208,.806,-.274,.379,.117),
             (1.348,.765,-.218,.328,.086)],.014,True)
        cover('Apron',GREY,0,-.224,1.212,.466,.19,.257,.058,.011,True)
        face('Belt',GUN,0,-.322,1.22,.34,.109,.027)
        face('Belt key',ALLOY,0,-.325,1.222,.174,.033,.008)
        if not l:
            for s in SIGNS:
                box('Chase',ALLOY,s*.271,.296,1.228,.071,.156,.238,.012,.004)
                label_side('Latch',TEAM,s*.376,.201,1.22,.097,.038)
    part('Hull')
    marker('Wreck',(0,.024,1.254))
    disc('Waist',IRON,(0,.041,0),[(1.285,.295),(1.383,.358)],n=[16,10,8][l])
    if l!=2:
        disc('Pivot key',ALLOY,(0,.041,0),[(1.352,.358),(1.389,.355)],n=16 if not l else 10)
    part('Crown')
    disc('Waist bearing',GUN,(0,.041,0),[(1.388,.334),(1.486,.394)],n=[16,12,8][l])
    cover('Tilt bearing',DARK,0,.059,1.565,.741,.547,.304,.092,.013,True)
    if l!=2:
        for s in SIGNS:
            hub(s*.345,.046,1.641,.14,l)
        cover('Buckle',IRON,0,-.213,1.542,.406,.113,.142,.034,.007)
        face('Indicator',TEAM,0,-.273,1.543,.26,.046,.009)

def bridge(l):
    part('Body')
    # A single armoured hull rises from the recessed windshield to the engine deck.
    # The cab, its lower prow, and the backs of the shoulders have no intervening neck.
    if l==2:
        side('Trunk',IRON,0,1.061,[(-.225,1.621),(.298,1.646),(.798,1.992),
             (.678,2.577),(-.254,2.419),(-.752,2.111),(-.699,1.876)])
        box('Axle',GUN,0,.108,2.238,1.64,.236,.21)
        side('Chin',WHITE,0,.806,[(-.94,1.986),(-.564,1.811),(-.315,2.137),(-.897,2.129)])
    else:
        plate('Underbody',IRON,0,[(1.628,.625,-.181,.236,.062),
             (1.841,.981,-.464,.512,.139),(2.042,1.117,-.593,.678,.164),
             (2.321,1.133,-.389,.699,.12),(2.488,.964,-.027,.659,.112)],.017,True)
        disc('Shoulder bridge',GUN,(0,.108,2.238),[(-.813,.131),(.813,.131)],'X',16)
        fairing('Keel',DARK,0,[(-.917,.577,1.934,2.117,.076),(-.674,.897,1.79,2.184,.107),
              (-.292,1.032,1.713,2.259,.137),(.157,.982,1.802,2.258,.101)],.016)
        fairing('Chin plate',GREY,0,[(-.961,.589,1.941,2.041,.035),
              (-.729,.844,1.86,2.083,.061),(-.401,.951,1.848,2.111,.071)],.01)
        plate('Visor sill',WHITE,0,[(1.965,.609,-.968,-.515,.069),
             (2.028,.739,-.994,-.496,.081),(2.139,.875,-.886,-.477,.096)],.008,True)
        badge(0,-.994,2.028,-.886,2.139,.288)
        cover('Chin guard',GUN,0,-.903,1.935,.478,.116,.133,.04,.009)
        face('Running bar',TEAM,0,-.965,1.941,.339,.027,.005)
        for s in SIGNS:
            disc('Shoulder socket',DARK,(0,.108,2.238),[(s*.476,.218),(s*.625,.218),
                 (s*.651,.173)],'X',14)
            disc('Bridge lock',ALLOY,(0,.108,2.238),[(s*.64,.154),(s*.669,.154)],'X',14)
            side('Rib',GUN,s*.442,.199,[(-.396,1.838),(-.131,1.736),
                (.391,2.012),(.295,2.259),(-.53,2.028)],.013,True)
            if not l:
                rod('Abdomen lift',ALLOY,(s*.313,-.138,1.711),(s*.446,-.412,1.932),.038)
                rod('Sleeve',GUN,(s*.375,-.261,1.799),(s*.446,-.412,1.932),.055)
                rod('Return',IRON,(s*.243,.229,1.703),(s*.349,.558,1.979),.064)
                for i in range(3):
                    t=.285+.2*i
                    strip('Prow slit',DARK,s*.206,.096,-.994+.108*t,2.028+.111*t,
                        -.994+.108*(t+.092),2.028+.111*(t+.092))
    cockpit(l)
    for s in SIGNS:
        x=s*.382
        if l==2:
            side('Bank',DARK,x,.349,[(.267,1.936),(.936,1.976),(.932,2.574),
                (.641,2.708),(.237,2.596)])
            label_top('Vent',GUN,x,.565,2.704,.213,.238)
            continue
        # Twin slotted heat exchangers frame a narrower raised spine at the rear.
        fairing('Back bank',DARK,x,[(.127,.314,1.971,2.446,.066),(.417,.41,1.909,2.707,.086),
                (.721,.41,1.941,2.707,.086),(.934,.382,2.024,2.585,.069)],.012)
        fairing('Bank shroud',GREY,x,[(.13,.311,2.374,2.522,.048),(.406,.382,2.485,2.721,.046),
               (.752,.382,2.453,2.721,.046),(.886,.354,2.425,2.619,.043)],.01)
        grille(x,.578,2.721,.284,.294,5)
        cover('Exhaust',GUN,x,.93,2.299,.314,.121,.427,.053,.01)
        face('Baffle',RUB,x,.994,2.316,.238,.306,.029,False)
        face('Tail bar',TAIL,x,.995,2.121,.159,.027,.005,False)
        if not l:
            for j in range(5):
                side('Vane',GREY,x,.239,[(.986,2.163+j*.059),(1.023,2.177+j*.059),
                    (1.023,2.201+j*.059),(.986,2.189+j*.059)],.003)
            for j in SIGNS:
                rod('Guard',IRON,(x+j*.136,.988,2.19),(x+j*.136,.988,2.452),.018,6)
            label_side('Service panel',GUN,s*.589,.528,2.218,.184,.311,.028)
            for j in range(3):label_side('Slot',ALLOY,s*.592,.519,2.152+.069*j,.126,.025)
    if l!=2:
        fairing('Dorsal lock',IRON,0,[(.499,.29,2.074,2.594,.041),(.916,.284,2.171,2.581,.037)],.01)
        for j in range(4):
            cover('Power bus',ALLOY if j==3 else DARK,0,.914,2.207+j*.082,.172,.091,.044,.012,.005)
        face('Lock',GOLD,0,.963,2.454,.086,.025,0,False)

def cockpit(l):
    # The glass sits between two swept cheek plates. Continuous light across the
    # corners reads at a distance even when the gun points down the camera axis.
    fairing('Cabin',GUN,0,[(-.906,.733,2.018,2.145,.051),
          (-.455,.9,2.098,2.432,.105),(.125,.993,2.126,2.566,.134)],.008)
    def panel(u,t,lip=0):
        return (u*(.286+.053*t),-.909+.451*t-lip,2.149+.287*t)
    def glass(label,shade,u0,u1,t0,t1,lip=0):
        mark(label,shade,[panel(u,t,lip) for u,t in ((u0,t0),(u1,t0),(u1,t1),(u0,t1))],(0,-1,1))
    glass('Windscreen rim',IRON,-1,1,.001,.978,.003)
    glass('Armoured glazing',GUN,-.936,.936,.072,.908,.007)
    glass('Sunshade',RUB,-.937,.937,.583,.91,.01)
    glass('HUD',ION,-.819,.819,.187,.295,.014)
    glass('Mullion',DARK,-.028,.028,.057,.936,.017)
    for s in SIGNS:
        def edge(t):
            return (s*(.369+.082*t),-.909+.451*t,2.097+.233*t)
        mark('Corner return',GUN,[panel(s,.013,.005),edge(.013),edge(.972),panel(s,.972,.005)],(s,-1,1))
        mark('Corner light',TEAM,[panel(s,.191,.015),edge(.191),edge(.3),panel(s,.3,.015)],(s,-1,1))
        if l!=2:
            rod('Pillar',GREY,panel(s,.008,.007),panel(s,.966,.007),.021,6)
            rod('Storm rail',IRON,edge(.018),edge(.948),.019,6)
            if not l:
                mark('Reflection',DARK,[panel(u*s,t,.013) for u,t in
                     [(.651,.325),(.79,.325),(.563,.715),(.41,.715)]],(0,-1,1))
                for j in range(2):
                    k=.278+.078*j
                    glass('Gauge',ALLOY,(k-.027)*s,(k+.027)*s,.11,.141,.016)
        # A continuous lower cheek rises to a contrasting armoured rim behind the cab.
        side('Cheek',GREY,s*.469,.19,[(-.768,1.965),(-.386,1.896),(.004,2.131),
            (.214,2.586),(-.201,2.454),(-.627,2.219),(-.778,2.103)],.011,True)
        side('Raised cheek',WHITE,s*.492,.194,[(-.695,2.039),(-.568,2.006),
            (-.116,2.283),(.176,2.59),(-.034,2.563),(-.542,2.292),(-.695,2.156)],.011,True)
        if l==2:continue
        cover('Cheek inset',GUN,s*.49,-.759,2.089,.17,.098,.095,.022,.005)
        face('Running light',LED,s*.49,-.811,2.092,.106,.033,.005)
        if not l:
            for j in range(3):
                t=.19+.126*j
                strip('Gill',IRON,s*.491,.11,-.542+.508*t,2.292+.271*t,-.542+.508*(t+.058),2.292+.271*(t+.058))
            label_side('Cheek key',GOLD,s*.591,-.496,2.154,.085,.039)
    fairing('Brow',IRON,0,[(-.565,.817,2.37,2.454,.027),(-.21,.896,2.415,2.571,.031),
            (.642,.681,2.399,2.651,.051)],.01)
    fairing('Spine',WHITE,0,[(-.546,.761,2.403,2.461,.02),(-.078,.837,2.464,2.619,.047),
            (.243,.614,2.522,2.706,.049),(.561,.442,2.598,2.706,.03),
            (.803,.312,2.512,2.606,.029)],.012)
    if l==2:
        label_top('Spine band',TEAM,0,.404,2.709,.28,.148)
        return
    badge(0,-.546,2.461,-.078,2.619,.401)
    hatch(0,.369,2.709,.125,l)
    for s in SIGNS:
        if not l:
            for j in range(4):
                t=.193+.16*j
                strip('Spine vent',GUN,s*.265,.104,-.546+.468*t,2.461+.158*t,
                      -.546+.468*(t+.061),2.461+.158*(t+.061))
            rod('Lift eye',ALLOY,(s*.156,.221,2.703),(s*.156,.316,2.718),.014,6)
            dot('Key',IRON,(s*.153,.481,2.709),.018,n=6)
        strip('Flash',TEAM,s*.112,.153,-.015,2.637,.138,2.68)

def mantles(l):
    for suffix,s in SIDES:
        x,y,z=shoulder_axis(s)
        q,u,v=elbow(s)
        part('Brace'+suffix)
        # Each shoulder turns with its arm. The bridge meets it only at the axle.
        if l==2:
            side('Arm',DARK,x,.362,[(u-.062,v-.011),(u+.153,v-.011),(.344,2.24),(-.025,2.293),(u-.034,v+.192)])
            side('Pauldron',WHITE,x,.646,[(-.661,2.224),(-.315,2.086),(.639,2.237),
                (.59,2.571),(.418,2.719),(-.169,2.719),(-.661,2.418)])
            wrap(x,.146,2.719,.646,.337,.413)
            face('Lens',ION,x,-.666,2.32,.266,.038)
            hub(s*1.329,y,z,.155,l,GOLD)
            continue
        side('Upper arm',IRON,x,.344,[(u-.074,v-.01),(u+.104,v-.043),
             (.299,1.914),(.331,2.222),(.162,2.35),(-.107,2.306),(u-.049,v+.192)],.016,True)
        disc('Spindle',GUN,(x,y,z),[(-s*.284,.216),(s*.274,.216)],'X',16)
        disc('Clutch',DARK,(x,y,z),[(s*.246,.217),(s*.305,.203)],'X',16)
        side('Upper arm shell',GREY,x+s*.11,.211,[(u-.048,v+.16),(u+.076,v+.103),
            (.183,1.924),(.251,2.17),(.02,2.231),(-.086,2.061)],.011,True)
        if not l:
            for j in SIGNS:
                p=(x+j*.119,.312,2.162)
                r=(q+j*.119,u+.091,v+.014)
                rod('Muscle',ALLOY,p,r,.043)
                rod('Drive',GUN,p,Vector(p).lerp(Vector(r),.546),.061)
            label_side('Triceps',DARK,s*1.22,.029,1.971,.126,.081,.008)
            label_side('Catch',GOLD,s*1.223,.029,1.971,.086,.044,.007)
        fairing('Floating shield',DARK,x,[(-.694,.43,2.2,2.395,.044),
              (-.281,.596,2.106,2.594,.073),(.462,.598,2.141,2.618,.074),
              (.667,.482,2.239,2.528,.051)],.014)
        fairing('Shoulder plate',WHITE,x,[(-.708,.47,2.287,2.413,.037),
              (-.469,.607,2.249,2.584,.064),(-.185,.646,2.349,2.719,.062),
              (.426,.646,2.312,2.719,.062),(.649,.556,2.279,2.564,.048)],.015)
        # Large double sash read from above and outside. The axle cap sits just below it.
        wrap(x,.108,2.719,.646,.337,.344,.062)
        hub(x+s*.309,y,z,.161,l,GOLD)
        cover('Headlight recess',GUN,x,-.697,2.304,.37,.112,.123,.032,.008)
        face('Inset',DARK,x,-.756,2.307,.303,.067,.012)
        face('Pilot lamps',ION,x,-.759,2.307,.247,.032,.005)
        grille(x,.349,2.72,.368,.134,3)
        face('Rear lock',GUN,x,.67,2.441,.358,.159,.023,False)
        face('Tail',TAIL,x,.673,2.461,.224,.037,.006,False)
        if not l:
            # A thin cheek interrupts the long plane and carries the painted unit number.
            side('Outer guard',GREY,s*1.296,.079,[(-.554,2.295),(-.149,2.183),
                (-.062,2.331),(-.085,2.553),(-.325,2.553),(-.56,2.407)],.009,True)
            label_side('Number recess',GUN,s*1.338,-.259,2.401,.318,.144,.018)
            stencil(118,s*1.341,-.265,2.401,.101)
            label_side('Unit tab',GOLD,s*1.342,-.135,2.401,.022,.094)
            for i in range(3):
                t=.183+.24*i
                strip('Pauldron intakes',DARK,x,.266,-.469+.284*t,2.584+.135*t,
                      -.469+.284*(t+.116),2.584+.135*(t+.116))
            for j in SIGNS:
                dot('Stud',IRON,(x+j*.227,.344,2.722),.016,n=6)
                t=.48
                strip('Grip',GREY,x+j*.162,.024,-.708+.239*t,2.413+.171*t,
                      -.708+.239*(t+.266),2.413+.171*(t+.266))
                rod('Shoulder rail',IRON,(x+j*.231,.421,2.687),(x+j*.22,.638,2.532),.019,6)

def hands(l):
    for suffix,s in SIDES:
        part('Fore'+suffix)
        x,y,z=elbow(s)
        if l==2:
            box('Hinge',IRON,x,y-.018,z,.382,.326,.241)
        else:
            disc('Fore pivot',IRON,(x,y,z),[(-.211,.156),(.211,.156)],'X',14)
            hub(x+s*.189,y,z,.137,l)
    # A tucked inward palm behind a broad guard balances the right gun without
    # resembling a second firing port.
    x=elbow(1)[0]
    if l==2:
        side('Cuff',WHITE,x,.431,[(-.604,1.368),(-.142,1.403),(-.104,1.713),
              (-.244,1.822),(-.605,1.681)])
        strip('Mark',TEAM,x,.398,-.422,1.752,-.306,1.798)
    else:
        fairing('Arm',DARK,x,[(-.607,.367,1.274,1.581,.067),
                (-.279,.403,1.296,1.711,.072),(.028,.317,1.492,1.749,.061)],.012)
        fairing('Cuff armour',WHITE,x,[(-.61,.422,1.433,1.663,.051),
              (-.264,.513,1.419,1.812,.08),(-.194,.448,1.514,1.801,.064),
              (-.118,.357,1.526,1.692,.035)],.012)
        side('Vambrace',GREY,x+.199,.125,[(-.618,1.359),(-.263,1.336),
             (-.096,1.486),(-.164,1.684),(-.573,1.592)],.013,True)
        strip('Flash',TEAM,x,.333,-.511,1.706,-.388,1.759)
        strip('Key',GUN,x,.333,-.382,1.762,-.338,1.781)
        cover('Lock',GUN,x,-.554,1.442,.404,.129,.284,.056,.011)
        disc('Wrist',DARK,(x,-.52,1.434),[(.019,.146),(.151,.133)],'Y',12)
        if not l:
            for j in range(3):
                label_side('Gill',GUN,x+.264,-.501+j*.066,1.483,.032,.104)
                rod('Hydraulic',ALLOY,(x+(j-1)*.107,-.528,1.342),
                     (x+(j-1)*.107,-.178,1.381),.029,6)
            label_side('Tab',GOLD,x+.264,-.234,1.584,.076,.035)
    part('Hand')
    marker('Wrist',(x,-.716,1.402))
    if l==2:
        cover('Gauntlet',IRON,x,-.729,1.421,.354,.35,.278,.045)
        face('Knuckles',GREY,x,-.907,1.456,.314,.123)
        return
    cover('Palm',IRON,x,-.744,1.418,.316,.195,.228,.042,.009)
    fairing('Hand guard',GREY,x,[(-.854,.344,1.448,1.544,.032),
         (-.72,.368,1.439,1.596,.049),(-.67,.314,1.427,1.565,.042)],.009)
    for j in SIGNS+(0,):
        q=x+j*.115
        side('Knuckle',DARK,q,.103,[(-.947,1.373),(-.82,1.392),(-.771,1.504),
             (-.84,1.552),(-.934,1.516)],.009,True)
        side('Digit',GUN,q,.096,[(-.92,1.311),(-.793,1.296),(-.742,1.379),
             (-.884,1.434),(-.955,1.402)],.007)
        if not l:
            strip('Finger guard',GREY,q,.085,-.925,1.521,-.864,1.544)
            face('Finger pad',ALLOY,q,-.946,1.442,.057,.037,.006)
    side('Thumb',GREY,x-.165,.107,[(-.876,1.375),(-.754,1.337),(-.677,1.414),
         (-.724,1.496),(-.855,1.481)],.008,True)
    if not l:
        dot('Wrist pin',GOLD,(x+.165,-.722,1.401),.041,'X',8)
        dot('Wrist lock',GUN,(x+.167,-.722,1.401),.021,'X',6)

def beacon(l):
    # The right elbow drives a single offset gun. Its carriage ends well behind
    # the muzzle. Keep the projecting tube slim even on the far mesh.
    x,y,z=elbow(-1)
    part('ForeL')
    local((x,y,z))
    if l==2:
        cover('Sleeve',GREY,0,-.474,0,.415,.729,.386,.06)
        box('Plate',WHITE,0,-.482,.149,.444,.542,.147)
        label_top('Band',TEAM,0,-.524,.225,.405,.152)
    else:
        cover('Elbow link',IRON,0,-.153,-.006,.331,.275,.239,.049,.009)
        fairing('Recoil bed',DARK,0,[(-.836,.366,-.159,.156,.062),
                (-.619,.419,-.221,.169,.061),(-.221,.434,-.198,.161,.072),
                (-.076,.31,-.114,.128,.047)],.012)
        fairing('Hood',WHITE,0,[(-.806,.389,-.033,.116,.033),(-.639,.46,-.052,.222,.051),
              (-.284,.46,-.073,.222,.051),(-.147,.382,.021,.161,.042)],.013)
        wrap(0,-.457,.222,.46,.218,.23,.051)
        cover('Buffer',IRON,0,-.825,0,.364,.115,.336,.068,.008)
        disc('Race',GUN,(0,0,0),[(.847,.161),(.898,.146)],'Y',12)
        if not l:
            for i in range(3):
                t=.23+.19*i
                strip('Vent',IRON,0,.213,-.806+.167*t,.116+.106*t,-.806+.167*(t+.082),.116+.106*(t+.082))
                label_side('Exhaust',GUN,-.226,-.711+i*.044,.043,.022,.071)
            for j in SIGNS:
                rod('Lower guide',ALLOY,(j*.137,-.211,-.163),(j*.137,-.778,-.163),.031)
                cover('Stop',GUN,j*.143,-.719,-.141,.11,.136,.12,.022,.005)
                dot('Key',GOLD,(j*.151,-.885,.064),.018,'Y',6)
            label_side('Caution',GOLD,-.231,-.342,.051,.049,.036)
    part('Beam')
    local((x,y,z))
    tip=2.33
    marker('Pulse',(0,-tip-.004,0))
    if l==2:
        disc('Lance',[DARK,TEAM,IRON,GUN,ALLOY,IRON,GUN],(0,0,0),
             [(.676,.122),(.917,.11),(.997,.099),(1.127,.07),(tip-.154,.041),(tip,.058)],'Y',7)
        return
    n=14 if not l else 10
    disc('Collar',[IRON,DARK,TEAM,ALLOY,IRON,GUN],(0,0,0),
         [(.67,.119),(.962,.12),(1.022,.12),(1.098,.104),(1.182,.086)],'Y',n)
    disc('Beam',[DARK,ALLOY,IRON,GUN,IRON,GUN],(0,0,0),
         [(1.137,.089),(1.246,.079),(1.382,.062),(tip-.283,.047),(tip-.092,.047)],'Y',n)
    disc('Crown',[DARK,TEAM,IRON,GREY,GUN,DARK,RUB],(0,0,0),
         [(tip-.232,.058),(tip-.175,.058),(tip-.144,.063),(tip-.047,.077),
          (tip-.014,.077),(tip,.066)],'Y',n)
    dot('Edge',ALLOY,(0,-tip-.001,0),.051,'Y',n)
    dot('Recess',RUB,(0,-tip-.002,0),.043,'Y',n)
    dot('Focus',ION,(0,-tip-.004,0),.019,'Y',n)
    if not l:
        for s in SIGNS:
            cover('Barrel cheek',GREY,s*.071,-1.325,.001,.04,.444,.07,.016,.005)
            label_side('Trace',TEAM,s*.093,-1.325,.003,.294,.023)
        for i in range(4):
            b=1.265+.056*i
            disc('Index',DARK,(0,0,0),[(b,.069),(b+.02,.069)],'Y',12)

def build(code,l):
    chassis(l)
    for suffix,s in SIDES:leg(l,suffix,s)
    bridge(l)
    mantles(l)
    hands(l)
    beacon(l)
