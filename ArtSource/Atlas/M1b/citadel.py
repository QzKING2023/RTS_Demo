"""175. Common tiers and mutually exclusive upper works. The four lift pods stay visible."""
from industrial import *
from refit import nozzles


def wings(l):
    # Twin command galleries, inset from the rotor wells. From above the white
    # shoulders widen at T2 while preserving the original central insignia.
    for s in SIGNS:
        x=3.389*s
        plate('Bracket',GUN,x,[(2.764,1.722,-1.76,1.866,.328),(3.219,1.76,-1.838,1.911,.385),
              (3.882,1.363,-1.231,1.629,.183,-s*.203)],.048,True)
        plate('Gallery',GREY,x,[(3.158,1.68,-1.769,1.817,.303),
              (3.837,1.529,-1.497,1.769,.229,-s*.061),
              (4.653,1.218,-.955,1.486,.194,-s*.112)],.065,True)
        box('Visor',GUN,x-.154*s,.248,4.628,1.369,2.663,.617,.283,.034)
        label_side('Glass',ION,s*3.924,.262,4.649,1.636,.228,.066)
        face('Light',ION,x-s*.154,-1.089,4.626,.714,.196,.04)
        plate('Upper shoulder',WHITE,x,[(4.867,1.649,-1.251,1.766,.298,-s*.119),
              (5.009,1.637,-1.251,1.766,.298,-s*.119),(5.328,1.33,-1.046,1.612,.259,-s*.134)],.055,True)
        stripes(x-.134*s,-.202,5.328,.872,1.409)
        if l==2:continue
        coolant(x-.134*s,1.007,5.323,.903,.709,.124,4)
        label_side('Vent',IRON,s*4.208,-.056,3.471,2.046,.527,.108)
        for a in SIGNS:
            box('Belt',DARK,x+s*.749,a*1.067,3.448,.252,.351,.87,.061,.028)
            label_side('Latch',ALLOY,s*4.269,a*1.067,3.441,.152,.384)
        if not l:
            for j in range(8):
                label_side('Grille',ALLOY,s*4.215,-.841+.21*j,3.461,.094,.298)
            for j in range(4):
                box('Mullion',IRON,s*3.923,-.312+j*.383,4.602,.094,.083,.52)
            pipe([(s*3.018,-1.538,3.453),(s*3.018,-1.816,3.467),
                  (s*3.635,-1.816,3.787),(s*3.651,-1.463,4.202),
                  (s*3.653,-1.068,4.235)],.081,ALLOY)
            rivets(x-.134*s,-.143,5.33,1.033,1.451,.042)
            beacon(x+s*.332,1.317,5.323,.071,.291)


def fins(l):
    # High, aft-raked dorsal fins distinguish T3 even when a specialization fills the roof.
    for s in SIGNS:
        x=s*3.469
        side('Fin foot',GUN,x,1.246,[(.228,4.319),(.643,5.611),(1.898,6.102),
             (2.648,5.961),(2.361,3.449),(1.291,2.713)],.067,True)
        side('Spine',WHITE,x,.966,[(.202,5.371),(.459,5.823),(1.987,6.949),
             (2.537,6.949),(2.484,5.041),(1.674,4.976)],.069,True)
        rake(x,.459,5.823,1.987,6.949,.607)
        label_top('Tip',GUN,x,2.238,6.951,.744,.332,.071)
        for j in (-1,0,1):
            label_top('Level',GOLD,x+.196*j,2.236,6.958,.133,.221)
        box('Outer guard',IRON,s*4.041,1.418,4.842,.448,1.953,1.61,.187,.046)
        label_side('Plate',DARK,s*4.27,1.398,4.919,1.689,1.091,.211)
        for j in (-1,0,1):
            mark('Chevron',TEAM,[(s*4.276,1.299+.439*j+u+.339*v,4.698+.697*v)
                 for u,v in [(-.119,-.21),(.119,-.21),(.119,.756),(-.119,.756)]],(s,0,0))
        if l!=2:
            box('Radiator',IRON,x,2.471,5.622,.939,.379,1.817,.093,.029)
            for j in range(5):
                face('Nickel rib',ALLOY,x,2.671,5.227+j*.218,.686,.111,.023,False)
            lamps(x,2.636,6.461,.734,.281,TAIL,True)
            if not l:
                pipe([(s*3.815,1.979,3.231),(s*4.247,1.932,3.636),
                      (s*4.319,1.932,4.146),(s*4.046,1.873,4.683)],.087,ALLOY)


