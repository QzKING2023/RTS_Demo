"""Designer revision 02. One path on each side, above-water launchers, lowered gunhouses.
All edits applied through Arachne mesh on the v01 copy by unchanged node name.
"""
from revision import *
from cutter import cutter
from depthguard import depthguard
from bulwark import bulwark
from shipfit import SIDES,lettering
from math import copysign,hypot
BUILDERS={114:cutter,117:depthguard,142:bulwark}
# Deck, human scale (illustrative), side path centerline stations from bow to stern.
DECK={
114:(.277,[(.135,1.42),(.23,1.154),(.265,.928),(.283,.58),(.285,-.565),(.259,-1.27),(.207,-1.424)]),
117:(.323,[(.152,1.985),(.306,1.53),(.376,1.105),(.424,.536),(.426,-1.31),(.345,-1.766),(.294,-2.032)]),
142:(.388,[(.201,2.825),(.391,2.382),(.519,1.69),(.591,.764),(.613,-.935),(.589,-2.349),(.489,-2.786)])}
EYES={114:(.602,.322),117:(.72,.444),142:(.957,.457)}
def chamfer(v,key,m,x,y,z,w,h,d,c=.006):
    v.box(key,m,x,y,z,w,h,d,min(c,w*.23,d*.23))
def strut(v,key,m,a,b,rad,segments=5):
    axis=sub(b,a);n=sqrt(dot(axis,axis))
    assert n>.0001
    d=[x/n for x in axis]
    i=cross(d,[0,1,0] if abs(d[1])<.9 else [1,0,0]);l=sqrt(dot(i,i));i=[u/l for u in i];j=cross(d,i)
    rings=[]
    for pt in (a,b):
        rings.append([[p+rad*(cos(2*pi*t/segments)*u+sin(2*pi*t/segments)*w) for p,u,w in zip(pt,i,j)] for t in range(segments)])
    v.loft(key,m,rings)
