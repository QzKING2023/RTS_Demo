"""Coarse silhouettes of the roof and side attachments. Same origin and sockets as LOD0."""
from industrial import *


def build(key,cells):
    # Sockets stay in the parent pivot's space, independent of a reduced outline.
    for child in rig.mounts[0,key].children:
        if 'socket' in child:
            marker(child['socket'],rig.origin(key)+child.location*cells)
    if key=='Float':
        box('Float',DARK,0,0,.14825,1.986,1.986,.2965,.19)
        for i in range(4):
            local((0,0,0),i*90,'Z')
            label_side('Edge',TEAM,.994,0,.188,1.15,.076)
    elif key=='MineLift':
        for s in SIGNS:
            box('Guide',DARK,s*.78,0,.842,.348,.513,1.032)
            box('Head',WHITE,s*.74,0,1.429,.353,.538,.216)
            stripes(s*.74,0,1.537,.246,.368,True)
            label_side('Stem',GOLD,s*.955,0,.858,.163,.718)
    elif key=='MineCrown':
        ring('Collar',[DARK,GREY,GOLD,GUN],(0,0,0),[(.487,1.31),(.645,1.31),
             (.645,1.594),(.487,1.594)],8)
        for s in SIGNS:
            side('Crosshead',WHITE,0,.495,[(s*.858,.96),(s*.731,1.643),
                 (s*.459,1.643),(s*.558,.96)])
            label_top('Band',TEAM,0,s*.591,1.647,.321,.261)
    elif key=='AirDeck':
        side('Wing',WHITE,2.68,.567,[(-1.4,.995),(-1.4,2.5),(1.366,2.5),(1.366,.995)])
        for s in SIGNS:
            side('Fin',TEAM,2.794,.262,[(s*.607,2.48),(s*1.42,3.077),(s*1.341,2.48)])
            label_top('Stripe',TEAM,2.665+s*.191,0,2.51,.154,2.128)
        dot('Fan',GUN,(2.971,0,1.699),.71,'X',n=10)
        dot('Hub',TEAM,(2.978,0,1.699),.259,'X',n=6)
    elif key=='Slipway':
        for s in SIGNS:
            disc('Ballast',[DARK,WHITE,GUN,IRON],(2.64,.945*s,0),
                 [(.857,.334),(1.931,.334),(2.51,.31)],n=6)
        box('Davit',WHITE,2.665,0,2,.493,1.251,1.685)
        label_side('Water',TEAM,2.919,0,1.944,1.173,1.339)
        stripes(2.666,0,2.845,.34,.777,True)
    elif key=='DockLift':
        for s in SIGNS:
            x=s*1.621
            plate('Post',[DARK,WHITE,DARK,WHITE],x,[(2.291,.613,1.75,2.49,0),(3.411,.833,1.65,2.6,0),(4.364,.833,1.65,2.6,0)])
            stripes(x,2.126,4.364,.542,.839)
        box('Beam',GUN,0,2.131,3.921,3.222,.621,.603)
        for s in SIGNS:label_top('T2',GOLD,s*.238,2.131,4.225,.331,.262)
    elif key=='DockSpine':
        for s in SIGNS:
            plate('Arch',WHITE,s*1.98,[(2.02,1.011,-2.448,-1.742,0),(4.421,.799,-2.239,-1.76,0)])
            rake(s*1.98,-2.448,2.02,-2.239,4.421,.488)
            box('Rail',WHITE,s*1.801,.054,4.501,.647,4.805,.501)
            stripes(s*1.801,0,4.754,.45,3.511)
        box('Truss',GUN,0,-1.941,4.454,3.55,.663,.621)
        for j in (-1,0,1):label_top('T3',GOLD,j*.383,-1.934,4.77,.264,.303)
    elif key=='BridgeWings':
        for s in SIGNS:
            plate('Gallery',[GREY,GUN,WHITE,DARK,WHITE],s*3.289,
                  [(2.773,1.822,-1.716,1.858,0),(4.317,1.394,-1.16,1.65,0),
                   (4.892,1.43,-1.16,1.65,0),(5.329,1.425,-1.047,1.613,0)])
            stripes(s*3.255,-.212,5.329,.874,1.483)
            face('Glass',ION,s*3.289,-1.165,4.613,.879,.277)
    elif key=='BridgeFins':
        for s in SIGNS:
            side('Fin',WHITE,s*3.462,1.163,[(.218,4.317),(.46,5.823),(1.987,6.949),
                 (2.537,6.949),(2.484,4.057)])
            rake(s*3.462,.46,5.823,1.987,6.949,.69)
            label_side('Mark',TEAM,s*4.053,1.416,4.918,1.622,.953)
            label_top('Tip',GOLD,s*3.462,2.237,6.957,.737,.329)
    elif key=='SealedBay':
        box('Closed',DARK,0,-4.306,1.113,2.401,1.158,2.131)
        for s in SIGNS:face('Block',TEAM,s*.813,-4.891,1.126,.447,1.722)
        for j in range(3):face('Bolt',GOLD,0,-4.894,.775+.36*j,.779,.181)
    elif key=='Bastion':
        for s in SIGNS:
            plate('Wall',WHITE,s*1.478,[(2.722,1.321,-3.771,-1.687,0),
                  (5.571,1.203,-2.861,-1.801,0)])
            rake(s*1.478,-3.771,2.722,-2.861,5.571,.812)
        disc('Drum',IRON,(0,-.03,0),[(4.858,2.209),(5.62,2.088)],n=10)
    elif key=='Keep':
        disc('Bearing',GUN,(0,-.03,0),[(5.588,1.724),(5.739,1.705)],n=8)
        box('Block',DARK,0,-.229,6.245,3.887,3.979,1.14,.504)
        for s in SIGNS:
            box('Crest',WHITE,s*1.119,0,6.876,1.331,2.738,.319)
            stripes(s*1.119,-.294,7.036,.772,1.712)
            face('Pulse',TAIL,s*.471,-2.23,6.118,.542,.255)
    elif key=='Aerial':
        disc('Pedestal',[DARK,TEAM,IRON,GUN],(0,0,0),
             [(4.921,1.868),(5.57,1.521),(6.109,1.316)],n=8)
        for s in SIGNS:
            box('Ear',WHITE,s*1.497,-2.444,4.088,.891,.778,1.41)
            face('Receiver',ION,s*1.497,-2.846,4.112,.731,1.025)
    elif key in ('Scanner','Parked'):
        up=key=='Scanner'
        z=8.011 if up else 7.112
        disc('Yoke',DARK,(0,0,0),[(6.077,1.331),(z-.471,1.019)],n=8)
        local((0,0,z),47 if up else 0,'X')
        ring('Dish',[GUN,DARK,TEAM,WHITE,GREY],(0,0,0),[(.21,-.713),(1.205,-.513),
             (2.123,.023),(2.123,.241),(.21,-.349)],10)
        disc('Eye',[GUN,IRON,ION],(0,0,0),[(-.573,.318),(1.223 if up else .19,.256)],n=6)
    elif key in ('CoreHull','DockHull'):
        core=key=='CoreHull'
        box('Keel',DARK,0,0,.693 if core else .563,cells*1.677,cells*1.598,.841 if core else .719,.681)
        if not core:box('Stowed',IRON,0,.953,2.416,3.279,.97,.913)
        x,y,r=(3.48,3.52,1.184) if core else (2.042,1.913,.721)
        for s in SIGNS:
            for t in SIGNS:
                disc('Pod',[DARK,ION,GUN],(s*x,t*y,0),[(0,r*.739),(r*1.166,r*.941)],n=6)
    else:raise ValueError(key)
