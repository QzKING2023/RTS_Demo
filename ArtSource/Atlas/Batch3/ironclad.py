"""119 Ironclad. Three linked gun mounts form one main battery. No separate gameplay outputs."""
from naval import *
def battery(v,name,z,y,f=1,k=1,pose=78):
    gz='Mount'+name;el=gz+'Pitch';rc=gz+'Slide'
    a=y+.22*k
    v.group(gz,'Hull',(0,y+.097*k,z),'Y',[-107,107] if name=='B' else [-119,119],pose*f)
    v.group(el,gz,(0,a,z+f*.241*k),'X',[-39,0] if f>0 else [0,39],-f*12)
    v.group(rc,el,(0,a,z+f*.241*k),'linearZ',[-.133,0] if f>0 else [0,.133],-f*.078*k)
    for m,r,yy,t in [('Gunmetal',.445,.036,.079),('Alloy',.409,.087,.04),('Ink',.378,.112,.034)]:
        v.drum('Hull.Turntable',m,0,y+yy*k,z,r*k,t*k,20)
    def plate(m,levels):
        stack(v,gz,m,[(y+t*k,0,z+d*f*k,w*k,l*k,c*k) for t,d,w,l,c in levels])
    def b(m,x,h,q,w,t,l,c=.027):
        v.box(gz,m,x*k,y+h*k,z+f*q*k,w*k,t*k,l*k,c*k,min(c*.27,t*.17)*k)
    plate('Mechanism',[(.118,-.046,.694,.846,.119),(.248,-.071,.783,.874,.117),(.332,-.122,.681,.735,.106)])
    plate('Armor',[(.251,-.089,.805,.854,.118),(.361,-.133,.703,.715,.113),(.375,-.134,.662,.673,.107)])
    b('Ceramic',0,.38,-.182,.516,.026,.414,.056)
    b('Seat',0,.397,-.234,.431,.013,.088,.018)
    b('Gunmetal',0,.388,-.424,.244,.053,.086,.016)
    b('Lamp',0,.399,-.464,.164,.018,.009,.003)
    for s,tag in SIDES:
        b('Armor',s*.376,.233,-.104,.092,.157,.535,.033)
        b('Seat',s*.424,.248,-.168,.009,.097,.224,.003)
        v.drum(gz,'Gunmetal',s*.402*k,a,z+f*.194*k,.071*k,.045*k,12,'x')
        v.drum(gz,'Warning',s*.429*k,a,z+f*.194*k,.042*k,.015*k,10,'x')
        b('Steel',s*.275,.359,-.176,.071,.062,.276,.016)
        for j in range(3):b('Ink',s*.275,.392,-.242+.068*j,.059,.006,.028,.004)
    for i in range(3):
        x=(i-1)*.194*k
        for m,start,end,r,r2 in [('Gunmetal',.224,.496,.082,.085),('Steel',.442,.579,.084,.077),
                    ('Alloy',.557,.713,.069,.069),('Mechanism',.697,1.264,.064,.053),
                    ('Seat',1.137,1.191,.059,.059),('Steel',1.242,1.38,.066,.066),('Ink',1.374,1.388,.049,.049)]:
            v.drum(el if start<.23 else rc,m,x,a,z+f*k*(start+end)*.5,r*k,k*(end-start),12,'z',r2*k)
        v.marker(name+'.Muzzle.'+str(i+1),rc,(x,a,z+f*k*1.389),(0,0,f))
    v.marker(name+'.Axis',gz,(0,a,z+f*.241*k),(0,0,f))
