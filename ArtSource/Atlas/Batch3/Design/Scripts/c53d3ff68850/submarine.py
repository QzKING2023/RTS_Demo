"""Fixed-depth Atlas studios. One bow, one drive line per shaft. No surface weapons."""
from yard import *
from shipfit import SIDES,stack,lettering
def skin(v,key,sections,n=20):
    # Each z station specifies half beam, centre and half height. Flatten the upper shoulders.
    rings=[]
    for z,w,y,h in sections:
        pts=[]
        for j in range(n):
            t=2*pi*j/n
            x=cos(t)
            b=sin(t)
            pts.append((w*x,y+h*min(.965,b*1.03 if b>0 else b),z))
        rings.append(pts)
    v.loft(key,'Mechanism',rings)
    pieces=v.parts.pop(key+'.Mechanism')
    for i,p in enumerate(pieces):
        ht=avg(p)[1]
        m='Gunmetal' if ht<-.117 else 'Mechanism' if ht<.019 else 'Steel'
        if i in (0,len(pieces)-1):m='Gunmetal'
        v.parts.setdefault(key+'.'+m,[]).append(p)
def axial(v,k,m,x,y,z,r,length,n=16,end=None):
    v.drum(k,m,x,y,z,r,length,n,'z',r if end is None else end)
def hoop(v,key,x,y,z,r,depth,accent=False):
    # A real annular opening around the propulsor keeps the blades visible from astern.
    m=20
    rings=[]
    for dz,w in [(-.51,.89),(-.43,1.),(.36,1.05),(.51,.98),(.49,.845),(-.47,.792)]:
        rings.append([(x+r*w*cos(2*pi*j/m),y+r*w*sin(2*pi*j/m),z+dz*depth) for j in range(m)])
    for k,(a,b) in enumerate(zip(rings,rings[1:]+rings[:1])):
        paint=['Alloy','Armor' if accent else 'Steel','Gunmetal','Alloy','Ink','Gunmetal'][k]
        for j in range(m):
            i=(j+1)%m
            t=2*pi*(j+.5)/m
            v.face(key,paint,[a[j],a[i],b[i],b[j]],(x+r*.9*cos(t),y+r*.9*sin(t),z))
def rotor(v,tag,x,y,z,r,s,count):
    name='Jet'+tag
    v.group(name,'Hull',(x,y,z),'Z',[-360,360],s*177)
    axial(v,name,'Gunmetal',x,y,z,r*.24,r*.59,12,r*.32)
    axial(v,name,'Alloy',x,y,z-r*.41,r*.101,r*.326,12,r*.244)
    for j in range(count):
        a=2*pi*j/count
        def blade(dx,dy,dz):return (x+r*(dx*cos(a)-s*dy*sin(a)),y+r*(dx*sin(a)+s*dy*cos(a)),z+r*dz)
        v.loft(name,'Steel',[[blade(u,w-.17,h),blade(u,w,h-.078),blade(u,w+.18,h-.12),blade(u,w+.17,h-.084),blade(u,w-.096,h+.034)]
             for u,w,h in [(.17,.011,.043),(.64,.012,.083),(.876,.2,.054)]])
    v.marker('Wake.'+tag,'Hull',(x,y,z-r*.76),(0,0,-1))
def shutter(v,s,tag,x,y,z,r,active=True):
    # Fixed alternating bow sockets, both facing +Z. The open one is the port example.
    k='Shutter'+tag
    axial(v,'Hull.Tube','Alloy',s*x,y,z-.027,r*1.08,.055,16)
    axial(v,'Hull.Tube','Ink',s*x,y,z+.002,r*.84,.012,16)
    axial(v,'Hull.Tube','Gunmetal',s*x,y,z+.008,r*.591,.004,16)
    v.group(k,'Hull',(s*(x+r*.98),y,z+.014),'Y',[0,99] if s>0 else [-99,0],93*s if active else 0)
    axial(v,k,'Steel',s*x,y,z+.016,r*.956,.011,16,r*.865)
    v.box(k,'Warning',s*x,y,z+.022,r*1.18,r*.24,.003,.001)
    v.drum(k,'Gunmetal',s*(x+r*.98),y,z+.015,.006,r*1.4,8)
    v.marker('Tube.'+tag,'Hull',(s*x,y,z+.028),(0,0,1))
def side_plane(v,s,tag,z,x,y,span,scale=1.):
    k='Plane'+tag
    v.group(k,'Hull',(s*x,y,z),'X',[-21,21],-15)
    def blade(u,w,a,b,paint):
        v.loft(k,paint,[[(s*(x+span*t),y+d*scale,z+(q-t*.116)*scale) for d,q in
                         ((0,.094*l),(.014,.063*l),(.008,-.105*l),(-.007,-.105*l),(-.014,.063*l))]
                        for t,l in ((u,a),(w,b))])
    blade(-.017,.78,1,.596,'Armor')
    blade(.777,.878,.604,.54,'Seat')
    blade(.877,1,.544,.421,'Gunmetal')
    v.drum('Hull.Pivot','Gunmetal',s*x,y,z,.045,.063,10,'x')
    v.drum(k,'Alloy',s*(x+.036),y,z,.025,.018,10,'x')
