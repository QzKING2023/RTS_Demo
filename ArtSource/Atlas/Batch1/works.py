"""168 and 169. Amphibious service vehicles with offset and twin articulated manipulators."""
from motor import *

DRAFT=.364

def arms(code):
    return [('',.422)] if code==168 else [('L',-.661),('R',.661)]

def pivots(code):
    out=list(BASE)
    for suffix,x in arms(code):
        out.extend([('Lift'+suffix,'Hull',(x,.613,1.019)),
                    ('Reach'+suffix,'Lift'+suffix,(x,-.026,1.78)),
                    ('Grab'+suffix,'Reach'+suffix,(x,-1.122,1.391))])
        for name,s in [('Left',-1),('Right',1)]:
            out.append((name+suffix,'Grab'+suffix,(x+s*.132,-1.122,1.235)))
    return out

def pose(code):
    for suffix,x in arms(code):
        for key,angle in [('Lift',8),('Reach',-33),('Grab',25)]:
            rig.mounts[0,key+suffix].rotation_euler.x=radians(angle)
        for key,s in [('Left',-1),('Right',1)]:
            rig.mounts[0,key+suffix].rotation_euler.y=radians(-s*23)

def build(code,l):
    twin=code==169
    trackbed(code,1.227 if twin else 1.18,.976 if twin else .959,.362,7 if twin else 6)
    marker('Waterline',(0,0,DRAFT))
    pontoons(code,l,twin)
    pilot(l,twin)
    if not twin:gantry(l)
    for suffix,x in arms(code): arm(l,suffix,x)

def gantry(l):
    # T2 carries a cable reel and a pair of inboard levelling shoes.
    # The yellow stirrups are readable from above, even beside 106.
    for s in SIGNS:
        x=s*.693
        side('Toe spar',IRON,x,.247,[(-1.411,.272),(-1.058,.327),(-1.064,.538),(-1.304,.436)])
        side('Levelling shoe',DARK,x,.538,[(-1.475,.203),(-1.243,.203),
            (-1.239,.465),(-1.326,.529),(-1.475,.463)],.013,True)
        box('Stirrup',GOLD,x,-1.362,.492,.423,.197,.097,.036,.008)
        if l==2:continue
        cover('Sole',IRON,x,-1.364,.221,.567,.252,.085,.021,.006)
        face('Stirrup tab',GOLD,x,-1.479,.388,.273,.082,.012)
        box('Step',GUN,x,-1.361,.54,.248,.108,.037,.019,.004)
        if not l:
            for q in SIGNS:
                dot('Bolt',ALLOY,(x+q*.213,-1.478,.361),.039,'Y',8)
                dot('Hex',GUN,(x+q*.213,-1.481,.361),.019,'Y',6)
                dot('Tie down',DARK,(x+q*.169,-1.362,.543),.019,n=6)
            for j in range(4):
                box('Pad',RUB,x+(j-1.5)*.12,-1.484,.239,.042,.039,.122,.006,.004)
    center=(-.841,.445,1.092)
    box('Cable bay',DARK,-.841,.426,.886,.431,.924,.283,.061,.01,True)
    if l==2:
        box('Cable reel',GOLD,-.841,.445,1.147,.389,.515,.411)
        box('Rack',GREY,-.842,-.086,.908,.357,.242,.273)
        return
    disc('Reel',GUN,center,[(-.158,.249),(.158,.249)],'X',14)
    for i in SIGNS:
        disc('Flange',[IRON,GOLD,GOLD,IRON],center,
             [(i*.134,.274),(i*.171,.274),(i*.185,.243)],'X',14)
        disc('Hub',ALLOY,center,[(i*.177,.151),(i*.212,.132)],'X',12)
        dot('Clutch',GOLD,(-.841+i*.215,.445,1.092),.081,'X',8,i)
    box('Rack',GREY,-.842,-.083,.904,.373,.245,.286,.043,.009)
    cover('Rack face',GUN,-.844,-.204,.932,.339,.049,.164,.034,.006)
    face('Rack ID',TEAM,-.842,-.232,.929,.229,.058,.007)
    if l:return
    for j in range(5):
        a=-.125+j*.061
        disc('Cable',DARK,center,[(a-.031,.243),(a-.021,.259),(a+.019,.259),(a+.03,.243)],'X',14)
    for j in range(8):
        ang=j*pi/4
        dot('Clutch pin',IRON,(-1.029,.445+.203*sin(ang),1.092+.203*cos(ang)),.029,'X',6,-1)
    for i in SIGNS:
        box('Guard',GOLD,-.842+i*.129,-.086,1.058,.046,.191,.039,.012,.004)
    label_side('Warning',GOLD,-1.06,.16,.866,.29,.041)
    label_top('Latch',IRON,-.843,-.082,1.05,.148,.088,.014)

