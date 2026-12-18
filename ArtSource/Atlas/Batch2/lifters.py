"""Side-loading shuttles, an articulated tactical transport and a heavy landing carrier."""
from systems import *
from fleet import FREIGHT, transfer, vectors

def pivots(code):
    w,front,rear,x,g=FREIGHT[code]
    out=[('Hull',None,(0,0,.514))]
    for k,s,u,y,z,*_ in vectors(code):out.append(('Vector'+k,'Hull',(s*u,y,z)))
    for k,s,y in transfer(code):
        out.extend([('Gate'+k,'Hull',(s*w*.497,y,.361)),
                    ('Crane'+k,'Hull',(s*.294,y,.476)),
                    ('Guide'+k,'Crane'+k,(s*.319,y,.443)),
                    ('Hook'+k,'Guide'+k,(s*.319,y,.255))])
    if g is not None:
        for k,s in SIDES:
            out.extend([('Mount'+k,'Hull',(s*x,g,.37)),('Gimbal'+k,'Mount'+k,(s*x,g,.37)),
                        ('Tube'+k,'Gimbal'+k,(s*x,g-.076,.37))])
    if code==139:out.append(('Indicator','Hull',(0,-.099,.951)))
    return out

def build(code,l):
    w,f,b,x,g=FREIGHT[code]
    part('Hull')
    marker('Center',(0,0,.514))
    marker('Keel',(0,0,0))
    marker('Wreck',(0,.196,.399))
    marker('Service',(0,b,.437))
    if l==2:return tactical(code)
    # Only the spine occupies the hold. Shutters open to genuine recesses on each side.
    box('Spine',IRON,0,(f+b)/2,.454,.332,b-f-.27,.544,.077,.011,True)
    box('Upper deck',GREY,0,(f+b)/2,.712,w-.103,b-f-.234,.291,.093,.016,True)
    box('Sill',DARK,0,(f+b)/2,.161,w-.141,b-f-.262,.083,.046,.01,True)
    if l<2:
        box('Rear coaming',DARK,0,b-.08,.45,w-.117,.181,.597,.056,.01,True)
        face('Pressure panel',IRON,0,b+.012,.443,w-.197,.426,.067,False)
        face('Latch bar',TEAM,0,b+.014,.269,w-.25,.049,.009,False)
        face('Hatch lock',GOLD,0,b+.018,.439,.151,.101,.013,False)
        if not l:
            for j in range(4):
                face('Cooling',GUN,0,b+.017,.546+j*.037,w-.343,.019,0,False)
            under_hatch(0,.138,.1195,w*.41,b-f-1.043)
    for k,s in SIDES:
        part('Hull')
        landing(code,s,k,l)
        half=w*.5
        stations=sorted([y for _,side,y in transfer(code) if side==s])
        intervals=[f+.482]+[v for y in stations for v in (y-.284,y+.284)]+[b-.101]
        for start,end in zip(intervals[::2],intervals[1::2]):
            if end<=start:continue
            q=(start+end)/2
            box('Load frame',DARK,s*(half-.154),q,.401,.256,end-start,.493,
                0 if l else min(.049,.29*(end-start)),.01,True)
            if end-start>.29 and l!=2:
                box('Cargo rib',GREY,s*(half-.062),q,.382,.132,end-start-.052,.369,.031,.007,True)
                label_side('Identification',GUN,s*(half+.006),q,.369,end-start-.118,.191,.034)
                if not l:stencil(code,s*(half+.009),q,.378,min(.114,(end-start-.149)/2.3))
                label_side('Cargo stripe',TEAM,s*(half+.006),q,.517,end-start-.119,.037)
        if l<2:
            face('Tall lamp',TAIL,s*(w/2-.116),b+.018,.468,.049,.221,.01,False)
            if not l:
                for j in range(4):
                    box('Rear grab',ALLOY,s*(w/2-.199),b+.021,.383+j*.059,.08,.039,.026,.007)
        # Long tail rails delineate the rear platform in top view.
        body('Return rail',IRON,s*(half-.119),[(b-.518,.131,.694,.801),
            (b-.298,.197,.678,.941),(b+.017,.158,.611,.873)],.007)
        if l!=2:
            face('Thruster',GUN,s*(half-.119),b+.019,.759,.123,.168,.021,False)
            face('Thrust light',TEAM,s*(half-.119),b+.021,.755,.079,.071,.013,False)
        if g is not None:
            platform(code,s,x,g,l)
    part('Hull')
    shell(code,l)
    for station in vectors(code):thrust_unit(*station)
    for key,s,y in transfer(code):hoist(key,w,s,y,l)
    if g is not None:
        for key,s in SIDES:sidearm(code,key,s*x,g,l)
    if code==139:shield(l)

