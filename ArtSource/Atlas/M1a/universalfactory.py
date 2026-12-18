"""108 · Universal Factory. An open land berth with a demountable track cassette."""
from architecture import *

pivots = [
    ('Foundation', None, (0,0,3)),
    ('Upper', 'Foundation', (0,0,3)),
    ('Gantry', 'Upper', (2.262,0,1.24)),
    ('Rail', 'Upper', (0,.494,2.961)),
    ('Trolley', 'Rail', (.321,.494,3.118)),
    ('Hoist', 'Trolley', (.321,.494,2.661)),
]
focus_z, profile_z, magnification = .51, .66, 1


def build(l):
    if l==2:
        tactical()
        rig.mounts[l,"Rail"].location.z+=.243
        return
    part('Foundation')
    # A continuous pass-through lane. Black tracks and chevrons stay visible from above.
    box("Underframe",GUN,0,0,.146,5.57,5.544,.292,.348,.042,True)
    box("Channel",IRON,0,0,.297,2.73,5.512,.092,.201)
    for t in SIGNS:
        side("Slip plate",GREY,0,2.581,[(2.668*t,.009),(2.951*t,.009),
             (2.871*t,.162),(2.686*t,.342)],.012)
        for s in SIGNS:
            x=2.116*s
            box("Pad",RUB,x,t*2.257,.108,1.584,1.238,.216,.229,.024)
            box("Jack",DARK,x,t*2.257,.327,1.572,1.23,.32,.204,.029)
            if not l:
                box("Foot",ALLOY,x,t*2.257,.468,1.624,1.298,.082,.231,.016)
                for j in [-1,0,1]:
                    box("Tooth",IRON,x+.278*j,t*2.847,.255,.182,.096,.278,.04,.01)
                box("Keeper",GUN,2.912*s,t*2.27,.326,.064,.689,.18,.024)
                label_side("Reflector",GOLD,s*2.95,t*2.27,.333,.434,.067)
        label_top("Threshold",GUN,0,2.55*t,.35,2.371,.201)
        hazard(0,2.55*t,.354,2.316,.142,13,True)
    for s in SIGNS:
        label_top("Track",RUB,s*.828,0,.352,.578,4.85)
        if not l:
            for j in range(24):
                y=-2.30+j*.2
                label_top("Feed roller",GREY,s*.828,y,.359,.458,.131,.025)
                label_top("Scoring",IRON,s*.828,y-.019,.364,.413,.03)
            for j in range(5):
                label_top("Index",LED,s*1.183,-2.089+1.038*j,.368,.053,.309)
        else:
            label_top("Track",GREY,s*.828,0,.359,.361,4.808)
        for j in range(3):
            y=-1.892+.542*j
            mark("Out",WHITE if j==0 else ALLOY,
                 [(x*s,y+dy,.373) for x,dy in [(0,0),(.398,.197),(.398,.344),(0,.144)]],(0,0,1))
        if not l:
            for j in range(4):
                label_top("Assembly shelf",DARK,s*.228,.007+j*.558,.349,.428,.525,.033)
                label_top("Handle",RUB,s*.347,.015+j*.558,.353,.086,.309,.032)
    marker("Exit",(0,-2.921,.075))
    marker("Delivery",(0,0,.369))

    part('Upper')
    for s in SIGNS:
        x=2.016*s
        box("Sidewall",DARK,x,0,.812,1.439,5.635,.908,.184,.057,True)
        side("Moulding",IRON,x,1.403,[(-2.805,.833),(-2.805,1.118),(-2.038,1.981),
              (2.299,2.097),(2.783,1.592),(2.783,.833)],.04,True)
        box("Sole rail",GUN,x,0,.695,1.542,5.661,.177,.145,.028)
        label_side("Transport guides",TEAM,s*2.794,0,.698,3.861,.072)
        for t in SIGNS:
            box("Pylon",GREY,x,t*1.64,1.178,1.399,.272,1.409,.057,.023)
            box("Collar",ALLOY,x,t*1.64,.908,1.576,.304,.208,.062)
            if not l:
                for i in range(3):
                    box("Claw",GUN,s*1.321,t*(.232+i*.458),1.262,.221,.213,1.325,.038)
                    label_side("Slide",GOLD,s*1.205,t*(.232+i*.458),1.515,.101,.546)
                for i in range(4):
                    box("Guide",ALLOY,s*2.747,t*(1.986+i*.167),.95,.096,.101,.261,.028)
        # Fore and aft caps leave the long, parallel travelling ways exposed.
        plate("Nose",WHITE,x,[(1.002,1.578,-2.894,-1.197,.197),
              (1.221,1.578,-2.894,-1.197,.197),(2.196,1.427,-2.061,-1.195,.143)],.045,True)
        box("Band",GUN,x,-2.858,.903,1.29,.143,.3,.06,.024)
        face("Running light",LED,x,-2.934,.921,.852,.071,.022)
        for offset,width,color in [(0,.904,IRON),(-.17,.417,TEAM),(.25,.282,TEAM)]:
            delta=.013 if color==TEAM else .007
            x0=x+s*offset
            mark("Fore band",color,[(x0+u*width,-2.894+.833*v-delta,1.221+.975*v+delta)
                for u,v in [(-.5,0),(.5,0),(.5,1),(-.5,1)]],(0,-1,1))
            label_top("Fore band",color,x0,-1.815,2.196+delta,width,.51)
        slits(x,-1.372,2.197,.673,.235,2)
        if not l:
            for u in SIGNS:
                rod("Handle",ALLOY,(x+u*.532,-2.667,1.521),(x+u*.532,-2.233,2.022),.037)
            rivets(x,-1.663,2.196,1.117,.337,.024)
            label_side("Insert",DARK,s*2.811,-2.116,1.165,.659,.222,.036)
            warning(s*2.82,-2.116,1.165,4,.091)
        box("Rear shell",ALLOY,x,2.195,1.628,1.524,1.301,1.492,.212,.042,True)
        box("Tail",IRON,x,2.808,1.413,1.034,.217,1.039,.087,.022)
        face("Safety",TAIL,x,2.921,1.64,.739,.075,.012,False)
        if not l:
            for i in range(3):
                cover("Return",GREY,x,2.921,1.075+i*.148,.793,.078,.075,.021)
            for i in SIGNS:
                face("Lock",GOLD,x+.597*i,2.854,1.723,.085,.361,0,False)
        # Dual rails support both ends of the moving overhead tram.
        box("Beam",IRON,x,.107,2.182,1.145,3.571,.573,.123,.027)
        box("Way",GUN,x,.131,2.504,.719,3.523,.309,.067,.026,True)
        box("Bearer",DARK,x,.136,2.741,.459,3.535,.269,.061,.021)
        box("Riding surface",SILVER,x,.136,2.928,.311,3.535,.113,.036,.018)
        for u in SIGNS:
            label_top("Liner",GOLD,x+u*.282,.074,2.666,.074,3.204)
            if not l:
                box("Stop",DARK,x,.136+u*1.707,2.887,.586,.178,.461,.04,.024)
                label_top("End",GOLD,x,.136+u*1.707,3.124,.418,.062)
        if not l:
            for i in range(8):
                y=-1.255+i*.383
                label_side("Index",ALLOY,x+.367*s,y,2.505,.115,.103)
            pipe([(s*1.423,-1.615,1.832),(s*1.423,-1.377,2.182),
                  (s*1.423,1.249,2.182),(s*1.423,1.624,1.792)],.061)
    cabin(l)
    land_module(l)
    tram(l)
    # Raise the complete bridge and its child tools above the tallest folded 106.
    rig.mounts[l,"Rail"].location.z+=.243