def pontoons(code,l,twin):
    w=.545 if twin else .455
    mid=.793 if twin else .771
    b=1.246 if twin else 1.192
    front=-b-.094
    if l==2:
        side('Tug bow',GREY,0,1.161,[(front,.38),(-.18,.38),(-.18,.696),(front+.31,.696),(front,.517)])
        face('Tow bar',GOLD,0,front-.003,.454,.89,.081)
        for s in SIGNS:
            side('Float tank',WHITE,s*mid,w,[(-b,.42),(b,.42),(b,.726),(b-.14,.777),
                    (-b+.26,.777),(-b,.60)])
            wrap(s*mid,-.508,.777,w,.34,.274)
        return
    plate('Bilge',IRON,0,[(.276,.976,front+.123,b-.088,.083),
          (.453,1.23,front,b-.09,.105),(.634,1.229,front+.204,b-.156,.076)],.011,True)
    cover('Fender',GUN,0,front+.031,.431,1.099,.159,.214,.03,.008)
    face('Reflector strip',GOLD,0,front-.052,.432,.866,.106)
    for k in range(6):
        mark('Hazard',GUN,[(.14*(k-2.5)+u,front-.055,.432+v)
             for u,v in [(-.066,-.054),(.005,-.054),(.067,.054),(-.004,.054)]],(0,-1,0))
    plate('Scow',GREY,0,[(.515,1.188,front-.016,-.042,.11),
          (.681,1.123,front+.267,-.099,.088)],.011,True)
    badge(0 if twin else -.241,front-.016,.515,front+.267,.681,.408)
    for s in SIGNS:
        x=s*mid
        edge=x+s*w/2
        box('Mooring',ALLOY,s*.468,front-.052,.428,.078,.06,.144,.009,.005)
        cover('Sponson',GUN,x,.002,.433,w+.019,2*b-.06,.151,.045,.009,True)
        side('Forward float',WHITE,x,w,[(-b,.463),(-.144,.463),(-.144,.777),(-b+.225,.777),(-b,.589)],.012,True)
        side('Rear float',WHITE,x,w,[(.271,.463),(b,.463),(b,.629),(b-.153,.777),(.271,.777)],.012,True)
        cover('Access port',DARK,x,.062,.577,w+.025,.388,.303,.042,.009,True)
        wrap(x,-.545,.777,w,.368,.291)
        label_side('Safety line',TEAM,edge+s*.015,.061,.501,.294,.036)
        lamp(x,-b,.555,w*.56)
        cover('Bollard',IRON,x,b-.015,.566,w*.726,.141,.124,.024,.007)
        face('Rear marker',TAIL,x,b+.058,.569,w*.52,.049,.009,False)
        grille(x,b-.292,.777,w*.71,.209,3)
        if l:continue
        bolts(x,-.551,.777,w-.123,.535,.014)
        stencil(code,edge+s*.016,.059,.616,.113)
        label_side('Patch',GUN,edge+s*.002,.649,.621,.447,.154,.017)
        warning(edge+s*.005,.649,.62,4,.063)
        for k in range(3):
            label_top('Steps',GUN,x,-b+.296+k*.053,.781,w*.494,.027)
            label_side('Seam',IRON,edge+s*.003,.978+k*.044,.611,.023,.128)
        for j in SIGNS:
            box('Clamp',ALLOY,edge-s*.065,.058+j*.117,.728,.107,.052,.054,.011,.004)
            label_side('Hinge',GREY,edge+s*.003,-.897+j*.049,.561,.041,.103)
            dot('Guide',GUN,(edge+s*.006,-.897+j*.049,.571),.014,'X',6,s)
        box('Grip',IRON,edge-s*.024,.057,.761,.048,.285,.053,.009,.004)
        label_side('Beacon',TAIL,edge+s*.005,-1.063,.566,.078,.031)
        box('Trim',ALLOY,s*.419,b-.038,.608,.104,.064,.092,.012,.006)