def landing(code,s,k,l):
    w,f,b,*_=FREIGHT[code]
    x=s*(w*.5-.134)
    for tag,y in [('Fore',f+.469),('Aft',b-.321)]:
        marker('Foot'+tag+k,(x,y,0))
        box('Shoe',RUB,x,y,.036,.193,.411,.072,.042 if not l else 0,.007,True)
        if l==2:
            box('Brace',GREY,x,y,.132,.114,.27,.141)
            continue
        box('Sole',IRON,x,y,.081,.199,.369,.067,.033 if not l else 0,.005)
        for d in (-1,1):
            side('Shock',GREY,x,.125,[(y+d*.049,.074),(y+d*.129,.086),
                (y+d*.188,.174),(y+d*.064,.193)],.009)
            if not l:
                dot('Hinge',GOLD,(x+.064*s,y+d*.116,.136),.026,'X',8,s)
                dot('Inner nut',GUN,(x+.065*s,y+d*.116,.136),.012,'X',6,s)
                box('Buffer',DARK,x+s*.021,y+d*.083,.035,.168,.072,.061,.014)
    if not l:
        side('Keel guard',IRON,x,.12,[(f+.552,.129),(b-.392,.129),(b-.528,.088),(f+.679,.088)],.004)

def hoist(key,w,s,y,l):
    half=w*.5
    part('Hull')
    marker('Transfer'+key,(s*half,y,.355))
    # The carriage passes below the wing stub and through the aperture.
    for j in (-1,1):
        box('Roller track',IRON,s*(half-.041),y+j*.259,.499,.091,.058,.643,0 if l else .017,.004)
        if not l:
            label_side('Guide line',ALLOY,s*(half+.006),y+j*.259,.481,.018,.497)
            dot('Track lock',GOLD,(s*(half+.007),y+j*.259,.659),.026,'X',8,s)
    box('Cross head',DARK,s*(half-.104),y,.55,.181,.519,.057,.022,.005)
    box('Shutter well',IRON,s*(half+.05),y,.716,.023,.469,.371,0,.004)
    for t in (-1,1):
        box('Guide shoe',IRON,s*(half-.123),y+t*.146,.481,.241,.047,.057,0 if l else .006,.003)
    # Shutter lifts above the hanging fork before its horizontal travel starts.
    part('Gate'+key)
    x=s*(half+.017)
    box('Shutter',GREY,x,y,.361,.034,.459,.321,0,.006,True)
    if l!=2:
        label_side('Door seal',GUN,x+s*.019,y,.349,.405,.245,.027)
        label_side('Safety',GOLD,x+s*.021,y,.255,.384,.048)
        if not l:
            mark('Arrow',TEAM,[(x+s*.021,y+i,.362+v) for i,v in
                 [(-.119,.065),(.119,.065),(.119,.018),(0,-.064),(-.119,.018)]],(s,0,0))
            for j in range(5):
                mark('Hazard',GUN,[(x+s*.023,y+.071*(j-2)+i,.255+v) for i,v in
                   [(-.027,-.024),(.007,-.024),(.034,.024),(0,.024)]],(s,0,0))
    part('Crane'+key)
    box('Transfer rail',ALLOY,s*.269,y,.469,.244,.314,.058,.025,.005,True)
    if not l:
        box('Winch',IRON,s*.339,y,.438,.09,.252,.069,.021,.004)
        for t in (-1,1):
            box('Arm',GOLD,s*.208,y+t*.117,.476,.349,.044,.05,.012,.005)
            if not l:
                dot('Pin',DARK,(s*.391,y+t*.117,.474),.017,'X',6,s)
    part('Guide'+key)
    for t in (-1,1):
        box('Ram',ALLOY,s*.319,y+t*.084,.358,.054,.059,.23)
    part('Hook'+key)
    marker('HookEnd'+key,(s*.319,y,.21))
    box('Lifting saddle',GOLD,s*.319,y,.252,.108,.352,.069,.021,.006,True)
    for t in (-1,1):
        box('Plunger',IRON,s*.319,y+t*.084,.354,.031,.035,.215)
        if not l:
            box('Fork',ALLOY,s*.286,y+t*.137,.236,.13,.043,.059,.009,.003)
            label_side('Tab',GUN,s*.375,y+t*.091,.25,.05,.045)


