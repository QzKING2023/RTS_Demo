"""106 Engineer • sealed twin sponsons, port cabin and articulated starboard grab."""
from foundry import *

framing=(0,-.048,.754,66)
hero=(3.47,-5.94,3.97)
xarm=.346
shoulder=(xarm,.485,.948)
elbow=(xarm,-.022,1.602)
wrist=(xarm,-.987,1.236)
pivots=[("Frame",None,(0,0,1)),("Hull","Frame",(0,0,1)),
        ("Lift","Hull",shoulder),("Reach","Lift",elbow),("Grab","Reach",wrist),
        ("Left","Grab",(xarm-.113,-.987,1.102)),("Right","Grab",(xarm+.113,-.987,1.102))]
belts=[(-.588,0),(.635,0),(.907,.17),(.907,.298),(.783,.436),(-.721,.436),(-.91,.297),(-.91,.181)]

def pose():
    # Demonstration of a raised, open tool only. No construction state in the roster.
    for key,a in [("Lift",8),("Reach",-29),("Grab",21)]:
        rig.mounts[0,key].rotation_euler.x=radians(a)
    for key,s in [("Left",-1),("Right",1)]:
        rig.mounts[0,key].rotation_euler.y=radians(-22*s)

def build(l):
    part("Frame")
    if l==2:box("Pan",GUN,0,0,.274,1.298,1.734,.292)
    else:
        plate("Keel",DARK,0,[(.111,1.046,-.736,.73,.187),(.347,1.279,-1.057,.921,.152),
               (.435,1.303,-1.01,.95,.172)])
    for s in (-1,1):
        crawler(s,.674,.332,belts,4,z=.2,r=.135)
    part("Hull")
    if l==2:
        box("Deck",GREY,0,0,.462,1.309,1.927,.395)
        for s in (-1,1):
            side("Float",WHITE,.719*s,.43,[(-1.019,.316),(.957,.316),(1.109,.61),
                 (.915,.707),(-.812,.707),(-1.119,.552)])
            label_top("Wrap",TEAM,s*.719,-.497,.709,.424,.316)
            label_top("Aft",DARK,s*.719,.471,.709,.409,.762)
        box("Cab",WHITE,-.281,-.33,.876,.686,.867,.533)
        side("Glass",GUN,-.281,.719,[(-.926,.885),(.061,.885),(-.043,1.173),(-.745,1.173)])
        box("Hood",WHITE,-.28,-.357,1.209,.727,.906,.123)
        box("Beacon",TAIL,-.501,-.102,1.349,.085,.085,.16)
        box("Box",DARK,-.231,.538,.751,.716,.759,.463)
        box("Heel",GUN,.341,.498,.778,.423,.49,.354)
        face("Caution",GOLD,0,-.966,.492,.772,.064)
    else:
        body(l)
        cabin(l)
    boom(l)

