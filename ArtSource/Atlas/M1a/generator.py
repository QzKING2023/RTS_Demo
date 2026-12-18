"""109 · T1 Generator. Paired cooling towers above a sloping switching cabinet."""
from architecture import *

pivots = [
    ("Foundation",None,(0,0,1)),
    ("Upper","Foundation",(0,0,1)),
    ("WestFan","Upper",(-.466,.289,1.802)),
    ("EastFan","Upper",(.466,.289,1.802)),
]
focus_z, profile_z, magnification = .857, .934, .925


def emblem():
    # One inset silver-rimmed enamel bolt on the tilted face.
    y,z=-.911,.663
    def at(x,t,dist):
        return x,y+.724*t-dist,z+.538*t+dist
    for color,w,h,dist in [(ALLOY,.721,.892,.004),(GUN,.646,.806,.009)]:
        mark("Escutcheon",color,[at(u,v+.51,dist) for u,v in octagon(w,h,.072)],(0,-1,1))
    mark("Energy",GOLD,[at(u,v,.014) for u,v in
         [(-.051,.837),(.192,.837),(.036,.568),(.211,.568),
          (-.131,.177),(-.039,.455),(-.215,.455)]],(0,-1,1))


def build(l):
    if l==2:
        tactical()
        return
    part("Foundation")
    box("Insulation",GUN,0,0,.122,1.837,1.707,.244,.172,.022,True)
    box("Skirt",GREY,0,0,.249,1.886,1.787,.168,.204,.019,True)
    for s in SIGNS:
        for t in SIGNS:
            box("Foot",RUB,s*.681,t*.643,.071,.551,.495,.142,.093,.022)
            box("Shoe",IRON,s*.682,t*.65,.166,.571,.519,.121,.097,.018)
            if not l:
                label_side("Reflector",GOLD,s*.974,t*.648,.171,.18,.041)
                face("Lock",ALLOY,s*.678,t*.916,.168,.263,.057,.011,t<0)
        if not l:
            box("Bottom plate",DARK,s*.939,0,.171,.063,.627,.192,.022,.012)
            warning(s*.975,0,.198,5,.064)
    marker("Bus",(0,-.895,.077))

    part("Upper")
    box("Transformer",DARK,0,.012,.493,1.813,1.672,.412,.147,.034,True)
    box("Casing",IRON,0,.258,.717,1.737,1.174,.208,.132,.02)
    plate("Cabinet",GREY,0,[(.355,1.761,-.911,-.075,.096),(.663,1.761,-.911,-.075,.093),
          (1.201,1.285,-.187,.013,.065)],.023,True)
    cover("Breaker box",GUN,0,-.913,.51,1.011,.076,.211,.049,.017)
    face("Signal",ION,0,-.957,.518,.55,.069,.018)
    if not l:
        for s in SIGNS:
            face("Latch",GOLD,s*.387,-.956,.518,.065,.058)
            for j in range(2):
                face("Fuse",IRON,s*(.633+j*.106),-.917,.501,.061,.143)
    emblem()
    for s in SIGNS:
        # High shoulders fold down to the central breaker cabinet.
        x=s*.674
        plate("Transformer guard",WHITE,x,[(.456,.499,-.924,-.032,.061),
              (.69,.501,-.924,-.032,.063),(1.213,.414,-.203,-.038,.048,-.076*s)],.024,True)
        for t,w,paint,gap in [(0,.284,IRON,.003),(-.056,.137,TEAM,.006),(.083,.085,TEAM,.006)]:
            mark("Switch bands",paint,[(x+s*(t+u*w-.076*v),-.924+.721*v-gap,.69+.523*v+gap)
                 for u,v in [(-.5,0),(.5,0),(.5,1),(-.5,1)]],(0,-1,1))
            label_top("Switch bands",paint,x+s*(t-.076),-.121,1.213+gap,w,.145)
        if not l:
            for j in range(3):
                label_side("Air",GUN,.93*s,-.721+.112*j,.624,.062,.099)
            face("Recess",DARK,s*.601,-.907,.247,.286,.089,.014)
            for j in range(3):
                face("Latch",SILVER,s*(.517+j*.081),-.912,.248,.041,.052)
            face("Slot",RUB,.245*s,-.901,.236,.327,.048,.014)
            for u in SIGNS:
                dot("Retainer",GUN,(x+u*.178,-.928,.607),.019,"Y",6)
        box("Service",IRON,s*.883,.242,.532,.143,.898,.441,.044,.014)
        label_side("Nameplate",GUN,s*.958,.242,.527,.719,.31,.057)
        stencil(109,s*.963,.242,.535,.196)
        label_side("Signal",TEAM,s*.96,.242,.395,.492,.029)
        if not l:
            box("Rear panel",GUN,s*.458,.801,.546,.701,.178,.446,.067,.018)
            for j in range(3):
                cover("Fin",ALLOY,s*.458,.896,.451+.103*j,.51,.055,.044,.019)
            box("Bracket",GREY,s*.857,-.215,.664,.169,.148,.627,.028,.018)
            pipe([(s*.824,-.621,.372),(s*.918,-.485,.424),
                  (s*.918,-.32,.781),(s*.742,-.073,.902)],.037,GOLD)
            pipe([(s*.777,.708,.434),(s*.893,.754,.531),(s*.893,.754,.891),
                  (s*.737,.61,1.056)],.054,ALLOY)
        tower(s,l)
    if not l:
        box("Link",GUN,0,.739,.842,.21,.182,.37,.049,.018)
        pipe([(0,.782,.821),(0,.937,.685),(0,.937,.367),(0,.81,.296)],.043,GOLD)
        face("Light",LED,0,.838,.922,.118,.052,.018,False)


