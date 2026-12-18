"""123 Lobber • short tracked chassis with a high, slender diagonal silhouette."""
from foundry import *
framing=(0,-.13,1.219,57)
focus_offset=-.226
turn_lens=48
turn_camera=(-4.9,-3.8,3.43)
front_width=3.81
joint=(0,.225,1.155)
pivots=[("Frame",None,(0,0,1)),("Hull","Frame",(0,0,1)),("Yoke","Hull",(0,.225,.748)),
        ("Pod","Yoke",joint)]
belts=[(-.711,0),(.688,0),(.993,.215),(.993,.392),(.881,.512),(-.883,.512),(-1.012,.36),(-1.012,.206)]

def pose():
    rig.mounts[0,"Yoke"].rotation_euler.z=radians(-42)
    rig.mounts[0,"Pod"].rotation_euler.x=radians(-11)

def far():
    part("Frame")
    box("Deck",GUN,0,0,.355,1.33,1.9,.39)
    for s in (-1,1):
        crawler(s,.721,.393,belts,4)
    part("Hull")
    side("Brow",GREY,0,1.046,[(-1.087,.389),(.998,.389),(.935,.673),(-.821,.673),(-1.087,.45)])
    for s in (-1,1):
        box("Shoulder",WHITE,s*.715,-.533,.582,.482,.937,.273)
        box("Locker",DARK,s*.715,.56,.574,.502,.975,.292)
        label_top("Seat wrap",TEAM,s*.715,-.516,.72,.471,.287)
        label_top("Return",TEAM,s*.715,.898,.724,.483,.152)
    part("Yoke")
    box("Base",GUN,0,.225,.781,1.04,1.069,.25)
    for s in (-1,1):
        side("Ear",WHITE,.426*s,.188,[(-.266,.879),(.736,.879),(.435,1.372),(.095,1.372)])
        dot("Swivel",DARK,(s*.526,.225,1.136),.199,"X",8,s)
        dot("Key",TEAM,(s*.53,.225,1.136),.132,"X",6,s)
    silhouette(2)

def body(l):
    part("Frame")
    plate("Tub",GUN,0,[(.121,1.14,-.734,.811,.135),(.407,1.398,-1.008,.99,.106),(.513,1.35,-.96,.96,.125)])
    for s in (-1,1):
        crawler(s,.721,.393,belts,4,z=.238,r=.169)
    part("Hull")
    plate("Pan",IRON,0,[(.31,1.148,-.98,.963,.094),(.518,1.509,-.944,1.014,.096),(.664,1.335,-.802,.908,.114)],.015)
    plate("Brow",GREY,0,[(.398,1.019,-1.093,-.269,.128),(.685,1.042,-.816,-.239,.088)],.015,True)
    badge(0,-1.093,.398,-.816,.685,.366)
    cover("Toe",GUN,0,-1.039,.321,1.041,.129,.173,.049,.009)
    face("Chin",TEAM,0,-1.106,.325,.538,.056,.009)
    cover("Heat exchanger",GUN,0,.991,.455,1.081,.111,.345,.071,.009)
    if not l:
        for k in range(5):
            box("Blower vane",ALLOY,0,1.053,.342+k*.052,.584,.028,.021)
        for s in (-1,1):
            disc("Pin",GOLD,(s*.357,-1.101,.317),[(0,.044),(.019,.042)],"Y",8)
            side("Collar",IRON,s*.348,.087,[(-1.034,.446),(-.799,.7),(-.48,.693),(-.533,.634)],.007)
            box("Inspection tag",WHITE,s*.4,1.056,.438,.101,.04,.15,.017,.006)
    grille(0,-.578,.686,.466,.306,4)
    for s in (-1,1):
        x=.721*s
        # Separate bright outer shoulders and dark rear saddlebags. The spine floats in the gap.
        box("Mudguard",GUN,x,-.026,.487,.456,1.96,.159,.05)
        plate("Cowl",WHITE,x,[(.421,.475,-.984,-.039,.073),(.559,.475,-1.067,-.047,.069),
                (.733,.475,-.873,-.102,.049)],.016,True)
        wrap(x,-.517,.733,.475,.357,.291)
        lamp(x,-1.05,.535,.284)
        plate("Saddlebag",DARK,x,[(.435,.498,.066,1.025,.079),(.646,.498,.073,1.065,.063),
              (.726,.442,.119,.981,.054)],.011,True)
        grille(x,.424,.727,.352,.483,6)
        box("Return sash",TEAM,x,.869,.731,.413,.117,.032,.017,.006)
        label_side("Side trim",TEAM,s*.972,.797,.487,.283,.052)
        face("Return",TAIL,x,1.067,.571,.253,.045,.009,False)
        if l:continue
        bolts(x,-.496,.733,.337,.591)
        box("Clutch",IRON,x,.019,.592,.459,.19,.146,.018,.009)
        label_side("Pivot key",GOLD,s*.954,.016,.602,.069,.089)
        for i in (-1,1):
            box("Stud",ALLOY,x+i*.145,.01,.676,.082,.163,.054,.008,.006)
            box("Skid",DARK,x+i*.136,-.973,.407,.052,.145,.073,.01,.007)
        for i in range(3):
            label_top("Sector",GUN,x,-.276+i*.047,.735,.229,.021)
        warning(s*.974,.826,.594,3,.049)
        box("Unit plaque",GUN,s*.971,.374,.565,.025,.434,.144,0,.004)
        serial(123,s*.987,.367,.562,.106)
        label_side("Lane marker",TAIL,s*.961,-.852,.546,.083,.037)
        box("Return block",GREY,x,1.037,.44,.379,.119,.102,.027,.009)
        for j in (-1,1):
            box("Deck latch",GREY,s*.328,-.587+j*.064,.704,.084,.043,.041,.009,.005)