def platform(code,s,x,y,l):
    # Keep both the hinge and feed above the head's yaw sweep.
    box('Sponson',IRON,s*(x+.354)*.5,y,.683,x-.19,.184,.182,.043,.007,True)
    if l!=2:
        box('Pylon',WHITE,s*(x+.38)*.5,y,.781,x-.342,.16,.078,.037,.009)
        label_top('Identification',TEAM,s*.719,y,.822,.188,.126,.023)
        if not l:
            for j in (-1,1):dot('Cap',DARK,(s*(x+.021),y+j*.047,.777),.017,n=6)
    disc('Suspension',IRON,(s*x,y,0),[(.461,.091),(.541,.132),(.639,.098)],n=8 if l else 12)

def sidearm(code,key,x,y,l):
    heavy=code==139
    part('Mount'+key)
    disc('Yaw ring',GUN,(x,y,.37),[(.056,.141),(.109,.144),(.139,.118)],n=8 if l else 14)
    marker('Yaw'+key,(x,y,.37))
    for s in (-1,1):
        box('Fork',GREY,x+s*.109,y,.377,.061,.181,.197,0 if l else .023,.011)
        if not l:
            disc('Trunnion',ALLOY,(x,y,.37),[(s*.116,.071),(s*.158,.059)],'X',10)
            dot('Axle',IRON,(x+.16*s,y,.37),.039,'X',8,s)
            dot('Tab',TEAM,(x+.162*s,y,.37),.02,'X',6,s)
    part('Gimbal'+key)
    cover('Mantlet',WHITE,x,y-.021,.37,.149,.276,.144,.025,.006,True)
    if l!=2:
        face('Shroud',GUN,x,y-.161,.368,.118,.121,.024)
        label_top('Tab',TEAM,x,y-.109,.444,.082,.047)
    part('Tube'+key)
    barrel(x,y-.126,.37,.374 if heavy else .281,.044 if heavy else .031,'Muzzle'+key)

def shield(l):
    part('Hull')
    q=(0,-.099,.905)
    marker('Shield',(0,0,.514))
    marker('Emitter',(0,-.099,1.035))
    if l==2:
        disc('Generator',IRON,q,[(-.054,.378),(.089,.33)],n=10)
        dot('Emitter',TEAM,(0,-.099,1),.21,n=8)
    else:
        disc('Dish',[IRON,GUN,ALLOY,IRON,DARK,GUN],q,[(-.068,.345),(.014,.379),
             (.057,.342),(.092,.288),(.084,.217)],n=16)
        for j in range(6):
            rig.space=Matrix.Translation(q)@Matrix.Rotation(j*pi/3,4,'Z')
            deck('Shutter',WHITE,1,[(-.081,.218),(.081,.218),(.111,.316),(.064,.368),
                 (-.064,.368),(-.111,.316)],.102,.056,.005)
            if not l:
                label_top('Index',TEAM,0,.286,.105,.093,.089,.013)
                dot('Anchor',IRON,(0,.345,.105),.016,n=6)
            rig.space=Matrix.Identity(4)
        disc('Generator',GREY,q,[(.073,.212),(.098,.164),(.112,.143)],n=8)
        dot('Core',GUN,(0,-.099,1.019),.128,n=8)
    part('Indicator')
    disc('Shield lamp',ION,q,[(.109,.111),(.126,.088)],n=8)
    if not l:dot('Centre',LED,(0,-.099,1.033),.047,n=6)


