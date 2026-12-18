"""Short-delta point defence, twin-tail pursuit and a forked long-range interceptor."""
from systems import *

def pivots(code):
    x,y,z={105:(.845,.602,.245),131:(1.094,.679,.313),137:(1.138,1.272,.279)}[code]
    out=[('Hull',None,(0,0,.26)),('ElevonL','Hull',(-x,y,z)),('ElevonR','Hull',(x,y,z))]
    if code==137:
        for k,s in SIDES:out.append(('Cannon'+k,'Hull',(s*.237,-1.446,.23)))
    else:out.append(('Cannon','Hull',(0,-1.044 if code==105 else -1.268,.153 if code==105 else .166)))
    return out

def build(code,l):
    part('Hull')
    marker('Wreck',(0,0,.26))
    marker('Center',(0,0,.26))
    marker('Keel',(0,.021,0))
    if code==105:delta(l)
    elif code==131:pursuit(l)
    else:trident(l)
    for key,s in SIDES:
        part('Elevon'+key)
        x,y,z=rig.origin('Elevon'+key)
        w={105:.543,131:.553,137:.371}[code]
        piston(s,abs(x)-.5*w,y,z,w,.136 if code==105 else .17)
        if l==2:box('Pin',IRON,x,y-.022,z,w*.451,.089,.047)
    if code==137:
        for k,s in SIDES:
            part('Cannon'+k)
            barrel(s*.237,-1.488,.23,.349,.044,'Muzzle'+k)
    else:
        part('Cannon')
        small=code==105
        barrel(0,-1.073 if small else -1.304,.153 if small else .166,.269 if small else .258,.042 if small else .046,'Muzzle')

def delta(l):
    # One broad, clipped, near-continuous delta. Short centreline gun and a recessed visor.
    body('Shoe',IRON,0,[(-1.127,.196,.071,.267),(-.714,.417,.012,.334),
        (-.312,.598,0,.373),(.458,.589,0,.376),(.937,.41,.137,.327)],.008)
    body('Shell',WHITE,0,[(-1.142,.206,.188,.303),(-.864,.409,.212,.411),
        (-.312,.528,.194,.513),(.419,.64,.208,.528),(.799,.369,.19,.422)],.009)
    if l!=2:
        body('Dark screen',RUB,0,[(-.792,.188,.398,.453),(-.553,.332,.371,.594),
            (-.173,.394,.412,.639),(.162,.291,.456,.547)],.005)
        body('Shield',GREY,0,[(-.115,.39,.468,.584),(.011,.426,.476,.654),(.418,.389,.362,.524)])
        badge(0,-1.071,.335,-.901,.403,.173)
        cover('Targeting unit',GUN,0,-1.106,.265,.172,.099,.081,.022,.004)
        face('Lead cue',ION,0,-1.157,.266,.119,.027,.006)
        under_hatch(0,.126,0,.32,.433)
        cover('Firing recess',GUN,0,-1.08,.157,.167,.123,.155,.039,.004)
        for s in (-1,1):
            mark('Pilot window',DARK,[(s*u,y,z) for u,y,z in [(.01,-.756,.48),
                (.074,-.756,.48),(.111,-.573,.589),(.01,-.573,.589)]],(0,-1,1))
            mark('Sight glass',TEAM,[(s*u,y,z) for u,y,z in [(.012,-.725,.499),
                (.084,-.725,.499),(.088,-.694,.518),(.012,-.694,.518)]],(0,-1,1))
            rod('Seal',ALLOY,(s*.17,-.477,.573),(s*.187,-.198,.615),.012,6)
        if not l:
            for j in range(3):
                v=.049+.057*j
                mark('Tail grille',DARK,[(x,y+v,.662-(y+v)*.319) for x,y in octagon(.22,.029,.008)],(0,1,1))
    else:
        side('Visor',GUN,0,.284,[(-.83,.387),(-.579,.607),(.036,.632),(.248,.421)])
    fin(105,0,.135,.417,.969,.427)
    slot(0,1.055,.237,.447,.242,'Engine')
    for k,s in SIDES:
        marker('Trail'+k,(s*1.335,.497,.23))
        deck('Delta core',DARK,s,[(.13,-.932),(1.32,.169),(1.392,.419),
            (1.292,.578),(.37,.578),(.166,.334)],.283,.137,.009)
        deck('Delta moulding',WHITE,s,[(.192,-.799),(1.287,.224),(1.332,.434),
            (1.257,.546),(.322,.546)],.324,.064,.007)
        wing_id(s,.686,.988,lambda u:.931*u-.917,lambda u:.516,.324)
        if l==2:continue
        x=s*.36
        body('Deflector shoulder',GREY,x,[(-.528,.077,.237,.311),(-.278,.24,.213,.455),(.27,.281,.178,.486),(.784,.21,.167,.386)])
        box('Ceramic fin root',WHITE,x,-.025,.458,.246,.446,.088,.047,.008,True)
        wrap(x,-.072,.503,.211,.156,.041)
        slotted(x,.081,.505,.144,.104,3)
        rail(s,.448,-.587,1.24,.143,.021,.286,ALLOY)
        if not l:
            for j in range(4):
                box('Raised spine lug',IRON,s*.374,.398+.076*j,.487-.028*j,.19,.043,.046,.011,.004)
                label_top('Pawl',ALLOY,s*.374,.398+.076*j,.512-.028*j,.137,.022)
        if not l:
            deck('Outer stabilisation pad',DARK,s,[(1.065,.126),(1.252,.293),
                (1.262,.474),(1.073,.474)],.339,.057,.005)
            label_top('Beacon',ION,s*1.173,.408,.342,.119,.033,.009)
            for i in (0,1):label_top('Wing status',GOLD,s*1.124,.258+.042*i,.342,.052,.026)
            for i in (0,1,2):label_side('Charge',TEAM,s*.5,.033+.07*i,.351,.042,.055)
            for j in (-1,1):dot('Rivet',DARK,(s*.553,.081+.351*j,.326),.013,n=6)
        face('Pulse slit',ION,s*.36,-.531,.283,.059,.026)


