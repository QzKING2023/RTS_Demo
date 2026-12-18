"""Revision 03. Fair the underwater run into a raised transom and an unducted twin screw.
The simulation envelope is kept verbatim in spec.simulation. No authored mesh is a collider.
"""
from open_deck import *
from math import atan2
D={114:.148,117:.210,142:.279}
def shell(v,depth):
    small=v.uid==114
    k='Hull.Keel' if small else 'Hull.Shell'
    former={
        114:[(.031,1.68),(.22,1.423),(.387,.944),(.407,.59),(.407,-.57),(.37,-1.455),(.295,-1.55)],
        117:[(.022,2.445),(.298,1.86),(.5,1.18),(.577,.56),(.586,-1.46),(.464,-2.12),(.376,-2.248)],
        142:[(.081,3.19),(.524,2.538),(.733,1.475),(.768,.5),(.768,-2.432),(.633,-2.963),(.514,-3.066)]
    }[v.uid]
    empty(v,k+'.Gunmetal')
    if small:
        # The uppermost strake meets the existing belt without moving the deck.
        def edge(a,b):
            pts=[(x*a,z*b) for x,z in former]
            return pts+[(-x,z) for x,z in pts[::-1]]
        v.plates(k,'Gunmetal',[(.002,edge(.977,.995)),(.069,edge(1,1))])
        waist=[(x*.982,z*.993) for x,z in former]
        reshape(v,'Hull.Boot.',lambda x,y,z:(x,(-.008 if y<0 else y),z))
        # At the waterline retain the chine seam, inset where the belt steps down.
        high=.004
    else:
        reshape(v,'Hull.Shell.Ink',lambda x,y,z:(x,-.009 if y<0 else y,z))
        waist=[(x*.945,z*.973) for x,z in former];high=-.006
    def beam(z):
        for (x1,z1),(x2,z2) in zip(waist,waist[1:]):
            if z1>=z>=z2:return x1+(x2-x1)*(z-z1)/(z2-z1)
        return waist[0][0] if z>0 else waist[-1][0]
    end=abs(waist[-1][1]);stem=waist[0][1]
    shape=[(-1,.089),(-.895,.13),(-.81,.19),(-.731,.278),(-.628,.492),(-.515,.717),(-.352,.917),(-.166,.994),(.116,1),(.361,.977),(.573,.889),(.738,.765),(.878,.574),(.951,.368),(1,.12)]
    def ratio(z):return z/(stem if z>=0 else end)
    def depth_at(z):
        p=ratio(z)
        for (a,t),(b,h) in zip(shape,shape[1:]):
            if a-.00001<=p<=b+.00001:return t+(p-a)*(h-t)/(b-a)
    stations=sorted(set([round(z,7) for x,z in waist]+[round((stem if a>=0 else end)*a,7) for a,b in shape]))
    rings=[]
    for z in stations:
        w=beam(z);p=ratio(z);t=depth_at(z)
        q=1-.72*max(0.,(p-.33)/.67);aft=max(0,(-p-.32)/.68)
        # Fine deadrise near the stem. Buttocks rise before the screws, leaving the rudders exposed.
        section=[(1.,0),(.934,.34),(.805*(.84+.16*q),.663),(.593*q,.859),(.289*q,.958),(.067*q,1.)]
        side=[(w*x,high+(-depth*t-high)*h,z) for x,h in section]
        rings.append(side+[(-x,y,z) for x,y,z in side[::-1]])
    # Caps are convex across each section. Upper seam is hidden beneath the unchanged boot stripe.
    v.loft(k,'Gunmetal',rings)
    return end
