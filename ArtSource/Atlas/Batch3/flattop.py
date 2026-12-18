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

def yardarm(v,s,side,beam,h,z):
    # Deck-edge gantries fold along the fore-aft axis. The wrist translates inside the second boom.
    x=s*(beam+.243)
    box=v.box
    pod='Hull.Davit'
    stack(v,pod,'Mechanism',[(h-.372,x-s*.497,z+.65,.495,1.421,.147),
        (h-.181,x-s*.177,z+.628,.862,1.912,.174),(h-.123,x-s*.132,z+.628,.702,1.903,.173)])
    box(pod,'Armor',x,h-.115,z+.647,.429,.091,1.853,.092,.012)
    box(pod,'Ink',x,h-.063,z+.687,.294,.032,1.657,.064)
    for i in range(4):
        box(pod,'Warning',x+s*.176,h-.058,z+.985+i*.104,.053,.032,.056,.006)
    g='Service'+side
    v.group(g,'Hull',(x,h-.054,z),'linearY',[0,.354],.354)
    v.drum(g,'Gunmetal',x,h-.223,z,.127,.429,12)
    v.drum(g,'Alloy',x,h-.013,z,.141,.043,12)
    v.drum(g,'Seat',x,h+.008,z,.132,.026,12)
    b=g+'Slew';p=g+'Lift';e=g+'Elbow';w=g+'Wrist';a=h+.051
    v.group(b,g,(x,a,z),'Y',[-83,0] if s>0 else [0,83],-s*64)
    v.group(p,b,(x,a,z),'X',[-72,0],-51)
    v.drum(b,'Mechanism',x,a,z,.088,.258,12,'x')
    for t in (-1,1):v.drum(b,'Warning',x+t*.139,a,z,.054,.028,12,'x')
    box(p,'Armor',x,a,z+.406,.138,.126,.746,.046,.012)
    box(p,'Seat',x,a+.063,z+.412,.104,.014,.406,.012)
    for t in (-1,1):
        v.drum(p,'Steel',x+t*.079,a-.027,z+.404,.019,.594,8,'z')
    joint=z+.783
    v.group(e,p,(x,a,joint),'X',[0,92],67)
    v.drum(e,'Gunmetal',x,a,joint,.078,.213,12,'x')
    for t in (-1,1):v.drum(e,'Alloy',x+t*.109,a,joint,.054,.023,12,'x')
    box(e,'Ceramic',x,a,joint+.262,.124,.121,.438,.033,.012)
    box(e,'Mechanism',x,a,joint+.443,.14,.131,.112,.023,.009)
    v.group(w,e,(x,a,joint+.491),'linearZ',[0,.468],.424)
    box(w,'Alloy',x,a,joint+.353,.081,.079,.481,.018)
    box(w,'Gunmetal',x,a,joint+.628,.148,.131,.172,.021)
    for t in (-1,1):box(w,'Warning',x+t*.064,a-.042,joint+.711,.042,.083,.138,.01)
    v.drum(w,'SeatLight',x,a,joint+.72,.041,.021,10,'z')
    v.marker('Maintenance.'+side,w,(x,a,joint+.788))