def cabin(l):
    part("Upper")
    # Offset operator cabin on one rear corner; lower cooling pack on the other.
    box("Cab",DARK,-2.045,2.338,2.624,1.432,1.132,.73,.237,.039,True)
    plate("Cab glass", GUN,-2.045,[(2.775,1.396,1.904,2.825,.19),
          (3.191,1.635,1.79,2.944,.238)])
    for j in SIGNS:
        mark("Glazing",ION,[(-2.046+j*u,1.903-.114*v-.006,2.775+.416*v)
             for u,v in [(.034,.266),(.463,.266),(.511,.797),(.034,.797)]],(0,-1,0))
        mark("Glazing",ION,[(-2.045+j*(.705+.1195*v),y,2.775+.416*v)
             for y,v in [(2.112,.29),(2.615,.29),(2.615,.771),(2.112,.771)]],(j,0,0))
    box("Roof",WHITE,-2.045,2.369,3.246,1.672,1.223,.226,.219,.042,True)
    if not l:
        box("Coolant",ALLOY,-2.334,2.442,3.412,.629,.514,.143,.102,.021)
        slits(-2.334,2.45,3.484,.417,.34,4)
        beacon(-1.549,2.614,3.352,.087,.261)
        face("Status",ION,-2.044,2.912,2.602,.935,.076,.021,False)
    stripes(-1.731,2.219,3.361,.451,.692)
    box("Return pack",DARK,2.036,2.341,2.461,1.439,.98,.226,.15,.029)
    coolant(2.038,2.324,2.564,1.299,.858,.139,5)
    box("Maintenance box",ALLOY,-2.554,.025,1.646,.634,2.578,1.235,.124,.034,True)
    box("Fuse access",IRON,-2.876,.137,1.653,.106,1.839,.942,.05,.021)
    label_side("Fuse",GUN,-2.934,.146,1.667,1.584,.703,.112)
    stencil(108,-2.941,.146,1.714,.417)
    label_side("Seat",TEAM,-2.943,.146,1.379,1.108,.057)
    if not l:
        for s in SIGNS:
            label_side("Lock",GUN,-2.875,.02+s*1.113,1.689,.107,.528)
            for i in range(3):
                label_top("Isolation",GUN,-2.662,.414*s+i*.167,2.273,.172,.084)
        pipe([(-2.743,-1.298,.893),(-2.843,-1.119,1.102),(-2.843,1.081,1.102),
              (-2.743,1.332,.893)],.057,GOLD)


