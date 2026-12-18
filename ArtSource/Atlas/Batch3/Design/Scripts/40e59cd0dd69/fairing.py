"""Submarines v03. Apply the designer's new bow, propulsion and casing instructions to v02 node IDs."""
from fins import *
from revision import remap
def clear(v,*prefixes):
    for name in v.parts:
        if name.startswith(prefixes):v.parts[name]=[]
def fair_nose(v,z,w,h,cy,cap,n):
    # The two flush doors are part of a continuous curved bow. No protruding barrel geometry.
    # Arc coordinates refer to the original end ring in the approved vessel preview convention.
    clear(v,'Hull.Tube.','Shutter')
    for key in ('Tube.L','Tube.R'):v.tags.pop(key,None)
    for s,tag in SIDES:
        key='Shutter'+tag
        def pt(u,t,offset=0):
            dy=t*(sqrt(max(0,1-u*u)) if abs(t)>.61 else 1)
            return (s*w*u,cy+h*dy,z+cap*(1-u*u-dy*dy)+offset)
        U=[0,.09,.164,.257,.348,.446,.56,.681,.787,.893,.963,.987]
        T=[-1,-.871,-.721,-.564,-.39,-.19,0,.19,.39,.564,.721,.871,1]
        # Vertical stations converge at the cheeks. Keep the two jambs parallel at the hinge.
        def skinpoint(u,t,off=0):
            if u<=.56:return pt(u,t,off)
            blend=min(1,(u-.56)/.14)
            x,y,zz=pt(u,t,off)
            f=(1-u*u)**.5
            td=t*f if abs(t)>.61 else (t*(1-blend)+t*f*blend)
            return (x,cy+h*td,z+cap*max(0,1-u*u-td*td)+off)
        def panel(k,m,quad):
            v.face(k,m,quad,(0,cy,z-.113))
        for i,(u,q) in enumerate(zip(U,U[1:])):
            for j,(t,b) in enumerate(zip(T,T[1:])):
                door=2<=i<6 and 3<=j<9
                Q=[(u,t),(q,t),(q,b),(u,b)]
                if door:
                    # Inset edge of the skin panel and its dark elastomer lip.
                    def inset(u,t):
                        return .362+(u-.362)*.906,t*.946
                    panel(key,'Steel',[skinpoint(*inset(x,y),-.00032) for x,y in Q])
                    for e,flag in enumerate((j==3,i==5,j==8,i==2)):
                        if not flag:continue
                        a,c=Q[e],Q[(e+1)%4]
                        panel(key,'Gunmetal',[skinpoint(*p,-.00032) for p in (inset(*a),inset(*c),c,a)])
                        panel(key,'Gunmetal',[skinpoint(*a,-.00032),skinpoint(*c,-.00032),skinpoint(*c,-.002),skinpoint(*a,-.002)])
                else:panel('Hull.Tube','Gunmetal',[skinpoint(*p) for p in Q])
        # A tiny index belongs to the moving cover rather than the seat paint.
        panel(key,'Warning',[pt(u,t,.00061) for u,t in ((.317,.363),(.475,.363),(.475,.417),(.317,.417))])
        hinge=pt(.563,0,.002)
        v.group(key,'Hull',hinge,'Y',[0,105] if s>0 else [-105,0],98*s)
        r=.0118 if n==2 else .0138
        for j in range(n):
            x=s*w*.349;y=cy+(j-(n-1)*.5)*h*(.431 if n==2 else .313)
            front=z+cap*.358
            axial(v,'Hull.Tube','Gunmetal',x,y,z+cap*.165,r*1.095,cap*.35,16)
            axial(v,'Hull.Tube','Alloy',x,y,front,r*1.102,.006,16)
            axial(v,'Hull.Tube','Ink',x,y,front+.0035,r*.836,.002,16)
            v.marker('Tube.'+tag+'.'+str(j+1),'Hull',(x,y,z+cap+.001))
            v.marker('Port.'+tag+'.'+str(j+1),'Hull',(x,y,front+.0047))
    v.spec.update(bowPorts=n*2,doorStyle='flush pair',illustratedLaunch='inspection · both banks unlocked')