def heavy_island(v,x,h,z):
    # Forward flight control and an independent aft radar block straddle the stepped funnel.
    stack(v,'Hull.Crown','Steel',[(h+.383,x,z-.513,.423,.499,.086),(h+.625,x,z-.555,.336,.382,.071)])
    for s,tag in SIDES:
        v.box('Hull.Crown','Ink',x+s*.182,h+.562,z-.53,.041,.108,.24,.012)
        for j in range(4):v.box('Hull.Crown','Alloy',x+s*.205,h+.563,z-.641+.067*j,.016,.119,.019)
    stack(v,'Hull.Crown','Ceramic',[(h+.623,x,z-.547,.386,.391,.067),(h+.721,x,z-.539,.291,.315,.05)])
    navradar(v,x,h+.694,z-.54,.85,69)
    v.box('Hull.Signal','Gunmetal',x,h+.526,z+.601,.289,.148,.306,.072,.014)
    v.drum('Hull.Signal','Armor',x,h+.659,z+.593,.172,.139,12,'y',.09)
    v.drum('Hull.Signal','Beacon',x,h+.744,z+.593,.044,.04,10)
    for i in (-1,1):
        v.drum('Hull.Signal','Steel',x+i*.126,h+.724,z-.709,.014,.273,8)
        v.drum('Hull.Signal','Lamp',x+i*.126,h+.866,z-.709,.016,.029,8)
    v.box('Hull.Controller','Mechanism',x,h+.397,z-.132,.421,.227,.336,.051,.017)
    v.box('Hull.Controller','Glass',x,h+.491,z-.132,.492,.077,.408,.053)
    v.box('Hull.Controller','Armor',x,h+.549,z-.132,.526,.051,.455,.059,.009)
def tailbay(v,x,h,z):
    # Recessed two-bank support cells with sliding shutters outside the landing guide.
    k='Hull.Support'
    v.box(k,'Gunmetal',x,h-.091,z,.863,.235,1.141,.088,.014)
    v.box(k,'Ink',x,h+.028,z,.751,.018,1.024,.069)
    for t in (-1,1):
        for i in range(3):
            a=x+t*.168;b=z+(i-1)*.311
            v.drum(k,'Steel',a,h+.043,b,.136,.018,12)
            v.drum(k,'Gunmetal',a,h+.053,b,.107,.012,12)
            v.drum(k,'Warning',a,h+.062,b,.037,.008,8)
            v.marker('Support.'+str(t)+'.'+str(i),'Hull',(a,h+.083,b),(0,1,0))
    for t,side in SIDES:
        a=x+t*.182;g='AftBay'+side
        v.group(g,'Hull',(a,h+.08,z),'linearX',[0,.357] if t>0 else [-.357,0],t*.357)
        v.box(g,'Armor',a,h+.083,z,.357,.038,1.051,.051,.008)
        v.box(g,'Steel',a,h+.104,z,.289,.019,.913,.029)
        for i in range(3):v.box(g,'Warning',a-t*.081,h+.116,z+(i-1)*.306,.04,.009,.189,.008)
        for i in (-1,1):
            v.box(k,'Alloy',a,h+.039,z+i*.552,.603,.04,.041,.008)
def heavy():
    v=Vessel(144,'v01','Harbormaster',2.1,1.849,.349)
    v.spec.update(simulation=dict(radius=2.1,height=2.5,draft=1.))
    v.cam.update(orthoHeight=7.704,target=[0,.324,0])
    h=.606
    shell(v,5.046,4.812,1.257,.37,.349)
    flightdeck(v,2.087,1.936,5.119,4.925,h,True)
    island(v,-2.123,h,1.487,1.14,1.936,True)
    heavy_island(v,-2.123,h,1.487)
    for s,side in SIDES:
        beam=2.087 if s>0 else 1.936
        yardarm(v,s,side,beam,h,-1.952)
        # Distinct shoulder aprons, long deck slots and spare pallet racks.
        x=s*(beam-.29)
        for j in range(3 if s>0 else 0):
            v.box('Hull.Stow','Steel',x,h+.006,-2.56+j*.431,.426,.014,.396,.047)
            v.box('Hull.Stow','Alloy',x,h+.016,-2.56+j*.431,.251,.012,.292,.029)
        for t in (-1,1):
            v.box('Hull.Apron','Seat',x,h+.006,-2.984+t*.129,.366,.014,.176,.027)
    tailbay(v,-1.319,h,-3.874)
    aa(v,'PointAft',2.288,h-.164,-4.407,.702,-57)
    stack(v,'Hull.Battery','Armor',[(h-.323,1.687,-4.217,.643,.473,.062),(h-.164,2.164,-4.367,.802,.821,.121)])
    return v
if __name__=='__main__' and '144' in sys.argv:build(heavy())
