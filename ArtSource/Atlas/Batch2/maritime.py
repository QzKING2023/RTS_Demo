"""Low-altitude maritime strike aircraft, each carries one retractable centreline store."""
from systems import *

def pivots(code):
    h=code==141
    spec=[('Hull',None,(0,0,.411 if h else .357)),('Torpedo','Hull',(0,-.073,.203 if h else .107))]
    for k,s in SIDES:
        spec.extend([('Latch'+k,'Hull',(s*(.251 if h else .151),-.065,.037 if h else .217)),
                     ('Flap'+k,'Hull',(s*(1.12 if h else .837),.661 if h else .714,.422 if h else .388))])
    return spec

def build(code,l):
    h=code==141
    part('Hull')
    marker('Wreck',(0,.047,.417))
    marker('Center',(0,0,.411 if h else .357))
    marker('Keel',(0,0,0))
    if h:deep(l)
    else:skimmer(l)
    part('Hull')
    z=.203 if h else .107
    r=.129 if h else .107
    rack(0,-.052,.401 if h else .323,z+(.957 if h else .987)*r,.668)
    for k,s in SIDES:
        part('Flap'+k)
        if h:piston(s,.954,.661,.422,.372,.16)
        else:piston(s,.691,.714,.388,.291,.154)
        if l==2:
            box('Hinge',IRON,s*(1.14 if h else .834),.642 if h else .691,.418 if h else .385,.18,.095,.029)
        part('Latch'+k)
        if h:door(k,s,l)
        else:
            u=s*.151
            box('Folding clamp',DARK,u,-.065,.154,.048,.245,.111,0 if l==2 else .012,.005)
            box('Claw',ALLOY,s*.14,-.065,.13,.048,.237,.047,0,.004)
            marker('Grip'+k,(u,-.065,.135))
            if l==2:
                box('Clamp hinge',IRON,u,-.065,.227,.067,.15,.071)
            else:
                disc('Clamp joint',IRON,(u,-.065,.217),[(-.13,.041),(.13,.041)],'Y',8)
                label_side('Lock',GOLD,s*.176,-.065,.155,.143,.036)
    part('Torpedo')
    length=1.914 if h else 1.69
    marker('Release',(0,-.073,z))
    marker('Nose',(0,-.073-.501*length,z))
    # Faceted underwater capsule, flush sensor cap and a shrouded pump.
    if l==2:
        body('Capsule',DARK,0,[(-.073+v*length,2*r*w,z-r*w,z+r*w) for v,w in
            [(-.5,.48),(-.334,1),(.279,1),(.48,.643)]],0)
        return
    y=-.073
    body('Abyssal casing',[IRON,DARK,ALLOY,GUN,GREY,IRON,GUN,DARK,IRON],
        0,[(y+v*length,2*r*w,z-r*w,z+r*w,.285) for v,w in
            [(-.5,.538),(-.45,.826),(-.367,1),(-.299,1),(.175,1),(.25,.964),(.396,.661),(.481,.646)]],.002)
    face('Seek head',ION,0,y-.501*length,z,r*.723,r*.335,.006)
    for t,paint in [(-.326,TEAM),(-.29,GOLD),(.31,TEAM)]:
        size=(.883 if t<.25 else .748)*r
        disc('Depth seal',paint,(0,y+t*length,z),[(-.017,size*1.13),(.017,size*1.13)],'Y',10)
    for s in (-1,1):
        deck('Retractable foil',WHITE,s,[(.47*r,y+.16*length),(1.38*r,y+.351*length),
            (1.38*r,y+.451*length),(.46*r,y+.43*length)],z+.014,.028,.002)
        label_side('Store stencil',GOLD,s*(r+.002),y-.131*length,z,.175,.027)
        if not l:
            label_side('Status strip',TEAM,s*(r+.002),y+.047*length,z,.271,.021)
            for j in range(3):
                label_side('Ballast port',GUN,s*(r+.002),y+j*.051,z-.037,.027,.014)
    disc('Pump outlet',[IRON,ALLOY,GUN,GUN],(0,y+.5*length,z),
        [(r*.653,r*.606),(0,r*.687),(0,r*.38)],'Y',10)
    dot('Pump drive',TEAM,(0,y+.501*length,z),r*.291,'Y',8,-1)

