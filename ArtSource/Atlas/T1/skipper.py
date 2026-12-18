"""124 Skipper • six-wheel escort, bifurcated silhouette and a swept central fin."""
from foundry import *

framing=(0,-.175,.952,61)
turn_camera=(-4.9,-3.8,3.24)
hero=(5.18,-4.302,3.57)
axles=[("Fore",-.749),("Middle",0),("Aft",.749)]
pods=[("Port",-1),("Starboard",1)]
pivots=[("Frame",None,(0,0,1)),("Hull","Frame",(0,0,1))]+[
    (key,"Frame",(0,y,.309)) for key,y in axles]+[
    ("Crown","Hull",(0,.146,.866))]+[(key,"Crown",(s*.517,.146,1.209)) for key,s in pods]

def pose():
    rig.mounts[0,"Crown"].rotation_euler.z=radians(-51)
    for key,s in pods:
        rig.mounts[0,key].rotation_euler.x=radians(-17)
    rig.mounts[0,"Port"].location.y+=.051

def build(l):
    part("Frame")
    if l==2: box("Pan",GUN,0,0,.357,1.269,2.11,.351)
    else:
        plate("Keel",GUN,0,[(.128,1.01,-.949,1.024,.124),(.443,1.281,-1.138,1.134,.115),(.543,1.235,-.945,1.115,.115)])
    for key,y in axles:
        if l==0:
            part("Frame")
            box("Axle",IRON,0,y,.319,1.397,.116,.123)
            for s in (-1,1):
                rod("Strut",GREY,(s*.483,y+.155,.227),(s*.681,y,.352),.043,6)
        part(key)
        for s in (-1,1):
            wheel(s,.692,y,.309,.306,False)
    part("Hull")
    if l==2:
        side("Tub",GREY,0,1.056,[(-1.182,.4),(1.114,.4),(.952,.692),(-.811,.692)])
        for s in (-1,1):
            box("Fairing",DARK,s*.668,.001,.61,.398,2.129,.197)
            box("Wing",WHITE,s*.668,-.716,.693,.398,.795,.13)
            label_top("Stripe",TEAM,s*.668,-.715,.761,.395,.312)
        label_top("Deck",RUB,0,-.628,.697,.722,.346)
    else:
        body(l)
    part("Crown")
    local((0,0,.072))
    if l==2:
        box("Base",GUN,0,.146,.874,1.119,.915,.323)
        side("Swept head",WHITE,0,.613,[(-.394,.986),(.639,.986),(.499,1.436),(.237,1.436),(-.394,1.159)])
        face("Visor",ION,0,-.396,1.073,.419,.084)
        label_top("Spire",TEAM,0,.355,1.439,.35,.222)
    else:
        crown(l)
    for key,s in pods:
        part(key)
        local((s*.517,.146,1.209),-23)
        marker("Pulse"+key,(0,-1.789,0))
        if l==2:
            box("Pod",DARK,0,-.188,0,.269,1.095,.254)
            box("Guard",WHITE,0,-.09,.117,.302,.839,.102)
            box("Slim line",IRON,0,-1.212,0,.117,1.146,.117)
            box("Light",TEAM,0,-.787,0,.181,.097,.175)
        else:
            wing(l,s)

