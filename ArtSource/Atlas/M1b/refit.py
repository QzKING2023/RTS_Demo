"""Retrofits that sit on the existing 107 and 108 and a common floating foundation."""
from industrial import *


def pontoon(l):
    # Position the deck just above water. Rubber fenders turn into an almost continuous
    # dark waterline at tactical distance. Four corners keep the support inside one site.
    plate('Caisson',IRON,0,[(0,1.687,-.843,.843,.23),(.082,1.924,-.96,.96,.207),
                             (.24,1.882,-.938,.938,.17)],.018,True)
    box('Waterline',GREY,0,0,.161,1.965,1.965,.103,.218,.014)
    box('Deck',GUN,0,0,.255,1.951,1.951,.083,.186,.014,True)
    marker('Waterline',(0,0,.087))
    for i in range(4):
        local((0,0,0),90*i,'Z')
        box('Fender',DARK,.918,0,.171,.156,1.176,.217,.049,.012)
        label_side('Reflective rail',WHITE,.998,0,.192,.931,.095)
        label_side('Dock band',TEAM,.999,0,.189,.736,.052)
        if l!=2:
            for s in SIGNS:
                box('Buffer',RUB,.921,s*.687,.187,.141,.172,.211,.027,.011)
                label_side('Reflector',GOLD,.994,.687*s,.19,.1,.079,.018)
            if not l:
                for s in SIGNS:
                    for j in range(3):
                        label_side('Seam',GUN,.9995,s*(.454+.038*j),.158,.014,.126)
                    dot('Mooring',SILVER,(.891,s*.789,.298),.033,n=8)
        if not l:
            local((0,0,0),90*i+45,'Z')
            box('Corner post',DARK,1.196,0,.204,.113,.291,.203,.027,.009)
            label_side('Float light',LED,1.255,0,.22,.145,.041)
    part('Float')


def hoist(l):
    # The original radial jacks and well remain visible. Two piston towers mark T2.
    marker('RailStop',(.78,0,1.53))
    for s in SIGNS:
        x=.789*s
        plate('Ram guide',DARK,x,[(.318,.29,-.279,.279,.058),
             (1.214,.27,-.253,.253,.044),(1.484,.284,-.201,.201,.057,-s*.057)],.018,True)
        box('Head',WHITE,x-s*.049,0,1.422,.353,.538,.219,.074,.021,True)
        stripes(x-s*.049,0,1.532,.246,.368,True)
        if l==2:
            label_side('Amber',GOLD,.941*s,0,.889,.146,.663)
            continue
        box('Stem',IRON,x+s*.102,0,.91,.126,.366,.728,.032,.012)
        label_side('Rack',GUN,s*.957,0,.897,.265,.611,.039)
        label_side('Hydraulic',GOLD,s*.96,0,.897,.082,.527)
        for t in SIGNS:
            face('Lock',ALLOY,x-s*.049,t*.273,1.403,.147,.068,.022,t<0)
            if not l:
                disc('Lift shaft',SILVER,(s*.672,t*.206,0),[(.672,.038),(1.388,.038)],n=8)
                disc('Seal',IRON,(s*.672,t*.206,0),[(.831,.064),(1.027,.064)],n=8)
                pipe([(s*.817,t*.144,.403),(s*.936,t*.207,.526),
                      (s*.936,t*.207,1.129),(s*.798,t*.162,1.361)],.031,ALLOY)


def crosshead(l):
    # A high bridge with a through-hole leaves the original reciprocating head clear.
    n=(20,12,8)[l]
    ring('Hoist ring',[GUN,IRON,ALLOY,DARK],(0,0,0),
         [(.473,1.308),(.628,1.308),(.655,1.491),(.474,1.491)],n)
    ring('Mineral return',[DARK,GOLD,ALLOY,GUN],(0,0,0),
         [(.479,1.484),(.629,1.484),(.64,1.595),(.489,1.595)],n)
    marker('BridgeTop',(0,-.563,1.601))
    for t in SIGNS:
        side('Crosshead',WHITE,0,.495,[(t*.743,.922),(t*.858,1.049),(t*.732,1.621),
              (t*.505,1.653),(t*.431,1.454),(t*.638,1.201)],.021,True)
        for u,w,paint,gap in [(0,.324,IRON,.004),(-.065,.151,TEAM,.007),(.088,.096,TEAM,.007)]:
            mark('Cage band',paint,[(u+k*w,t*(.858-.126*v+gap),1.049+.572*v+gap)
                 for k,v in [(-.5,0),(.5,0),(.5,1),(-.5,1)]],(0,t,.25))
        if not l:
            for s in SIGNS:
                rod('Lift shaft',SILVER,(s*.347,t*.517,.867),(s*.307,t*.436,1.378),.045)
                rod('Seal',IRON,(s*.345,t*.52,.932),(s*.323,t*.49,1.115),.067)
                for i in range(3):
                    dot('Rivet',IRON,(s*(.334+i*.072),t*(.427-.068*i),1.599),.021,n=6)