def build(l):
    if l==2:
        far()
        return
    body(l)
    part("Yoke")
    disc("Seat",[GUN,ALLOY,IRON,GUN,DARK],(0,.225,0),[(.649,.506),(.741,.506),(.778,.49),(.818,.49)],n=16 if not l else 10)
    plate("Pedestal",DARK,0,[(.799,1.066,-.216,.766,.16),(.928,1.194,-.254,.819,.142),
          (1.003,1.017,-.211,.791,.131)],.014,True)
    cover("Return bridge",IRON,0,.728,1.061,.976,.29,.329,.056,.011)
    box("Aft sash",TEAM,0,.863,1.12,.806,.033,.064)
    for s in (-1,1):
        x=.455*s
        side("Yoke cheek",WHITE,x,.227,[(-.242,.912),(.609,.91),(.757,1.09),(.537,1.286),
             (.414,1.432),(.087,1.432),(-.222,1.205)],.021,True)
        side("Underbite",GUN,x,.196,[(-.317,.986),(-.172,.909),(-.105,1.217),(-.322,1.164)],.009)
        face("Status",ION,x,-.324,1.092,.122,.05,.011)
        label_top("Cheek stripe",TEAM,x,.246,1.435,.182,.163)
        # Nested segmented dial on the outside of each yoke.
        center=(s*.566,.225,1.155)
        if l:
            disc("Joint",GUN,center,[(0,.22),(.057*s,.203)],"X",10)
            dot("Dial",TEAM,(s*.626,.225,1.155),.122,"X",8,s)
            continue
        disc("Joint",[GUN,GREY,ALLOY,IRON,GUN],center,[(s*-.017,.226),(s*.034,.226),
            (s*.059,.201),(s*.059,.167)],"X",16)
        disc("Dial",[TEAM,IRON,TEAM,TEAM,GUN],center,[(s*.053,.14),(s*.081,.14),
              (s*.088,.117),(s*.09,.076)],"X",12)
        dot("Stud",GOLD,(s*.659,.225,1.155),.045,"X",6,s)
        for i in range(8):
            a=i*pi*.25
            dot("Bearing rivet",IRON,(s*.628,.225+.184*cos(a),1.155+.184*sin(a)),.013,"X",6,s)
        for i in range(3):
            label_side("Cheek detail",DARK,s*.571,-.12+i*.046,1.116,.023,.139)
        box("Bridge jack",GREY,.401*s,.823,1.015,.129,.154,.152,.023,.008)
        face("Amber",TAIL,.401*s,.902,1.015,.079,.042,.009,False)
        for j in (-1,1):
            dot("Top pin",GUN,(x,.246+j*.127,1.436),.017,n=6)
    if not l:
        cover("Crossmember",IRON,0,-.228,.947,.634,.082,.099,.024,.007)
        for j in range(5):
            face("Inlay",ALLOY,(j-2)*.093,-.272,.942,.06,.033)
        for s in (-1,1):
            for i in range(3):
                mark("Trim",GOLD if i==0 else DARK,
                     [(x+s*.455,-.222+.309*t-.003,1.205+.227*t+.003)
                      for x,t in [(-.055,.205+i*.116),(.055,.205+i*.116),
                                  (.055,.269+i*.116),(-.055,.269+i*.116)]],(0,-1,1))
        grille(0,.736,1.219,.567,.225,3)
        for i in range(5):
            box("Back channel",GREY,(i-2)*.111,.878,1.007,.047,.022,.103)
    silhouette(l)