def body(l):
    plate("Tub",DARK,0,[(.328,1.091,-1.037,1.068,.066),(.494,1.324,-1.096,1.156,.139),
        (.69,1.068,-.763,1.019,.126)],.014,True)
    plate("Nose",GREY,0,[(.415,1.044,-1.224,-.479,.147),(.724,.986,-.81,-.369,.088)],.017,True)
    badge(0,-1.224,.415,-.81,.724,.368)
    cover("Intake",GUN,0,-1.153,.382,1.004,.132,.168,.044,.008)
    face("Guide",TEAM,0,-1.222,.365,.565,.048)
    cover("Rear vents",GUN,0,1.125,.461,.98,.102,.249,.054,.01)
    plate("Pilot",IRON,0,[(.703,.703,-.857,-.325,.072),(.815,.614,-.677,-.295,.06)],.009)
    label_top("Aperture",GUN,0,-.542,.817,.442,.188,.052)
    for s in (-1,1):
        x=s*.671
        # Faired wheel wells with a dark waist, no continuous skirt.
        side("Wing",WHITE,x,.428,[(-1.111,.48),(-1.187,.585),(-.999,.777),(-.378,.777),(-.229,.66),
             (-.871,.66),(-1.027,.496)],.014,True)
        side("Sill",GUN,x,.402,[(-.393,.658),(.41,.658),(.351,.771),(-.327,.771)],.008)
        side("Flank",DARK,x,.417,[(.274,.654),(.396,.765),(.98,.765),(1.153,.599),
             (1.082,.474),(.964,.625),(.874,.655)],.016,True)
        wrap(x,-.688,.777,.428,.349,.108)
        lamp(x,-1.157,.567,.268)
        grille(x,.687,.766,.33,.445,6)
        face("Tail",TAIL,x,1.13,.557,.182,.044,.006,False)
        mark("Pilot light",ION,[(s*a,-.859+.18*t,.705+.112*t)
             for a,t in [(.032,.43),(.252,.43),(.225,.67),(.032,.67)]],(0,-1,1))
        if l:continue
        box("Link",IRON,s*.704,-.006,.763,.276,.614,.042,.031,.004)
        box("Shoulder line",TEAM,s*.747,-.006,.789,.086,.473,.024,.011,.003)
        serial(124,s*.875,-.023,.714,.084)
        for q in (-1,1):
            side("Wheel shroud",IRON,x,.379,[(q*.339,.473),(q*.402,.473),(q*.45,.665),(q*.275,.665)],.006)
            box("Shroud tail",GREY,x,q*.368,.694,.319,.058,.079,.009,.004)
            label_side("Bump stop",GOLD,s*.863,q*.369,.609,.048,.072)
        bolts(x,-.685,.777,.305,.515,.015)
        box("Lamp lock",GREY,s*.411,-1.124,.459,.085,.105,.052,.009,.006)
        label_top("Grab slot",GUN,x,-.925,.779,.159,.023)
        face("Tow pin",GOLD,s*.377,-1.223,.38,.069,.056,.012)
        side("Skeg",IRON,s*.368,.061,[(-1.152,.44),(-1.13,.516),(-.799,.751),(-.503,.731),(-.72,.661)],.008)
        for j in range(3):
            mark("Chin ribs",IRON,[(s*(.276+x),-1.228+.414*t,.419+.309*t)
                 for x,t in [(-.038,.34+j*.089),(.038,.34+j*.089),(.038,.389+j*.089),(-.038,.389+j*.089)]],(0,-1,1))
        label_side("Starboard marker",TAIL,s*.889,-.998,.705,.061,.023)
        warning(.883*s,.795,.711,3,.036)
        box("Marker",TEAM,x,.934,.768,.304,.063,.034,.016,.006)
        box("Tail lamp",GUN,x,1.108,.541,.271,.086,.11,.019,.006)
        face("Lens",TAIL,x,1.154,.541,.181,.046,.011,False)
        box("Rear spacer",DARK,s*.379,1.171,.467,.106,.087,.171,.018,.005)
        face("Tag",GOLD,s*.379,1.218,.467,.047,.113,front=False)
        for i in range(2):
            label_top("Ticks",ALLOY,s*.123,-.585+i*.062,.82,.093,.025)
    if not l:
        for j in range(4):
            box("Rear fins",GREY,0,1.184,.384+j*.055,.491,.036,.023)
        for j in range(5):
            label_top("Slot",RUB,(j-2)*.161,.962,.694,.065,.064)


def crown(l):
    disc("Ball race",[GUN,ALLOY,GUN,GUN,IRON],(0,.146,0),[(.594,.441),(.773,.441),
         (.802,.421),(.845,.417)],n=14 if not l else 8)
    plate("Carrier",DARK,0,[(.829,.878,-.307,.572,.121),(.978,1.013,-.37,.715,.137),
         (1.089,.951,-.206,.614,.096)],.015,True)
    # A central white fin and a single narrow dark face between the outriggers.
    plate("Glass",RUB,0,[(.919,.552,-.462,.624,.065),(1.164,.581,-.471,.649,.081)],.012)
    face("Eye bezel",GREY,0,-.474,1.063,.449,.144,.031)
    face("Sweep",GUN,0,-.477,1.063,.413,.119,.029)
    face("Eye strip",ION,0,-.48,1.063,.33,.049,.009)
    plate("Spire",WHITE,0,[(1.138,.694,-.525,.624,.069),(1.276,.622,-.393,.613,.073),
         (1.439,.529,.144,.53,.066)],.016,True)
    plate("Crest",GUN,0,[(1.426,.459,.144,.522,.057),(1.485,.404,.191,.512,.053)],.007)
    box("Spire cover",GREY,0,.354,1.492,.375,.254,.039,.041,.006)
    label_top("Mark",TEAM,0,.354,1.514,.275,.166,.023)
    for width,paint,dy in [(.242,GUN,0),(.119,TEAM,-.042),(.062,TEAM,.068)]:
        mark("Spine",paint,[(x+dy,-.393+.537*t,1.276+.163*t+(.006 if paint==TEAM else .004))
             for x,t in [(-width/2,.062),(width/2,.062),(width/2,.937),(-width/2,.937)]],(0,-1,1))
    cover("Tail pack",IRON,0,.625,1.167,.637,.205,.381,.057,.01)
    face("Aft stripe",TEAM,0,.73,1.212,.524,.066,.01,False)
    if l:return
    for s in (-1,1):
        for j in range(3):
            a=.163+j*.043
            mark("Brow slit",GUN,[(s*x,-.393+.537*t,1.28+.163*t)
                 for x,t in [(a,.234),(a+.019,.234),(a+.019,.45),(a,.45)]],(0,-1,1))
        dot("Fastener",GOLD,(s*.225,-.474,1.16),.016,"Y",6)
        box("Tail wing",DARK,.267*s,.61,1.31,.099,.284,.195,.03,.009)
        face("Glow",TAIL,s*.269,.756,1.311,.046,.103,.007,False)
    for j in range(3):
        box("Baffle",ALLOY,0,.728,1.047+j*.042,.349,.034,.019)
    bolts(0,.354,1.513,.303,.174,.012)
    label_top("Crest indicator",GOLD,0,.361,1.518,.128,.034)