def belt(v,y):
    # Stepped external armour follows the shoulders and contracts into the forefoot.
    for s,side in SIDES:
        edges=[(.689,-4.22),(.964,-3.76),(1.079,-3.18),(1.119,-2.08),(1.119,-.217),(1.119,.467),
            (1.119,1.194),(1.098,2.162),(.959,2.916),(.71,3.512),(.359,4.172),(.043,4.702)]
        for i,((x,z),(u,t)) in enumerate(zip(edges,edges[1:])):
            def rib(off,a,b):
                return [(s*(r+o),q) for r,q,o in [(x,z+.009,off),(u,t-.009,off),(u,t-.009,a),(x,z+.009,b)]]
            full=.126 if 1<=i<=7 else .061
            m='Seat' if i==4 else 'Armor' if i%2 else 'Alloy'
            v.plates('Hull.Cuirass',m,[(.077,rib(-.115,.016,.016)),(.168,rib(-.125,full,full)),(.326,rib(-.129,full,full)),(.416,rib(-.098,.031,.031))])
            if 1<=i<=7:
                angled(v,'Hull.Trim','Gunmetal',(s*(x+.03),.416,z+.012),(s*(u+.03),.416,t-.012),.035,.006)
            if i in (2,3,5,6):
                for r in (.22,.5,.78):
                    q=z+(t-z)*r
                    v.box('Hull.Ports','Ink',s*(x+(u-x)*r+full),.239,q,.028,.058,.143,.012)
                    v.box('Hull.Ports','Steel',s*(x+(u-x)*r+full+.019),.222,q,.019,.028,.127,.006)
        v.box('Hull.Broadside','Gunmetal',s*1.242,.244,-1.176,.033,.151,.796,.016)
        sign(v,'Hull.Name',119,(s*1.262,.239,-1.176),.112,False,s)
        for i in range(2):v.box('Hull.Broadside','Seat',s*1.254,.24,.67+i*.168,.029,.169,.097,.012)
        path=[(s*x,z) for x,z in [(.158,4.4),(.353,4.08),(.675,3.482),(.904,2.868),(1.026,2.117),
                (1.052,1.385),(1.052,-2.787),(.982,-3.529),(.81,-3.963),(.609,-4.219)]]
        # Low rail with occasional cast posts. Remains outside both side paths.
        rail(v,'Hull.Rail',path,y,.056,.272)
        for x,z in [(.287,3.943),(.707,-3.814)]:
            v.box('Hull.Bollard','Mechanism',s*x,y+.017,z,.129,.038,.172,.023,.007)
            for t in [-.048,.048]:
                v.drum('Hull.Bollard','Steel',s*x,y+.056,z+t,.031,.061,8)
                v.drum('Hull.Bollard','Warning',s*x,y+.087,z+t,.037,.012,8)
        for x,z in [(.731,1.318),(.762,-1.814),(.732,2.469),(.72,-2.5)]:
            cover(v,'Hull.Hatch',s*x,y,z,.177,.312)
        for j in range(11):v.box('Hull.Guide','Alloy',s*.86,y+.003,-2.342+j*.46,.017,.006,.291)
        for j in range(4):v.box('Hull.Strip','Seat',s*.98,y+.005,-.241+j*.157,.133,.008,.083,.01)
        v.drum('Hull.Moor','Ink',s*.158,y+.014,-4.129,.092,.038,12)
        v.drum('Hull.Moor','Steel',s*.158,y+.051,-4.129,.064,.058,12)
    topsign(v,0,y+.003,-3.74,1.837)