def air(l):
    # A swept flight deck sits to starboard. Its folding vanes flank one ducted lift fan.
    marker('Deck',(2.741,0,2.965))
    side('Air cradle',GUN,2.633,.544,[(-1.337,1.013),(-1.337,1.924),(-.972,2.444),
         (.874,2.389),(1.365,1.884),(1.365,1.037)],.041,True)
    side('Wing',WHITE,2.714,.498,[(-1.457,2.084),(-.606,2.473),(.904,2.479),
         (1.438,2.882),(1.44,2.119),(.917,1.461),(-.807,1.35)],.03,True)
    disc('Turbofan',[GUN,ALLOY,GUN,GUN],(2.777,0,1.69),
         [(-.115,.692),(.122,.714),(.191,.639)],'X',n=(20,12,8)[l])
    dot('Well',RUB,(2.974,0,1.69),.536,'X',n=(20,12,8)[l])
    for j in range(9 if not l else 5):
        a=j*2*pi/(9 if not l else 5)
        mark('Fan',ALLOY,[(2.979,r*cos(a+t),1.69+r*sin(a+t)) for r,t in
             [(.113,-.173),(.494,-.056),(.494,.293),(.217,.224)]],(1,0,0))
    dot('Hub',TEAM,(2.981,0,1.69),.191,'X',8)
    plate('Runway',DARK,2.668,[(2.256,.603,-1.376,1.38,.121),
          (2.502,.618,-1.351,1.408,.108)],.021,True)
    for s in SIGNS:
        label_top('Skylight',TEAM,2.664+s*.203,0,2.506,.079,2.377)
        if l!=2:
            for j in range(4):
                label_top('Guides',CHALK,2.655,-1.023+j*.531,2.509,.067,.287)
            face('Lamp',LED,2.668,-1.378,2.337,.306,.071)
            # Swept, upright tails stand clear of the travelling bridge.
            side('Stabilizer',WHITE,2.794,.237,
                [(s*.611,2.468),(s*1.169,2.478),(s*1.421,3.052),(s*1.177,3.052)],.014,True)
            mark('Wing tip',TEAM,[(2.918,s*u,v) for u,v in
                 [(.89,2.714),(1.224,2.714),(1.361,2.976),(1.171,2.976)]],(1,0,0))
            if not l:
                for j in range(3):
                    label_side('Flap',DARK,2.967,s*(.841+.112*j),1.972,.057,.207)
                beacon(2.78,s*1.278,3.043,.048,.123)


def naval(l):
    # A folded slipway and twin buoyancy chambers. The broad white water marks face out.
    marker('Slip',(2.704,-1.404,1.105))
    box('Shoe',IRON,2.591,0,1.389,.606,2.699,.914,.163,.032,True)
    for t in SIGNS:
        y=.953*t
        disc('Ballast tank',[GUN,DARK,TEAM,WHITE,ALLOY,IRON,GUN,GUN],(2.64,y,0),
            [(.856,.219),(1.012,.328),(1.711,.328),(1.891,.33),(2.329,.327),
             (2.471,.264),(2.506,.241)],n=(14,10,8)[l])
        dot('Lid',DARK,(2.64,y,2.514),.181,n=8)
        if not l:
            dot('Valve',GOLD,(2.64,y,2.518),.112,n=8)
            for i in range(3):label_side('Scale',SILVER,2.964,y,1.159+i*.151,.201,.052)
    side('Davit',WHITE,2.666,.49,[(-.666,1.17),(.666,1.17),(.627,2.525),
          (.439,2.842),(-.439,2.842),(-.627,2.525)],.028,True)
    label_side('Slip panel',GUN,2.921,0,1.944,1.176,1.333,.13)
    for j in range(3):
        for s in SIGNS:
            mark('Wave',TEAM if j==0 else ALLOY,
                 [(2.928,u*s,1.634+j*.307+v) for u,v in
                  [(0,.137),(.299,.017),(.484,.119),(.484,-.047),(.308,-.154),(0,-.015)]],(1,0,0))
    stripes(2.666,0,2.844,.34,.777,True)
    if not l:
        for s in SIGNS:
            pipe([(2.671,s*.973,1.813),(2.875,s*.741,2.063),
                  (2.875,s*.573,2.575),(2.736,s*.286,2.692)],.046,GOLD)