def shaft(v,t3,junction,y,r):
    # Reuse the old nacelle and rotor IDs. 104 has a single duct with a stationary intake and one rotor.
    v.spec['partRoles']={}
    clear(v,'Hull.Duct.','Jet','Hull.Nacelle.','Hull.Tail.')
    for name in list(v.tags):
        if name.startswith('Wake.'):del v.tags[name]
    tag='C' if t3 else 'L'
    if not t3:
        v.rig.pop('JetR');v.rig.pop('JetL')
        v.group('JetC','Hull',(0,y,junction))
        for n in v.parts:
            if n.startswith('JetR.'):v.spec['partRoles'][n]='Hull'
            if n.startswith('JetL.'):v.spec['partRoles'][n]='JetC'
    hub='Hull.Tail' if t3 else 'Hull.Nacelle'
    z=junction-r*1.11
    axial(v,hub,'Mechanism' if t3 else 'Steel',0,y,junction+.52*r,.672*r,2*r,16,1.125*r)
    axial(v,hub,'Seat',0,y,junction-.125*r,.774*r,.29*r,16,.839*r)
    axial(v,hub,'Alloy',0,y,junction-.455*r,.667*r,.272*r,16,.731*r)
    hoop(v,'Hull.Duct',0,y,z,r,r*1.485,not t3)
    for j in range(6):
        a=pi*j/3
        v.loft(hub,'Gunmetal',[[((t*cos(a)-b*sin(a))*r,y+(t*sin(a)+b*cos(a))*r,z+l*r) for b,l in
              ((-.04,.624),(.04,.624),(.04,.787),(-.04,.787))] for t in (.238,.976)])
    rotor(v,tag,0,y,z-r*.21,r*.775,-1,7 if t3 else 5)
    if not t3:
        v.rig['JetC']=v.rig.pop('JetL')
        axial(v,'JetR','Gunmetal',0,y,z+.226*r,.21*r,.55*r,12)
        axial(v,'JetR','Alloy',0,y,z+.336*r,.343*r,.144*r,12)
        for j in range(5):
            a=2*pi*j/5
            v.loft('JetR','Steel',[[((t*cos(a)-b*sin(a))*r,y+(t*sin(a)+b*cos(a))*r,z+l*r) for b,l in
                       ((-.05,.214),(.05,.247),(.05,.412),(-.05,.377))] for t in (.19,.947)])
        v.tags['Wake.C']=v.tags.pop('Wake.L')
    v.spec['drive']='single compact stern pump-jet'
    v.spec['driveDiameter']=r*2.1
def slender(v,t3):
    # Stretch the pressure body longitudinally, not the covers, sail, lettering, hinges or actuator roots.
    xk=.782 if t3 else .746
    fk=1.337 if t3 else 1.067
    ak=1.421 if t3 else 1.147
    def along(z):return z*fk if z>=0 else z*ak
    def lengthwise(x,y,z):return x*xk,y,along(z)
    def fitted(fn,z0,z1,xscale=xk,zscale=1):
        remap(v,fn,lambda x,y,z:(x*xscale,y,z1+(z-z0)*zscale))
    reshape(v,'Hull.Pressure. Hull.Stripe. Hull.Chine. Hull.Spine. Hull.Array. Hull.Sonar.',lengthwise)
    for sign,tag in SIDES:
        k='Plane'+tag
        x,y,z=v.rig[k]['pivot']
        def mount(a,b,t):return x*xk+(a-x)*.8,b,along(z)+(t-z)*.93
        for n in list(v.parts):
            if n.startswith((k+'.','Hull.Pivot.')):
                v.parts[n]=[[mount(*p) for p in face] if avg(face)[0]*sign>0 else face for face in v.parts[n]]
        v.rig[k]['pivot']=mount(x,y,z)
    y0=-.102 if t3 else -.062
    z0=-1.753 if t3 else -1.298
    z1=-2.770 if t3 else -1.355
    def turn(x,y,z):
        return x*.781,y0+(y-y0)*(.815 if t3 else .826),z1+(z-z0)*(.889 if t3 else .765)
    reshape(v,'Rudder. Hull.Hinge.Mechanism',turn)
    v.rig['Rudder']['pivot']=turn(*v.rig['Rudder']['pivot'])
    if t3:
        fitted(lambda k:k.startswith(('Hull.Sail.','Hull.Fairwater.')),-.607,-.142,.876,.883)
        # The aft coaming tapers clear of the rudder. The upper plate still supports both rows of lids.
        reshape(v,'Hull.Backing.',lambda x,y,z:(x*xk,y,z*(1.576 if z<0 else 1.192)))
        reshape(v,'Hull.Casing.',lambda x,y,z:(x*xk,y,z*((1.863 if y>.221 and abs(x)<.2395 else 1.735) if z<0 else 1.192)))
        fitted(lambda k:k.startswith('Hull.Fins.'),-1.753,-2.438,.835,.924)
        fitted(lambda k:k.startswith(('Hull.Number.','Hull.Plate.')),-.698,along(-.698))
        fitted(lambda k:k.startswith('Hull.Cooling.'),-.658,along(-.658))
        # Keep a small forward service hatch on the extended shoulder. Aft hatch sits under the sail heel.
        reshape(v,'Hull.Access.',lambda x,y,z:(x*.841,y if z>0 else y-.007,z+.351 if z<0 else z+.173))
        v.tags['Lookout']['position']=(0,.362,.106)
        v.tags['Sonar']['position']=(0,.017,along(2.349))
        shaft(v,True,-2.287*ak,-.101,.1075)
        fair_nose(v,2.407*fk,.137*xk,.107,-.074,.122,3)
    else:
        fitted(lambda k:k.startswith('Hull.Sail.'),.184,.184,.918,.918)
        fitted(lambda k:k.startswith('Hull.Number.'),-.124,along(-.124))
        fitted(lambda k:k.startswith('Hull.Grille.'),-.314,along(-.314))
        reshape(v,'Hull.Access.',lambda x,y,z:(x*.9,y,z+(.04 if z>=0 else -.072)))
        v.tags['Lookout']['position']=(0,.217,.348)
        v.tags['Sonar']['position']=(0,.027,along(1.47))
        # Retain bilateral cooling grilles on the shoulders and replace outboard pods by small fixed sternplanes.
        clear(v,'Hull.Pylon.','Hull.Hinge.Beacon','Hull.Cooling.')
        for s,_ in SIDES:
            for j in range(6):v.box('Hull.Cooling','Ink',s*.142,.062,-.648+.046*j,.062,.005,.023,.006)
            for u,w,m in [(.059,.228,'Gunmetal'),(.224,.26,'Alloy')]:
                v.loft('Hull.Pylon',m,[[(s*t,-.059+j,-1.151+p*(1-t*2.37)-t*.871)
                    for j,p in [(0,.171),(.012,.118),(.012,-.149),(-.011,-.152),(-.011,.106)]] for t in (u,w)])
            v.box('Hull.Hinge','Beacon',s*.217,-.046,-1.333,.021,.009,.054,.005)
        shaft(v,False,-1.432*ak,-.063,.0718)
        fair_nose(v,1.502*fk,.111*xk,.071,-.053,.086,2)
    return v