def deck_gear(v):
    uid=v.uid; y,route=DECK[uid]
    k={114:'Hull.Tubes',117:'Hull.ASW',142:'Hull.ASW'}[uid]
    layer={114:'Hull.Shield',117:'Hull.Sponson',142:'Hull.Shoulder'}[uid]
    paint={114:'Hull.Sigil',117:'Hull.ID',142:'Hull.Numeral'}[uid]
    rail={114:'Hull.Hatch',117:'Hull.Vanes',142:'Hull.Engine'}[uid]
    for full in list(v.parts):
        if full.startswith(k+'.'):v.parts[full]=[]
    for s,side in SIDES:
        # Two or three deck-mounted tubes grouped on a swivel pedestal.
        x,z,r,length,count={114:(.128,-.935,.029,.224,2),117:(.204,-1.332,.039,.312,3),142:(.375,-1.163,.042,.293,3)}[uid]
        x*=s
        f=(s*.811,0,-.585);l=(s*.585,0,.811)
        m='Mechanism' if uid!=114 else 'Steel'
        v.drum(k,'Ink',x,y+.014,z,.09 if count==2 else .116,.028,12)
        v.drum(k,m,x,y+.036,z,.061 if count==2 else .08,.036,12)
        for j in range(count):
            q=(j-(count-1)*.5)*r*2.19
            h=y+.054+r
            def at(t):return (x+q*l[0]+f[0]*t*length,h,z+q*l[2]+f[2]*t*length)
            strut(v,k,'Steel',at(-.49),at(.5),r,10)
            for t in [-.435,.133,.445]:
                strut(v,k,'Ink',at(t-.026),at(t+.026),r*1.085,10)
            strut(v,layer,'Ceramic',at(.475),at(.51),r*1.06,10)
            strut(v,k,'Ink',at(.51),at(.518),r*.759,10)
            strut(v,k,m,at(-.505),at(-.491),r*.871,10)
            v.marker('Tube.'+side+'.'+str(j+1),'Hull',at(.524),f)
        # Water entry remains distinct from physical tubes and is purely a VFX reference.
        v.marker('ASW.'+side,'Hull',(s*{114:.446,117:.652,142:.832}[uid],-.026,z-.139),f)
        # Bow to stern deck-edge rails with gaps abreast of tube stations.
        edge={
          114:[(.063,1.617),(.183,1.445),(.337,.927),(.354,.593),(.354,-.543),(.332,-.948),None,(.313,-1.202),(.293,-1.403),(.232,-1.487)],
          117:[(.037,2.264),(.239,1.786),(.431,1.122),(.503,.543),(.504,-1.355),None,(.474,-1.76),(.393,-2.043),(.311,-2.149)],
          142:[(.099,3.009),(.435,2.417),(.64,1.403),(.668,.557),(.668,-1.172),None,(.666,-1.61),(.662,-2.308),(.554,-2.824),(.436,-2.93)]
        }[uid]
        previous=None
        for point in edge:
            if not point:previous=None;continue
            u,t=point;u*=s
            if previous:
                a,b=previous;dist=hypot(u-a,t-b);n=round(dist/.164)+1
                for j in range(n):
                    X=a+(u-a)*j/n;Z=b+(t-b)*j/n
                    strut(v,rail,'Steel',(X,y-.001,Z),(X,y+.053,Z),.0035)
                for h in [.024,.051]:
                    strut(v,rail,'Steel',(a,y+h,b),(u,y+h,t),.0028)
            previous=(u,t)
        # Fine white line follows the outside edge of the safe walking strip.
        for (a,b),(c,d) in zip(route,route[1:]):
            q=.026
            x1,x2=s*(a+q),s*(c+q)
            path=[(x1-.0028,b),(x1+.0028,b),(x2+.0028,d),(x2-.0028,d)]
            v.plate(paint,'Stencil',path,y+.001,.001)
        # Recessed hatch and a pair of raised coamings along the centerline.
        for X,Z in {114:[(.079,1.461),(.149,-1.398)],117:[(.138,1.817),(.243,-1.92)],142:[(.195,2.63),(.39,-2.761)]}[uid]:
            v.drum(rail,'Steel',s*X,y+.017,Z,.019,.033,8)
            v.drum(k,'Ink',s*X,y+.036,Z,.023,.01,8)
    if uid==114:
        for s,_ in SIDES:lettering(v,paint,'114',(s*.441,.189,.125),(0,0,-s),(0,1,0),.073)
    # Human-scale bridge glazing mullions, wing lights, deck access.
    eye,front=EYES[uid];v.marker('BridgeEye','Hull',(0,eye,front))
    house={114:'Hull.Bridge',117:'Hull.Bridge',142:'Hull.Citadel'}[uid]
    vx={114:.095,117:.177,142:.187}[uid]
    for j in [-2,-1,1,2]:
        x=vx*(j-.5*copysign(1,j))*.67
        strut(v,house,'Gunmetal',(x,eye-.062,front-.028),(x,eye+.052,front+.006),.006,5)
    for s,_ in SIDES:
        # An outboard door is a scale cue as well as an exit to each side deck.
        x,z={114:(.19,-.161),117:(.288,-.27),142:(.343,.048)}[uid]
        chamfer(v,house,'Gunmetal',x*s,y+.057,z,.035,.108,.059,.004)
        chamfer(v,house,'Armor',s*(x+.018),y+.053,z,.011,.096,.049,.003)
        chamfer(v,k,'Ink',s*(x+.024),y+.076,z,.004,.022,.032,.001)
        chamfer(v,rail,'Steel',s*(x+.013),y+.007,z,.049,.013,.078,.003)
    # Review reference only; these are not gameplay paths or new units.
    for i,(a,t) in enumerate(route):v.marker('Pass.L.'+str(i),'Hull',(a,y+.003,t))
    for i,(a,t) in enumerate(route):v.marker('Pass.R.'+str(i),'Hull',(-a,y+.003,t))
def overhang(v,name,base,hscale,yscale,forward,dz=0,dx=1):
    reshape(v,name,lambda x,y,z:(x*hscale*dx,base+(y-base)*yscale,z*forward+dz))