def tactical(code):
    # Hand-built silhouettes. Preserve all pivots and sockets, including the moving lifts.
    w,f,b,x,g=FREIGHT[code]
    half=w*.5
    side('Box',DARK,0,.332,[(f,.325),(f+.132,.131),(b-.078,.131),(b,.718),
         (b-.041,.875),(f+.091,.855),(f-.052,.522)])
    # Keep the shutter apertures all the way down to the silhouette mesh.
    box('Shoulders',DARK,0,(f+b)/2,.702,w*.913,b-f,.322)
    for k,s in SIDES:
        stops=sorted(q for _,sign,q in transfer(code) if sign==s)
        intervals=[f+.124]+[v for q in stops for v in (q-.248,q+.248)]+[b-.055]
        for start,end in zip(intervals[::2],intervals[1::2]):
            if end>start:
                box('Side frame',DARK,s*(half*.465+.079),(start+end)/2,.356,half*.93-.158,end-start,.45)
    shell(code,2)
    part('Hull')
    for key,s in SIDES:
        for tag,y in [('Fore',f+.469),('Aft',b-.321)]:
            xx=s*(half-.134)
            marker('Foot'+tag+key,(xx,y,0))
            box('Shoe',IRON,xx,y,.101,.193,.411,.202)
        if code!=129:box('Rail',IRON,s*(half-.119),b-.212,.836,.159,.456,.187)
    for station in vectors(code):thrust_unit(*station)
    for key,s,y in transfer(code):
        part('Hull')
        marker('Transfer'+key,(s*half,y,.355))
        part('Gate'+key)
        box('Gate',GREY,s*(half+.017),y,.361,.034,.459,.321)
        label_side('Chevron',GOLD,s*(half+.035),y,.271,.371,.065)
        part('Crane'+key)
        box('Crane',ALLOY,s*.241,y,.467,.309,.248,.062)
        part('Guide'+key)
        box('Jack',ALLOY,s*.319,y,.358,.052,.154,.23)
        part('Hook'+key)
        marker('HookEnd'+key,(s*.319,y,.21))
        box('Link',DARK,s*.319,y,.361,.046,.081,.203)
        box('Saddle',GOLD,s*.319,y,.252,.097,.353,.069)
    if g is not None:
        for key,s in SIDES:
            part('Hull')
            box('Guard',GREY,s*((x+.394)*.5),g,.651 if code==139 else .716,x-.244,.19,.134)
            box('Collar',GUN,s*x,g,.553,.139,.126,.253)
            part('Mount'+key)
            box('Gimbal',DARK,s*x,g,.402,.271,.18,.182)
            marker('Yaw'+key,(s*x,g,.37))
            part('Gimbal'+key)
            box('Socket',WHITE,s*x,g-.065,.37,.146,.228,.129)
            part('Tube'+key)
            barrel(s*x,g-.126,.37,.374 if code==139 else .281,.044 if code==139 else .031,'Muzzle'+key)
    if code==139:
        part('Hull')
        marker('Shield',(0,0,.514))
        marker('Emitter',(0,-.099,1.035))
        disc('Emitter',WHITE,(0,-.099,0),[(.895,.338),(1.004,.289)],n=8)
        dot('Band',DARK,(0,-.099,1.008),.216,n=8)
        part('Indicator')
        dot('On',ION,(0,-.099,1.018),.165,n=8)


def shell(code,l):
    part('Hull')
    w,f,b,_,_=FREIGHT[code]
    if code==129:shuttle(w,f,b,l)
    elif code==133:tactical_lift(w,f,b,l)
    else:carrier(w,f,b,l)