def skimmer(l):
    # The lifting body widens behind the flight deck. A single pointed keel reaches
    # ahead of two forward-raked wings, with the capsule entirely behind the nose.
    body('Chine',GUN,0,[(-1.458,.238,.237,.341),(-1.261,.467,.194,.427),
        (-.911,.578,.238,.478),(-.337,.718,.247,.517),(.167,1.058,.246,.491),
        (.79,.812,.241,.511),(1.201,.208,.254,.422)],.009)
    body('Dorsal shell',WHITE,0,[(-1.431,.231,.29,.374),(-1.117,.496,.31,.477),
        (-.618,.604,.31,.562),(.018,.768,.375,.594),(.572,.551,.396,.555),
        (1.113,.199,.361,.447)],.009)
    sight(0,-1.467,.307,.257,.117)
    pane(0,-1.076,.476,.333,.692,.19)
    if l!=2:
        badge(0,-1.361,.398,-1.14,.473,.198)
        body('Spinal cap',GREY,0,[(-.334,.298,.52,.678),(-.162,.317,.52,.715),
            (.36,.301,.476,.715),(.816,.167,.417,.545)])
        spine(0,.107,.716,.223,.448,4)
        face('Dorsal beacon',TAIL,0,1.203,.343,.131,.034,.006,False)
        for s in (-1,1):
            body('Fore rail',IRON,s*.234,[(-.947,.05,.197,.339),(-.636,.133,.091,.342),
                (-.241,.135,.091,.339),(-.214,.133,.157,.327)])
            body('Aft rail',IRON,s*.258,[(.094,.118,.159,.351),(.156,.135,.091,.342),
                (.437,.136,.091,.339),(.741,.071,.212,.316)])
            label_side('Depth strip',TEAM,s*.304,-.437,.162,.327,.031)
            label_side('Depth strip',TEAM,s*.327,.306,.162,.216,.03)
    for k,s in SIDES:
        part('Hull')
        marker('Trail'+k,(s*1.589,-.148,.433))
        marker('Array'+k,(s*.237,-.854,.279))
        wingblade(s,[(.229,-.279,.671),(.755,-.351,.684),(.993,-.508,.684),
            (1.501,-.912,-.121),(1.632,-.916,-.277)],.466,.161,GREY,False)
        if l!=2:
            deck('Forward-raked surface',WHITE,s,[(.817,-.281),(.984,-.401),(1.552,-.834),
                (1.558,-.367),(1.021,.426),(.835,.436)],.498,.052,.006)
            wing_id(s,1.128,1.394,lambda x:-.435-(x-1)*.764,lambda x:.37-(x-1)*1.469,.498)
            rail(s,.864,-.247,1.49,-.723,.013,.501,DARK)
            deck('Wing fillet',DARK,s,[(.543,.109),(.782,-.167),(.813,.562),(.667,.643)],.49,.037)
            if not l:
                for j in range(4):
                    rail(s,.866,.219-j*.055,1.019,.178-j*.055,.029,.501,IRON)
                for j in range(2):
                    label_top('Sensor plate',GOLD,s*1.484,-.59+.124*j,.5,.046,.077,.009)
        # Jet thrust and sonar electronics are buried in the wing root.
        x=s*.487
        body('Reactor cowling',IRON,x,[(-.296,.174,.32,.493),(-.041,.33,.28,.589),
            (.474,.369,.28,.613),(.976,.287,.306,.531)],.008)
        if l!=2:
            body('Curved mantle',WHITE,x,[(-.253,.152,.407,.496),(.047,.274,.439,.642),
                (.504,.292,.46,.642),(.737,.242,.453,.555)],.006)
            wrap(x,.175,.643,.201,.188,0)
            slotted(x,.422,.644,.17,.156,3)
            box('Wing seal',GUN,s*1.573,-.601,.412,.121,.713,.147,.047,.006)
            label_top('Guide',ION,s*1.573,-.635,.488,.037,.457,.014)
            face('Wing scanner',LED,s*1.573,-.959,.413,.068,.031)
            if not l:
                bolts(x,.309,.644,.173,.331,.012)
                rod('Pitch servo',ALLOY,(s*.334,.181,.612),(s*.318,.764,.461),.018)
        slot(x,1.081,.414,.267,.193,'Jet'+k)
        short_fin(s,.456,.538,.55,.46,.31,39)
        deck('Strake',DARK,s,[(.196,-1.078),(.286,-.989),(.559,-.56),(.552,-.439),(.22,-.65)],.413,.075,.004)
        if l!=2:
            rail(s,.289,-.91,.509,-.558,.031,.416,TEAM)
            box('Scout vane',GREY,s*.339,-.446,.489,.067,.314,.136,.024,.006)
            label_top('Emitter',ION,s*.339,-.462,.558,.023,.198)


