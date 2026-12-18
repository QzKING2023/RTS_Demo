"""160/161. A diagonal spine above two prismatic shoulders, with a low stepped foundation."""
from castings import *

def dimensions(t):
    return (.585,.102,1.036,39,1.207) if t==2 else (.61,.146,1.105,46,1.374)

def pivots(t):
    z,y,h,_,_=dimensions(t)
    return ROOTS+[('Crown','Upper',(0,0,z)),('Spine','Crown',(0,y,h)),
                  ('Beacon','Spine',(0,y,h))]

def build(code,t,l):
    z,y,h,a,d=dimensions(t)
    big=t==3
    n=[32,16,10][l]
    plinth(code,l,t)
    part('Upper')
    plate('Sunken deck',[DARK,GREY,GUN,DARK],0,[
          (.232,1.82,-.91,.91,.265),(.339,1.82,-.91,.91,.265),
          (.443,1.592,-.796,.796,.24)],.016,True)
    for s in SIGNS:
        for k in SIGNS:
            x,v=s*.704,k*.671
            if l!=2:
                box('Corner seal',GUN,x,v,.344,.486,.535,.184,.109,.012)
            plate('Corner crest',WHITE,0,[(.363,.467,v-.244,v+.244,.098,x),
                  (.461,.467,v-.244,v+.244,.098,x),(.534,.384,v-.204,v+.204,.067,x)],.014,True)
            if big:
                if k<0:
                    stripes(x,v+.071,.534,.231,.226)
                    if l!=2:
                        label_top('Brow',IRON,x,v-.116,.537,.274,.095,.021)
                        hazard(x,v-.116,.54,.226,.052,5,True)
                else:
                    if l!=2: impeller(x,v,.539,.171,9,s>0)
                    else: dot('Port',GUN,(x,v,.537),.159,n=8)
            else: stripes(x,v,.534,.231,.384)
            if l==0:
                rivets(x,v,.534,.319,.272,.012)
                face('Recess',RUB,x,k*.918,.406,.221,.07,.015,k<0)
                face('Status strip',SILVER,x,k*.921,.407,.151,.019,.005,k<0)
        if l!=2:
            box('Saddle',IRON,s*.842,0,.359,.217,.781,.211,.055,.013)
            coolant(s*.844,0,.46,.195,.62,.044,9)
            label_side('Seal',GUN,s*.953,0,.367,.526,.114,.019)
            label_side('Ribbon',TEAM,s*.956,0,.365,.404,.052,.012)
    if l!=2:
        for k in SIGNS:
            box('Apron',GUN,0,k*.851,.366,.779,.172,.108,.029,.008)
            hazard(0,k*.854,.423,.503,.074,7,True)
            for s in SIGNS:dot('Index',SILVER,(s*.314,.855*k,.424),.023,n=6)
    bearings(z,.73,.656)
    marker('Deck',(0,0,z))
    part('Crown')
    disc('Rotunda',[GUN,IRON,DARK,GUN,GREY],(0,0,z),[(0,.622),(.055,.635),(.121,.61),(.155,.568)],n=n)
    if l!=2:
        disc('Seat ribbon',TEAM,(0,0,z),[(.039,.64),(.068,.634)],n=n)
        for i in range(8):
            local((0,0,z),45*i,'Z')
            box('Cut',IRON,0,-.632,.061,.091,.029,.06,.008,.004)
        local((0,0,0))
    for s in SIGNS:
        x=.44*s
        top=h+.162
        plate('Arch',[IRON,DARK,GUN,DARK],x,[(z+.098,.361,-.426,.358,.072),
            (h-.014,.311,-.292,.389,.057),(top,.287,-.122,.339,.056)],.014,True)
        plate('Sloped cheek',[GREY,WHITE,GREY,WHITE],x,[(z+.209,.379,-.468,.403,.077),
            (h-.055,.379,-.443,.419,.071),(top+.019,.312,-.154,.359,.055)],.017,True)
        rake(x,-.429,h-.044,-.17,top+.007,.207)
        stripes(x,.006,top+.019,.207,.292)
        slits(x,.223,top+.02,.169,.103,3)
        if l!=2:
            cover('Seat lip',GUN,x,-.463,z+.243,.236,.066,.099,.018,.008)
            face('Running bar',SILVER,x,-.499,z+.243,.135,.028,.006)
        dial(s*.627,y,h-.018,.164)
        if not l:
            warning(s*.632,-.263,h-.103,3,.045)
            label_side('Side recess',IRON,s*.633,.301,h-.122,.135,.094,.019)
        if big:
            # A second, higher pair of fins behind the low primary shoulders.
            plate('Fin root',[IRON,GREY,GUN,DARK],s*.384,[(z+.097,.31,.196,.528,.059),
                (h-.02,.31,.282,.67,.06),(h+.281,.284,.325,.621,.047)],.017,True)
            plate('Fin',WHITE,s*.384,[(h+.173,.337,.278,.663,.047),
                (h+.314,.337,.302,.663,.047),(h+.402,.278,.393,.618,.039)],.013,True)
            stripes(s*.384,.502,h+.402,.168,.198)
            rake(s*.384,.31,h+.322,.389,h+.398,.168)
            if l!=2:
                label_side('Accent',GUN,s*.555,.487,h+.237,.184,.039)
                face('Panel',IRON,s*.384,.666,h+.251,.19,.093,.014,False)
                for i in range(3):
                    face('Tab',GOLD,s*.384+(i-1)*.051,.669,h+.251,.027,.052,front=False)
                for i in range(3):
                    box('Fin spine',DARK,s*(.31+.069*i),.655,h+.064,.042,.049,.188,.009,.005)
            # The lower cheek makes the profile legible from the tactical camera.
            plate('Outboard keel',[GUN,ALLOY,IRON,ALLOY],.663*s,[(z+.143,.25,-.344,.157,.058),
                   (h-.122,.25,-.433,.175,.059),(h-.064,.221,-.317,.15,.049)],.012,True)
            if l!=2:
                stripes(s*.714,-.154,h-.064,.105,.28)
                label_side('End clasp',GUN,s*.791,-.133,h-.202,.363,.108,.027)
                warning(s*.794,-.145,h-.202,4,.052)
    if l!=2:
        box('Bridge',IRON,0,.485,z+.165,.61,.186,.101,.042,.009)
        label_top('Maker panel',GREY,0,.491,z+.219,.394,.146,.022)
        badge(0,.42,z+.219,.558,z+.219,.283)
    part('Spine')
    local((0,y,h),-a)
    cover('Cowl',GREY,0,-.096,0,.434 if big else .441,.461,.405,.074,.014,True)
    cover('Back cap',IRON,0,.144,0,.441 if big else .459,.098,.331,.057,.012)
    box('Dorsal inset',GUN,0,-.058,.21,.298,.314,.027,.036,.007)
    pips(t,0,.032,.225,.227,.105)
    if not l:
        slits(0,-.102,.224,.214,.139,4,ALLOY)
    for s in SIGNS:
        disc('Boss',IRON,(0,0,0),[(s*.212,.143),(s*.295,.143)],'X',12 if not l else 8)
    cover('Facet',GUN,0,-d*.5,0,.213,d-.268,.208,.041,.012,True)
    cover('Wide bevel',DARK,0,-.36,0,.302,.373,.286,.051,.012,True)
    for s in SIGNS:
        cover('Edge',ALLOY,s*.128,-.61,.016,.061,.721,.159,.019,.005)
        if l!=2: label_side('Shoulder stripe',TEAM,s*.161,-.686,.015,.469,.049,.012)
        if big:
            cover('Twin blade',GREY,s*.151,-.733,-.026,.094,.785,.231,.019,.009,True)
            cover('Crest ridge',WHITE,s*.158,-.753,.088,.087,.663,.076,.018,.006)
            label_top('Paint',TEAM,s*.158,-.767,.128,.053,.537)
            if l!=2:
                label_side('Insert',GUN,s*.201,-.77,-.012,.605,.118,.019)
                for i in range(3):
                    label_side('Brick',ALLOY,s*.203,-.77+.196*(i-1),-.012,.152,.068,.014)
                cover('Tip',IRON,s*.151,-1.107,-.026,.1,.078,.212,.029,.007)
    if l!=2:
        for v in (-.324,-.433):
            cover('Step',IRON,0,v,0,.332,.047,.314,.068,.006)
        label_top('White spine',SILVER,0,-.769,.107,.097,.423)
    cover('Lantern',DARK,0,-d+.112,0,.27,.224,.266,.053,.012,True)
    cover('Band',ALLOY,0,-d+.165,0,.287,.059,.275,.052,.006)
    face('Dark glass',RUB,0,-d-.002,0,.216,.213,.047)
    if l!=2:
        face('Frame',GOLD,0,-d-.004,0,.153,.145,.034)
        face('Glass',GUN,0,-d-.006,0,.121,.114,.026)
        label_top('Line',SILVER,0,-d+.068,.136,.113,.053,.008)
    marker('Crest',(0,-d-.012,0))
    part('Beacon')
    local((0,y,h),-a)
    face('Pulse',TAIL,0,-d-.009,0,.096,.077,.019)
    label_top('Lit inset',ION,0,-.258,.207,.196,.054,.012)
    marker('Glow',(0,-.258,.209))
