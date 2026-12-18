"""T2 carrier 143 and T3 carrier 144. Runway and off-deck fittings are independent named parts."""
from naval import *
def flightdeck(v,port,star,fwd,aft,h,t3):
    box=v.box
    # Port landing area is kept clear right to the stern. The island sits on a separate starboard shelf.
    outline=[(-star+.286,-aft),(-star,-aft+.547),(-star,fwd*.387),(-star+.113,fwd*.68),
             (-star+.493,fwd-.416),(-star+.902,fwd),(.919 if not t3 else 1.22,fwd),
             (port-.102,fwd-.287),(port,fwd*.55),(port,-aft+.443),(port-.119,-aft+.14),(port-.361,-aft)]
    def rim(f):return [(x*f,z*(1-(1-f)*.34)) for x,z in outline]
    for m,steps in [('Gunmetal',[(-.284,.671),(-.193,.833),(-.113,.997)]),
                    ('Alloy',[(-.151,.959),(-.099,1),(-.044,1)]),
                    ('Steel',[(-.045,.997),(-.024,.987)]),
                    ('Mechanism',[(-.024,.967),(0,.961)])]:
        v.plates('Hull.FlightDeck',m,[(h+y,rim(f)) for y,f in steps])
    for s,side in SIDES:
        w=port if s==1 else star
        # Truss lines, intake bays and hanging edge walkways, all below the work surface.
        for j in range(6):
            z=(-.64+j*.223)*aft
            if s<0 and z>-.52:continue
            v.plates('Hull.Underframe','Steel',[(h-.34,rect(s*w*.57,z,.194,.129,.022)),(h-.134,rect(s*w*.824,z,.364,.158,.022))])
        for j in range(3):
            z=-.529*aft-.234+j*.235
            box('Hull.Fascia','Ink',s*(w-.007),h-.121,z,.056,.098,.188,.012)
            for r in range(3):box('Hull.Fascia','Alloy',s*(w+.025),h-.121,z+(r-1)*.048,.013,.076,.021)
        for j in range(2):
            z=.251*fwd-.515+j*.293
            box('Hull.Fascia','Seat',s*w,h-.09,z,.028,.089,.183,.01)
        for i in range(9):
            z=(-.751+i*.141)*aft
            box('Hull.Perimeter','Lamp',s*(w-.04),h+.002,z,.041,.007,.102,.011)
        z=-aft*.794
        for k in range(3):
            box('Hull.AftMark','Stencil',s*(w-.378-.095*k),h+.002,z,.048,.004,.231,.007)
    for a,b in zip(outline,outline[1:]+outline[:1]):
        angled(v,'Hull.Gutter','Ceramic',(a[0]*.936,h+.001,a[1]*.971),(b[0]*.936,h+.001,b[1]*.971),.023)
    lane=.25 if not t3 else .19
    wide=1.15 if not t3 else 1.045
    v.spec.update(deckY=h,track=lane,heavyTrack=wide,flightOutline=outline)
    v.marker('Approach','Hull',(lane,h,-aft+.16))
    v.marker('Launch','Hull',(lane,h,fwd-.127))
    v.marker('Stop','Hull',(lane,h,-aft*.441))
    v.marker('WideStop','Hull',(wide,h,-aft*.441))
    # Single optic centreline on 143. Paired launch guides and a broad work rectangle on 144.
    width=.664 if not t3 else .837
    for x in ([lane] if not t3 else [lane-.345,lane+.345]):
        z=(fwd-aft)*.5
        box('Hull.Catapult','Gunmetal',x,h+.002,z,.124,.005,aft+fwd-.865,.031)
        box('Hull.Catapult','SeatLight',x,h+.005,z,.035,.004,aft+fwd-.962,.009)
        for t in range(3):
            for s,_ in SIDES:
                zz=fwd-.876-.168*t
                angled(v,'Hull.Launch','Stencil',(x+s*.144,h+.007,zz-.113),(x,h+.007,zz),.041)
    for s,side in SIDES:
        x=lane+s*width
        z=(fwd-aft)*.5
        box('Hull.Lane','Alloy',x,h+.0015,z,.031,.004,aft+fwd-1.204,.007)
        for i in range(11 if not t3 else 14):
            zz=-aft*.787+.539*i
            box('Hull.Lane','Stencil',x+s*.066,h+.002,zz,.047,.004,.264,.013)
        # Landing marks and edge thresholds.
        for i in range(5):
            box('Hull.Touchdown','Stencil',lane+s*(.138+i*.098),h+.002,-aft+.37,.061,.004,.346,.004)
        for zz in [-aft+.947,-aft+1.132,-aft+1.317]:
            box('Hull.Wires','Ink',lane+s*width*.555,h+.004,zz,width-.042,.006,.035,.007)
        for i in (-1,1):
            zz=-aft*.435+i*.657
            box('Hull.WorkPad','Warning',x-s*.163,h+.004,zz,.284,.006,.048,.01)
            box('Hull.WorkPad','Warning',x-s*.045,h+.004,zz-i*.133,.048,.006,.275,.01)
        for zz in (-aft*.441,0,fwd*.408):
            box('Hull.Crossing','Stencil',x,h+.005,zz,.271,.008,.049,.009)
    # Side lift and separate anti-skid apron. Low-contrast stencils keep the runway dominant.
    x=-star+.421;z=-aft*.339
    cover(v,'Hull.Lift',x,h,z,.569 if not t3 else .738,1.328 if not t3 else 1.74,'Steel')
    for t in range(6):box('Hull.Lift','Alloy',x,h+.016,z+(t-2.5)*.143,.272,.002,.012)
    for i in range(5):box('Hull.Lift','Warning',x-.084+i*.052,h+.016,z+.53,.027,.003,.083,.005)
    sign(v,'Hull.Number',v.uid,(-.619 if not t3 else -.855,h+.008,fwd*.735),.284 if not t3 else .352)
    for i in range(2):
        box('Hull.Sash','Seat',port-.268,h+.005,-.073-i*.231,.309,.009,.134,.013)
        box('Hull.Sash','Seat',-star+.336,h+.005,.073+i*.231,.374,.009,.134,.013)
    # Limited-height anti-air position on the forward port sponson, not on the runway.
    x=port+.074;z=fwd*.632
    stack(v,'Hull.Battery','Armor',[(h-.359,x-.324,z,.319,.284,.055),(h-.224,x-.105,z,.622,.547,.08),(h-.2,x-.084,z,.604,.517,.067)])
    aa(v,'PointFore',x,h-.20,z,.587 if not t3 else .653,-77)
    rail(v,'Hull.Catwalk',[(port+.018,-aft*.746),(port+.018,-aft*.49)],h-.086,.052)