def seal(l):
    # Both specializations permanently close the dispatch gate.
    box('Plug',GUN,0,-3.932,1.136,2.417,.763,1.949,.192,.034)
    plate('Apron',GREY,0,[(.043,2.614,-4.812,-3.81,.204),
          (.429,2.507,-4.693,-3.875,.179),(2.137,2.342,-4.356,-3.796,.106)],.055,True)
    for s in SIGNS:
        rake(s*.849,-4.693,.429,-4.356,2.137,.376)
    cover('Escutcheon',GUN,0,-4.685,1.166,1.075,.408,1.513,.163,.037,True)
    face('Seal',DARK,0,-4.897,1.173,.856,1.294,.064)
    for j in range(3):
        for s in SIGNS:
            mark('Bolt',GOLD,[(s*u,-4.907,.761+j*.363+z) for u,z in
                 [(0,.201),(.373,.043),(.373,-.123),(0,.029)]],(0,-1,0))
    if not l:
        hazard(0,-4.903,.499,.717,.132,5)


def bastion(l):
    # Buff-armoured walls turn the original bridge into a sunken keep.
    for s in SIGNS:
        x=1.479*s
        plate('Bulwark',IRON,x,[(2.655,1.344,-3.771,-1.733,.213),
              (3.221,1.249,-3.661,-1.794,.189),(4.927,1.128,-2.754,-1.68,.199)],.062,True)
        plate('Rampart',WHITE,x,[(3.172,1.361,-3.787,-2.467,.116),
              (3.647,1.364,-3.714,-2.418,.117),(5.452,1.209,-2.862,-1.803,.188)],.076,True)
        rake(x,-3.714,3.647,-2.862,5.452,.816)
        box('Rampart cap',DARK,x,-2.318,5.497,1.082,.861,.249,.113,.023)
        if l!=2:
            coolant(x,-2.318,5.611,.86,.631,.129,4)
            lamps(x,-3.711,3.431,1.166,.307,TAIL)
            if not l:
                for t in SIGNS:
                    rod('Lock',IRON,(x+t*.548,-3.589,3.657),(x+t*.489,-2.853,5.203),.061)
                pipe([(s*.534,-2.403,3.413),(s*.704,-2.739,3.832),
                      (s*.778,-2.674,4.765),(s*1.126,-2.216,5.188)],.066,ALLOY)
    n=(24,16,8)[l]
    c=(0,-.03,0)
    disc('Keep foundation',[IRON,GUN,ALLOY,GUN,DARK],c,
         [(4.861,2.21),(5.071,2.136),(5.439,2.013),(5.623,1.822)],n=n)
    if l==2:return
    for j in range(8):
        local(c,45*j,'Z')
        box('Crenel',GREY,1.987,0,5.339,.534,.989,.53,.093,.037)
        label_side('Charge port',GUN,2.259,0,5.36,.696,.251,.052)
        for t in SIGNS:label_side('Diode',TAIL,2.266,.161*t,5.36,.228,.098)