def silhouette(l):
    # Keep the light panels close to the yoke. The projecting line is mostly dark steel.
    part("Pod")
    local(joint,-37)
    marker("Pulse",(0,-2.02,0))
    if l==2:
        disc("Spine",[DARK,WHITE,TEAM,IRON,IRON,ALLOY,GUN,RUB],(0,0,0),
             [(-.26,.25),(.316,.25),(.519,.201),(.603,.201),(.696,.113),
              (1.807,.092),(2.015,.106)],"Y",8)
        return
    n=14 if not l else 8
    disc("Carriage",[IRON,GUN,DARK,IRON,GUN,DARK],(0,0,0),
         [(-.258,.217),(-.199,.281),(.313,.281),(.427,.228),(.46,.203)],"Y",n)
    # A faceted, sloping transition with the repeated Atlas double stripe.
    disc("Shoulder",[DARK,IRON,DARK,GUN,GUN,GUN],(0,0,0),
         [(.373,.216),(.426,.224),(.542,.202),(.659,.175),(.708,.142)],"Y",n)
    for s in (-1,1):
        cover("Cheek",GREY,.257*s,-.142,.002,.143,.476,.263,.041,.011,True)
        side("Frost",WHITE,.209*s,.075,[(-.591,-.093),(-.601,.073),(-.507,.132),
             (-.243,.132),(-.211,-.105),(-.366,-.131)],.009,True)
        label_side("Long mark",TEAM,s*.248,-.477,.002,.148,.046)
    cover("Mantle",GREY,0,-.124,.229,.396,.505,.138,.041,.013,True)
    box("Ridge",DARK,0,-.21,.283,.233,.512,.065,.022,.006)
    label_top("Spine",TEAM,0,-.229,.317,.136,.391,.026)
    disc("Sash",[GUN,TEAM,IRON,IRON,GUN],(0,0,0),
         [(.669,.151),(.695,.156),(.757,.156),(.795,.118)],"Y",n)
    disc("Line",[GREY,ALLOY,IRON,GUN,GUN],(0,0,0),
         [(.766,.117),(.904,.108),(.964,.098),(1.867,.076)],"Y",n)
    # A restrained, chamfered graphic tip. Leave the luminous color at the shoulders.
    disc("Cuff",[GUN,TEAM,IRON,IRON,GUN],(0,0,0),
         [(1.674,.082),(1.69,.095),(1.729,.095),(1.819,.093)],"Y",n)
    loft("Endcap",[IRON,GREY,ALLOY,GUN,RUB,GUN],[
        [(x,-distance,z) for x,z in octagon(w,h,c)]
        for distance,w,h,c in [(1.773,.175,.163,.043),(1.823,.228,.207,.048),
            (1.984,.228,.207,.048),(2.011,.193,.182,.041),(2.012,.135,.131,.034)]])
    dot("Recess",DARK,(0,-2.014,0),.069,"Y",n)
    dot("Center",RUB,(0,-2.016,0),.054,"Y",n)
    if l:return
    for s in (-1,1):
        for j in range(3):
            label_side("Lower vent",GUN,s*.332,-.302+j*.074,.004,.039,.11)
        box("Clasp",GOLD,s*.256,-.017,.095,.065,.112,.125,.011,.005)
        label_side("Joint line",IRON,.249*s,-.334,.008,.025,.109)
        for j in range(2):
            label_side("Dash",GUN,.1147*s,-1.934+j*.057,0,.034,.091)
    for i in range(3):
        q=.803+.038*i
        disc("Shoulder seam",GUN,(0,0,0),[(q,.119-i*.003),(q+.014,.119-i*.003)],"Y",10)
    box("Grip",ALLOY,0,-.435,.288,.181,.086,.051,.018,.006)
    label_top("Inspection",GOLD,0,-.437,.316,.096,.044,.009)