def command(v,y):
    # Forward windows are a continuous bridge tier, not the top mast sensors.
    box=v.box
    stack(v,'Hull.House','Gunmetal',[(y-.036,0,-.023,1.156,1.733,.235),(.65,0,-.043,1.121,1.675,.228),(.893,0,-.025,.978,1.397,.189)])
    stack(v,'Hull.House','Armor',[(.588,0,.009,1.18,1.486,.184),(.797,0,.019,1.081,1.379,.185)])
    stack(v,'Hull.House','Steel',[(.792,0,.146,.899,1.06,.196),(1.023,0,.128,.827,.934,.139)])
    stack(v,'Hull.Bridge','Ceramic',[(.994,0,.169,.869,.925,.165),(1.075,0,.193,1.014,.993,.164)])
    stack(v,'Hull.Bridge','Glass',[(1.071,0,.203,.965,.955,.153),(1.181,0,.214,1.007,.998,.151)])
    stack(v,'Hull.Bridge','Ceramic',[(1.18,0,.217,1.04,1.026,.148),(1.217,0,.215,.998,1.002,.147)])
    for j in range(-3,4):box('Hull.Frame','Steel',j*.096,1.126,.697,.019,.113,.047,.005)
    box('Hull.Roof','Seat',0,1.219,.485,.613,.012,.209,.037)
    v.marker('BridgeEye','Hull',(0,1.126,.715))
    for s,side in SIDES:
        box('Hull.Bridge','Seat',s*.538,.752,.047,.053,.083,.839,.017)
        box('Hull.Bridge','Glass',s*.441,.953,.169,.019,.043,.581,.008)
        box('Hull.Bridge','Lamp',s*.492,1.062,.187,.031,.024,.359,.008)
        for i in range(4):box('Hull.Frame','Steel',s*.491,1.126,.016+i*.146,.047,.113,.017,.005)
        box('Hull.Walk','Alloy',s*.597,y+.023,.223,.247,.042,1.026,.039)
        for z in (-.167,.489):
            box('Hull.House','Ink',s*.566,y+.113,z,.05,.155,.092,.015)
            box('Hull.House','Steel',s*.593,y+.116,z,.016,.136,.073,.008)
        # Two point-defence galleries, behind and outboard of the bridge.
        z=-.741
        stack(v,'Hull.Gallery','Mechanism',[(y-.01,s*.466,z,.371,.542,.093),(.618,s*.718,z,.396,.473,.089)])
        aa(v,'Guard'+side,s*.733,.619,z,.798,-s*81)
        stack(v,'Hull.Trunk','Mechanism',[(y-.013,s*.243,-1.341,.466,.804,.117),(.652,s*.243,-1.357,.421,.737,.093),(.966,s*.202,-1.516,.353,.542,.081)])
        vents(v,s*.203,.971,-1.516,.297,.465,6)
        box('Hull.Trunk','Warning',s*.202,.938,-1.788,.197,.037,.031,.011)
        rail(v,'Hull.Rail',[(s*.715,.66),(s*.715,-.247)],y+.044,.058,.174)
    stack(v,'Hull.Director','Gunmetal',[(.786,0,-.336,.67,.48,.114),(1.253,0,-.234,.385,.395,.08),(1.432,0,-.217,.302,.324,.062)])
    stack(v,'Hull.Director','Armor',[(1.297,0,-.183,.45,.43,.092),(1.455,0,-.205,.342,.376,.077)])
    box('Hull.Director','Glass',0,1.392,.006,.214,.075,.046,.015)
    box('Hull.Director','SeatLight',0,1.398,.034,.122,.036,.013,.004)
    v.drum('Hull.Director','Steel',0,1.477,-.205,.104,.056,12)
    v.group('Optic','Hull',(0,1.507,-.205),'Y',[-180,180],78)
    box('Optic','Mechanism',0,1.552,-.205,.57,.096,.178,.034,.01)
    for s,side in SIDES:
        box('Optic','Ceramic',s*.263,1.562,-.205,.103,.137,.233,.024,.008)
        v.drum('Optic','Glass',s*.263,1.57,-.079,.035,.029,10,'z')
        v.drum('Optic','Seat',s*.288,1.563,-.205,.047,.061,12,'x')
    v.drum('Optic','Alloy',0,1.615,-.205,.034,.086,8)
    v.drum('Optic','Beacon',0,1.677,-.205,.034,.046,8)
    v.marker('Rangefinder','Optic',(0,1.58,-.078))
    # Clear both the raised turret and the gun sight with a raised observation tier.
    from revision import reshape
    reshape(v,'Hull.Bridge. Hull.Frame. Hull.House. Hull.Roof.',lambda x,b,z:
        (x,b+.197*min(1,max(0,(b-.798)/.196)),z))
    v.marker('BridgeEye','Hull',(0,1.323,.715))
def ironclad():
    v=Vessel(119,'v01','Ironclad',2.3,2.087,.387)
    v.cam.update(orthoHeight=6.43,target=[0,.392,0])
    v.spec.update(simulation=dict(radius=2.3,height=2.8,draft=1.1),mainBattery='A, B and Y linked',weatherDeck=.424)
    shell(v,4.708,4.384,1.045,.414,.387,True)
    y=.424
    belt(v,y)
    # Second turret rests on a stepped armoured barbette.
    v.drum('Hull.Barbette','Gunmetal',0,.565,1.804,.493,.319,20,'y',.461)
    v.drum('Hull.Barbette','Armor',0,.692,1.804,.476,.092,20)
    battery(v,'A',3.098,y,1,.975)
    battery(v,'B',1.804,.744,1,.975)
    battery(v,'Y',-2.892,y,-1,1.032)
    command(v,y)
    return v
if __name__=='__main__':build(ironclad())