def land_module(l):
    # A separate removable LAND cassette, with rollers and a guide belt on its outer face.
    part("Gantry")
    side("Cassette",DARK,2.552,.679,[(-1.431,1.216),(-1.067,.88),(1.136,.88),
         (1.439,1.244),(1.439,1.962),(1.137,2.316),(-1.109,2.316),(-1.431,1.985)],.049,True)
    for s in SIGNS:
        box("Latch",WHITE,2.565,s*1.203,1.662,.736,.402,1.311,.085,.029,True)
        label_side("Lock",GUN,2.94,s*1.2,1.615,.216,.824,.05)
        label_side("Index",GOLD,2.945,s*1.2,1.638,.087,.516)
        label_top("Latch",TEAM,2.598,s*1.2,2.323,.452,.17)
    side("Feed belt",RUB,2.857,.146,[(-1.042,1.358),(-.777,1.122),(.781,1.122),
          (1.04,1.358),(1.04,1.786),(.769,2.035),(-.788,2.035),(-1.042,1.786)])
    for j in [-1,0,1]:
        y=j*.641
        if l:
            dot("Roller",ALLOY,(2.934,y,1.579),.29,"X")
        else:
            disc("Roller",[ALLOY,GREY,GUN,IRON],(2.92,y,1.579),
                [(0,.312),(.037,.312),(.054,.249)],"X",12)
            dot("Lock",TEAM,(2.977,y,1.579),.172,"X",10)
            dot("Hub",IRON,(2.98,y,1.579),.097,"X",6)
    if not l:
        for j in range(9):
            for s in SIGNS:
                box("Tread",GREY,2.928,(j-4)*.178,1.576+s*.388,.059,.136,.078)
        for j in range(7):
            label_top("Gripper",ALLOY,2.707,(j-3)*.261,2.325,.273,.102)
    marker("Module",(2.953,0,1.579))


