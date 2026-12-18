"""Three one-pass bombers. Positive side space for the ejection paths is modelled, including the flying wing bay."""
from airframe import *

def pivots(code):
    out=[('Hull',None,(0,0,.46))]
    if code==138:
        for k,s in SIDES:out.append(('Door'+k,'Hull',(s*.208,.036,.023)))
        out.append(('Bomb','Hull',(0,.036,.188)))
    elif code==132:
        for k,s in SIDES:out.append(('Bomb'+k,'Hull',(s*.961,.05,.072*1.102)))
    else:out.append(('Bomb','Hull',(0,-.044,.108*1.102)))
    for k,s in SIDES:
        x,y,z={128:(.946,.319,.445),132:(1.136,.532,.399),138:(1.31,.92,.261)}[code]
        out.append(('Flap'+k,'Hull',(s*x,y,z)))
    return out

def build(code,l):
    part('Hull')
    marker('Center',(0,0,.46))
    marker('Wreck',(0,0,.409))
    marker('Keel',(0,0,0))
    if code==138:flying_wing(code,l)
    else:conventional(code,l)

def conventional(code,l):
    light=code==128
    z=.264 if light else .128
    n=-1.244 if light else -1.384
    if l==2:
        body('Armoured car',DARK,0,[(n,.34,z+.066,.566),(n+.462,.643,z,.647),(.522,.592,z,.631),
             (1.242,.273,.284,.574)],0)
    else:
        body('Reinforced floor',IRON,0,[(n+.042,.368,z+.069,.52),(-.804,.599,z,.531),
            (.453,.567,z,.482),(.946,.405,.283,.488),(1.211,.25,.369,.468)])
        body('Pressure shell',GREY,0,[(n,.37,z+.144,.539),(n+.356,.647,z+.067,.658),
             (-.214,.758,z+.033,.657),(.531,.543,z+.087,.661),(.904,.338,.352,.588),
             (1.256,.267,.379,.565)],.011)
        body('Brow',WHITE,0,[(n-.02,.381,z+.128,.528),(n+.281,.591,.437,.624),
            (n+.439,.616,.46,.629)])
        # Wide, blunt flight deck with a separate visor for the bomb aimer.
        cover('Visor',GUN,0,n-.034,.44,.343,.071,.127,.032,.009,True)
        face('Bomb sight',TEAM,0,n-.072,.439,.26,.067,.015)
        face('Divider',IRON,0,n-.075,.439,.017,.067)
        badge(0,n+.002,.533,n+.225,.608,.215)
        body('Insulated deck',WHITE,0,[(-.42,.444,.579,.712),(-.111,.456,.603,.72),
              (.472,.383,.582,.72),(.814,.294,.522,.61)])
        slotted(0,.278,.72,.263,.211,5)
        label_top('Cockpit line',GUN,0,-.044,.721,.32,.149,.023)
        label_top('Spine sash',TEAM,0,-.044,.723,.248,.094,.012)
        if not l:
            bolts(0,.278,.721,.332,.235,.012)
            if not light:under_hatch(0,-.116,z,.338,.799)
            for s in (-1,1):
                box('Window hood',IRON,s*.22,n+.179,.498,.102,.137,.091,.021,.005)
                face('Landing light',LED,s*.22,n+.108,.491,.074,.03,.005)
                for j in range(3):
                    box('Access rung',ALLOY,s*.296,n+.362+j*.093,z+.177,.062,.043,.13,.012,.005)
    pane(0,n+.201,.59,.521,.579 if light else .752,.219)
    if light:
        fin(code,0,.541,.492,.852,.527)
        exhaust(0,1.403,.434,.155)
        rack(0,-.044,.319,.226)
    else:
        fin(code,0,.451,.513,.983,.456,.082)
        cover('Tail cone',DARK,0,1.184,.449,.306,.303,.229,.043,.008,True)
        face('Spine rear light',TEAM,0,1.339,.456,.193,.061,.016,False)
        if not l:
            for s in (-1,1):
                box('Lower rail',IRON,s*.174,-.028,.182,.119,1.355,.072,.041,.008)
                for j in range(3):
                    label_side('Kick plate',GOLD,s*.29,.229+j*.081,.232,.035,.063)
    for suffix,s in SIDES:
        part('Hull')
        if light:
            wingblade(s,[(.176,-.421,.287),(1.406,-.37,.303),(1.552,-.256,.244)],.534,.172)
            aero_light(s,1.555,-.015,.533,.439,.085)
            marker('Trail'+suffix,(s*1.55,.233,.451))
            deck('Tip fairing',GREY,s,[(.081,.732),(.664,.925),(.664,1.117),(.111,1.14)],.617,.079,.007)
            if l!=2:
                body('Cheek intake',DARK,s*.352,[(-.697,.212,.342,.559),
                   (-.379,.328,.333,.625),(.386,.226,.344,.583),(.682,.153,.407,.519)])
                face('Well',RUB,s*.352,-.698,.454,.182,.166,.026)
                for j in range(3):face('Inlet vane',ALLOY,s*.352,-.7,.401+j*.051,.148,.016)
                box('Intake cover',GREY,s*.369,-.079,.57,.283,.878,.138,.054,.009,True)
                wrap(.369*s,-.286,.639,.255,.22,0)
                slotted(s*.369,.123,.64,.154,.232)
                label_top('Stabiliser code',TEAM,s*.478,1.01,.619,.139,.154)
                if not l:
                    for j in range(3):
                        label_top('Vent',GUN,s*.667,-.022+j*.063,.536,.153,.037)
                    box('Walkway',DARK,s*.609,-.128,.546,.162,.313,.035,.013,.005)
                    for i in range(5):
                        label_top('Footing',ALLOY,s*.609,-.224+i*.049,.565,.124,.013)
                    box('Landing pod',IRON,s*.62,.027,.401,.209,.62,.206,.057,.007,True)
                    face('Lamp',LED,s*.62,-.286,.42,.124,.041,.009)
                    label_side('Pod rash',TEAM,s*.726,-.029,.359,.319,.053)
            part('Flap'+suffix)
            piston(s,.553,.319,.445,.791,.136)
        else:
            wingblade(s,[(.206,-.763,.435),(.702,-.523,.506),(1.638,-.008,.514),
                (1.756,.122,.451)],.498,.201,GREY)
            aero_light(s,1.747,.285,.52,.307)
            if l!=2:
                deck('Wing front',WHITE,s,[(.715,-.414),(1.623,.094),(1.62,.264),(.729,-.132)],.526,.052,.008)
                wing_id(s,.969,1.32,lambda x:.552*x-.794,lambda x:.442*x-.467,.526)
                if not l:
                    for j in range(4):
                        label_top('Intake hood',IRON,s*.779,.041+.071*j,.502,.095,.029)
                    for x in [.889,1.477]:
                        dot('Stop',GOLD,(x*s,x*.565-.785,.528),.014,n=6)
            turbine(s*.543,-.731,.983,.416,.233,'Jet'+suffix)
            deck('Tailplane',WHITE,s,[(.091,.753),(.644,.993),(.637,1.227),(.091,1.179)],.536,.088,.009)
            if l!=2:
                decal('Tail code',TEAM,s,[(.396,.921),(.513,.977),(.513,1.19),(.396,1.174)],.538)
                for j in range(2):
                    label_top('Slot',GUN,s*.278,1.008+j*.047,.54,.102,.021)
            marker('Trail'+suffix,(s*1.73,.451,.409))
            rack(.961*s,.05,.333,.158,.539)
            part('Bomb'+suffix)
            store(.961*s,.05,.072*1.102,1.043,.072,'glider','Release'+suffix)
            part('Flap'+suffix)
            piston(s,.828,.532,.399,.721,.162)
    if light:
        part('Bomb')
        store(0,-.044,.108*1.102,1.253,.108,'bomb')