def pilot(l,twin):
    x=0 if twin else -.301
    w=.692 if twin else .833
    h=1.484 if twin else 1.361
    f=-.958
    if l==2:
        box('Pilot',WHITE,x,-.329,.821,w,1.17,.462)
        side('Glass',GUN,x,w,[(f,.984),(.152,.984),(.152,h-.093),(f+.205,h-.093)])
        box('Roof',WHITE,x,-.326,h-.047,w,.956,.094)
        box('Signal',TAIL,x-.184,.026,h+.069,.132,.138,.167)
        if twin:box('Signal',TAIL,x+.184,.026,h+.069,.132,.138,.167)
        box('Service pack',DARK,x,.623,.827,w,.846,.473)
        label_top('Locker lid',GREY,x,.616,1.067,w*.827,.606)
        for d in SIGNS:
            label_top('Locker slot',GUN,x,.616+d*.122,1.071,w*.681,.104)
        label_top('Roof band',TEAM,x,-.451,h+.002,w*.852,.197)
        return
    # Sloped two-pane screen. Two outer plates run up to the cab roof.
    plate('Pilot',GREY,x,[(.614,w-.061,f+.031,.197,.093),
          (.864,w,f-.049,.224,.084),(.986,w-.035,f,.203,.082)],.012,True)
    plate('Cab trim',GUN,x,[(.937,w-.009,f-.036,.205,.083),
          (1.005,w+.016,f,.219,.094)],.009,True)
    plate('Panoramic glass',RUB,x,[(.997,w+.008,f,.216,.071),
          (h-.087,w+.008,f+.201,.216,.071)],.009,True)
    plate('Brow',WHITE,x,[(h-.119,w+.044,f+.097,.264,.114),
          (h-.04,w+.035,f+.12,.25,.074),(h,w-.014,f+.213,.195,.057)],.009,True)
    label_top('Cab stripe',TEAM,x,-.454,h+.003,w-.096,.16)
    label_top('Cab key',DARK,x,-.595,h+.003,w-.096,.049)
    label_top('Cab stripe',TEAM,x,-.595,h+.005,w-.121,.033)
    for s in SIGNS:
        for shade,thick,u,v in [(DARK,.004,.074,.874),(ION,.008,.468,.634)]:
            mark('Windshield',shade,[(x+s*a,f+.201*t-thick,.997+(h-1.084)*t)
                 for a,t in [(.019,u),(w/2-.097,u),(w/2-.097,v),(.019,v)]],(0,-1,1))
        box('Roof lamp',GUN,x+s*w*.278,f+.104,h-.078,.136,.148,.081,.021,.004)
        face('Work light',LED,x+s*w*.278,f+.028,h-.077,.101,.042,.006)
        if l:continue
        label_side('Side pane',DARK,x+s*(w/2+.007),-.267,(h+.88)*.5,.712,h-1.16,.038)
        label_side('Pane light',TEAM,x+s*(w/2+.01),-.267,(h+.88)*.5+.032,.534,.034)
        box('Headlight',DARK,x+s*w*.299,f-.044,.863,.126,.076,.098,.016,.004)
        face('Bezel',LED,x+s*w*.299,f-.084,.865,.084,.042,.005)
        box('Grab rail',GREY,x+s*(w/2-.048),-.071,h+.012,.029,.354,.049,.009,.004)
    # Amber service beacon appears once on T2 and as a pair on T3.
    for s in (SIGNS if twin else (-1,)):
        p=(x+s*(w/2-.153),-.014,h)
        disc('Beacon base',GUN,p,[(-.008,.094),(.057,.091)],n=10)
        disc('Beacon',TAIL,p,[(.054,.08),(.168,.068)],n=10)
        disc('Lid',ALLOY,p,[(.164,.071),(.185,.057)],n=10)
    cover('Power pack',DARK,x,.636,.843,w-.008,.873,.533,.076,.013,True)
    box('Gasket',GUN,x,.631,1.113,w,.872,.093,.071,.008)
    box('Access hatch',WHITE,x,.638,1.163,w-.012,.876,.098,.071,.009)
    grille(x,.673,1.212,w*.669,.527,6)
    face('Tool locker',IRON,x,1.075,.903,w-.147,.304,.038,False)
    face('Locker ID',TEAM,x,1.078,.973,.341,.057,0,False)
    if l:return
    for j in range(4):
        face('Flute',IRON,x+(j-1.5)*.068,f-.053,.865,.034,.085)
    if twin:
        box('Cab hatch',GREY,x,-.201,h+.023,.272,.163,.056,.032,.006)
    else:
        disc('Cab hatch',[GUN,GREY,IRON,GREY],(x+.088,-.051,h),
             [(-.004,.17),(.034,.165),(.054,.142)],n=12)
        box('Latch',DARK,x+.088,-.085,h+.067,.151,.039,.036,.009,.003)
    for s in SIGNS:
        box('Tie',GOLD,x+s*w*.319,1.057,1.131,.066,.087,.143,.016,.005)
        dot('Lock',ALLOY,(x+s*w*.263,1.079,.848),.031,'Y',6,-1)
    bolts(x,-.56,h,w-.089,.307,.013)
    if not twin:
        box('Tool tray',GUN,.322,-.348,.695,.393,1.042,.091,.049,.008)
        for j in range(6):
            box('Tread',GREY,.325,-.746+j*.15,.745,.353,.058,.037,.012,.004)
        for s in SIGNS:
            box('Tool',ALLOY,.324+.133*s,-.341,.78,.038,.589,.048,.009,.004)
        box('Tool latch',GOLD,.324,-.398,.809,.34,.087,.032,.012,.004)

