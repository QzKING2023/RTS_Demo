"""113 Surveyor • folding periscope rover, knuckle suspension and narrow waist."""
from foundry import *

framing=(0,-.015,.817,71)
pivots=[
    ("Frame",None,(0,0,1)),("Hull","Frame",(0,0,1)),
    ("Fore","Frame",(0,-.694,.342)),("Aft","Frame",(0,.694,.342)),
    ("Mast","Hull",(0,.245,.94)),("Eye","Mast",(0,.245,1.47))]

def pose():
    rig.mounts[0,"Mast"].rotation_euler.z=radians(-42)
    rig.mounts[0,"Eye"].rotation_euler.x=radians(-10)

def tactical():
    part("Frame")
    box("Tunnel",GUN,0,0,.39,.828,1.93,.362)
    for key,off in [("Fore",-.694),("Aft",.694)]:
        part(key)
        for s in (-1,1):
            wheel(s,.62,off,.342,.296)
    part("Hull")
    side("Spine",GREY,0,.84,[(-1.104,.39),(1.062,.39),(.886,.788),(-.799,.788),(-1.104,.546)])
    for s in (-1,1):
        side("Fore arch",WHITE,.542*s,.393,[(-1.114,.56),(-.166,.694),(-.24,.866),(-.938,.866),(-1.114,.662)])
        box("Rear arch",DARK,.542*s,.623,.743,.396,.828,.142)
        label_top("Stripes",TEAM,.542*s,-.592,.869,.38,.278)
    side("Cab",RUB,0,.666,[(-.688,.78),(.514,.78),(.441,.943),(-.447,.943)])
    box("Sunshade",WHITE,0,0,.945,.63,.91,.062)
    part("Mast")
    box("Neck",GREY,0,.245,1.134,.253,.214,.398)
    part("Eye")
    cover("Optics",GUN,0,.221,1.468,.843,.53,.325,.058)
    box("Orbit hood",WHITE,0,.224,1.626,.803,.482,.098)
    label_top("Eye stripe",TEAM,0,.209,1.679,.242,.424)
    face("Eye",ION,.115,-.047,1.447,.225,.176)