def tram(l):
    part("Rail")
    y=.494
    for s in SIGNS:
        x=2.016*s
        box("Truck",DARK,x,y,2.847,1.003,1.088,.341,.107,.043,True)
        box("Cap",WHITE,x,y,3.154,1.126,1.146,.493,.153,.048,True)
        stripes(x,y,3.403,.937,.784,True)
        if not l:
            rivets(x,y,3.402,.832,.911)
            box("End plate",GUN,s*2.589,y,3.141,.109,.727,.316,.049,.017)
            label_side("End",ION,s*2.65,y,3.155,.505,.082)
            for j in SIGNS:
                disc("Wheel",ALLOY,(s*2.504,y+.275*j,2.847),[(0,.132),(.089*s,.132)],"X",10)
                dot("Hub",IRON,(s*2.602,y+.275*j,2.847),.077,"X",6,s)
    for t in SIGNS:
        box("Beam",DARK,0,y+t*.322,3.136,3.211,.249,.606,.064,.028,True)
        box("Wearing strip",SILVER,0,y+t*.322,3.46,3.162,.157,.079,.033)
        face("Crane stripe",GOLD,0,y+t*.454,3.126,2.979,.198,0,t<0)
        if not l:
            for i in range(10):
                k=(i-4.5)*.294
                mark("Caution",IRON,[(k+u,y+t*.461,3.126+v) for u,v in
                     [(-.143,-.1),(-.012,-.1),(.137,.1),(.007,.1)]],(0,t,0))
    box("Web",IRON,0,y,3.056,3.251,.517,.286)
    part("Trolley")
    x=.321
    box("Carriage",IRON,x,y,3.131,1.163,1.247,.88,.127,.037,True)
    cover("Bridge face",WHITE,x,-.176,3.192,1.237,.179,.818,.117,.032,True)
    face("Code",GUN,x,-.274,3.211,.978,.486,.083)
    stencil(108,x,-.281,3.231,.352,'Y')
    box("Drive",GREY,x,y,3.608,1.287,1.346,.263,.114,.046,True)
    label_top("Stamp",DARK,x,y,3.747,1.114,1.161,.111)
    badge(x+.031,y-.558,3.752,y+.531,3.752,.961)
    if not l:
        for s in SIGNS:
            face("Charge",LED,x+s*.319,1.128,3.19,.246,.113,.022,False)
            box("Motor",GUN,x+.509*s,y,2.696,.242,.731,.38,.061,.023)
            disc("Shaft",SILVER,(x+.331*s,y,2.419),[(-.159,.097),(.39,.097)],n=10)
        rivets(x,y,3.746,1.022,1.141,.029)
    else:
        box("Shaft",SILVER,x,y,2.584,.392,.398,.587)
    part("Hoist")
    box("Gripper",GUN,x,y,2.467,.87,.851,.41,.148,.022)
    box("Head",GOLD,x,y,2.266,1.031,.851,.266,.142,.025,True)
    for s in SIGNS:
        box("Jaw",IRON,x+s*.361,y,2.127,.215,.629,.224,.043)
        face("Marker",LED,x+s*.346,y-.428,2.25,.156,.075)
    marker("HoistTip",(x,y,2.015))

def tactical():
    part("Foundation")
    box("Bed",IRON,0,0,.181,5.644,5.671,.362,.364)
    for s in SIGNS:
        label_top("Track",ALLOY,s*.826,0,.369,.405,5.315)
        mark("Out",WHITE,[(s*u,v,.374) for u,v in [(0,-1.964),(.404,-1.749),(.404,-1.514),(0,-1.729)]],(0,0,1))
    part("Upper")
    for s in SIGNS:
        x=2.061*s
        box("Shell",DARK,x,0,1.206,1.653,5.699,2.411,.236)
        box("Seat",TEAM,x,-2.047,2.424,.834,1.439,.039)
        face("Doorpost",TEAM,x,-2.857,1.627,.834,.957)
        box("Rail",ALLOY,x,.126,2.699,.321,3.511,.653)
    box("Cab",GUN,-2.043,2.378,2.838,1.442,1.063,1.117)
    box("Roof",WHITE,-2.045,2.367,3.233,1.635,1.096,.237)
    face("Window",ION,-2.046,1.837,2.893,1.072,.239)
    part("Gantry")
    box("Belt",GUN,2.812,.077,1.527,.277,2.693,1.115)
    for i in [-1,0,1]:
        dot("Roller",SILVER,(2.965,i*.687,1.589),.316,"X",6)
    part("Rail")
    for s in SIGNS:
        box("Cap",WHITE,s*2.016,.494,3.092,1.14,1.147,.673)
        stripes(s*2.016,.494,3.432,.935,.759,True)
    box("Tram",DARK,0,.494,3.158,3.115,.762,.623)
    face("Caution",GOLD,0,.102,3.158,3.078,.227)
    part("Trolley")
    box("Trolley",GREY,.321,.494,3.132,1.28,1.322,1.206,.128)
    label_top("Badge",GUN,.321,.494,3.741,1.024,1.11)
    box("Shaft",SILVER,.321,.494,2.473,.36,.35,.538)
    part("Hoist")
    box("Lift",GOLD,.321,.494,2.296,.891,.8,.494)


def pose():
    rig.mounts[0,"Rail"].location.y-=1.159/3
    rig.mounts[0,"Trolley"].location.x-=1.039/3
    rig.mounts[0,"Hoist"].location.z-=.219/3
