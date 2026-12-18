"""102 Bastion and 125 Vanguard. Low body, armoured cheeks and a dark centre line."""
from motor import *

def pivots(code):
    defs=BASE+[('Crown','Hull',(0,.089,.779))]
    if code==102:
        return defs+[('Spine','Crown',(0,-.33,1.011))]
    return defs+[('West','Crown',(-.166,-.31,.988)),('East','Crown',(.166,-.31,.988))]

def pose(code):
    rig.mounts[0,'Crown'].rotation_euler.z=radians(49)
    rig.mounts[0,'Spine' if code==102 else 'East'].location.y+=.084

def line(key,x,y,z,length,l):
    part(key)
    local((x,y,z))
    tip=length
    marker('Pulse',(0,-tip-.004,0))
    if l==2:
        disc('Lance',[IRON,GREY,GUN,TEAM,IRON,GUN,RUB],(0,0,0),
              [(-.02,.137),(.33,.137),(.43,.084),(tip-.27,.058),(tip-.222,.082),(tip,.082)],'Y',6)
        return
    n=12 if not l else 8
    cover('Slide',GUN,0,-.118,0,.268,.32,.254,.065,.016,True)
    disc('Socket',[DARK,ALLOY,GUN,DARK,IRON,GUN],(0,0,0),[(.225,.14),(.344,.14),(.374,.115),
                      (.451,.11),(.472,.096)],'Y',n)
    disc('Long rail',[GREY,ALLOY,IRON,IRON,GUN],(0,0,0),
         [(.426,.091),(.594,.087),(.646,.068),(tip-.102,.054)],'Y',n)
    disc('Band',[GUN,TEAM,IRON,IRON,IRON],(0,0,0),
         [(tip-.341,.065),(tip-.312,.079),(tip-.268,.079),(tip-.211,.076)],'Y',n)
    loft('Chisel cap',[IRON,DARK,ALLOY,GUN,GUN,RUB],[[(a,-d,v) for a,v in octagon(w,h,c)]
        for d,w,h,c in [(tip-.246,.141,.138,.03),(tip-.204,.204,.193,.047),
                         (tip-.025,.204,.193,.047),(tip,.167,.155,.039),(tip+.001,.112,.104,.026)]])
    dot('Tip inset',RUB,(0,-tip-.002,0),.06,'Y',8)
    dot('Pilot light',ION,(0,-tip-.003,0),.039,'Y',8)
    dot('Centre',RUB,(0,-tip-.0035,0),.031,'Y',8)
    box('Bridge line',TEAM,0,-.197,.13,.072,.281,.021,.01,.004)
    if l:return
    for j in range(3):
        d=.473+j*.043
        disc('Seat line',GUN,(0,0,0),[(d,.093),(d+.017,.093)],'Y',10)
        for s in SIGNS:
            label_side('Relief',GUN,s*.104,-tip+.06+j*.049,0,.023,.071)
    for s in SIGNS:
        label_side('Lock',GOLD,s*.136,-.193,0,.056,.094)
    box('Crest',ALLOY,0,-.112,.147,.122,.071,.021,.008,.004)