def tower(s,l):
    # Wide intake shoulders, waisted shells and flared lips keep the two stacks legible.
    x,y=.466*s,.289
    c=x,y,0
    n=16 if not l else 10
    disc("Intake",[IRON,DARK,GUN,ALLOY,GUN,GUN],c,
         [(.642,.408),(.734,.456),(.851,.456),(.889,.396),(.956,.396)],n=n)
    disc("Turbine core",[GUN,TAIL,IRON,DARK,GUN,IRON],c,
         [(.843,.366),(.913,.387),(1.136,.367),(1.221,.329),(1.318,.314)],n=n)
    for i in range(n):
        a=360*i/n
        local((x,y,0),a,'Z')
        cross("Radiator",DARK,0,.079 if not l else .146,
              [(.341,.868),(.418,.868),(.394,1.175),(.32,1.185)],.006)
        if not l:
            mark("Rim",ALLOY,[(.42-.024*t,u,.868+.307*t) for u,t in
                  [(-.021,.13),(.021,.13),(.021,.913),(-.021,.913)]],(1,0,0))
    part("Upper")
    disc("Neck",[GUN,ALLOY,DARK,IRON,GUN],c,
         [(1.136,.408),(1.211,.408),(1.319,.318),(1.417,.302)],n=n)
    disc("Cowl",[WHITE,WHITE,WHITE,GREY,GUN,IRON],c,
         [(1.241,.38),(1.317,.347),(1.488,.321),(1.71,.429),(1.754,.44)],n=n)
    disc("Stripe collar",[GUN,TEAM,GUN,TEAM,GUN,GUN,GUN],c,
         [(1.34,.35),(1.369,.347),(1.422,.342),(1.439,.341),(1.472,.339),(1.492,.338)],n=n)
    disc("Lip",[IRON,DARK,GUN,GUN],c,[(1.704,.428),(1.751,.456),(1.817,.456)],n=n)
    if not l:
        ring("Heat ring",[DARK,ALLOY,SILVER,GUN],(x,y,1.805),
             [(.341,-.021),(.459,-.021),(.428,.063),(.354,.063)],n)
        for a in range(8):
            t=a*pi/4
            dot("Lock",IRON,(x+.392*cos(t),y+.392*sin(t),1.873),.017,n=6)
        for a in range(4):
            local((x,y,0),90*a,'Z')
            for j in range(3):
                mark("Vent",GUN,[(.317+.108*v,u+(j-1)*.061,1.488+.222*v)
                     for u,v in [(-.016,.27),(.016,.27),(.016,.759),(-.016,.759)]],(1,0,1))
    part("WestFan" if s<0 else "EastFan")
    impeller(x,y,1.819,.35,9,s<0)
    marker("ExhaustL" if s<0 else "ExhaustR",(x,y,1.897))
    part("Upper")


def tactical():
    part("Foundation")
    box("Skirt",GUN,0,0,.193,1.908,1.781,.386,.175)
    part("Upper")
    box("Cabinet",DARK,0,.08,.562,1.793,1.488,.468)
    side("Face",GREY,0,1.643,[(-.911,.481),(-.911,.663),(-.187,1.201),(-.064,1.201),(-.064,.481)])
    face("Band",ION,0,-.916,.572,.644,.061)
    emblem()
    for s in SIGNS:
        mark("Seat",TEAM,[(s*(.638+u),-.921+.724*v,.673+.538*v)
             for u,v in [(-.151,0),(.151,0),(.151,1),(-.151,1)]],(0,-1,1))
        x,y=.466*s,.289
        disc("Tower",[GOLD,GUN,WHITE,TEAM,WHITE,IRON,GUN,GUN],(x,y,0),
             [(.727,.455),(1.169,.388),(1.24,.39),(1.358,.332),(1.494,.332),(1.741,.457),(1.841,.454)],n=8)
        part("WestFan" if s<0 else "EastFan")
        impeller(x,y,1.849,.405)
        part("Upper")


def pose():
    rig.mounts[0,"WestFan"].rotation_euler.z=1.43
    rig.mounts[0,"EastFan"].rotation_euler.z=-1.43