def stabilizer(v,z,y,h,scale=1):
    v.group('Rudder','Hull',(0,y,z),'Y',[-35,35],24)
    for s,_ in SIDES:
        for a,b,m in [(0,.79,'Steel'),(.775,1,'Alloy')]:
            v.plates('Rudder',m,[(y+t*h*s,rect(0,z-(.052+.141*t)*scale,(.058-.033*t)*scale,(.316-.147*t)*scale,.011)) for t in (a,b)])
    v.drum('Hull.Hinge','Mechanism',0,y,z,.04*scale,h*.93,10)
def sail(v,x,z,bottom,top,length,beam,number):
    # A low, swept fairing and integrated observation strip. Fixed periscope fairings, no radar.
    k='Hull.Sail'
    def layer(material,rows):
        stack(v,k,material,[(bottom+(top-bottom)*t,x,z+p*length,w*beam,d*length,min(w*beam*.245,d*length*.236)) for t,p,w,d in rows])
    layer('Gunmetal',[(-.08,0,1,1),(.237,-.038,.929,.842)])
    layer('Armor',[(.196,-.033,.934,.879),(.672,-.041,.783,.696)])
    layer('Glass',[(.654,-.04,.765,.704),(.806,-.05,.807,.721)])
    layer('Ceramic',[(.803,-.05,.817,.724),(.935,-.063,.76,.664)])
    layer('Seat',[(.93,-.045,.621,.469),(1,-.048,.558,.428)])
    v.marker('Lookout','Hull',(x,top-(top-bottom)*.24,z+.3*length))
    for s,_ in SIDES:
        v.box(k,'SeatLight',x+s*beam*.395,bottom+(top-bottom)*.75,z+.036*length,.009,.008,.112*length,.002)
        for j in range(3):v.box(k,'Gunmetal',x+s*.4*beam,bottom+(top-bottom)*.736,z+length*(.004-.12*j),.007,(top-bottom)*.154,.007,.001)
    v.box(k,'Alloy',x,top-.005,z-.176*length,beam*.171,.009,length*.161,.009)
def hatch(v,x,y,z,w,d):
    v.box('Hull.Access','Ink',x,y,z,w,.008,d,.026)
    v.box('Hull.Access','Alloy',x,y+.004,z,w-.017,.006,d-.017,.024)
    v.box('Hull.Access','Gunmetal',x,y+.008,z,w*.324,.003,.009,.002)