def shuttle(w,f,b,l):
    # Short commuter, tapered cabin and a single external utility pack on top.
    if l==2:
        spar('Tub',WHITE,0,[(-1.318,.366,.311,.522),(-.792,.793,.18,.831),(-.389,.736,.181,.875)])
        face('Light',ION,0,-1.32,.415,.291,.043)
        pane(0,-1.136,.652,.504,.672,.314)
        box('Pack',GREY,0,.371,.942,.521,.709,.197)
        label_top('Identification',TEAM,0,.367,1.042,.363,.147)
        for k,s in SIDES:
            deck('Shoulder',WHITE,s,[(.249,-.661),(.811,-.169),(.811,.196),(.656,.166),(.271,-.21)],.819,.261)
            short_fin(s,.27,.646,.821,.467,.244,41)
        return
    body('Landing tub',GREY,0,[(-1.317,.336,.307,.485),(-.993,.672,.174,.643),
        (-.618,.776,.181,.717),(-.476,.658,.212,.708)],.011)
    body('Shoulder fairing',WHITE,0,[(-1.309,.367,.381,.532),(-1.044,.639,.471,.708),
        (-.738,.819,.537,.851),(-.302,.754,.531,.902),(.023,.603,.654,.871)],.007)
    sight(0,-1.335,.425,.349,.133,twin=False)
    pane(0,-1.136,.652,.504,.672,.314)
    box('Freight collar',DARK,0,.376,.881,.618,.836,.102,.061 if l!=2 else 0,.008)
    box('Utility pack',GREY,0,.371,.948,.487,.698,.151,.064 if l!=2 else 0,.009,True)
    if l!=2:
        badge(0,-1.296,.54,-1.156,.636,.196)
        box('Service tile',WHITE,0,.361,1.031,.413,.527,.042,.044,.006)
        label_top('Cargo ID',DARK,0,.344,1.053,.319,.248,.036)
        badge(0,.238,1.054,.448,1.054,.258)
        for j in (-1,1):
            label_top('Key',GOLD,0,.344+j*.175,1.054,.188,.037)
            box('Rail',IRON,j*.28,.38,.953,.075,.647,.119,.018,.005)
            label_top('Status',TEAM,j*.28,.378,1.015,.024,.357)
    for k,s in SIDES:
        # Forward root passes ahead of the loading hatch, leaves the carriage clear.
        deck('Swept beam',IRON,s,[(.232,-.678),(.79,-.219),(.814,-.082),(.814,.212),
            (.658,.187),(.546,-.136),(.28,-.223)],.78,.231,.008)
        deck('Foil',WHITE,s,[(.268,-.614),(.791,-.186),(.791,.167),(.663,.116),
            (.482,-.194),(.253,-.241)],.826,.113,.009)
        wing_id(s,.506,.7,lambda x:.841*x-.789,lambda x:1.61*x-1.011,.826)
        if l!=2:
            body('Door sill lights',IRON,s*.307,[(-1.094,.068,.472,.574),
                (-.893,.168,.361,.62),(-.592,.178,.397,.681)])
            face('Low markers',LED,s*.306,-1.096,.528,.053,.031)
            for j in (-1,1):
                label_side('Handhold',GOLD,s*.4,-.772+j*.064,.449,.077,.026)
            rail(s,.334,-.493,.705,-.163,.016,.829,ALLOY)
        short_fin(s,.27,.646,.836,.467,.244,41)
        if not l:
            for i in (0,1,2):
                label_top('Oil check',GUN,s*.723,.033-i*.048,.83,.083,.017)