def wing(l,s):
    n=12 if not l else 8
    # Graphic stepped vanes and a bright longitudinal spine frame the negative space.
    cover("Carriage",GUN,0,.036,0,.344,.692,.416,.081,.015,True)
    cover("Fork",IRON,s*.006,-.422,0,.282,.463,.333,.076,.009)
    side("Hood",WHITE,s*.024,.349,[(-.458,.129),(-.207,.255),(.295,.255),(.45,.133),
         (.45,-.153),(.294,-.201),(.19,.094)],.013,True)
    box("Flag",TEAM,s*.02,.038,.266,.261,.141,.027,.021,.005)
    cover("Bearing",DARK,0,-.641,0,.289,.104,.285,.06,.007)
    if l:
        # One continuous outline for the middle distance. The two highlights stay separated.
        disc("Line",[TEAM,IRON,ALLOY,DARK,DARK,TEAM,IRON,GUN,RUB],(0,0,0),
             [(.678,.115),(.775,.112),(.854,.067),(.952,.058),(1.602,.049),
              (1.624,.061),(1.656,.061),(1.785,.057)],"Y",n)
    else:
        disc("Inset",[IRON,TEAM,IRON,GUN,GUN],(0,0,0),
             [(.668,.117),(.718,.112),(.777,.112),(.848,.074)],"Y",n)
        disc("Line",[ALLOY,IRON,DARK,GUN,GUN],(0,0,0),
             [(.791,.069),(.93,.061),(.971,.054),(1.703,.047)],"Y",n)
        disc("Edge",[DARK,TEAM,IRON,ALLOY,GUN,RUB],(0,0,0),
             [(1.586,.048),(1.623,.057),(1.656,.057),(1.759,.057),(1.783,.049)],"Y",n)
        dot("Edge trim",GREY,(0,-1.785,0),.037,"Y",n)
        dot("Center",RUB,(0,-1.787,0),.027,"Y",n)
    disc("Cam",DARK,(s*.167,.025,0),[(0,.178),(s*.048,.157)],"X",n)
    dot("Turn ring",TEAM,(s*.219,.025,0),.122,"X",10,s)
    dot("Cross pin",IRON,(s*.222,.025,0),.082,"X",8,s)
    if l:return
    for i in range(6):
        a=pi*i/3
        dot("Pin",ALLOY,(s*.222,.025+.093*cos(a),.093*sin(a)),.01,"X",6,s)
    for j in range(3):
        label_side("Air slot",GUN,s*.201,.281+j*.042,.082,.02,.107)
    for j in range(3):
        t=-.327+.053*j
        mark("Vent",GUN,[(s*.024+x,t+u,.132+(.458+t+u)*.502)
             for x,u in [(-.082,0),(.082,0),(.082,.027),(-.082,.027)]],(0,-1,1))
    for i in range(2):
        t=.958+i*.045
        disc("Line trim",DARK,(0,0,0),[(t,.063),(t+.018,.063)],"Y",10)
    dot("Hub nut",ALLOY,(s*.225,.025,0),.042,"X",6,s)
    for j in range(4):
        q=-.554+j*.068
        label_side("Rib",GREY,.15*s,q,0,.038,.138)
    for j in range(3):
        box("Ridge",DARK,0,-.536+.062*j,.175,.123,.031,.027)
    label_side("Gate",GOLD,.175*s,-.229,0,.058,.126)
    bolts(.024*s,.077,.255,.239,.339,.013)
    for j in range(4):
        face("Cooling",GUN,.024*s,.453,-.062+j*.052,.217,.028,front=False)
    box("Return",IRON,.024*s,.451,.086,.234,.024,.076,.011,.005)
    face("Red",TAIL,.024*s,.465,.089,.167,.027,front=False)