def pursuit(l):
    # A wide dogfighter. Cut-outs between the trapezoid wings and the twin outward tails.
    body('Gondola',DARK,0,[(-1.367,.15,.104,.241),(-.936,.392,.082,.371),
        (-.403,.644,0,.488),(.431,.719,0,.499),(.993,.392,.164,.344)],.008)
    body('Nose and saddle',GREY,0,[(-1.391,.174,.185,.309),(-1.105,.339,.218,.39),
        (-.42,.622,.275,.532),(.168,.782,.273,.567),(.807,.477,.279,.452)],.006)
    if l!=2:
        body('Lancet',WHITE,0,[(-1.371,.198,.242,.304),(-1.139,.353,.254,.414),
            (-.553,.532,.332,.503),(-.233,.633,.349,.546)])
        body('Dorsal sheath',WHITE,0,[(-.272,.409,.462,.616),
            (-.053,.44,.441,.699),(.211,.409,.479,.696),(.738,.289,.36,.468)])
        badge(0,-1.343,.32,-1.15,.414,.165)
        spine(0,.075,.701,.292,.259,3)
        under_hatch(0,-.007,0,.291,.598)
        if not l:
            for j in range(4):
                p=.331+.067*j
                mark('Cross vent',IRON,[(x,y+p,.702-(y+p-.211)*.432) for x,y in octagon(.184,.033,.009)],(0,1,1))
            cover('Gun cowl',ALLOY,0,-1.341,.17,.173,.106,.151,.033,.005)
    pane(0,-1.083,.423,.414,.901,.246)
    for k,s in SIDES:
        marker('Trail'+k,(s*1.661,.68,.293))
        # Planform reads as a skewed X. Wing tips rise and taper rather than continuing the shoulder block.
        wingblade(s,[(.189,-.777,.216),(.668,-.487,.467),(.813,-.376,.649),
            (1.418,.036,.649),(1.658,.292,.736),(1.726,.431,.674)],.403,.155,GREY,False)
        deck('Clipped shoulder',WHITE,s,[(.508,-.514),(.772,-.342),(1.393,.096),
             (1.578,.277),(1.533,.553),(.936,.536),(.623,.356)],.451,.098,.009)
        wing_id(s,.956,1.288,lambda x:.708*x-.822,lambda x:.506,.451)
        # Engine crucibles sit well behind the observer. Angular separation reveals the dark channel between them.
        x=s*.449
        body('Drive trunk',GUN,x,[(-.687,.116,.196,.381),(-.301,.36,.104,.482),
             (.355,.423,.066,.536),(.835,.376,.113,.494),(1.167,.309,.161,.406)],.007)
        if l!=2:
            body('Outboard thermal jacket',WHITE,x,[(-.711,.155,.261,.382),
                (-.367,.334,.292,.55),(-.212,.383,.329,.604),
                (.174,.367,.32,.604),(.608,.31,.294,.511)])
            cover('Cheek array',RUB,x,-.697,.316,.167,.127,.113,.023,.004)
            face('Line tracker',ION,x,-.764,.334,.121,.024)
            wrap(x,-.089,.604,.256,.182,0)
            slotted(x,.098,.606,.212,.099,3)
            rail(s,.688,-.357,1.366,.123,.022,.454,IRON)
            rail(s,.742,-.287,.933,-.154,.014,.456,ION)
            if not l:
                for i in range(5):
                    rail(s,.765+i*.024,.103+i*.023,.765+i*.024,.352,.014,.454,DARK)
                bolts(x,-.096,.605,.209,.247,.011)
                for i in (-1,1):
                    rod('Lower conduit',IRON,(x+i*.082,-.343,.161),(x+i*.107,.663,.15),.023)
        # Secondary tail planes leave a V notch behind the control flaps.
        deck('Split horizontal stabiliser',WHITE,s,[(.301,.605),(.644,.761),
             (1.044,1.306),(.953,1.406),(.43,1.221),(.367,.96)],.335,.092,.007)
        if l!=2:
            rail(s,.642,.854,.972,1.308,.044,.337,DARK)
            rail(s,.602,.932,.866,1.294,.035,.339,TEAM)
            label_top('Capsule tab',GOLD,s*.741,1.253,.337,.117,.034)
            aero_light(s,1.661,.493,.436,.511,.103)
        slot(x,1.297,.287,.323,.247,'Jet'+k)
        canted_fin(131,s,.47,.402,.428,.788,.518,24)
        if not l:
            label_side('Guide',GOLD,s*.648,.061,.327,.209,.036)
            for i in (0,1):
                label_top('Rib',DARK,s*1.409,.279+.064*i,.455,.143,.032)