def sounder():
    v=Vessel(104,'v01','Sounder',.85,.5,0)
    v.spec.update(depth=2.5,platform='shallow',reference='hull axis',illustratedLaunch='L')
    v.cam.update(eye=[4,2.36,2.43],target=[0,0,0],orthoHeight=1.884)
    skin(v,'Hull.Pressure',[
        (-1.432,.044,-.063,.051),(-1.351,.092,-.058,.098),(-1.141,.145,-.056,.141),
        (-.833,.197,-.057,.159),(-.661,.238,-.064,.183),(-.3,.247,-.065,.185),
        (.474,.249,-.065,.185),(.875,.227,-.066,.176),(1.164,.186,-.069,.142),
        (1.39,.134,-.058,.105),(1.502,.111,-.053,.071)])
    # Soft sonar brow, wedge shoulder shields and an inset maintenance spine.
    stack(v,'Hull.Spine','Gunmetal',[(.048,0,.075,.315,2.26,.106),(.111,0,.078,.284,2.042,.092)])
    stack(v,'Hull.Spine','Steel',[(.107,0,.038,.268,1.968,.088),(.127,0,.071,.229,1.816,.086)])
    stack(v,'Hull.Sonar','Gunmetal',[(.006,0,1.112,.298,.703,.115),(.053,0,1.079,.281,.61,.112),(.098,0,1.017,.221,.396,.081)])
    stack(v,'Hull.Sonar','Glass',[(.052,0,1.153,.247,.501,.086),(.083,0,1.138,.191,.413,.084)])
    v.marker('Sonar','Hull',(0,.027,1.47))
    v.marker('Axis','Hull',(0,0,0))
    sail(v,0,.184,.118,.25,.603,.182,'104')
    hatch(v,0,.126,.684,.119,.194)
    hatch(v,0,.126,-.643,.118,.148)
    for s,tag in SIDES:
        x=s*.281;y=-.075
        # Outboard independent propulsion, open after nozzles. Keep pods within the shoulder line.
        axial(v,'Hull.Nacelle','Gunmetal',x,y,-.801,.106,.134,16,.055)
        axial(v,'Hull.Nacelle','Steel',x,y,-.988,.114,.276,16,.107)
        axial(v,'Hull.Nacelle','Seat',x,y,-.906,.114,.051,16)
        axial(v,'Hull.Nacelle','Alloy',x,y,-1.139,.111,.083,16,.118)
        hoop(v,'Hull.Duct',x,y,-1.251,.11,.153,True)
        rotor(v,tag,x,y,-1.248,.087,s,5)
        v.box('Hull.Pylon','Gunmetal',s*.218,-.067,-.953,.183,.065,.407,.056)
        v.box('Hull.Pylon','Alloy',s*.225,-.026,-.961,.16,.044,.318,.051)
        for n in range(4):
            v.box('Hull.Cooling','Ink',x,.037,-1.035+.034*n,.08,.01,.017,.004)
        # Signature white shoulders, dark number panels and two independent team-colour cuts.
        v.box('Hull.Chine','Armor',s*.201,-.009,.563,.114,.104,.711,.036,.013)
        v.box('Hull.Chine','Ceramic',s*.197,.046,.577,.104,.04,.647,.039,.009)
        v.box('Hull.Chine','Gunmetal',s*.222,-.02,-.158,.092,.115,.738,.041,.009)
        for z,d in ((.114,.095),(.243,.047)):
            v.box('Hull.Stripe','Seat',s*.212,.008,z,.118,.138,d,.018,.005)
        v.box('Hull.Chine','Alloy',s*.198,.029,-.454,.121,.063,.351,.036,.012)
        v.box('Hull.Chine','Seat',s*.218,-.104,.065,.034,.021,.949,.006)
        lettering(v,'Hull.Number','104',(s*.269,-.011,-.124),(0,0,-s),(0,1,0),.077)
        for j in range(6):v.box('Hull.Cooling','Ink',s*.191,.062,-.566+.041*j,.084,.005,.02,.005)
        v.box('Hull.Sonar','Lamp',s*.106,.029,1.397,.031,.012,.044,.009)
        side_plane(v,s,tag,1.018,.199,-.045,.174,.9)
        shutter(v,s,tag,.061,-.056,1.515,.046,s>0)
    stabilizer(v,-1.298,-.062,.18,.91)
    for j in range(5):
        v.box('Hull.Grille','Gunmetal',0,.128,-.224-.043*j,.168,.006,.017,.006)
    v.box('Hull.Spine','SeatLight',0,.128,.865,.124,.006,.019,.005)
    for x in (-.046,.046):v.box('Hull.Hinge','Beacon',x,-.056,-1.399,.019,.014,.043,.005)
    return v