def tactical_lift(w,f,b,l):
    # Split flight deck and a staggered pair of pylons, the aft wing has much longer span.
    body('Forward landing sill',DARK,0,[(-1.429,.522,.326,.552),(-1.211,.813,.179,.577),
        (-.796,.911,.173,.618),(-.646,.825,.178,.61)],.009)
    body('Arrow cheek',WHITE,0,[(-1.467,.483,.479,.633),(-1.284,.776,.348,.703),
        (-.927,.902,.481,.813),(-.594,.816,.675,.888)],.008)
    sight(.085,-1.503,.534,.342,.17,twin=True)
    # Offset cabin with a starboard landing instrument block inside a metal rail.
    body('Cab pressure cell',GREY,-.104,[(-1.335,.369,.528,.698),(-.904,.598,.671,.87),
        (-.477,.602,.722,.947),(-.182,.314,.742,.875)],.009)
    pane(-.13,-1.264,.725,.452,.687,.269)
    box('Side rack',IRON,.296,-.643,.851,.213,.874,.192,.041 if l!=2 else 0,.009)
    box('Cargo enclosure',GREY,0,.176,.88,.664,.701,.213,.051 if l!=2 else 0,.009,True)
    box('Rear gantry',DARK,0,.775,.91,.712,.404,.254,.033 if l!=2 else 0,.009)
    if l!=2:
        for j in (0,1):
            y=-.861+j*.388
            box('Landing circuits',WHITE,.296,y,.948,.184,.341,.081,.032,.006)
            label_top('Circuit ID',TEAM,.296,y,.991,.073,.251,.021)
            bolts(.296,y,.99,.141,.27,.011)
        badge(-.146,-1.445,.648,-1.31,.695,.142)
        for j in (0,1):
            box('Hatch',WHITE,0,.007+j*.338,.996,.613,.306,.063,.036,.007)
            label_top('Handling rails',GUN,0,.012+j*.338,1.029,.436,.186,.027)
            label_top('Tray',ALLOY,0,.012+j*.338,1.03,.368,.115,.019)
            for a in (-1,1):label_top('Stop',GOLD,.141*a,.012+j*.338,1.031,.028,.111)
        spine(0,.749,1.039,.497,.351,3)
    for k,s in SIDES:
        deck('Fore arm',IRON,s,[(.286,-1.077),(.634,-1.024),(.634,-.654),
             (.305,-.477)],.837,.228,.009)
        if l!=2:
            box('Fore plate',WHITE,s*.489,-.826,.855,.238,.358,.111,.04,.006)
            wrap(s*.49,-.839,.911,.216,.169,.038)
        # The shoulder above the door is a bridge with a recessed lower edge.
        deck('Upper arch',DARK,s,[(.231,.018),(.604,.046),(.97,.429),
            (.986,.972),(.649,1.13),(.256,1.01)],1.003,.119,.009)
        deck('Wing column',IRON,s,[(.621,.203),(.961,.508),(1.013,.513),
            (1.013,.898),(.724,1.019),(.616,1.004)],.956,.26,.009)
        deck('Canard shield',WHITE,s,[(.399,.145),(.594,.174),(.953,.56),
            (.945,.963),(.674,1.069),(.411,.971)],1.047,.109,.009)
        wing_id(s,.631,.815,lambda x:1.077*x-.393,lambda x:1.111-.217*x,1.047)
        if l!=2:
            rail(s,.452,.258,.453,.854,.032,1.051,IRON)
            box('Cab rail',DARK,s*.39,-.139,.715,.142,.37,.267,.029,.007)
            label_top('Bar',GOLD,s*.402,-.143,.851,.073,.091)
            for j in range(3):
                rail(s,.526,.471+j*.096,.609,.53+j*.096,.035,1.049,DARK)
        short_fin(s,.649,.67,1.037,.582,.29,14)