def flying_wing(code,l):
    # The centre is an empty rectangular well with separate door leaves.
    # Design envelope for the store ±.151 X / ±.486 Y / .056..320 Z.
    body('Vault roof',DARK,0,[(-1.121,.272,.279,.405),(-.579,.679,.325,.532),
        (.662,.856,.343,.521),(.886,.625,.231,.372)])
    body('Raked nose',GREY,0,[(-1.201,.211,.194,.337),(-.875,.468,.11,.432),
        (-.546,.667,.091,.513)])
    body('Boat tail',IRON,0,[(.636,.926,.048,.447),(.998,.582,.162,.349),(1.059,.414,.185,.284)])
    pane(0,-1.011,.381,.513,.701,.194)
    if l<2:
        cover('Chin',RUB,0,-1.176,.257,.258,.107,.117,.038,.006,True)
        face('Visor',TEAM,0,-1.231,.258,.197,.049,.011)
        body('Flight deck',WHITE,0,[(-.491,.483,.439,.587),(-.197,.574,.475,.607),
            (.229,.53,.434,.599),(.783,.366,.389,.45)],.008)
        box('Centreline spine',IRON,0,.163,.585,.265,.53,.058,.043,.011,True)
        slotted(0,.224,.615,.207,.279,6)
        label_top('Stripe',TEAM,0,-.008,.616,.167,.079,.01)
        badge(0,.412,.556,.639,.496,.244)
        cover('Aft scanner',GUN,0,.996,.241,.345,.145,.089,.021,.003)
        face('Running light',TEAM,0,1.07,.237,.225,.039,.006,False)
        if not l:
            under_hatch(0,.704,.074,.225,.121)
            for j in range(3):
                box('Bay rib',ALLOY,0,-.332+.347*j,.344,.424,.053,.034,.012,.003)
    for k,s in SIDES:
        part('Hull')
        x=s*.407
        # Internal sponsons carry the pivots, forward out of the swept wings.
        box('Bay sidewall',GUN,s*.313,.036,.267,.186,1.259,.438,.028,.009,True)
        body('Inner shoulder',GREY,s*.48,[(-.691,.181,.174,.379),(-.441,.406,.059,.508),
            (.618,.479,.058,.468),(.944,.365,.156,.335)])
        stations=[(.298,-.918,.792),(.829,-.388,1.084),(1.111,-.138,.868),
                  (1.579,.328,.904),(1.873,.567,1.105)]
        wingblade(s,stations,.365,.242,GREY,False)
        # Clip the trailing edge around the paired exhausts, and step down at the tip.
        deck('Lower trailing skin',IRON,s,[(.786,.679),(1.08,.669),
              (1.114,.913),(.812,1.138)],.353,.167,.006)
        if l!=2:
            deck('Wing root',WHITE,s,[(.187,-.949),(.548,-.62),(.676,-.366),
                (.33,.014),(.209,-.255)],.452,.11,.01)
            deck('Recessed vent bed',IRON,s,[(.217,-.49),(.503,-.544),
                 (.735,-.289),(.781,.25),(.408,.614),(.26,.219)],.497,.148,.008)
            deck('Leading wing plate',WHITE,s,[(.736,-.389),(1.815,.597),(1.796,.792),
                 (1.589,.761),(.898,.297)],.414,.086,.009)
            deck('Outer shell',DARK,s,[(1.602,.81),(1.846,.837),(1.851,1.039),(1.793,1.034),(1.611,.897)],.393,.052)
            wing_id(s,1.114,1.477,lambda u:.917*u-1.012,lambda u:.669*u-.348,.414)
            decal('Belly identification',TEAM,s,[(1.133,-.025),(1.419,.292),(1.419,.719),(1.133,.758)],.121,-1)
            if not l:
                for j in range(5):
                    u=1.114+j*.073
                    decal('Vortex fence',IRON,s,[(u,.491+j*.044),(u+.031,.512+j*.044),
                          (u+.031,.806),(u,.798)],.368)
                    dot('Vortex stud',SILVER,(s*(u+.016),.784,.371),.011,n=6)
                for j in range(3):
                    x0=1.702+.035*j
                    label_top('Air brake slit',GUN,s*x0,.662,.416,.018,.118)
                bolts(s*1.556,.568,.416,.118,.134,.012)
        else:
            wing_id(s,1.148,1.552,lambda u:.968*u-1.09,lambda u:.852,.365)
        aero_light(s,1.874,.829,.391,.389,.057)
        marker('Trail'+k,(s*1.857,1.073,.265))
        pod138(s,k,l)
        # Each flap hinges in a straight cut in the trailing edge.
        part('Flap'+k)
        piston(s,1.151,.92,.261,.406,.123,ALLOY)
        part('Door'+k)
        box('Magazine door',DARK,s*.105,.036,.023,.2,1.128,.046,0,.004,True)
        if l!=2:
            for j in range(4):
                y=-.374+j*.27
                decal('Door panel',GREY,s,[(.026,y-.124),(.183,y-.124),(.183,y+.124),(.026,y+.124)],-.00042,-1)
                if not l:
                    for a in [-1,1]:
                        dot('Captive pin',GUN,(s*.155,y+a*.088,-.00085),.012,'Z',6,-1)
            decal('Bay identification',TEAM,s,[(.036,-.44),(.101,-.44),(.101,.499),(.036,.499)],-.00093,-1)
            for j in (-1,1):
                disc('Door hinge',IRON,(s*.208,.036+j*.366,.023),[(-.091,.022),(.091,.022)],'Y',8)
    part('Bomb')
    store(0,.036,.188,.939,.117,'heavy')