def undertow():
    v=Vessel(120,'v01','Undertow',1.1,.8,0)
    v.spec.update(depth=9.,platform='deep',reference='hull axis',illustratedLaunch='R')
    v.cam.update(eye=[4.,2.43,2.19],target=[0,0,0],orthoHeight=3.16)
    skin(v,'Hull.Pressure',[
        (-2.287,.091,-.101,.082),(-2.082,.122,-.105,.121),(-1.746,.19,-.109,.161),
        (-1.493,.279,-.111,.226),(-1.184,.345,-.111,.258),(-.729,.382,-.106,.294),
        (-.124,.39,-.106,.294),(.711,.391,-.106,.294),(1.291,.382,-.106,.288),
        (1.713,.357,-.106,.268),(1.941,.319,-.103,.238),(2.197,.262,-.091,.188),
        (2.343,.19,-.085,.134),(2.407,.137,-.074,.107)],24)
    # Long, unbroken pressure-spine shoulders. No deck guns, launch cells or deployable radar.
    stack(v,'Hull.Backing','Gunmetal',[(.054,0,.105,.681,3.48,.213),(.138,0,.169,.612,3.322,.203),(.216,0,.153,.497,2.979,.196)])
    stack(v,'Hull.Casing','Armor',[(.118,0,.179,.622,3.281,.235),(.186,0,.188,.584,3.174,.204),(.231,0,.191,.492,2.922,.179)])
    stack(v,'Hull.Casing','Steel',[(.224,0,.2,.477,2.871,.172),(.247,0,.222,.422,2.771,.163)])
    stack(v,'Hull.Fairwater','Gunmetal',[(.222,0,-.662,.439,1.186,.176),(.257,0,-.612,.352,1.068,.134)])
    sail(v,0,-.607,.242,.4,.964,.276,'120')
    v.marker('Axis','Hull',(0,0,0));v.marker('Sonar','Hull',(0,.017,2.349))
    stack(v,'Hull.Sonar','Glass',[(.013,0,2.038,.467,.631,.129),(.077,0,1.992,.43,.615,.162),(.139,0,1.922,.327,.437,.149)])
    v.box('Hull.Recovery','Ink',0,.244,.674,.295,.014,1.057,.116,.003)
    v.box('Hull.Recovery','Gunmetal',0,.25,.674,.271,.013,1.034,.108,.003)
    v.box('Hull.Recovery','Steel',0,.258,.615,.189,.015,.833,.073,.004)
    v.box('Hull.Recovery','SeatLight',0,.266,.644,.027,.006,.659,.007)
    hatch(v,0,.249,1.378,.187,.218)
    hatch(v,0,.254,-1.035,.158,.143)
    for s,tag in SIDES:
        # Interrupted long lateral acoustic panels along the pressure hull.
        v.box('Hull.Array','Gunmetal',s*.364,-.053,.178,.082,.194,2.324,.038,.012)
        v.box('Hull.Array','Steel',s*.395,-.064,.114,.034,.133,2.11,.014,.006)
        v.box('Hull.Array','Glass',s*.411,-.066,.251,.013,.073,1.457,.006)
        for i in range(9):
            v.box('Hull.Array','Mechanism',s*.419,-.066,-.421+.163*i,.006,.076,.017,.002)
        v.box('Hull.Plate','Gunmetal',s*.413,-.042,-.698,.013,.139,.392,.005)
        lettering(v,'Hull.Number','120',(s*.42,-.048,-.699),(0,0,-s),(0,1,0),.109)
        for z,w in ((1.122,.12),(1.291,.062),(-.198,.165),(-.029,.062)):
            v.box('Hull.Stripe','Seat',s*.374,-.016,z,.113,.205,w,.024,.009)
        v.box('Hull.Chine','Ceramic',s*.302,.088,.503,.124,.086,.904,.054,.019)
        v.box('Hull.Chine','Steel',s*.301,.087,-.658,.124,.086,.797,.054,.019)
        for i in range(7):
            v.box('Hull.Cooling','Ink',s*.295,.129,-.945+i*.09,.079,.012,.051,.009)
        v.box('Hull.Array','Alloy',s*.341,-.104,1.581,.063,.143,.334,.026,.009)
        v.box('Hull.Array','Lamp',s*.371,-.103,1.655,.009,.019,.077,.004)
        v.box('Hull.Recovery','Alloy',s*.167,.246,.662,.028,.011,1.393,.011)
        v.box('Hull.Recovery','Warning',s*.162,.253,.024,.044,.006,.104,.012)
        for k in range(3):v.box('Hull.Sonar','Mechanism',s*.111,.14,1.818+k*.067,.046,.008,.019,.008)
        side_plane(v,s,tag,1.872,.328,-.08,.231,1.245)
        shutter(v,s,tag,.073,-.085,2.423,.057,s<0)
        # Stabilizing planes at the narrowing stern, inboard of the propulsor.
        for u,w,m in ((.113,.333,'Mechanism'),(.332,.375,'Seat'),(.374,.417,'Alloy')):
            v.loft('Hull.Fins',m,[[(s*t,-.092+j*(1-t*.9),-1.586+p*(1-t*1.48)-t*.743)
                for j,p in [(0,.291),(.025,.148),(.018,-.249),(0,-.287),(-.019,-.247),(-.024,.143)]] for t in (u,w)])
        v.box('Hull.Fins','Beacon',s*.312,-.072,-1.791,.024,.012,.087,.005)
    stabilizer(v,-1.753,-.102,.278,1.34)
    axial(v,'Hull.Tail','Mechanism',0,-.103,-2.112,.114,.339,20,.166)
    axial(v,'Hull.Tail','Seat',0,-.103,-2.161,.117,.082,20,.132)
    axial(v,'Hull.Tail','Alloy',0,-.103,-2.253,.132,.06,20,.11)
    for j in range(6):
        a=2*pi*j/6
        v.loft('Hull.Tail','Gunmetal',[[((r*cos(a)-k*sin(a)),-.103+r*sin(a)+k*cos(a),z) for k,z in
              ((-.012,-2.21),(.012,-2.21),(.012,-2.296),(-.012,-2.296))] for r in (.087,.181)])
    hoop(v,'Hull.Duct',0,-.103,-2.386,.197,.314,False)
    rotor(v,'C',0,-.103,-2.437,.159,-1,7)
    return v
if __name__=='__main__':
    for arg in sys.argv[1:]:
        if not arg.isdigit():continue
        v=sounder() if int(arg)==104 else undertow()
        coords=[p for data in v.parts.values() for f in data for p in f]
        bounds=[(min(a),max(a)) for a in zip(*coords)]
        print(v.label,bounds,len(v.parts),flush=True)
        assert all(abs(q+w)<.00001 for q,w in zip(bounds[1],[v.spec['height']/2,-v.spec['height']/2]))
        list(v.ops())
        if '--check' not in sys.argv:build(v)
