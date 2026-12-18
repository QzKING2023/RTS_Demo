"""157–159. Squat floating buoys with two, three or four raised shoes and an open concentric collar."""
from castings import *
from catalog import DRAFT

DECK=(.513,.574,.647)
TOP=(.882,.985,1.184)
COUNT=(2,3,4)


def pivots(t):
    z=DECK[t-1]
    return ROOTS+[('Band','Upper',(0,0,z)),('Cap','Upper',(0,0,z)),
                  ('Beacon','Cap',(0,0,TOP[t-1]))]


def float_base(code,t,l):
    part('Foundation')
    marker('Waterline',(0,0,DRAFT))
    n=[24,16,10][l]
    if l==2:
        disc('Pontoon',DARK,(0,0,0),[(0,.711),(.375,.818)],n=n)
    else:
        disc('Bell',[GUN,IRON,DARK,IRON,GUN],(0,0,0),[(0,.461),(.121,.721),
             (.232,.812),(.349,.805)],n=n)
        disc('Float band',[GREY,ALLOY,DARK,DARK],(0,0,0),[(.189,.835),(.273,.836),(.31,.814)],n=n)
        if not l:
            disc('Lower boss',ALLOY,(0,0,0),[(.008,.48),(.048,.579)],n=16)
            for i in range(12):
                local((0,0,0),i*30,'Z')
                side('Key',GUN,0,.146,[(-.789,.198),(-.839,.223),(-.735,.093),
                    (-.529,.018),(-.47,.033)],.008)
                cover('Mooring pad',GUN,0,-.819,.275,.213,.07,.107,.023,.009)
                face('Safety rail',GOLD if i%2 else WHITE,0,-.857,.274,.143,.041,.009)
    part('Foundation')
    cover('Number board',ALLOY,0,-.814,.359,.47,.13,.171,.036,.013)
    number(code,0,-.881,.359,.093)


def outer(t,l,z):
    part('Upper')
    n=[32,16,10][l]
    disc('Float crown',[IRON,ALLOY,IRON,IRON],(0,0,0),[(.31,.785),(.406,.814),(z-.066,.736)],n=n)
    if l!=2:
        disc('Shadow',GUN,(0,0,0),[(.376,.826),(.412,.826)],n=n)
        disc('Cove',TEAM,(0,0,0),[(.386,.829),(.402,.829)],n=n)
        ring('Guard',[GUN,WHITE,ALLOY,GUN],(0,0,z),
             [(.676,-.12),(.756,-.109),(.732,-.018),(.676,-.018)],n)
        if not l:
            for i in range(16):
                local((0,0,0),i*22.5,'Z')
                dot('Ring bolt',GUN,(0,-.693,z-.015),.016,n=6)
    # An expanding set of floats forms a distinct negative shape in plan.
    count=COUNT[t-1]
    for j in range(count):
        angle=([90,270], [60,180,300], [45,135,225,315])[t-1][j]
        local((0,0,0),angle,'Z')
        h=z+[.181,.253,.342][t-1]
        y=[-.776,-.774,-.829][t-1]
        w=[.558,.516,.487][t-1]
        if l==2:
            box('Fender',GUN,0,y,.253,w,.357,.29,.071)
            plate('Pylon',WHITE,0,[(.374,w,y-.154,y+.168,.058),(h,w-.079,y-.103,y+.112,.041)])
            label_top('Scale',TEAM,0,y,h+.003,w*.54,.188)
            rake(0,y-.154,.381,y-.103,h-.003,w*.533)
            continue
        box('Fender',IRON,0,y,.234,w+.045,.41,.314,.097,.021,True)
        cover('Bumper',RUB,0,y-.179,.27,w-.031,.066,.169,.036,.009)
        face('Bumper strip',ALLOY,0,y-.214,.277,w*.7,.093,.019)
        plate('Pylon',[DARK,ALLOY,WHITE,GUN,WHITE],0,[(.31,w,y-.177,y+.161,.081),
              (.403,w,y-.169,y+.165,.071),(.485,w-.018,y-.164,y+.158,.073),
              (h,w-.113,y-.068,y+.117,.045)],.016,True)
        rake(0,y-.159,.496,y-.074,h-.011,w*.528)
        stripes(0,y+.011,h,w*.529,.133)
        if t>1:
            cover('Lip',GUN,0,y-.169,.431,w*.747,.044,.103,.023,.008)
            face('Reflector',GOLD,0,y-.193,.438,w*.509,.039,.011)
        if not l:
            for s in SIGNS:
                x=s*(w/2-.044)
                rod('Guard web',DARK,(x,y-.118,.437),(x,y+.061,h-.04),.042)
                rod('Orange key',GOLD,(x,y-.137,.471),(x,y-.042,h-.077),.018)
                dot('Plug',GUN,(s*(w*.5-.081),y+.028,h+.003),.016,n=6)
                face('Bolt',IRON,s*w*.25,y-.218,.278,.041,.061)
        if t==3:
            cover('Foot',DARK,0,y-.168,.374,w*.833,.053,.048,.012,.005)
    part('Upper')
    marker('Deck',(0,0,z))
    # This central stack sits below the revolving collar and inside the rising cap.
    disc('Stem',IRON,(0,0,z),[(-.099,.362),(.16,.362)],n=n)
    if l!=2:
        disc('Fixed stripe',GOLD,(0,0,z),[(.067,.372),(.094,.371)],n=n)
        disc('Rail',ALLOY,(0,0,z),[(.126,.374),(.16,.373)],n=n)