def body(l):
    plate("Skiff",GREY,0,[(.293,1.248,-.968,.894,.128),(.557,1.351,-1.109,1.042,.159),
        (.664,1.219,-.869,.953,.098)],.009,True)
    cover("Toe beam",GUN,0,-1.034,.364,1.075,.168,.177,.043,.008)
    face("Warning panel",GOLD,0,-1.12,.356,.775,.091)
    if not l:
        for j in range(5):
            mark("Caution",GUN,[(.148*(j-2)+u,-1.123,.356+v)
                 for u,v in [(-.072,-.046),(-.001,-.046),(.072,.046),(.001,.046)]],(0,-1,0))
        for j in range(3):
            label_top("Grip slot",IRON,.262+j*.078,-.659,.669,.043,.234)
    box("Transom",IRON,0,1.002,.447,1.083,.164,.258,.05,.009)
    for s in (-1,1):
        x=.719*s
        plate("Bladder",IRON,x,[(.338,.366,-.873,.93,.096),(.423,.484,-1.021,1.071,.087),
             (.475,.477,-1.045,1.067,.086)],.011)
        # Self-contained white float heel and prow, divided by a recessed utility channel.
        side("Prow",WHITE,x,.46,[(-1.016,.422),(-1.159,.593),(-.93,.756),(-.237,.756),
             (-.176,.63),(-.206,.422)],.023,True)
        side("Heel",WHITE,x,.46,[(.346,.422),(.979,.422),(1.136,.553),(1.135,.627),(.955,.751),
             (.443,.751),(.346,.66)],.021,True)
        wrap(x,-.568,.756,.46,.308,.274)
        box("Gap rail",DARK,x,.076,.544,.492,.58,.239,.031,.008)
        lamp(x,-1.118,.578,.26)
        grille(x,.709,.753,.319,.377,4)
        label_side("Sill stripe",TEAM,s*.969,.061,.482,.483,.043)
        cover("Aft rubber",GUN,x,1.11,.583,.289,.082,.133,.032,.006)
        face("Return",TAIL,x,1.154,.582,.204,.056,.013,False)
        # Graphic dark waterline carries through the gap.
        if l:continue
        bolts(x,-.57,.756,.324,.59,.014)
        for j in range(3):
            label_top("Toe ticks",IRON,x,-.857+j*.042,.759,.165,.019)
        serial(106,.969*s,.073,.584,.097)
        warning(.953*s,.761,.601,3,.063)
        for j in (-1,1):
            box("Latch",GREY,s*.876,.071+j*.191,.67,.152,.054,.072,.008,.005)
            label_side("Seam",DARK,s*.951,.067+j*.406,.568,.016,.141)
        box("Handhold",GUN,s*.903,.073,.712,.051,.423,.045,.009,.004)
        box("Rub rail",IRON,x,-1.035,.422,.344,.081,.087,.014,.006)
        label_side("Marker",TAIL,s*.953,-.93,.609,.095,.032)
        face("Ejector",GUN,s*.324,1.088,.453,.337,.199,.049,False)
        for j in range(4):
            box("Jet fin",GREY,s*.324,1.094,.393+j*.041,.26,.027,.019)
        box("Turn lock",IRON,x,.423,.718,.287,.102,.067,.021,.006)
        label_top("Pin",GOLD,x,.428,.755,.114,.043)
        for j in (-1,1):
            dot("Anchor",GUN,(s*.952,-.812+j*.027,.529),.015,"X",6,s)
        box("Hinge",ALLOY,s*.433,-1.108,.384,.093,.069,.111,.012,.006)
        box("Bumper",DARK,x,1.036,.419,.26,.104,.106,.026,.005)
    # Rear service bay and articulated arm pedestal.
    box("Service pack",DARK,-.262,.54,.789,.698,.789,.395,.074,.014,True)
    box("Top gasket",GUN,-.262,.536,.981,.716,.741,.077,.07,.006)
    box("Toolbox",WHITE,-.262,.53,1.046,.703,.708,.097,.069,.01)
    grille(-.259,.535,1.096,.393,.479,6)
    box("Hoist block",IRON,xarm,.483,.745,.491,.519,.302,.064,.011)
    if not l:
        for j in (-1,1):
            box("Clamp",GOLD,-.262+j*.221,.893,1.031,.078,.057,.122,.012,.005)
        for s in (-1,1):
            label_side("Box service",GUN,-.263+s*.353,.54,.857,.433,.16,.025)
            label_side("Box inset",GREY,-.263+s*.356,.54,.857,.403,.139,.019)
            for j in range(4):
                label_side("Channel",IRON,-.263+s*.359,.427+j*.066,.857,.031,.083)
        box("Tool tray",IRON,.306,-.287,.68,.391,.776,.055,.035,.006)
        label_top("Tray inset",RUB,.306,-.287,.71,.35,.731,.032)
        for j in range(5):
            box("Tread bar",GREY,.306,-.574+j*.128,.718,.291,.045,.043,.013,.005)
        for i in (-1,1):
            box("Tool",ALLOY,.282+i*.126,-.252,.758,.037,.405,.056,.012,.004)
            label_top("Tool tag",GOLD,.282+i*.126,-.289,.789,.03,.13)
        box("Tail latch",DARK,0,1.103,.446,.146,.069,.176,.014,.009)
        face("Tail pin",TEAM,0,1.14,.451,.082,.061,.009,False)
        box("Hatch",GUN,-.261,.937,.791,.497,.031,.205,.013)
        for j in range(3):
            box("Back plate",GREY,-.261,.963,.738+j*.053,.404,.031,.017)
        box("Tail ID",TEAM,-.262,.903,1.046,.298,.029,.039)
        for j in range(2):
            box("Stow",DARK,.348,.795+j*.089,.712,.354,.062,.143,.021,.008)
        label_top("Stow tag",GOLD,.352,.884,.786,.218,.032)