def carrier(w,f,b,l):
    # A heavy lift barge. Fore and aft bridge girders reach beyond a recessed pair of centre drives.
    if l==2:
        side('Landing prow',GREY,0,1.001,[(-1.815,.324),(-1.639,.183),(-1.154,.185),
             (-1.152,.877),(-1.692,.877),(-1.815,.62)])
        side('Bridge',RUB,0,1.133,[(-1.75,.664),(-1.153,.665),(-1.167,.991),(-1.66,.991)])
        box('Cap',WHITE,0,-1.378,1.017,1.148,.618,.136)
        face('Visor',ION,0,-1.818,.505,.644,.083)
        label_top('Crown',TEAM,0,-1.35,1.088,.603,.141)
        for k,s in SIDES:
            box('Spine',GREY,s*.609,.131,.958,.25,2.543,.123)
            for v,u in [(-1.126,1.123),(.071,.822),(1.181,1.077)]:
                box('Beam',WHITE,s*(u+.577)*.5,v,.812,u-.577,.414,.192)
                label_top('Index',TEAM,s*(u-.178),v,.911,.154,.223)
        return
    plate('Lower ram',IRON,0,[(.149,.851,-1.576,-.957,.129),(.318,1.081,-1.823,-.919,.152),
         (.65,1.154,-1.759,-.832,.175)],.013,True)
    plate('Broad prow',WHITE,0,[(.433,1.168,-1.882,-.846,.159),(.647,1.271,-1.827,-.85,.168),
         (.718,1.219,-1.718,-.829,.178)],.012,True)
    sight(0,-1.894,.487,.688,.155,twin=False)
    plate('Command bridge',GUN,0,[(.664,1.212,-1.741,-.845,.144),(.973,1.069,-1.584,-.91,.117)],.012,True)
    plate('Cast roof',GREY,0,[(.938,1.195,-1.64,-.857,.149),(1.061,1.092,-1.603,-.959,.119)],.009,True)
    box('Deck shelter',WHITE,0,-1.274,1.075,.571,.577,.092,.082,.006,True)
    label_top('Bridge number',GUN,0,-1.303,1.122,.378,.334,.044)
    badge(0,-1.457,1.123,-1.14,1.123,.302)
    box('Emitter plinth',ALLOY,0,-.101,.833,.874,.868,.107,.104,.008)
    for y in [-.685,.533,.955,1.301]:
        box('Interlock',DARK,0,y,.841,.681,.339,.156,.05,.007)
        if y in (-.685,1.301):
            slotted(0,y,.921,.393,.243,4)
        else:
            box('Centre spine',GREY,0,y,.904,.572,.314,.163,.041,.009)
            label_top('Seal',GUN,0,y,.989,.467,.135,.02)
            label_top('Power rail',TEAM,0,y,.991,.312,.055,.012)
    for k,s in SIDES:
        for mat,a,bv,t in [(RUB,.063,.922,.006),(DARK,.168,.805,.009),(TEAM,.236,.339,.013)]:
            mark('Panoramic screen',mat,[(s*(x-.05*j),-1.741+.157*j-t,.664+.309*j)
                for x,j in [(.074,a),(.43,a),(.43,bv),(.074,bv)]],(0,-1,1))
        box('Corner hardpoint',GUN,s*.475,-1.714,.501,.193,.266,.172,.042,.009)
        face('Flood lamp',LED,s*.475,-1.849,.514,.12,.047,.011)
        box('Running light',TAIL,s*.628,-1.387,.561,.049,.211,.064,.015,.004)
        box('Roof guards',WHITE,s*.412,-1.251,1.056,.193,.59,.12,.041,.009)
        wrap(s*.412,-1.234,1.117,.181,.286,.055)
        # Full-length raised box girders leave the four sliding shutters underneath.
        box('Box girder',DARK,s*.596,.042,.934,.264,2.607,.139,.046,.009)
        box('Deck rail',ALLOY,s*.595,.062,1.018,.181,2.356,.068,.044,.007)
        label_top('Longitudinal link',GUN,s*.595,.057,1.054,.104,2.251,.037)
        label_top('Powered bus',TEAM,s*.595,.068,1.056,.048,2.112,.016)
        for j,y in enumerate([-1.126,.071,1.181]):
            ext=[1.119,.831,1.095][j]
            length=[.586,.489,.632][j]
            y0=y-length*.5
            bottom=.658 if j==0 else .674
            root=.378 if not j else .591
            box('Cross member',IRON,s*(root+ext)*.5,y,bottom+.118,
                ext-root,length,.236,.051,.008)
            box('Box cover',WHITE,s*(root+ext)*.5,y,bottom+.24,
                ext-root-.017,length-.046,.141,.04,.009)
            if j==1:
                # A high mounting shelf connects the centre pivot to the side beam.
                label_top('Index light',GOLD,s*.77,y,.988,.06,.233)
            else:
                wrap(s*(ext-.16),y,bottom+.312,.269,.226,.094)
                if not l:
                    for i in [-1,1]:
                        label_top('Handhold',DARK,s*(ext-.163),y+i*length*.294,bottom+.314,.153,.034,.009)
                        dot('Lock',GOLD,(s*(ext-.059),y+i*length*.291,bottom+.316),.015,n=8)
            if not l:
                box('Index stop',GUN,s*.595,y,1.037,.209,.134,.092,.018,.003)
                label_top('Stop',GOLD,s*.595,y,1.086,.111,.062,.011)
        # Two small, recessed radiator banks between the central shoulder rails.
        for y in (-.61,.655):
            box('Pulse bank',DARK,s*.391,y,.947,.168,.498,.141,.03,.009)
            slotted(s*.391,y,1.019,.118,.379,6)
        if not l:
            for y in (.192,.33,.465):
                label_top('Row',SILVER,s*.611,y,1.058,.131,.02)
            for j in (0,1,2,3):
                face('Bridge sill',IRON,s*(.103+.071*j),-1.834,.614,.045,.022)
            bolts(s*.406,-1.238,1.118,.122,.437,.014)
            label_side('Bridge badge',GUN,s*.603,-1.263,.853,.407,.144,.022)
            stencil(139,s*.608,-1.254,.854,.092)