def screws(v,t,end,spacing=None):
    uid=v.uid
    tag='Hull.Duct' if uid==114 else 'Hull.Propulsion'
    empty(v,tag+'.Ink',tag+'.Gunmetal',tag+'.Alloy','JetL.Steel','JetR.Steel')
    # Former jet node names stay stable across revisions. A fixed bearing surrounds each independent shaft.
    z0=-end*.814;h=-.647*t;r=.299*t
    v.spec.update(propellerDiameter=2*r,propellerCenterDepth=-h)
    for s,side in SIDES:
        x=s*(spacing if spacing is not None else {114:.152,117:.217,142:.286}[uid]);key='Jet'+side
        v.rig[key]['pivot']=(x,h,z0)
        # Shaft line, tapered bossing and a small V-shaped support.
        strut(v,tag,'Alloy',(x,h,z0+.109*t),(x*.74,-t*.546,-end*.405),.042*t,9)
        strut(v,tag,'Gunmetal',(x*.83,-t*.58,-end*.546),(x*.77,-t*.492,-end*.39),.085*t,9)
        v.drum(tag,'Ink',x,h,z0+.276*t,.081*t,.265*t,10,'z')
        for sense in (-1,1):
            strut(v,tag,'Alloy',(x,h,z0+.29*t),(x+sense*.193*t,-.077*t,z0+.493*t),.026*t,6)
        v.drum(key,'Steel',x,h,z0,.088*t,.196*t,12,'z')
        v.drum(key,'Steel',x,h,z0-.128*t,.023*t,.083*t,12,'z',.082*t)
        # Five swept blades. Each cross section has its own pitching angle and chord.
        for j in range(5):
            a=(j*2*pi/5)+s*.21
            def blade_point(u,w,b):
                return (x+s*r*(u*cos(a)-w*sin(a)),h+r*(u*sin(a)+w*cos(a)),z0+t*b)
            rings=[]
            for u,lead,trail,dz in [(.17,-.076,.129,.009),(.45,-.159,.233,.024),(.755,-.164,.25,.029),(.934,-.053,.21,.022),(.97,.068,.156,.007)]:
                rings.append([blade_point(u,q,f) for q,f in [(lead,dz-.008),(lead,dz+.008),(trail,-dz+.008),(trail,-dz-.008)]])
            v.loft(key,'Steel',rings)
        # Chord tapers to the lower rudder toe. Nothing protrudes past the transom.
        v.plates(tag,'Alloy',[(h-.219*t,rect(x,-end*.919,.057*t,.075*end,.018*t)),(-.233*t,rect(x,-end*.921,.083*t,.102*end,.033*t)),(-.031*t,rect(x,-end*.918,.084*t,.095*end,.031*t))])
        v.drum(tag,'Ink',x,-.093*t,-end*.912,.061*t,.157*t,10)
        v.marker('Wake.'+side,'Hull',(x,h,-end*.988),(0,0,-1))
def fit_check_fixes(v):
    # Upper hull v02 stays fixed. Correct cooling louvres whose frame was moved without its cap.
    uid=v.uid
    if uid in (117,142):
        for name in ['Hull.Cooling.Alloy','Hull.Cooling.Ink']:
            def rectify(x,y,z):
                if uid==117 and abs(x)<.409:
                    # Original covers were lowered with the edge rails; restore the exhaust group transform.
                    h=.445+(y+.127-.445)/.787
                    return x*.674,.323+(h-.323)*.843,z*.866-.014
                if uid==142 and abs(x)<.447:
                    h=.558+(y+.173-.558)/.709
                    return x*.65,.388+(h-.388)*.787,z*.82-.068
                if uid==142 and z>0:return x,y-.012,z
                return x,y,z
            reshape(v,name,rectify)
    if uid==142:
        # Stern mooring-pad tops placed at deck level to clear both routes. Keep their footprint.
        reshape(v,'Hull.Transom.Steel',lambda x,y,z:(x,.388+(y-.443)*.66,z))
def revision_three(uid):
    _,old=revision(uid)
    v=copy.deepcopy(old);v.ver='v03'
    t=D[uid]
    v.spec.update(version=v.ver,simulation={k:old.spec[k] for k in ['radius','height','draft']},height=round(old.spec['height']-old.spec['draft']+t,5),draft=t)
    end=shell(v,t)
    screws(v,t,end)
    fit_check_fixes(v)
    return old,v
if __name__=='__main__':
    for uid in (114,117,142):
        if len(sys.argv)>1 and str(uid) not in sys.argv:continue
        old,v=revision_three(uid);patch(v,old)