def island(v,x,h,z,k,star,t3):
    # x is the island centre, z the middle of its long starboard foundation.
    box=v.box
    def piece(tag,m,a,b,c,w,y,d,ch=.019):
        box('Hull.'+tag,m,x+a*k,h+b*k,z+c*k,w*k,y*k,d*k,ch*k)
    def tier(key,m,levels):
        stack(v,'Hull.'+key,m,[(h+y*k,x+a*k,z+t*k,w*k,d*k,c*k) for y,a,t,w,d,c in levels])
    tier('Cantilever','Mechanism',[(-.368,.736,.14,.598,1.186,.102),(-.179,.227,.018,.887,1.799,.193),(-.074,.148,.023,.821,1.84,.179)])
    tier('Cantilever','Armor',[(-.123,.153,.02,.809,1.886,.148),(-.029,.144,.008,.865,1.904,.159),(.001,.145,.011,.81,1.862,.116)])
    tier('Island','Gunmetal',[(-.017,0,0,.481,1.629,.122),(.147,0,.023,.477,1.607,.119),(.259,0,.032,.413,1.469,.085)])
    tier('Island','Armor',[(.116,0,.061,.503,1.505,.093),(.241,0,.093,.459,1.376,.086)])
    tier('Island','Steel',[(.237,0,.209,.386,.876,.077),(.312,0,.233,.437,.902,.087)])
    tier('Pilothouse','Ceramic',[(.275,0,.299,.448,.916,.089),(.332,0,.306,.517,.996,.106)])
    tier('Pilothouse','Glass',[(.331,0,.308,.499,.973,.108),(.414,0,.321,.525,1.014,.104)])
    tier('Pilothouse','Ceramic',[(.414,0,.316,.549,1.066,.106),(.453,0,.324,.533,1.033,.101)])
    for s,side in SIDES:
        for i in range(5):
            piece('Mullions','Alloy',s*.257,.376,.029+i*.151,.015,.084,.013,.003)
        for t in (-1,1):
            piece('Mullions','Alloy',t*.093,.372,.813,.021,.085,.029,.003)
        piece('Island','Seat',s*.241,.187,.33,.019,.092,.378,.005)
        piece('Island','Glass',s*.231,.202,-.286,.024,.057,.438,.004)
        piece('Walk','Lamp',s*.263,.321,.159,.012,.019,.273,.003)
        piece('Walk','Ink',s*.239,.056,.192,.018,.102,.073,.006)
        piece('Walk','Steel',s*.251,.05,.194,.009,.082,.058,.003)
    piece('Roof','Seat',0,.455,.547,.383,.012,.259)
    piece('Roof','Gunmetal',0,.466,.297,.197,.024,.167)
    v.marker('BridgeEye','Hull',(x,h+.375*k,z+.826*k))
    if not t3:
        tier('Exhaust','Steel',[(.187,0,-.402,.355,.522,.062),(.392,0,-.494,.281,.421,.06)])
        piece('Exhaust','Ink',0,.395,-.494,.247,.027,.357)
        for i in range(4):piece('Exhaust','Alloy',0,.414,-.493+(i-1.5)*.078,.242,.034,.027,.005)
        tier('Mast','Mechanism',[(.421,0,.064,.287,.253,.057),(.612,0,.021,.148,.143,.036)])
        navradar(v,x,h+.599*k,z+.021*k,.74*k,78)
        v.drum('Hull.Whip','Steel',x,h+.572*k,z+.196*k,.014*k,.209*k,8)
        v.drum('Hull.Whip','Beacon',x,h+.684*k,z+.196*k,.019*k,.025*k,8)
    rail(v,'Hull.Safety',[(x-k*.292,z-k*.689),(x-k*.292,z+k*.713)],h+.002,.051)
    for j in range(3):
        piece('Fender','Steel',-.361,-.114,-.49+j*.49,.097,.149,.189,.023)
    for s,side in SIDES:
        sign(v,'Hull.Numeral',v.uid,(s*((v.spec['flightOutline'][8][0] if s>0 else star)+.002),h-.087,-.823),.061,False,s)
def light():
    v=Vessel(143,'v01','Mariner',1.7,1.579,.279)
    v.spec.update(simulation=dict(radius=1.7,height=2,draft=.7))
    v.cam.update(orthoHeight=6.14,target=[0,.292,0])
    shell(v,4.055,3.824,.949,.30,.279)
    flightdeck(v,1.645,1.425,4.077,3.907,.527,False)
    island(v,-1.778,.527,.738,1.,1.425,False)
    return v
if __name__=='__main__' and '143' in sys.argv:build(light())