def keep(l):
    # Fictional split energy crest. This rotating block reads separately from the two fixed walls.
    c=(0,-.03,0)
    marker('Crest',(0,-2.237,6.162))
    disc('Drum',[DARK,TEAM,DARK,GUN,GUN],c,[(5.514,1.688),(5.645,1.844),
         (5.793,1.844),(5.982,1.543)],n=(20,12,8)[l])
    box('Keephouse',GUN,0,-.039,6.187,3.004,3.121,.777,.629,.083,True)
    for s in SIGNS:
        x=s*1.097
        plate('Split crest',WHITE,x,[(5.917,1.369,-1.662,1.491,.331),
            (6.618,1.497,-1.549,1.443,.371),(6.994,1.184,-1.261,1.253,.251)],.069,True)
        stripes(x,-.393,6.994,.724,1.392)
        plate('Baffle',DARK,.471*s,[(5.824,.762,-2.217,.824,.162),
              (6.313,.769,-2.196,.797,.139),(6.58,.617,-2.103,.651,.139)],.038,True)
        face('Portal',GUN,s*.471,-2.222,6.133,.503,.387,.071)
        face('Pulse',TAIL,s*.471,-2.23,6.118,.361,.147,.036)
        label_top('Trim',ALLOY,s*.471,-1.324,6.586,.398,1.152,.061)
        if l!=2:
            coolant(x,.757,6.983,.749,.591,.121,4)
            box('Shield',IRON,1.821*s,.072,6.321,.443,1.947,.766,.166,.049)
            label_side('Port',GUN,s*2.049,.081,6.308,1.313,.493,.119)
            for j in range(4):label_side('Segment',GOLD,s*2.053,-.336+j*.282,6.315,.137,.34)
            if not l:
                for j in range(3):label_top('Score',IRON,s*.469,-1.665+j*.298,6.591,.271,.099)
                face('Rear',GUN,s*1.091,1.451,6.401,.796,.301,.064,False)
                face('Rear lamp',ION,s*1.091,1.457,6.398,.484,.097,.024,False)
                rivets(x,-.511,6.996,.932,1.011,.039)
    box('Emblem',GREY,0,.417,6.689,1.213,1.684,.531,.146,.046,True)
    label_top('Index',GUN,0,.417,6.96,1.031,1.394,.132)
    badge(.041,-.086,6.967,.961,6.967,.93)


def aerial(l):
    n=(24,12,8)[l]
    disc('Array pedestal',[IRON,DARK,WHITE,TEAM,GUN,GUN,IRON],(0,0,0),
         [(4.919,1.809),(5.219,1.884),(5.373,1.597),(5.722,1.473),
          (5.857,1.487),(6.114,1.312)],n=n)
    for s in SIGNS:
        x=1.498*s
        box('Receiver house',DARK,x,-2.211,3.689,.739,1.206,1.727,.144,.037)
        box('Ear',WHITE,x,-2.449,4.086,.892,.774,1.403,.115,.042,True)
        face('Receiver',GUN,x,-2.843,4.112,.716,.996,.103)
        for j in range(3):face('Band',ION,x,-2.85,3.854+j*.26,.472,.133)
        if l!=2:
            beacon(x,-2.445,4.786,.119,.329)
            for j in range(3):
                local((0,0,0),s*(j*47+53),'Z')
                box('Support',IRON,1.615,0,5.498,.624,.392,.779,.111,.04)
                label_side('Marker',TEAM,1.934,0,5.514,.233,.371)
        part('Aerial')


def scanner(l):
    n=(32,16,10)[l]
    disc('Bearing',[IRON,ALLOY,DARK,GUN,GUN],(0,0,0),
         [(6.079,1.317),(6.281,1.341),(6.449,1.136),(6.564,.956)],n=n)
    for s in SIGNS:
        side('Arm',DARK,s*.796,.484,[(-.556,6.419),(.73,6.364),(1.231,7.492),
             (.983,7.977),(.526,7.891),(.209,7.129)],.061,True)
        disc('Knuckle',[ALLOY,GUN,IRON,GUN],(s*.477,.521,7.518),
              [(s*.04,.527),(s*.611,.507),(s*.711,.373)],'X',n=12 if not l else 8)
        dot('Index',TEAM,(s*1.194,.521,7.518),.262,'X',8,s)
    reflector(l,False)


def parked(l):
    disc('Lock ring',[IRON,DARK,ALLOY,GUN],(0,0,0),
         [(6.071,1.337),(6.303,1.349),(6.576,1.204)],n=(24,12,8)[l])
    for i in range(4):
        local((0,0,0),90*i,'Z')
        side('Stow cradle',GREY,0,.583,[(.823,6.282),(1.412,6.19),
             (1.886,6.872),(1.915,7.134),(1.675,7.113)],.041,True)
        face('Lock',TEAM,0,1.917,6.997,.453,.172,.02,False)
    reflector(l,True)