def cabin(l):
    x=-.263
    plate("Cab floor",WHITE,x,[(.561,.644,-.851,.083,.065),(.838,.724,-.987,.131,.078),
          (.92,.71,-.932,.133,.083)],.012,True)
    plate("Windscreen gasket",GUN,x,[(.869,.742,-.97,.123,.084),(1.189,.713,-.753,.104,.073)],.014,True)
    plate("Visor",RUB,x,[(.919,.759,-.954,.125,.101),(1.168,.742,-.787,.123,.091)])
    plate("Canopy",WHITE,x,[(1.153,.786,-.919,.176,.092),(1.267,.718,-.817,.106,.078)],.014,True)
    box("Cab ID",TEAM,x,-.43,1.272,.628,.158,.018,.008)
    for i in (-1,1):
        mark("Windscreen",DARK,[(x+i*a,-.96+.167*t,.921+.249*t)
            for a,t in [(.013,.1),(.245,.1),(.24,.88),(.013,.88)]],(0,-1,1))
        mark("Overhead light",ION,[(x+i*a,-.964+.167*t,.924+.249*t)
            for a,t in [(.029,.409),(.224,.409),(.216,.561),(.029,.561)]],(0,-1,1))
        if not l:
            label_side("Side window",DARK,x+i*.381,-.312,1.039,.557,.195,.03)
            label_side("Cab glass",TEAM,x+i*.384,-.315,1.084,.47,.028)
            cover("Corner lamp",GUN,x+.247*i,-.971,.831,.143,.056,.061,.011,.003)
            face("Corner lamp",LED,x+.247*i,-1.001,.831,.1,.024,.006)
            box("Rail",GREY,x+i*.29,-.123,1.278,.033,.264,.056,.009,.004)
        if not l and i<0:
            label_side("Cab marker",TAIL,x-.386,-.681,1.034,.055,.127)
    # Beacon, roof hatch and forward work lights.
    disc("Beacon cup",GUN,(-.493,-.107,0),[(1.255,.09),(1.323,.084)],n=10)
    disc("Beacon",TAIL,(-.493,-.107,0),[(1.32,.072),(1.429,.065)],n=10)
    disc("Beacon top",GREY,(-.493,-.107,0),[(1.426,.065),(1.451,.059)],n=10)
    if l:return
    disc("Access",[GUN,GREY,GUN,GREY],(-.196,-.133,0),[(1.263,.156),(1.29,.161),(1.307,.139)],n=10)
    box("Latch",IRON,-.198,-.138,1.32,.147,.044,.039,.01,.003)
    label_top("Canopy mark",GUN,x,-.614,1.269,.589,.066)
    label_top("Canopy ribbon",TEAM,x,-.614,1.271,.571,.045)
    bolts(x,-.652,1.268,.592,.204,.012)
    # Worksite mark and the characteristic slanted foundry brand on the prow.
    badge(-.223,-1.109,.557,-.869,.664,.294)
    for j in range(3):
        face("Step",IRON,x+(j-1)*.061,-.994,.839,.027,.061)
    box("Step",DARK,-.697,-.149,.775,.12,.258,.044,.013,.006)
    for i in range(3):
        label_top("Step rib",GREY,-.702,-.235+i*.078,.799,.09,.025)
    for q in (-1,1):
        box("Work light",GUN,x+.214*q,-.881,1.197,.147,.113,.07,.019,.004)
        face("Lamp",LED,x+.214*q,-.94,1.198,.119,.04,.006)

def bearing(key,xyz,r,w,l):
    x,y,z=xyz
    disc(key,IRON,(x,y,z),[(-w/2,r),(w/2,r)],"X",12 if not l else 8)
    for s in (-1,1):
        p=x+s*(w/2+.004)
        dot("Cap trim",GREY,(p,y,z),r*.833,"X",10,s)
        dot("Cap",GOLD,(p+.003*s,y,z),r*.583,"X",8,s)
        if not l:
            dot("Pivot socket",IRON,(p+.006*s,y,z),r*.255,"X",6,s)
            for j in range(6):
                theta=j*pi/3
                dot("Key",IRON,(p+.007*s,y+.72*r*cos(theta),z+.72*r*sin(theta)),r*.051,"X",6,s)