def refurbish(v):
    uid=v.uid;y,_=DECK[uid]
    def squash(keys,top,sy,shift=0):
        reshape(v,keys,lambda a,b,c:(a,top+(b-top)*sy+shift,c))
    if uid==114:
        # No move to the waterline, draft, stem or drive. Move shoulder blocks down to the deck edge.
        squash('Hull.Prow.',.294,.87,-.016)
        squash('Hull.Shield. Hull.Bands.',.318,.956,-.045)
        squash('Hull.Skirt. Hull.Intakes.',.333,.921,-.061)
        squash('Hull.Rails. Hull.Cleats.',.32,.882,-.054)
        squash('Hull.Lamps.',.306,.9,-.027)
        reshape(v,'Hull.Sigil.',lambda x,b,z:(x,b-.018,z))
        overhang(v,'Hull.Bridge.',y,.638,.994,.888,.022)
        reshape(v,'Hull.Bridge.Glass',lambda x,b,z:(x,b+.014,z))
        reshape(v,'Hull.Bridge.Ceramic Hull.Bridge.Seat',lambda x,b,z:(x,b+.014,z))
        reshape(v,'Hull.Mast.',lambda x,b,z:(x*.789,.697+(b-.679)*.944,z*.861))
        # Preserve the low optical mast height at exactly Y=1.
        reshape(v,'Hull.Mast.',lambda x,b,z:(x,b+.303-.321*.944,z))
        overhang(v,'Hull.Funnels. Hull.Louvres.',y,.607,.757,.691,-.128)
        def f(x,b,z):return (x*.705,y+(b-y)*.516,.94+(z-.936)*.748)
        rigmove(v,['Main','Slide','Barrel'],f)
        for n in ['Hull.Race.Ink','Hull.Race.Alloy']:reshape(v,n,f)
        def g(x,b,z):return (x*.719,y+(b-y)*.696,-1.217+(z+1.113)*.716)
        rigmove(v,['AA','AAElev'],g);reshape(v,'Hull.Race.Gunmetal',g)
        reshape(v,'Hull.Hatch.',lambda x,b,z:(x*.803,y+(b-y)*.556,z-.025))
        v.rig['Barrel']['pose']=-.025
    elif uid==117:
        squash('Hull.Forecastle.',.35,.839,-.025)
        squash('Hull.Eyes.',.356,.87,-.027)
        squash('Hull.Sponson. Hull.Bands. Hull.ID.',.455,.756,-.137)
        squash('Hull.Outrigger. Hull.Cooling.',.445,.787,-.127)
        squash('Hull.Boatdeck.',.39,.767,-.073)
        squash('Hull.Vanes.',.469,.65,-.153)
        overhang(v,'Hull.Bridge.',y,.684,1.039,.828,-.003)
        reshape(v,'Hull.Bridge.Ceramic Hull.Bridge.Glass Hull.Bridge.Alloy Hull.Bridge.Seat Hull.Bridge.SeatLight',lambda x,b,z:(x,b+.013,z))
        reshape(v,'Hull.RadarSeat.',lambda x,b,z:(x,.953+(b-.924)*.761,z+.042))
        rigmove(v,['Radar'],lambda x,b,z:(x*.92,b,z+.042))
        overhang(v,'Hull.Optics.',y,.735,1.067,.828,-.003)
        overhang(v,'Hull.Trunks.',y,.674,.843,.866,-.014)
        def f(x,b,z):return (x*.627,y+(b-y)*.518,1.397+(z-1.346)*.825)
        rigmove(v,['Main','MainPitch','MainRecoil'],f);reshape(v,'Hull.Races.',f)
        def g(x,b,z):return (x*.717,y+(b-y)*.63,-1.774+(z+1.71)*.729)
        rigmove(v,['AA','AAPitch'],g);reshape(v,'Hull.PointDefense. Hull.Quarterdeck.',g)
        v.rig['MainRecoil']['pose']=-.035
    elif uid==142:
        squash('Hull.Cuirass.',.449,.782,-.059)
        squash('Hull.Eyes.',.452,.9,-.055)
        squash('Hull.Shoulder. Hull.Stripes. Hull.Cooling.',.558,.709,-.173)
        squash('Hull.Engine. Hull.Numeral.',.545,.75,-.162)
        overhang(v,'Hull.Citadel.',y,.644,1,.815,-.014)
        reshape(v,'Hull.Citadel.',lambda x,b,z:(x,b+min(1,max(0,(b-y)/.428))*max(0,min(1,(1.33-b)/.368))*.043,z))
        reshape(v,'Hull.Array.',lambda x,b,z:(x*.772,b,z*.815-.014))
        overhang(v,'Hull.Director.',y,.699,1.036,.815,-.014)
        overhang(v,'Hull.Trunks.',y,.65,.787,.82,-.068)
        def f(x,b,z):return (x*.637,y+(b-y)*.459,2.046+(z-2.096)*.829)
        def g(x,b,z):return (x*.677,.552+(b-.726)*.505,1.178+(z-1.176)*.814)
        rigmove(v,['Fore','ForePitch','ForeRecoil'],f)
        rigmove(v,['Upper','UpperPitch','UpperRecoil'],g)
        reshape(v,'Hull.Races.',lambda x,b,z:(f if z>1.66 else g)(x,b,z))
        reshape(v,'Hull.Barbettes.',lambda x,b,z:(x*.653,y+(b-y)*.488,1.178+(z-1.176)*.733))
        def guard(x,b,z):return (copysign(.409+(abs(x)-.618)*.679,x),y+(b-.462)*.718,-.602+(z+.654)*.71)
        rigmove(v,['GuardL','GuardLPitch','GuardR','GuardRPitch'],guard)
        reshape(v,'Hull.PointDefense.',guard)
        v.rig['ForeRecoil']['pose']=-.041;v.rig['UpperRecoil']['pose']=-.04
    deck_gear(v)
    return v
def revision(uid):
    old=BUILDERS[uid]()
    v=copy.deepcopy(old);v.ver='v02';v.spec['version']='v02'
    refurbish(v)
    return old,v
if __name__=='__main__':
    for num in sys.argv[1:]:
        if not num.isdigit():continue
        old,v=revision(int(num))
        patch(v,old,os.getenv('ARACHNE_COPY_'+num))