def hatches(v):
    # Group existing recovery panels into a long, low paired bank. A single inspection lid articulates.
    clear(v,'Hull.Recovery.')
    z0=-.817;spacing=.1575
    x0=.081
    v.spec['partRoles'].update({'Hull.Recovery.Steel':'Hatch','Hull.Recovery.SeatLight':'Hatch'})
    v.group('Hatch','Hull',(x0+.0735,.264,z0),'Z',[-96,0],-87)
    v.spec.update(dorsalPanels=16,strategicSlots=1)
    v.marker('Strategic','Hull',(x0,.267,z0),(0,1,0))
    v.marker('DoorEnd','Hatch',(x0-.066,.263,z0),(0,1,0))
    for s,tag in SIDES:
        x=x0*s
        for j in range(8):
            z=z0-spacing*j;opening=s>0 and j==0
            v.box('Hull.Recovery','Ink',x,.247,z,.147,.011,.148,.039)
            v.drum('Hull.Recovery','Gunmetal',x,.253,z,.061,.004,16)
            if opening:
                v.drum('Hull.Recovery','Ink',x,.2555,z,.047,.003,16)
                v.drum('Hull.Recovery','Alloy',x,.257,z,.038,.0025,16)
            v.box('Hull.Recovery','Steel' if opening else 'Alloy',x,.264,z,.132,.014,.129,.032,.004)
            v.box('Hull.Recovery','SeatLight' if opening else 'Gunmetal',x-s*.036,.271,z,.012,.0025,.045,.004)
            v.drum('Hull.Recovery','Gunmetal',x+s*.0735,.264,z,.0048,.077,8,'z')
            # Pair of hinges, anchored to fixed coaming. The lifting edge is clear at every pose.
            for d in (-.024,.024):
                v.box('Hull.Recovery','Gunmetal',x+s*.0735,.253,z+d,.009,.019,.014,.002)
                v.box('Hull.Recovery','Steel' if opening else 'Alloy',x+s*.0645,.264,z+d,.0075,.004,.008,.0015)
        for j in (0,7):v.box('Hull.Recovery','Warning',s*.133,.249,z0+.092-j*.183,.061,.006,.013,.003)
    # The upper crew corridor ahead of the sail remains uninterrupted.
    v.box('Hull.Recovery','Gunmetal',0,.247,.918,.123,.004,.891,.054)
    v.box('Hull.Recovery','Alloy',0,.249,.922,.098,.004,.841,.047)
    for j in range(5):v.box('Hull.Recovery','Ink',0,.252,.648+.082*j,.065,.004,.024,.009)
    return v
def revision3(uid):
    old=(sounder2() if uid==104 else undertow2())[0]
    v=copy.deepcopy(old)
    v.spec['version']=v.ver='v03'
    slender(v,uid==120)
    if uid==120:hatches(v)
    assert set(old.parts)==set(v.parts)
    assert all(v.parts.values())
    return v,old
if __name__=='__main__':
    for arg in sys.argv[1:]:
        if not arg.isdigit():continue
        v,old=revision3(int(arg))
        coords=[p for data in v.parts.values() for f in data for p in f]
        print(v.uid,[(round(min(a),4),round(max(a),4)) for a in zip(*coords)],len(v.parts),flush=True)
        list(v.ops())
        if '--check' not in sys.argv:patch(v,old)