def pin(p,r,w,l):
    x,y,z=p
    if l==2:
        box('Pin block',IRON,x,y,z,w,.219,.211)
        return
    n=10 if l else 14
    disc('Bearing',IRON,p,[(-w/2,r),(w/2,r)],'X',n)
    for s in SIGNS:
        if l:
            dot('Key',GOLD,(x+s*(w/2+.004),y,z),.676*r,'X',8,s)
            continue
        disc('Plate',[GUN,ALLOY,GREY,GUN],p,
            [(s*(w/2-.004),r*.921),(s*(w/2+.012),r*.851),(s*(w/2+.016),r*.751)],'X',n)
        disc('Key',GOLD,p,[(s*(w/2+.009),r*.612),(s*(w/2+.026),r*.536)],'X',8)
        dot('Slot',IRON,(x+s*(w/2+.028),y,z),.252*r,'X',6,s)
        for j in range(6):
            a=j*pi/3
            dot('Stud',SILVER,(x+s*(w/2+.018),y+r*.727*sin(a),z+r*.727*cos(a)),.056*r,'X',6,s)

def arm(l,suffix,x):
    part('Hull')
    if l==2:
        box('Foot',GUN,x,.618,.844,.514,.604,.317)
    else:
        cover('Foot',GUN,x,.618,.839,.514,.604,.287,.071,.013,True)
        box('Lock',GREY,x,.609,.975,.46,.369,.112,.042,.009)
    if not l:
        for j in range(3):
            face('Lock key',GOLD,x+(j-1)*.119,.923,.847,.061,.096,.009,False)
        cover('Drawer',DARK,x,.997,.853,.362,.142,.175,.029,.006)
        label_top('Seal',TEAM,x,.997,.945,.254,.051)
    part('Lift'+suffix)
    pin((x,.613,1.019),.188,.478,l)
    side('Boom root',GREY,x,.331,[(.405,.961),(.676,.906),(.792,1.083),(.607,1.371),
        (.062,1.886),(-.084,1.812),(-.097,1.674),(.382,1.102)],.018,True)
    if l!=2:
        for s in SIGNS:
            mark('Root inset',GUN,[(x+s*.169,y,z) for y,z in
                [(.411,1.151),(.586,1.268),(.199,1.705),(.103,1.608)]],(s,0,0))
            rod('Sleeve',GOLD,(x+s*.192,.57,1.147),(x+s*.192,.336,1.423),.044)
            rod('Rod',SILVER,(x+s*.192,.336,1.423),(x+s*.192,.093,1.712),.027)
            if not l:
                rod('Shroud',GUN,(x+s*.192,.366,1.388),(x+s*.192,.328,1.432),.05)
        if not l:
            rod('Feed',GUN,(x,.768,1.032),(x,.765,1.361),.056)
            rod('Feed',GUN,(x,.765,1.348),(x,.079,1.871),.054)
            rod('Cuff',GOLD,(x,.765,1.243),(x,.765,1.311),.062)

    part('Reach'+suffix)
    pin((x,-.026,1.78),.175,.453,l)
    side('Gooseneck',WHITE,x,.355,[(.049,1.653),(.024,1.913),(-.353,1.913),
         (-1.122,1.559),(-1.224,1.409),(-1.07,1.297),(-.382,1.581)],.016,True)
    if l==2:
        label_top('Stripe',TEAM,x,-.206,1.916,.304,.192)
        for paint,u,v in [(GUN,.095,.896),(GOLD,.16,.778),(GUN,.286,.383),(GUN,.491,.588)]:
            skew=.097 if u>.2 else 0
            e=.003 if u<.1 else .006 if paint==GOLD else .009
            mark('Safety panel',paint,[(x+a,-.353-.769*t-e,1.913-.354*t+e)
               for a,t in [(-.147,u),(.147,u+skew),(.147,v+skew),(-.147,v)]],(0,-1,1))
    else:
        for s in SIGNS:
            for shade,dy,quad in [(GUN,.181,[(-.289,1.631),(-.307,1.868),(-1.004,1.543),(-.986,1.381)]),
               (TEAM,.184,[(-.371,1.677),(-.375,1.781),(-.931,1.531),(-.925,1.456)])]:
                mark('Hoist stripe',shade,[(x+s*dy,y,z) for y,z in quad],(s,0,0))
        for paint,u,v in [(GUN,.119,.887),(GOLD,.178,.61),(GOLD,.678,.81)]:
            f=.003 if paint==GUN else .006
            mark('Caution',paint,[(x+a,-.353-.769*t-f,1.913-.354*t+f)
                 for a,t in [(-.149,u),(.149,u),(.149,v),(-.149,v)]],(0,-1,1))
        if not l:
            for j in range(4):
                u=.184+j*.096
                mark('Hazard',GUN,[(x+a,-.353-.769*t-.008,1.913-.354*t+.008)
                   for a,t in [(-.149,u),(.149,u+.092),(.149,u+.126),(-.149,u+.034)]],(0,-1,1))
            box('Link',GUN,x,-.234,1.924,.252,.153,.042,.027,.004)
            bolts(x,-.234,1.945,.181,.082,.014)
            rod('Sheath',GUN,(x,-.127,1.604),(x,-.961,1.242),.048)
            rod('Cuff',GOLD,(x,-.773,1.325),(x,-.832,1.298),.056)

    part('Grab'+suffix)
    pin((x,-1.122,1.391),.144,.397,l)
    cover('Coupler',DARK,x,-1.122,1.267,.501,.254,.197,.042,.008,True)
    face('Work light',LED,x,-1.252,1.275,.177,.053,.007)
    marker('Tool'+suffix,(x,-1.122,.91))
    if not l:
        for s in SIGNS:
            dot('Anchor',GREY,(x+s*.173,-1.254,1.246),.041,'Y',8)
            dot('Key',IRON,(x+s*.173,-1.257,1.246),.019,'Y',6)
    for key,s in [('Left',-1),('Right',1)]:
        part(key+suffix)
        cross('Jaw',GOLD,-1.122,.164,[(x+s*u,v) for u,v in [(.079,1.246),(.184,1.246),
            (.28,1.108),(.245,.954),(.095,.853),(.052,.893),(.147,1.044),(.154,1.115)]],.01,True)
        if l!=2:
            cross('Tip',GUN,-1.122,.179,[(x+s*u,v) for u,v in [(.12,1.013),(.256,.967),
                  (.095,.824),(.04,.879)]],.007)
            if not l:
                face('Key',IRON,x+.203*s,-1.208,1.096,.064,.088,.009)
                face('Tooth',ALLOY,x+.096*s,-1.215,.89,.049,.034,.004)