def boom(l):
    a=xarm
    part("Lift")
    side("Heel",GREY,a,.297,[(.302,.815),(.59,.821),(.665,1.024),(.134,1.66),
         (-.038,1.728),(-.152,1.54),(.282,1.004)],.021,True)
    if l==2:
        box("Block",IRON,a,.479,.934,.371,.336,.212)
    else:
        bearing("Lift bearing",shoulder,.175,.462,l)
        for s in (-1,1):
            p=a+s*.152
            mark("Heel inset",GUN,[(p,y,z) for y,z in [(.338,1.138),(.456,1.138),
                 (.146,1.532),(.075,1.49)]],(s,0,0))
            rod("Piston",(GOLD if s>0 else IRON),(a+s*.174,.474,1.048),(a+s*.174,.241,1.35),.041,8)
            rod("Ram",SILVER,(a+s*.174,.241,1.35),(a+s*.174,.058,1.572),.023,8)
        if not l:
            for j in range(3):
                label_side("Pivot vent",GREY,.594,.487+(j-1)*.081,.778,.041,.095)
            rod("Hose jacket",GUN,(a,.662,.94),(a,.653,1.275),.047)
            rod("Hose",IRON,(a,.653,1.275),(a,.121,1.64),.043)
            rod("Band",GOLD,(a,.661,1.204),(a,.653,1.246),.052)
    part("Reach")
    side("Derrick",WHITE,a,.315,[(.029,1.454),(.073,1.663),(-.021,1.747),
        (-.315,1.727),(-.951,1.38),(-1.024,1.203),(-.894,1.157),(-.37,1.424)],.016,True)
    if l==2:
        box("Knuckle",DARK,a,-.022,1.603,.411,.225,.234)
        label_top("Cover",TEAM,a,-.195,1.745,.25,.197)
    else:
        bearing("Elbow",elbow,.162,.428,l)
        for s in (-1,1):
            p=a+s*.161
            mark("Crane insert",GUN,[(p,y,z) for y,z in [(-.248,1.473),(-.257,1.697),
             (-.808,1.4),(-.808,1.23),(-.387,1.447)]],(s,0,0))
            mark("Crane ID",TEAM,[(p+s*.002,y,z) for y,z in
                 [(-.362,1.514),(-.362,1.603),(-.769,1.38),(-.769,1.301)]],(s,0,0))
        for left,right,color in [(.153,.76,GUN),(.249,.55,GOLD),(.605,.722,GOLD)]:
            f=.006 if color==GOLD else .003
            mark("Safety livery",color,[(a+x,-.315-.636*t-f,1.727-.347*t+f) for x,t in
                  [(-.131,left),(.131,left),(.131,right),(-.131,right)]],(0,-1,1))
        if not l:
            for j in range(3):
                start=.282+j*.085
                mark("Diagonal",GUN,[(a+x,-.315-.636*t-.008,1.727-.347*t+.008) for x,t in
                     [(-.12,start-.01),(-.12,start+.023),(.12,start+.091),(.12,start+.058)]],(0,-1,1))
            box("Link",IRON,a,-.156,1.738,.198,.147,.042,.024,.004)
            bolts(a,-.162,1.759,.128,.082,.015)
            rod("Return cable",DARK,(a,-.093,1.454),(a,-.846,1.112),.038)
            rod("Flange",GOLD,(a,-.698,1.181),(a,-.743,1.159),.043)
    part("Grab")
    cover("Cradle",GUN,a,-.987,1.141,.425,.207,.207,.043,.009,True)
    face("Work light",LED,a,-1.094,1.136,.145,.043)
    if l!=2:
        bearing("Wrist",wrist,.122,.361,l)
        if not l:
            for i in (-1,1):
                dot("Wrist stud",GREY,(a+.151*i,-1.096,1.129),.032,"Y",6)
    marker("Tool",(a,-.987,.83))
    for key,s in [("Left",-1),("Right",1)]:
        part(key)
        cross("Jaw",GOLD,-.987,.141,[(a+s*x,z) for x,z in [(.071,1.131),(.161,1.132),
              (.237,1.02),(.213,.876),(.09,.78),(.061,.817),(.122,.948),(.132,1.016)]],.012,not l)
        if l!=2:
            cross("Pad",GUN,-.987,.149,[(a+s*x,z) for x,z in [(.106,.941),(.224,.89),(.088,.757),(.034,.805)]],.004)
            if not l:
                face("Finger notch",IRON,a+.176*s,-1.06,.989,.048,.087,.011)