def bastion(l):
    b=1.174
    trackbed(102,b,.943,.431,6)
    bow(b)
    shoulder(102,b,split=-.139,armored=True)
    plinth(.089,.467,.838,l)
    if l==2:
        plate('Mantle',DARK,0,[(.77,1.36,-.525,.756,.162),(1.039,1.264,-.426,.701,.145)])
        box('Spine',GREY,0,.127,1.113,.536,1.006,.199)
        for s in SIGNS:
            side('Mantle cheek',WHITE,s*.434,.382,[(-.531,.862),(.298,.862),(.298,1.206),(-.219,1.206),(-.531,1.016)])
            wrap(s*.434,.012,1.208,.382,.297,.312)
        label_top('Stripe',TEAM,0,.387,1.215,.541,.132)
    else:
        # A low, flared lower collar inside a split white shell.
        plate('Turntable',GUN,0,[(.779,1.037,-.351,.664,.179),(.88,1.469,-.473,.847,.183),
                  (.955,1.396,-.459,.826,.17)],.013,True)
        plate('Counterweight',DARK,0,[(.855,1.33,.087,.817,.133),
              (1.104,1.355,.133,.837,.113),(1.178,1.178,.225,.736,.097)],.015,True)
        cover('Tail rail',GREY,0,.807,1.056,.782,.132,.176,.046,.009)
        face('Wake',TEAM,0,.876,1.064,.616,.052,.009,False)
        plate('Bridge',GREY,0,[(.887,.628,-.405,.649,.077),(1.128,.571,-.41,.703,.066),
               (1.223,.527,-.236,.602,.054)],.017,True)
        cover('Black arch',IRON,0,-.393,1.007,.437,.304,.328,.082,.013,True)
        cover('Lead trim',ALLOY,0,-.396,1.143,.317,.236,.085,.027,.006)
        label_top('Bridge livery',TEAM,0,-.432,1.187,.106,.147,.02)
        box('Inset stripe',GUN,0,.36,1.229,.524,.207,.018,.021,.003)
        for a,w in [(.322,.087),(.408,.049)]:
            label_top('Roof stripe',TEAM,0,a,1.24,.505,w)
        hatch(-.065,.033,1.222,.178,l)
        if not l:
            box('Periscope',IRON,.174,-.073,1.264,.122,.297,.121,.031,.008)
            face('Optic',ION,.174,-.223,1.259,.078,.038,.009)
            label_top('Index',GOLD,.174,-.105,1.326,.084,.038)
            for j in range(3):
                label_top('Ports',GUN,.174,-.048+j*.038,1.326,.069,.018)
            box('Tail fin',IRON,0,.695,1.175,.375,.032,.037,.012)
            for j in range(5):
                face('Slot',GUN,(j-2)*.111,.841,.944,.057,.052,0,False)
            wand(-.378,.621,1.175,.26)
        for s in SIGNS:
            x=.454*s
            plate('Split cheek',WHITE,x,[(.871,.462,-.543,.341,.079),(.992,.462,-.575,.339,.073),
                 (1.222,.393,-.268,.332,.057,-s*.034)],.016,True)
            cover('Lamp plinth',GUN,x,-.541,.956,.269,.141,.113,.032,.01)
            face('Ice running lamp',LED,x,-.614,.962,.174,.037,.009)
            # Twin paint bands follow the facet from the top to the skirt.
            for offset,d,color in [(.02,.32,GUN),(-.047,.138,TEAM),(.107,.088,TEAM)]:
                gap=.004 if color==TEAM else .002
                path=[(.236,1.222+gap),(.616+gap,1.222+gap),(.685+gap,.992),(.685+gap,.889)]
                for (a,h),(c,k) in zip(path,path[1:]):
                    mark('Mantle flash',color,[(s*u,offset+j*d,v) for u,v,j in
                        [(a,h,-.5),(a,h,.5),(c,k,.5),(c,k,-.5)]],(s,0,1))
            plate('Flank guard',IRON,x,[(.887,.493,.28,.764,.058),(1.105,.493,.28,.768,.06),
                  (1.17,.346,.346,.701,.051,-s*.04)],.009,True)
            label_side('Rear line',TEAM,s*.703,.523,.969,.318,.024)
            if not l:
                box('Parts ID',GUN,s*.703,.515,1.031,.021,.346,.124,.009,.003)
                stencil(102,s*.715,.515,1.031,.094)
                label_side('Tag',GOLD,s*.717,.649,1.036,.025,.077)
                grille(x,.493,1.171,.224,.23,4)
                for j in range(3):
                    mark('Cheek slit',IRON,[(x+u-s*.034*t,-.577+.307*t,.995+.23*t)
                         for u,t in [(-.083,.28+j*.154),(.083,.28+j*.154),(.083,.352+j*.154),(-.083,.352+j*.154)]],(0,-1,1))
                for j in SIGNS:
                    dot('Skin pin',DARK,(s*.541,.024+j*.207,1.224),.018,n=6)
                box('Rear clasp',DARK,s*.483,.813,.998,.112,.122,.227,.023,.008)
                face('Rear tag',TAIL,s*.483,.876,1.041,.062,.067,.006,False)
                box('Breakwater',GREY,s*.643,.318,.959,.129,.065,.151,.012,.005)
        if not l:
            label_top('Inspection',GOLD,0,.532,1.225,.214,.038)
    line('Spine',0,-.33,1.011,1.736,l)

