"""114 Cutter. Compact single gun escort, low optical mast, twin waterjets."""
from yard import Vessel,rect,build
def cutter():
    v=Vessel(114,'v01','Cutter',.9,1.4,.4)
    box,drum,plate,plates=v.box,v.drum,v.plate,v.plates
    def outline(f,b,s=1):
        half=[(.031,f),(.22*s,f-.257),(.387*s,.944),(.407*s,.59),(.407*s,-.57),(.37*s,b+.095),(.295*s,b)]
        return half+[(-x,z) for x,z in half[::-1]]
    plates('Hull.Keel','Gunmetal',[(-.4,outline(1.38,-1.33,.36)),(-.27,outline(1.54,-1.48,.74)),(-.05,outline(1.64,-1.54,.92)),(.07,outline(1.68,-1.55,1.0))])
    plates('Hull.Belt','Mechanism',[(.046,outline(1.67,-1.54,.985)),(.108,outline(1.71,-1.565,1.03)),(.193,outline(1.735,-1.565,1.01)),(.255,outline(1.75,-1.545,.946))])
    plates('Hull.Deck','Steel',[(.25,outline(1.743,-1.537,.942)),(.277,outline(1.72,-1.529,.9))])
    plates('Hull.Boot','Ink',[(-.035,outline(1.66,-1.55,.96)),(.013,outline(1.685,-1.559,.995))])
    # Crown plate and foredeck. Side strakes narrow into the stem.
    prow=[(.028,1.748),(.213,1.475),(.384,.95),(.374,.537),(.241,.633),(.202,1.024),(.123,1.24),(.025,1.337)]
    for s,side in [(-1,'R'),(1,'L')]:
        def mirror(arr):return [(s*x,z) for x,z in arr]
        for j in range(len(prow)//2-1):
            a,b,c,d=prow[j],prow[j+1],prow[-j-2],prow[-j-1]
            plates('Hull.Prow','Armor',[(.133,mirror([(x*.985,z-.037) for x,z in [a,b,c,d]])),(.294,mirror([a,b,c,d]))])
        box('Hull.Shield','Ceramic',s*.361,.22,.263,.159,.19,.71,.049,.015)
        for z in [.37,.515]:
            box('Hull.Bands','Seat',s*.362,.225,z,.162,.187,.108,.01,.006)
        box('Hull.Bands','Seat',s*.411,.115,-.294,.017,.048,1.372,.005)
        box('Hull.Skirt','Gunmetal',s*.37,.206,-.426,.151,.179,.658,.035,.012)
        box('Hull.Skirt','Armor',s*.367,.295,-.402,.141,.067,.58,.022,.009)
        for z in [-.48,-.424,-.368,-.312]:
            box('Hull.Intakes','Ink',s*.368,.329,z,.101,.006,.029,.006)
        box('Hull.Rails','Alloy',s*.318,.221,-1.109,.16,.157,.63,.045,.014)
        box('Hull.Rails','Seat',s*.316,.300,-1.189,.111,.006,.213,.016)
        box('Hull.Cleats','Warning',s*.36,.309,-1.344,.043,.02,.104,.006)
        box('Hull.Lamps','Lamp',s*.338,.30,.74,.027,.017,.153,.008)
        # Side-firing submerged tubes and ducted propulsors
        for z in [-.282,-.105]:
            drum('Hull.Tubes','Steel',s*.353,-.094,z,.081,.068,10,'x')
            drum('Hull.Tubes','Ink',s*.389,-.094,z,.059,.012,10,'x')
        v.marker('ASW.'+side,'Hull',(s*.398,-.094,-.105),(s,0,0))
        x=s*.224
        drum('Hull.Duct','Alloy',x,-.107,-1.497,.141,.265,12,'z',.15)
        drum('Hull.Duct','Gunmetal',x,-.107,-1.631,.137,.045,12,'z')
        drum('Hull.Duct','Ink',x,-.107,-1.656,.114,.013,12,'z')
        v.group('Jet'+side,'Hull',(x,-.107,-1.664),'Z',[-360,360],s*160)
        drum('Jet'+side,'Steel',x,-.107,-1.676,.045,.05,10,'z')
        for dx,dy in [(.18,.024),(.024,.18)]:
            box('Jet'+side,'Steel',x,-.107,-1.672,dx,dy,.012,.006)
        v.marker('Wake.'+side,'Hull',(x,-.107,-1.71),(0,0,-1))
        box('Hull.Transom','Beacon',s*.273,.141,-1.569,.084,.029,.015,.004)
    # Low, reverse-raked bridge with a continuous smoked window band.
    def tower(m,levels):
        plates('Hull.Bridge',m,[(h,rect(0,z,w,d,c)) for h,z,w,d,c in levels])
    tower('Gunmetal',[(.264,-.009,.608,.896,.1),(.469,-.034,.52,.73,.096)])
    tower('Armor',[(.345,.014,.585,.769,.115),(.53,.003,.466,.574,.103)])
    tower('Glass',[(.508,.008,.459,.559,.095),(.627,.034,.539,.618,.111)])
    tower('Ceramic',[(.626,.034,.569,.654,.12),(.656,.034,.579,.653,.12),(.694,.023,.495,.56,.094)])
    for s in [-1,1]:
        box('Hull.Bridge','Gunmetal',s*.132,.582,.315,.017,.133,.065,.006)
        box('Hull.Bridge','Gunmetal',s*.244,.573,.043,.054,.126,.023,.004)
        box('Hull.Bridge','Seat',s*.178,.695,.061,.063,.007,.298,.012)
        box('Hull.Bridge','SeatLight',s*.202,.448,.314,.054,.024,.026,.006)
        # Paired aft-sloping exhaust trunks integrated with engine vents
        x=s*.171
        plates('Hull.Funnels','Alloy',[(.271,rect(x,-.576,.192,.446,.049)),(.526,rect(x,-.638,.161,.304,.036))])
        box('Hull.Funnels','Gunmetal',x,.527,-.638,.153,.047,.289,.032,.008)
        for i in range(5):
            box('Hull.Louvres','Steel',x,.555,-.734+.049*i,.116,.013,.02,.006)
        box('Hull.Funnels','Warning',x,.554,-.517,.094,.008,.023,.003)
    box('Hull.Mast','Gunmetal',0,.734,-.085,.201,.091,.235,.031,.009)
    plates('Hull.Mast','Alloy',[(.76,rect(0,-.089,.158,.156,.03)),(.88,rect(0,-.113,.103,.093,.02))])
    box('Hull.Mast','Gunmetal',0,.886,-.103,.238,.063,.102,.023,.008)
    box('Hull.Mast','Lamp',0,.89,-.05,.139,.027,.009,.003)
    drum('Hull.Mast','Steel',0,.95,-.114,.011,.082,8)
    drum('Hull.Mast','Beacon',0,.99,-.114,.018,.02,8)
    # Single 360-degree turret with coaxial sleeves and recoil track.
    main=.936
    drum('Hull.Race','Ink',0,.3,main,.234,.058,16)
    drum('Hull.Race','Alloy',0,.333,main,.216,.039,16)
    v.group('Main','Hull',(0,.352,main),'Y',[-180,180],56)
    v.group('Slide','Main',(0,.46,main+.077),'X',[-22,0],-12)
    v.group('Barrel','Slide',(0,.46,main+.077),'linearZ',[-.055,0],-.034)
    box('Main.Housing','Gunmetal',0,.437,main-.033,.36,.182,.409,.062,.019)
    for s in [-1,1]:
        x=s*.149
        plates('Main.Cheek','Ceramic',[(.367,rect(x,main,.116,.422,.047)),(.495,rect(x,main-.022,.127,.371,.042)),(.546,rect(x,main-.047,.089,.306,.035))])
        box('Main.Bands','Seat',x,.546,main-.051,.065,.006,.189,.011)
        drum('Main.Trunnion','Steel',s*.209,.452,main+.077,.051,.019,10,'x')
        drum('Main.Pin','Warning',s*.222,.452,main+.077,.031,.012,10,'x')
    box('Main.Head','Armor',0,.538,main-.099,.163,.037,.175,.031,.007)
    box('Main.Head','Lamp',0,.538,main-.008,.098,.017,.01,.003)
    drum('Slide','Mechanism',0,.46,main+.112,.077,.198,10,'z')
    for m,z,length,rad in [('Steel',.259,.144,.058),('Gunmetal',.425,.271,.036),('Seat',.529,.03,.044),('Mechanism',.59,.097,.052),('Ink',.641,.008,.032)]:
        drum('Barrel',m,0,.46,main+z,rad,length,10,'z')
    v.marker('Muzzle','Barrel',(0,.46,main+.645))
    # Twin AA on its own raised ring, facing astern.
    z=-1.113
    drum('Hull.Race','Gunmetal',0,.314,z,.167,.105)
    v.group('AA','Hull',(0,.362,z),'Y',[-180,180],-72)
    v.group('AAElev','AA',(0,.455,z-.021),'X',[0,72],36)
    box('AA','Armor',0,.428,z+.027,.269,.145,.21,.04,.014)
    box('AA','Seat',0,.503,z+.029,.148,.012,.058,.009)
    for s in (-1,1):
        drum('AAElev','Mechanism',s*.066,.455,z-.119,.032,.143,8,'z')
        drum('AAElev','Ink',s*.066,.455,z-.248,.019,.185,8,'z')
        v.marker('AA.'+('L' if s==1 else 'R'),'AAElev',(s*.066,.455,z-.341),(0,0,-1))
    box('Hull.Hatch','Gunmetal',0,.29,-1.421,.312,.038,.162,.035,.008)
    for x in [-.08,0,.08]:
        box('Hull.Hatch','Steel',x,.308,-1.421,.051,.011,.11,.008)
    plate('Hull.Sigil','Stencil',[(-.075,1.345),(0,1.553),(.075,1.345)],.295,.005)
    v.marker('Waterline','Hull',(0,0,0))
    return v
if __name__=='__main__':build(cutter())