def reflector(l,folded):
    n=(32,16,10)[l]
    local((0,0,7.112 if folded else 8.011),0 if folded else 47,'X')
    # A true concave reflector, backed with a shallow rib cage.
    radius=2.069
    disc('Backing',[DARK,IRON,ALLOY,WHITE,WHITE],(0,0,0),
         [(-.991,.579),(-.682,1.074),(-.521,1.264),(-.403,1.393)],n=n)
    ring('Dish',[GREY,DARK,ALLOY,WHITE,WHITE,WHITE,IRON],(0,0,0),
         [(.171,-.62),(1.257,-.519),(radius,.052),(radius,.217),
          (1.799,.093),(1.044,-.216),(.171,-.312)],n)
    ring('Rim',[GUN,TEAM,GUN,IRON],(0,0,0),[(1.966,.019),(2.111,.077),
          (2.126,.243),(1.971,.243)],n)
    for j in range(8):
        a=j*pi/4
        def segment(r,z,w,t):return (cos(a)*r+sin(a)*w*t,sin(a)*r-cos(a)*w*t,z)
        if not l:
            mark('Seam',ALLOY,[segment(r,z,.016,t) for r,z,t in
                [(.319,-.286,-1),(.319,-.286,1),(1.044,-.205,1),(1.044,-.205,-1)]],(0,0,1))
            mark('Rib',ALLOY,[segment(r,z,.027,t) for r,z,t in
                [(1.044,-.203,-1),(1.044,-.203,1),(1.961,.176,1),(1.961,.176,-1)]],(0,0,1))
            rod('Brace',GREY,segment(.913,-.711,0,0),segment(1.994,.017,0,0),.055)
        if j%2==0:
            mark('Rim mark',TEAM,[segment(r,z,.129,t) for r,z,t in
                 [(1.523,-.002,-1),(1.523,-.002,1),(1.917,.176,1),(1.917,.176,-1)]],(0,0,1))
            if not folded and l!=2:
                rod('Feed stay',IRON,segment(1.714,.027,0,0),segment(.128,.879,0,0),.027,6)
    if folded:
        disc('Recessed eye',[GUN,ALLOY,GUN,ION],(0,0,0),
             [(-.461,.413),(.138,.326),(.193,.263)],n=12)
        marker('FoldedFocus',(0,0,.193))
        return
    disc('Focal mast',[GUN,ALLOY,DARK,IRON,GUN],(0,0,0),
         [(-.543,.316),(-.046,.343),(.259,.149),(.981,.121)],n=10)
    disc('Eye',[GUN,ION,IRON,GUN,ION],(0,0,0),[(.794,.266),(.947,.332),
         (1.133,.31),(1.227,.183)],n=12)
    marker('Focus',(0,0,1.246))


def hull(l):
    plate('Airframe',DARK,0,[(.402,6.48,-3.12,3.373,1.061),
         (.684,8.072,-3.743,4.096,.861),(1.169,8.181,-3.962,4.123,.731)],.071,True)
    for s in SIGNS:
        for t in SIGNS:
            nozzles(s*3.48,t*3.52,1.184,l)
            marker(('Fore' if t<0 else 'Aft')+('L' if s<0 else 'R'),(s*3.48,t*3.52,.012))
        box('Tow rail',IRON,s*1.638,-.051,.496,.861,7.318,.428,.207,.037)
        if l!=2:
            for t in SIGNS:
                cover('Flap',GREY,s*1.519,3.641*t,.779,.721,.319,.551,.085,.022)
                face('Thruster',ION,s*1.519,3.812*t,.792,.458,.14,.037,t<0)
    box('Closed flight bay',IRON,0,-3.337,.578,2.443,1.324,.529,.181,.034)
    lamps(0,-4.021,.629,1.932,.351)