def moving(t,l,z,end):
    part('Band')
    n=[32,18,12][l]
    ring('Carousel',[GUN,ALLOY,GUN,DARK],(0,0,z),
         [(.397,-.055),(.573,-.055),(.573,.031),(.397,.031)],n)
    if l!=2:
        ring('Inner stripe',TEAM,(0,0,z),
             [(.41,.026),(.436,.026),(.436,.04),(.41,.04)],n)
    for i in range(3+t):
        local((0,0,z),i*360/(3+t),'Z')
        if l==2:
            label_top('Signal key',GOLD,0,-.494,.035,.192,.094)
            continue
        box('Key',DARK,0,-.494,.046,.231,.109,.054,.023,.009)
        label_top('Sliding mark',GOLD,0,-.496,.076,.151,.056,.012)
        if not l:
            for s in SIGNS:
                dot('Stop',ALLOY,(s*.095,-.494,.076),.011,n=6)
            mark('Phase',WHITE,[(x,-.482+v,.036) for x,v in
                [(.139,-.024),(.206,.007),(.197,.042),(.132,.008)]],(0,0,1))
    part('Band')
    marker('Index',(0,-.499,z+.077))
    part('Cap')
    # The light band plugs into the neck. The low ceramic dome keeps the water station distinct
    # from the factory and the storage silos at the same scale.
    rise=end-z
    disc('Cup',[IRON,DARK,GUN,GREY],(0,0,z),[(.017,.325),(rise-.209,.34),(rise-.135,.349)],n=n)
    if l!=2:
        ring('Gasket',RUB,(0,0,end),[(.326,-.225),(.351,-.225),(.351,-.144),(.326,-.144)],n)
        if t>1:
            disc('Intermediate lip',ALLOY,(0,0,end),[(-.207,.374),(-.19,.375)],n=n)
        if t==3:
            disc('Lower lip',ALLOY,(0,0,end),[(-.268,.375),(-.251,.375)],n=n)
    disc('Porcelain dome',[GREY,WHITE,WHITE,WHITE,IRON,WHITE],(0,0,end),
         [(-.139,.37),(-.097,.374),(-.044,.341),(-.012,.272),(0,.211)],n=n)
    dot('Cap seal',GUN,(0,0,end+.003),.206,n=n)
    dot('Cap halo',TEAM,(0,0,end+.005),.165,n=n)
    dot('Mark bed',DARK,(0,0,end+.007),.139,n=n)
    if l==0:
        for j in range(8):
            a=pi*j/4
            dot('Lock',IRON,(.227*cos(a),.227*sin(a),end+.002),.014,n=6)
    marker('Badge',(0,0,end+.009))
    part('Beacon')
    dot('Lamp',ION,(0,0,end+.011),.105,n=12)
    dot('Pool',LED,(0,0,end+.014),.061,n=10)
    for j in range(t):
        y=end-.168-.061*j
        disc('Light strip',ION,(0,0,y),[(-.019,.355),(.019,.355)],n=n)
    marker('Glow',(0,0,end+.015))


def build(code,t,l):
    z=DECK[t-1]
    float_base(code,t,l)
    outer(t,l,z)
    moving(t,l,z,TOP[t-1])