def door(k,s,l):
    # Two articulated long doors enclose the entire heavy torpedo.
    u=s*.251
    marker('Grip'+k,(s*.083,-.065,.031))
    deck('Bomb bay leaf',DARK,s,[(.003,-1.12),(.205,-1.12),(.25,-1.075),(.25,.921),
        (.187,.984),(.003,.984)],.05,.05,.005)
    if l==2:return
    for v in (-.852,.718):
        disc('Door hinge',IRON,(u,v,.037),[(-.099,.036),(.099,.036)],'Y',8)
        if not l:disc('Door limit band',GOLD,(u,v,.037),[(-.024,.037),(.024,.037)],'Y',8)
    for v,d in [(-.742,.642),(.019,.84),(.702,.47)]:
        decal('Hatch tile',GREY,s,[(.119+a,v+b) for a,b in octagon(.191,d,.038)],-.0006,-1)
        if not l:label_top('Inner latch plate',IRON,s*.129,v,.051,.146,d*.833,.025)
    decal('Drop track',TEAM,s,[(.026,-.994),(.043,-.941),(.043,.854),(.026,.91)],-.001,-1)

def deep(l):
    body('Central pressure hull',GUN,0,[(-1.428,.441,.24,.411),(-1.217,.779,.214,.521),
        (-1.031,.999,.366,.578),(.025,1.19,.355,.641),(.715,.976,.346,.591),
        (.996,.811,.379,.468),(1.171,.502,.225,.371)])
    # Deep weapon well, clear of the folding doors and fins.
    for k,s in SIDES:
        u=s*.352
        for v in (-.852,.718):
            box('Bay hinge guide',DARK,s*.283,v,.088,.059,.138,.101,0,.003)
        body('Bay side wall',IRON,u,[(-1.204,.096,.133,.372),(-1.102,.189,.095,.414),
            (.817,.189,.095,.456),(1.065,.12,.131,.353)],.006)
        if l!=2:
            label_side('Armour edge',GREY,s*.45,-.072,.158,1.714,.117,.028)
            for j in range(3):label_side('Scanner',TEAM,s*.452,-.65+.146*j,.154,.115,.058,.01)
    cover('Fore bulkhead',ALLOY,0,-1.181,.193,.586,.099,.209,.031 if l!=2 else 0,.008)
    cover('Aft bulkhead',DARK,0,1.057,.233,.63,.136,.288,.04 if l!=2 else 0,.006)
    # A broad armoured transverse sensor, no projecting float or bomb nose.
    deck('Hammer head',GREY,1,[(-.623,-1.24),(-.543,-1.416),(-.261,-1.525),
        (.261,-1.525),(.543,-1.416),(.623,-1.24),(.38,-.906),(-.38,-.906)],.452,.105,.011)
    sight(0,-1.557,.344,.517,.159,twin=False)
    body('Cockpit armour',WHITE,0,[(-1.491,.364,.319,.472),(-1.274,.726,.388,.533),
        (-.845,.809,.405,.638),(-.095,.727,.55,.726),(.617,.519,.552,.697),
        (1.108,.282,.376,.469)],.009)
    if l!=2:
        badge(0,-1.428,.491,-1.233,.548,.243)
        deck('Dorsal spar',DARK,1,[(-.188,-.34),(.188,-.34),(.243,.419),
            (.129,.91),(-.129,.91),(-.243,.419)],.748,.173,.009)
        spine(0,.208,.749,.306,.816,7)
    pane(0,-1.162,.557,.49,.663,.201)
    for k,s in SIDES:
        marker('Trail'+k,(s*1.734,1.312,.491))
        marker('Array'+k,(s*.521,-1.32,.361))
        if l!=2:
            deck('Sonar guard',WHITE,s,[(.293,-1.419),(.552,-1.371),(.614,-1.242),
                (.523,-.975),(.345,-1.041)],.498,.159,.006)
            rail(s,.448,-1.352,.511,-1.227,.037,.501,ION)
            label_top('Square service hatch',IRON,s*.456,-1.137,.5,.122,.128,.027)
            if not l:
                for j in (0,1,2):
                    label_top('Fine etch',ALLOY,s*.457,-1.166+j*.027,.503,.081,.014)
        # The outer tips sweep aft past a recessed control shelf, framing a
        # distinct broken trailing edge and leaving the centreline open.
        wingblade(s,[(.265,-.836,.907),(.73,-.817,.773),(.874,-.69,.634),
            (1.391,.021,.634),(1.541,.207,1.181),(1.763,.538,1.376),
            (1.861,.751,1.248)],.515,.207,GREY,False)
        deck('Inner wing armour',WHITE,s,[(.348,-.88),(.615,-.881),(.797,-.719),
            (1.302,-.014),(1.301,.275),(.683,.052),(.346,.236)],.571,.109,.008)
        if l!=2:
            deck('Outer blade',WHITE,s,[(1.357,.084),(1.541,.296),(1.774,.664),
                (1.787,1.12),(1.735,1.241),(1.649,1.182),(1.574,.981),
                (1.476,.591),(1.359,.503)],.551,.082,.007)
            wing_id(s,.912,1.189,lambda a:1.393*a-1.748,lambda a:.35*a-.252,.571)
            rail(s,.749,-.712,1.286,.033,.029,.575,GUN)
            rail(s,1.418,.214,1.739,.713,.027,.554,TEAM)
            rail(s,1.52,.488,1.699,1.087,.032,.554,IRON)
            rail(s,1.628,.714,1.717,1.009,.019,.556,ION)
            label_top('Outer vane',DARK,s*1.161,.473,.518,.294,.205,.02)
            if not l:
                for j in range(5):
                    rail(s,1.058,.398+.032*j,1.254,.463+.032*j,.018,.521,ALLOY)
                for j in range(2):
                    label_top('Wingtip signal',GOLD,s*1.714,1.119+j*.047,.554,.113,.031)
            # A long raised ventral-to-dorsal shoulder; no exposed turbine.
            for j in range(3):
                deck('Flank louvre',ALLOY,s,[(.346,-.144+.14*j),(.46,-.051+.14*j),
                    (.459,.054+.14*j),(.35,-.034+.14*j)],.707,.16,.004)
        x=s*.656
        body('Integrated linear drive',IRON,x,[(-.688,.19,.426,.53),(-.316,.436,.384,.644),
            (.219,.508,.346,.731),(.989,.472,.331,.623),(1.234,.421,.342,.599)],.009)
        if l!=2:
            body('Cascade armour',WHITE,x,[(-.59,.198,.478,.568),(-.179,.366,.539,.744),
                 (.394,.403,.58,.744),(.706,.351,.554,.704)],.007)
            wrap(x,.009,.746,.279,.287,0)
            slotted(x,.33,.747,.224,.223,4)
            body('Aft escutcheon',GREY,x,[(.732,.311,.471,.702),(1.044,.357,.51,.658),(1.173,.339,.477,.624)])
            if not l:
                bolts(x,.157,.748,.214,.384,.013)
                for off in (-.102,0,.102):
                    mark('Service tread',GUN,[(x+off+u,v,.706-.14*(v-.732)) for u,v in
                        [(-.022,.798),(.022,.798),(.022,.965),(-.022,.965)]],(0,0,1))
        slot(x,1.36,.47,.425,.225,'Jet'+k)
        short_fin(s,1.58,.653,.49,.576,.271,29)
    face('Tail sensor',TEAM,0,1.176,.312,.256,.059,.018,False)