def trident(l):
    # Two long separated rails carry the recoiling guns. The pilot sits deep in an armoured spine.
    body('Backbone',GUN,0,[(-.804,.309,.144,.287),(-.656,.614,.062,.428),
        (-.257,.861,0,.525),(.36,1.063,0,.479),(1.142,.666,.109,.431),(1.446,.221,.161,.353)])
    body('Command saddle',GREY,0,[(-.757,.271,.206,.372),(-.435,.469,.306,.561),
        (.067,.573,.346,.652),(.541,.616,.292,.623),(1.372,.309,.232,.422)],.011)
    # A shallow single-piece, diamond-cut canopy merges with a dark collar.
    body('Black glass',RUB,0,[(-.719,.208,.32,.432),(-.348,.449,.363,.679),
        (.041,.414,.452,.743),(.311,.273,.541,.682)])
    sight(0,-.844,.262,.234,.107,twin=False)
    if l!=2:
        body('Spine cap',WHITE,0,[(.055,.407,.583,.72),(.203,.511,.548,.766),
             (.566,.512,.49,.766),(.956,.317,.458,.556),(1.182,.223,.331,.479)])
        spine(0,.382,.768,.295,.292,3)
        for s in (-1,1):
            mark('Flush glazing',DARK,[(s*u,y,z) for u,y,z in [(.009,-.671,.472),
                (.079,-.67,.472),(.159,-.358,.68),(.011,-.358,.68)]],(0,-1,1))
            mark('Canopy sight line',TEAM,[(s*u,y,z) for u,y,z in [(.01,-.603,.519),
                (.098,-.603,.519),(.106,-.569,.541),(.01,-.569,.541)]],(0,-1,1))
            if not l:
                rod('Roll-over',ALLOY,(s*.218,-.29,.61),(s*.197,.108,.68),.014)
                for i in range(4):
                    v=.652+i*.057
                    mark('Radiator',DARK,[(s*.058+x,y+v,.771-(y+v-.566)*.54) for x,y in octagon(.083,.032,.007)],(0,1,1))
        under_hatch(0,.027,0,.38,.467)
    for k,s in SIDES:
        part('Hull')
        x=s*.237
        marker('Trail'+k,(s*1.441,1.521,.346))
        body('Gun rail',IRON,x,[(-1.599,.151,.143,.307),(-1.478,.192,.124,.375),
             (-.794,.292,.083,.417),(-.311,.387,.052,.48),(.322,.368,.073,.438)],.009)
        body('Shoulder wedge',WHITE,x,[(-1.521,.164,.277,.357),(-.956,.209,.269,.461),
            (-.676,.256,.269,.461),(-.206,.361,.217,.547),(.152,.311,.224,.534)])
        if l!=2:
            label_top('Sight rail',GUN,x,-.823,.463,.126,.22,.018)
            label_top('Range cue',ION,x,-.839,.466,.042,.166,.012)
            for j in range(3):
                v=-1.356+j*.086
                mark('Breech indexes',DARK,[(x+u,y+v,.364+(y+v+1.521)*.184)
                    for u,y in octagon(.089,.036,.006)],(0,-1,1))
            if not l:
                cover('Collar',ALLOY,x,-1.544,.226,.193,.072,.161,.033,.005)
                label_side('Link status',TEAM,s*.336,-1.402,.216,.159,.031,.006)
                rod('Service latch',GOLD,(s*.316,-.569,.411),(s*.393,-.103,.467),.018)
        # A deep diagonal channel narrows toward the long tip. The two outer vanes are the only fins.
        wingblade(s,[(.274,-.547,1.071),(.551,-.366,1.102),(.844,.12,1.248),
             (1.392,.943,1.248),(1.526,1.215,1.591),(1.585,1.44,1.628)],.354,.165,DARK,False)
        deck('Spear blade',WHITE,s,[(.46,-.375),(.553,-.236),(1.348,.994),
            (1.427,1.167),(1.127,1.061),(.722,.628),(.493,.158)],.413,.102,.007)
        wing_id(s,.751,1.018,lambda a:1.526*a-1.043,lambda a:1.329*a-.405,.414)
        n=s*.531
        body('Thrust nacelle',DARK,n,[(-.254,.177,.203,.405),(.157,.358,.105,.506),
             (.466,.388,.043,.544),(1.143,.456,.034,.538),(1.433,.384,.139,.428)],.007)
        if l!=2:
            body('Engine overplate',GREY,n,[(-.176,.156,.337,.449),(.206,.354,.382,.591),
                (.47,.35,.382,.589),(1.096,.431,.421,.589),(1.307,.409,.411,.493)])
            box('Cooler shroud',WHITE,n,.754,.579,.287,.713,.081,.042,.009,True)
            wrap(n,.534,.621,.254,.217,0)
            slotted(n,.871,.622,.193,.317,5)
            rail(s,.656,-.019,1.334,1.043,.024,.417,IRON)
            rail(s,.664,.064,1.041,.664,.013,.419,ION)
            deck('Trailing armour',GREY,s,[(.818,.846),(.983,1.012),(1.122,1.198),(.834,1.207)],.382,.055)
            if not l:
                for j in range(4):label_top('Secondary vent',GUN,s*.903,1.016+.043*j,.385,.121,.018)
                for j in range(2):
                    label_top('Shoulder lock',GOLD,n,.239+.077*j,.594,.074,.031)
                bolts(n,.822,.621,.247,.432,.01)
                rod('Rail',SILVER,(s*.362,.172,.521),(s*.342,1.093,.442),.017)
        slot(n,1.56,.277,.421,.272,'Jet'+k)
        short_fin(s,1.432,1.081,.304,.538,.313,26)
        if l!=2:
            deck('Canard',GREY,s,[(.281,-.933),(.622,-.55),(.648,-.418),(.31,-.52)],.336,.079,.006)
            rail(s,.369,-.78,.551,-.576,.043,.341,TEAM)