def pod138(s,k,l):
    # Two engines per side, paired into a single jacket. No vertical tail.
    x=s*.727
    body('Integrated power pack',DARK,x,[(-.39,.407,.37,.452),(-.168,.59,.27,.555),
         (.481,.593,.186,.574),(.962,.513,.204,.485)])
    if l!=2:
        body('Pack roof',WHITE,x,[(-.268,.531,.402,.552),(-.084,.548,.42,.627),
            (.54,.558,.409,.627),(.809,.459,.388,.532)],.012)
        wrap(x,.088,.627,.391,.221,0)
        cover('Air scoop',GUN,x,-.237,.54,.439,.185,.162,.04,.007,True)
        face('Inlet',RUB,x,-.332,.547,.386,.109,.018)
        for j in (-1,1):face('Strut',ALLOY,x+j*.064,-.334,.547,.023,.095)
        slotted(x,.393,.628,.357,.242,5)
        if not l:
            bolts(x,.089,.627,.332,.289,.015)
            for j in range(4):
                label_top('Slot',GUN,x+s*.22,.022+j*.063,.629,.022,.035)
            body('Low dorsal fin',GREY,s*.924,[(.414,.054,.467,.625),(.768,.08,.392,.746),
                 (.944,.065,.422,.733)],.004)
            label_side('Field',GUN,s*.967,.786,.639,.288,.134,.021)
            stencil(138,s*.97,.786,.64,.1)
            label_top('Ventral panel',GOLD,s*.377,-.263,.499,.172,.067,.012)
    else:label_top('Band',TEAM,x,.075,.57,.456,.227)
    for index in (-1,1):
        u=x+index*.134
        exhaust(u,1.132,.331,.124,'Jet'+k+('A' if index<0 else 'B'))