def dock_lift(l):
    # T2: a fixed service portal immediately behind the swept volume of the existing tram.
    for s in SIGNS:
        x=s*1.621
        box('Upright',DARK,x,2.126,3.154,.603,.742,1.718,.103,.032,True)
        box('Strut',WHITE,x,2.126,3.866,.817,.947,.991,.136,.033,True)
        stripes(x,2.126,4.362,.521,.774)
        face('Seat',TEAM,x,1.648,3.869,.451,.46,.038)
        if l!=2:
            face('Lift socket',IRON,x,2.604,3.844,.604,.743,.062,False)
            for j in range(2):
                face('Portal marker',TAIL,x,2.61,3.713+.248*j,.411,.084,front=False)
            if not l:
                label_side('Guard',IRON,x+s*.42,2.126,3.913,.617,.493,.049)
                for j in range(3):
                    label_side('Louvre',SILVER,x+s*.424,2.126,3.79+j*.134,.419,.069)
    box('Beam',GUN,0,2.131,3.897,3.222,.621,.531,.119,.029,True)
    box('Backing',ALLOY,0,2.131,4.181,2.487,.681,.131,.083,.022)
    label_top('Cover',IRON,0,2.131,4.251,2.165,.483,.071)
    hazard(0,1.816,3.892,2.161,.227,12)
    for j in (-1,1):label_top('T2',GOLD,j*.238,2.131,4.255,.331,.262)


def dock_spine(l):
    # T3 ties a second arch into the first with high side rails, leaving the lane visible.
    for s in SIGNS:
        x=s*1.984
        plate('Buttress',DARK,x,[(2.006,1.159,-2.407,-1.752,.167),
              (3.136,.835,-2.411,-1.698,.117),(4.411,.758,-2.089,-1.676,.086)],.031,True)
        plate('Portal',WHITE,x,[(2.19,.951,-2.488,-1.861,.108),
             (3.217,.872,-2.459,-1.787,.116),(4.378,.809,-2.239,-1.76,.081)],.042,True)
        rake(x,-2.459,3.217,-2.239,4.378,.593)
        if l!=2:
            lamps(x,-2.509,2.761,.71,.274)
            for j in range(3):face('Vent',IRON,x,-2.496,2.334+.099*j,.494,.048)
        box('Longeron',IRON,s*1.801,.054,4.436,.644,4.805,.362,.14,.029,True)
        box('Rolled cap',WHITE,s*1.801,.054,4.66,.603,4.706,.179,.103,.026)
        stripes(s*1.801,0,4.751,.411,3.509)
        if not l:
            for t in SIGNS:
                slits(s*1.801,2.011*t,4.753,.381,.321)
                beacon(s*1.981,t*2.133,4.745,.067,.191)
    box('Truss',GUN,0,-1.941,4.318,3.55,.538,.361,.083,.022)
    hazard(0,-2.215,4.341,2.867,.142,14)
    box('Carrier',GREY,0,-1.934,4.617,2.021,.762,.289,.233,.03,True)
    label_top('Cap',GUN,0,-1.934,4.769,1.765,.53,.088)
    for j in (-1,0,1):label_top('Tier',GOLD,j*.383,-1.934,4.772,.264,.303)


def nozzles(x,y,r,l):
    n=(16,10,8)[l]
    c=(x,y,0)
    disc('Lift pod',[IRON,GREY,DARK,GUN,GUN],c,[(.01*r,.744*r),(.177*r,.951*r),
         (.721*r,r),(1.195*r,.846*r)],n=n)
    dot('Nozzle',ION,(x,y,.007*r),.633*r,n=n,sign=-1)
    if not l:
        ring('Rim',[GUN,ALLOY,IRON,GUN],c,
             [(.547*r,0),(.801*r,0),(.861*r,.219*r),(.524*r,.217*r)],n)
        dot('Fan',GUN,(x,y,.005*r),.332*r,n=10,sign=-1)


def dock_hull(l):
    box('Folded keel',DARK,0,0,.476,4.979,4.664,.521,.566,.079,True)
    box('Interlock',IRON,0,0,.742,2.571,4.157,.382,.326,.03)
    # The bridge is latched against the rear bulkhead during transfer.
    box('Latched rail',GREY,0,.953,2.497,3.279,.882,.584,.134,.053,True)
    cover('Hoist casing',DARK,0,.814,2.139,1.169,1.218,1.453,.179,.049,True)
    label_top('Latch',TEAM,0,.814,2.869,.773,.914,.098)
    face('Retracted tool',GUN,0,.196,2.038,.94,.859,.092)
    if l!=2:
        hazard(0,.188,1.923,.804,.193,5)
        for s in SIGNS:
            label_top('Pin',GOLD,.231*s,.814,2.879,.085,.642)
    for s in SIGNS:
        for t in SIGNS:
            nozzles(2.042*s,t*1.913,.721,l)
            marker(('Front' if t<0 else 'Rear')+('L' if s<0 else 'R'),(s*2.042,t*1.913,.011))
        plate('Ramp',GREY,0,[(.33,2.431,s*1.74-.258,s*1.74+.258,.091),
              (1.048,2.3,s*2.136-.302,s*2.136+.302,.092)],.042,True)
        if l!=2:
            lamps(0,s*2.422,.967,1.487,.18,ION,s>0)
            for j in range(4):face('Latch',GOLD,(j-1.5)*.302,s*2.341,.743,.181,.051,front=s<0)