def build(l):
    if l==2:
        tactical()
        return
    part("Frame")
    plate("Tunnel",GUN,0,[(.196,.592,-.91,.934,.09),(.384,.848,-1.031,1,.086),(.53,.8,-.942,.914,.08)])
    for s in (-1,1):
        for q in (-1,1):
            if l==2:continue
            box("Axle",IRON,s*.457,q*.694,.342,.29,.119,.118)
            if not l:
                for i in (-1,1):
                    rod("Wishbone",ALLOY,(s*.318,q*.694+i*.163,.284),(s*.512,q*.694,.322),.031)
                rod("Strut",GOLD,(s*.431,q*.694,.35),(s*.374,q*.612,.597),.048)
    for key,off in [("Fore",-.694),("Aft",.694)]:
        part(key)
        for s in (-1,1):
            wheel(s,.62,off,.342,.296)
    part("Hull")
    plate("Spine",DARK,0,[(.36,.866,-1.006,1.04,.119),(.59,.97,-.989,1.054,.126),
          (.779,.757,-.755,.917,.106)],.018,True)
    plate("Sloping bonnet",GREY,0,[(.54,.735,-1.116,-.255,.09),(.79,.707,-.803,-.255,.068)],.014,True)
    badge(0,-1.116,.54,-.803,.79,.357)
    cover("Split lip",GUN,0,-1.052,.465,.813,.139,.16,.047,.01)
    face("Seat chin",TEAM,0,-1.124,.47,.412,.061,.012)
    for s in (-1,1):
        # Twin short fairings frame exposed tyres. Clear the steering line.
        x=s*.542
        side("Fore arch",WHITE,x,.393,[(-1.054,.554),(-1.123,.658),(-.95,.866),(-.254,.866),(-.183,.703),
              (-.385,.703),(-.536,.724),(-.811,.724),(-.99,.55)],.017,True)
        wrap(x,-.601,.866,.393,.326,.135)
        side("Rear arch",DARK,x,.393,[(.215,.694),(.228,.812),(.938,.812),(1.094,.668),
             (1.065,.549),(.998,.572),(.891,.698),(.743,.714)],.014,True)
        side("Waist",GUN,s*.544,.303,[(-.263,.332),(.269,.332),(.327,.552),(.198,.732),
             (-.179,.732),(-.312,.505)],.011)
        side("Keel stripe",TEAM,s* .698,.029,[(-.236,.391),(.207,.391),(.225,.459),(-.244,.459)])
        lamp(x,-1.087,.629,.271)
        grille(x,.638,.812,.288,.427,5)
        cover("Brake housing",IRON,x,1.049,.624,.246,.094,.11,.018,.006)
        face("Brake",TAIL,x,1.098,.625,.179,.051,.012,False)
        if not l:
            serial(113,.7*s,-.001,.566,.109)
            box("Nerf frame",IRON,s*.609,0,.322,.225,.388,.068,.028,.008)
            box("Latch",GOLD,s*.696,.112,.328,.076,.053,.059,.008,.003)
            bolts(x,-.59,.866,.28,.567,.016)
            for j in range(3):
                label_top("Arch slots",IRON,x,-.396+j*.038,.868,.145,.018)
            warning(.741*s,.755,.766,3,.042)
            box("Rear corner key",TEAM,x,.305,.822,.288,.069,.031,.011,.005)
            for k in (-1,1):
                box("Catch",GREY,x+k*.099,.183,.788,.052,.192,.043,.01,.006)
            disc("Guard pin",GOLD,(s*.31,-1.116,.468),[(0,.044),(.021,.039)],"Y",8)
            label_side("Marker",TAIL,.741*s,-.892,.778,.074,.035)
    # Low faceted sensor visor, with a single armoured brow across the glass.
    plate("Canopy gasket",IRON,0,[(.768,.718,-.697,.547,.091),(.933,.599,-.406,.48,.092)],.009)
    plate("Visor",RUB,0,[(.792,.676,-.699,-.126,.057),(.927,.575,-.437,-.135,.049)])
    for s in (-1,1):
        mark("Visor glint",ION,[(s*x,-.703+.262*t,.795+.135*t)
             for x,t in [(.043,.42),(.243,.42),(.222,.6),(.043,.6)]],(0,-1,1))
    plate("Sunshade",WHITE,0,[(.919,.651,-.49,.511,.078),(.978,.61,-.423,.45,.068)],.009,True)
    if l!=2:
        label_top("Aperture bed",GUN,0,-.224,.981,.405,.193,.037)
        label_top("Service cover",GREY,0,-.224,.983,.365,.166,.028)
        box("Rear heat sink",GUN,0,.789,.799,.58,.307,.093,.041,.008)
        cover("Tail",IRON,0,1.043,.486,.689,.112,.211,.04,.008)
        if not l:
            for j in range(7):
                box("Fin",GREY,-.21+.07*j,.788,.852,.026,.231,.035)
            for j in range(4):
                box("Tail fin",GREY,0,1.102,.416+.046*j,.403,.027,.013)
            for s in (-1,1):
                label_top("Service cut",GUN,.111*s,-.225,.986,.038,.087)
                face("Reflector",GOLD,s*.278,1.102,.485,.044,.106,front=False)
            label_top("Inspection seal",GOLD,0,-.384,.983,.14,.03)
            for s in (-1,1):
                side("Bonnet lock",IRON,s*.261,.043,[(-1.06,.58),(-.819,.80),(-.751,.793),(-.892,.645)],.005)
                box("Tail clamp",ALLOY,s*.313,.852,.808,.045,.14,.055,.01,.005)
                box("Rear strap",GREY,s*.322,.598,.789,.089,.08,.052,.008,.005)
                label_side("Bar code",ALLOY,s*.7,.17,.56,.013,.077)
                label_side("Bar code",ALLOY,s*.7,.202,.56,.027,.077)
                for j in range(3):
                    label_side("Pillar slot",GUN,s*.483,-.051+j*.054,.633,.027,.127)
            disc("Telemetry",IRON,(-.242,.912,.793),[(0,.058),(.068,.061),(.102,.027)],n=8)
            disc("Isolator",GOLD,(-.242,.912,.884),[(0,.032),(.041,.031)],n=8)
            rod("Flexible aerial",GUN,(-.242,.912,.921),(-.242,.99,1.27),.011)
            box("Uplink tip",ALLOY,-.242,.989,1.261,.031,.031,.054,.005)
    part("Mast")
    disc("Bearing",[DARK,ALLOY,IRON,DARK,GUN],(0,.245,0),[(.961,.23),(1.036,.23),(1.061,.193),(1.101,.173)],n=[16,10,6][l])
    if l<2:
        plate("Periscope",GUN,0,[(1.076,.266,.156,.368,.036),(1.41,.209,.231,.42,.034)],.009)
        for s in (-1,1):
            side("Yoke",ALLOY,.123*s,.061,[(.116,1.086),(.215,1.086),(.411,1.348),(.402,1.482),
                 (.291,1.482),(.251,1.351)],.007)
        if not l:
            rod("Cable",GOLD,(0,.379,1.015),(0,.44,1.304),.029)
            box("Mast catch",TEAM,0,.169,1.17,.141,.027,.07,.011)
            for j in range(6):
                a=j*pi/3
                dot("Clutch",RUB,(cos(a)*.202,.245+sin(a)*.202,1.038),.013,n=6)
    part("Eye")
    # Offset large blue aperture, narrow range window and swept rear counterweight.
    cover("Optics",GUN,0,.239,1.468,.765,.431,.341,.064,.013,True)
    cover("Visor frame",DARK,0,.042,1.457,.723,.156,.308,.051,.01)
    cover("Visor glass",RUB,0,-.029,1.457,.671,.047,.249,.043,.007)
    plate("Orbit hood",WHITE,0,[(1.569,.804,-.026,.503,.067),(1.677,.716,.022,.429,.06)],.012,True)
    label_top("Seat mount",GUN,0,.209,1.679,.24,.372)
    for x,w in [(-.046,.117),(.076,.069)]:
        label_top("Eye stripe",TEAM,x,.209,1.682,w,.372)
    axis=(.122,-.038,1.446)
    disc("Lens bezel",[GREY,ALLOY,IRON,DARK,RUB],axis,[(0,.137),(.049,.147),(.069,.125),(.069,.096)],"Y",14 if not l else 8)
    dot("Luminous iris",ION,(.122,-.111,1.446),.099,"Y",12)
    face("Auxiliary",LED,-.16,-.056,1.484,.157,.038,.009)
    face("Depth",TEAM,-.187,-.056,1.415,.103,.027)
    for s in (-1,1):
        cover("Temple",WHITE,s*.373,.231,1.46,.113,.433,.271,.042,.011,True)
        disc("Hinge",GUN,(s*.426,.245,1.449),[(0,.099),(.026*s,.089)],"X",10)
        dot("Hinge seat",TEAM,(s*.456,.245,1.449),.059,"X",8,s)
        if not l:
            dot("Hinge cap",SILVER,(s*.459,.245,1.449),.026,"X",6,s)
            face("Temple LED",TAIL,s*.369,.45,1.472,.041,.066,.008,False)
    if not l:
        dot("Dark glass",GUN,(.122,-.114,1.446),.073,"Y",12)
        dot("Aperture",ION,(.122,-.117,1.446),.049,"Y",12)
        dot("Catchlight",LED,(.102,-.12,1.468),.016,"Y")
        for i in range(3):
            label_top("Focus slots",IRON,-.217,.16+.061*i,1.68,.103,.029)
        box("Calibrator",GREY,.238,.23,1.69,.119,.18,.038,.021,.005)
        label_top("Calibrator mark",GOLD,.238,.23,1.712,.067,.085)
        bolts(0,.221,1.677,.546,.298,.013)
        for j in range(5):
            box("Eye return",GREY,(j-2)*.082,.461,1.464,.031,.031,.129)
        for s in (-1,1):
            for i in (-1,1):
                dot("Cowl stud",GREY,(s*.291,-.055,1.455+i*.075),.012,"Y",6)
            label_side("Hinge detent",GUN,s*.432,.092,1.471,.017,.106)
            label_side("Hinge detent",GUN,s*.432,.128,1.471,.017,.106)
            box("Brow clip",ALLOY,.253*s,.415,1.64,.069,.105,.053,.007,.005)
        marker("Lens",(.122,-.125,1.446))

