"""Shared surface-ship fairings for the second and third families. Dimensions in world units."""
from yard import *
from shipfit import *
from runoff import screws
from open_deck import strut
def shell(v,stem,stern,beam,deck,depth,capital=False):
    # Stem and transom geometry taper independently. Aft buttocks lift away from both propellers.
    stations=[(-1,.601,.088),(-.95,.806,.123),(-.86,.91,.16),(-.809,.956,.19),(-.72,.994,.31),
        (-.59,1,.528),(-.44,1,.832),(-.21,1,.974),(.06,1,1),(.293,.998,.983),(.485,.961,.902),
        (.641,.837,.831),(.771,.659,.698),(.905,.353,.442),(.973,.141,.271),(1,.033,.112)]
    def side(scale,rr):
        a=[(beam*w*scale,(stem if p>0 else stern)*p*rr) for p,w,d in stations]
        return a+[(-x,z) for x,z in a[::-1]]
    rings=[]
    for p,w,d in stations:
        z=p*(stem if p>0 else stern)*.963
        f=1-.67*max(0,(p-.12)/.88)
        section=[(x*beam*w,-.008+(.008-depth*d)*y,z) for x,y in
            [(1,0),(.953,.336),(.837*(.82+.18*f),.62),(.67*f,.84),(.427*f,.96),(.155*f,1)]]
        rings.append(section+[(-x,y,z) for x,y,z in section[::-1]])
    v.loft('Hull.Run','Gunmetal',rings)
    for m,ls in [('Ink',[(-.012,1,.963),(.025,1.015,.968)]),
            ('Mechanism',[(.016,1.009,.967),(.49*deck,1.038,.982),(.922*deck,1.067,1)]),
            ('Steel',[(.83*deck,1.071,.997),(deck,1.074,1)]),
            ('Alloy',[(deck-.014,1.08,1),(deck+.01,1.079,1)])]:
        v.plates('Hull.Flare',m,[(y,side(s,rr)) for y,s,rr in ls])
    v.marker('Waterline','Hull',(0,0,0))
    for s,tag in SIDES:v.group('Jet'+tag,'Hull',(0,0,0),'Z',[-360,360],s*150)
    screws(v,depth,stern*.963,beam*.392)
    # Two breaks in the side belt keep the seat colour legible at tactical scale.
    for s,tag in SIDES:
        for z,w,m in [(-.24*stern,.702,'Armor'),(.073*stem,.22,'Seat'),(.156*stem,.104,'Seat'),(.262*stem,.478,'Armor')]:
            v.box('Hull.Belt',m,s*beam*1.023,deck*.575,z,.128,deck*.67,w,.038,.012)
        if not capital:
            for z in [-.773*stern,-.58*stern]:
                v.box('Hull.Engine','Ink',s*.99*beam,deck*.51,z,.178,.184,.431,.032)
                for i in range(5):v.box('Hull.Engine','Steel',s*1.077*beam,deck*.521,z+(i-2)*.07,.022,.124,.028,.006)
    v.spec.update(propellerArrangement='two shafts, five blades per screw')
def rail(v,key,path,y,height=.054,spacing=.175):
    for i,(a,b) in enumerate(zip(path,path[1:])):
        x,z=a;u,t=b
        n=max(1,round(sqrt((x-u)**2+(z-t)**2)/spacing))
        for j in range(n+int(i==len(path)-2)):
            v.drum(key,'Alloy',x+(u-x)*j/n,y+height*.5,z+(t-z)*j/n,.005,height,5)
        for f in (.5,1):
            strut(v,key,'Alloy',(x,y+f*height,z),(u,y+f*height,t),.004,5)
def cover(v,key,x,y,z,w,d,paint='Alloy'):
    v.box(key,'Ink',x,y+.005,z,w,.01,d,.043)
    v.box(key,paint,x,y+.011,z,w-.023,.008,d-.023,.034)
    for s,_ in SIDES:
        for t in (-1,1):v.box(key,'Warning',x+s*(w*.5-.05),y+.015,z+t*(d*.5-.075),.031,.005,.076,.005)
def angled(v,key,m,a,b,w,h=.005):
    x,y,z=a;dx=b[0]-x;dz=b[2]-z;length=sqrt(dx*dx+dz*dz)
    q=dz/length*w/2;r=-dx/length*w/2
    v.plate(key,m,[(x+dx*t+q*s,z+dz*t+r*s) for t,s in [(0,1),(1,1),(1,-1),(0,-1)]],y,h)
def sign(v,key,text,pos,h,top=True,side=1,m='Stencil'):
    # Choose a right-handed face for each side of the hull and the flight deck.
    if top:lettering(v,key,text,pos,(-1,0,0),(0,0,1),h,m)
    else:lettering(v,key,text,pos,(0,0,-side),(0,1,0),h,m)
def navradar(v,x,y,z,scale,angle=69):
    k=scale
    v.drum('Hull.Aerial','Mechanism',x,y+.046*k,z,.052*k,.102*k,10)
    v.group('Radar','Hull',(x,y+.09*k,z),'Y',[-180,180],angle)
    for m,h,w,a,d,offset in [('Gunmetal',.155,.346,.141,.054,0),('SeatLight',.17,.288,.026,.009,.03),('Alloy',.221,.308,.027,.073,0)]:
        v.box('Radar',m,x,y+h*k,z+k*offset,w*k,k*a,k*d,.004)
    for s,_ in SIDES:
        v.box('Radar','Steel',x+s*.165*k,y+.153*k,z,.033*k,.151*k,.062*k,.006)
    v.marker('Sensor','Radar',(x,y+.154*k,z+.037*k))