def vanguard(l):
    # Three distinct shoulder masses. The two short track boxes and the central cap
    # stay low. A dark notch divides the pair of forward lines even from above.
    b=1.086
    trackbed(125,b,.976,.484,6)
    bow(b)
    for s in SIGNS:
        x=s*.764
        if l==2:
            side('Ram',WHITE,x,.509,[(-b,.372),(-.14,.372),(-.14,.724),(-.897,.724),(-b,.52)])
            wrap(x,-.551,.724,.509,.378,.309)
            box('Blister',DARK,x,.443,.51,.53,1.15,.318)
            label_top('Tail',TEAM,x,.846,.674,.457,.154)
            continue
        plate('Icebreaker',SILVER,x,[(.324,.492,-1.056,-.135,.072),
             (.412,.548,-1.102,-.085,.072),(.521,.486,-1.074,-.073,.058)],.014,True)
        plate('Striped shell',WHITE,x,[(.401,.528,-1.068,-.116,.072),(.565,.528,-1.097,-.113,.057),
             (.721,.528,-.894,-.138,.066)],.014,True)
        wrap(x,-.544,.721,.528,.365,.274)
        cover('Brow light',GUN,x,-1.099,.518,.372,.093,.129,.031,.007)
        for d in SIGNS:face('Pair',LED,x+d*.079,-1.147,.52,.123,.045,.007)
        plate('Rear sponson',DARK,x,[(.35,.524,-.06,1.013,.052),(.541,.534,-.086,1.043,.054),
             (.683,.405,-.052,.974,.067)],.014,True)
        grille(x,.673,.682,.349,.407,6)
        box('Return stripe',TEAM,x,.929,.687,.35,.077,.021,.019,.004)
        cover('Bumper',IRON,x,.994,.428,.485,.163,.192,.059,.009)
        face('Rear lamp',TAIL,x,1.078,.453,.271,.044,.008,False)
        for i in range(3):
            y=.052+i*.284
            side('Overlapping scute',GREY if i==0 else IRON,s*.995,.116,
                 [(y-.061,.32),(y+.167,.32),(y+.091,.585),(y+.005,.635),(y-.125,.635)],.012,True)
            label_side('Inlay',TEAM,s*1.055,y,.458,.169,.042)
            if not l:
                for j in SIGNS:dot('Bolt',ALLOY,(s*1.056,y+j*.059,.531),.014,'X',6,s)
        if not l:
            bolts(x,-.537,.721,.361,.551)
            box('Rear bulkhead',IRON,x,.15,.675,.352,.476,.065,.048,.007)
            for j in range(4):label_top('Cleat',GREY,x,.023+j*.081,.709,.223,.038)
            for j in range(3):
                label_top('Slits',DARK,x,-.214-j*.042,.723,.202,.024)
            label_side('Arrow',TAIL,s*1.03,-.811,.508,.115,.038)
            box('Hinge',GUN,x,-.099,.508,.412,.154,.242,.019,.009)
            for k in SIGNS:box('Pivot',ALLOY,x+k*.116,-.091,.634,.06,.164,.041,.011,.006)
            cover('Flag',GOLD,s*1.024,-.096,.518,.028,.088,.14,.012,.003)
            warning(s*1.036,.872,.519,3,.049)
    plinth(.089,.494,.83,l)
    if l==2:
        plate('Diamond',DARK,0,[(.779,1.735,-.529,.759,.253),(1.054,1.664,-.419,.726,.207)])
        plate('Cap',WHITE,0,[(1.011,.909,-.358,.768,.087),(1.208,.747,-.137,.661,.103)])
        for s in SIGNS:
            side('Wing',WHITE,s*.628,.434,[(-.622,.836),(.269,.836),(.269,1.135),(-.305,1.135),(-.622,.951)])
            wrap(s*.628,.025,1.135,.434,.268,.273)
        label_top('Cap stripe',TEAM,0,.232,1.212,.29,.731)
    else:
        plate('Octagonal raft',GUN,0,[(.777,1.201,-.421,.719,.182),
             (.864,1.676,-.593,.841,.278),(1.001,1.742,-.527,.806,.235)],.013,True)
        plate('Crown',GREY,0,[(.908,1.463,-.408,.827,.184),
              (1.113,1.476,-.333,.823,.127),(1.164,1.302,-.182,.763,.106)],.013,True)
        cover('Mantle',IRON,0,-.361,.986,.765,.302,.314,.079,.009,True)
        plate('Cap',WHITE,0,[(1.086,.921,-.459,.774,.119), (1.207,.743,-.203,.713,.079)],.016,True)
        box('Stripe border',GUN,0,.249,1.211,.308,.873,.018,.032,.003)
        label_top('Spine A',TEAM,-.053,.249,1.223,.153,.838,.013)
        label_top('Spine B',TEAM,.084,.249,1.223,.079,.838,.012)
        cover('Slit lamp',GUN,0,-.29,1.169,.251,.153,.1,.026,.006)
        face('Emitter',ION,0,-.369,1.166,.167,.039,.009)
        hatch(-.249,.366,1.213,.133,l)
        cover('Tail',IRON,0,.812,1.028,1.098,.121,.196,.061,.007)
        face('Tail sash',TEAM,0,.876,1.045,.776,.052,.007,False)
        for s in SIGNS:
            x=s*.62
            plate('Wing guard',SILVER,x,[(.829,.442,-.556,.707,.131),
                  (.89,.46,-.647,.737,.089),(1.026,.408,-.488,.687,.09)],.012,True)
            plate('Sweep',WHITE,x,[(.899,.464,-.651,.316,.069),(.972,.464,-.642,.316,.069),
                  (1.157,.464,-.343,.29,.056)],.016,True)
            wrap(x,.019,1.157,.464,.278,.144)
            cover('Glint',GUN,x,-.624,.953,.284,.115,.12,.027,.01)
            face('Glint inset',ION,x,-.684,.954,.194,.036,.009)
            plate('Cooler',DARK,x,[(.892,.483,.291,.767,.074),(1.077,.483,.281,.777,.078),
                  (1.165,.367,.347,.702,.049,-s*.051)],.012,True)
            grille(s*.571,.522,1.166,.295,.295,5)
            label_side('Sash',TEAM,s*.864,.542,.932,.301,.049)
            if not l:
                box('Plate',GUN,s*.864,.521,1.016,.021,.349,.115,.009,.003)
                stencil(125,s*.876,.508,1.012,.084)
                label_side('Key',GOLD,s*.878,.655,1.017,.026,.066)
                for j in range(3):
                    mark('Gills',DARK,[(x+u,-.645+.299*t,.974+.185*t)
                         for u,t in [(-.1,.28+j*.169),(.1,.28+j*.169),(.1,.369+j*.169),(-.1,.369+j*.169)]],(0,-1,1))
                bolts(x,.007,1.157,.276,.396)
                box('Tail lock',IRON,s*.474,.846,1.066,.082,.132,.177,.028,.005)
                face('Tag',TAIL,s*.474,.915,1.101,.047,.058,.006,False)
                for j in range(3):label_top('Index',DARK,s*.256,-.092+j*.061,1.21,.121,.031)
                dot('Latch',GOLD,(s*.261,.581,1.212),.032,n=6)
                for j in range(4):
                    face('Armour return',GREY,s*(.094+j*.09),.854,.934,.049,.053,0,False)
        if not l:
            cover('Sight',GUN,.245,.233,1.264,.178,.303,.139,.048,.009)
            face('Lens',LED,.245,.079,1.261,.106,.051,.012)
            box('Sight top',GREY,.245,.237,1.339,.16,.262,.032,.029,.006)
            label_top('Index',GOLD,.245,.202,1.357,.078,.039)
            for j in range(2):
                wand((j*2-1)*.593,.689,1.151,.173+j*.069)
    for s,key in zip(SIGNS,('West','East')):
        line(key,.166*s,-.31,.988,1.814,l)

def build(code,l):
    if code==102:bastion(l)
    else:vanguard(l)
