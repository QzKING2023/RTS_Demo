"""Shared castings, identification plates and seat wraps. Dimensions in half cells."""
from architecture import *

def nameplate(number, x, y, z, h):
    """Raised side ID. Extended set for the expansion series."""
    if rig.level: return
    side_sign=1 if x>0 else -1
    label_side('Serial plate',GUN,x,y,z,3.18*h,1.61*h,.21*h)
    segs = {'0':'abcdef','1':'bc','2':'abged','3':'abgcd','4':'fgbc','5':'afgcd','7':'abc','8':'abcdefg','9':'afgbcd'}
    bars = {'a':(0,.424,.56,.151),'b':(.21,.213,.16,.253),'c':(.21,-.213,.16,.253),
            'd':(0,-.424,.56,.151),'e':(-.21,-.213,.16,.253),'f':(-.21,.213,.16,.253),'g':(0,0,.56,.15)}
    x+=side_sign*.004
    for i,k in enumerate(str(number)):
        t=y+side_sign*h*(i-1)*.759
        if k=='1':
            mark('Foundry number',CHALK,[(x,t+side_sign*h*u,z+h*v) for u,v in
                  [(-.221,.168),(.041,.5),(.218,.5),(.218,-.5),(-.001,-.5),(-.001,.204),(-.221,-.006)]],(side_sign,0,0))
        else:
            for key in segs[k]:
                a,b,w,d=bars[key]
                label_side('Foundry number',CHALK,x,t+side_sign*h*a,z+h*b,h*w,h*d)
    for s in SIGNS:dot('Rivet',ALLOY,(x,y+s*1.313*h,z),.082*h,'X',6,side_sign)


def bed(c,l,number):
    """Four load-bearing shoes joined by a stepped flange."""
    part('Foundation')
    if l==2:
        box('Armoured sole',GUN,0,0,.181*c,1.87*c,1.86*c,.362*c,.17*c)
        return
    box('Manganese bed',GUN,0,0,.137*c,1.817*c,1.831*c,.247*c,.188*c,.021*c,True)
    box('Shear lip',GREY,0,0,.268*c,1.886*c,1.886*c,.125*c,.198*c,.016*c,True)
    box('Seal',IRON,0,0,.34*c,1.844*c,1.848*c,.061*c,.168*c,.009*c)
    for s in SIGNS:
        for t in SIGNS:
            x,y=.696*c*s,.696*c*t
            box('Rubber foot',RUB,x,y,.075*c,.537*c,.534*c,.15*c,.098*c,.014*c)
            box('Boot cap',DARK,x,y,.164*c,.555*c,.551*c,.11*c,.108*c,.013*c)
            if not l:
                label_side('Tab',ALLOY,.976*c*s,y,.166*c,.231*c,.03*c)
                face('Reflector',GOLD,x,t*.975*c,.165*c,.16*c,.038*c,.012*c,t<0)
                face('Clamp',GUN,x,t*.946*c,.27*c,.287*c,.064*c,.014*c,t<0)
                for j in range(3):
                    face('Pin',SILVER,x+(j-1)*.079*c,t*.949*c,.271*c,.039*c,.041*c,front=t<0)
        if l: continue
        box('ID base',DARK,.924*c*s,0,.191*c,.102*c,.718*c,.237*c,.029*c,.011*c)
        nameplate(number,s*(.976*c+.001),0,.193*c,.116*c)
        for k in SIGNS:
            face('Intake',RUB,k*.299*c,s*.946*c,.271*c,.369*c,.049*c,.009*c,s<0)
        box('Cradle',IRON,0,s*.918*c,.132*c,.774*c,.092*c,.142*c,.018*c,.008*c)
        if s<0:hazard(0,-.968*c,.133*c,.517*c,.069*c,6)
        else:face('Datum',SILVER,0,.966*c,.133*c,.379*c,.054*c,front=False)


def rake(x,fore,bottom,aft,top,w,shift=0):
    """Pair of ownership bands on one sloping armour facet."""
    bands=[(0,1,GUN,.003),(-.193,.48,TEAM,.006),(.278,.293,TEAM,.006)]
    for a,s,paint,d in ([(0,.93,TEAM,.006)] if rig.level==2 else bands):
        mark('Shoulder ribbon',paint,
             [(x+w*(a+k*s)+shift*t,fore+(aft-fore)*t-d,bottom+(top-bottom)*t+d)
              for k,t in [(-.5,0),(.5,0),(.5,1),(-.5,1)]],(0,-1,1))


def strike(x,y,z,run,rise,w):
    def pt(u,v,gap):return (x+u*w,y+v*run-gap,z+rise*v+gap)
    for color,sw,sh,d in [(SILVER,1,.93,.005),(GUN,.918,.86,.011)]:
        mark('Enamel',color,[pt(u,v+.5,d) for u,v in octagon(sw,sh,.096)],(0,-1,1))
    mark('Power',GOLD,[pt(u,v,.018) for u,v in
         [(-.081,.851),(.253,.851),(.037,.565),(.302,.565),(-.191,.134),(-.045,.444),(-.309,.444)]],(0,-1,1))
    if not rig.level:
        for s in SIGNS:
            for t in (.163,.837):
                mark('Enamel bolt',ALLOY,[pt(.381*s+.023*cos(i*pi/3),t+.016*sin(i*pi/3),.016) for i in range(6)],(0,-1,1))


def ingot(x,y,z,w,paint=CHALK):
    """Split isometric cube, the repeated mass-storage and output mark."""
    for color,poly in [(paint,[(0,.51),(-.463,.257),(0,.026),(.463,.257)]),
                       (ALLOY,[(-.468,.198),(-.029,-.042),(-.029,-.522),(-.468,-.256)]),
                       (SILVER,[(.468,.198),(.029,-.042),(.029,-.522),(.468,-.256)])]:
        mark('Mass',color,[(x+w*u,y+w*v,z) for u,v in poly],(0,0,1))


def lamps(x,y,z,w,h,paint=ION,back=False):
    if rig.level==2:return
    direction=1 if back else -1
    cover('Socket',GUN,x,y,z,w,.081,h,.24*h,.012)
    face('Running lamp',paint,x,y+direction*.043,z,w*.654,h*.299,.089*h,not back)
    if not rig.level:
        for s in SIGNS:
            face('Latch',GOLD,x+s*.41*w,y+direction*.043,z,w*.052,h*.32,.029*h,not back)
