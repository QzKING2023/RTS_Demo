"""The common Atlas family. Cast shoes, diagonal corner seams, ownership and rank markings."""
from industrial import *
from catalog import tier

ROOTS = [('Foundation',None,(0,0,1)), ('Upper','Foundation',(0,0,1))]


def number(code, x, y, z, h):
    """Condensed stencil on the front panel. All 15 codes have their own geometry."""
    if rig.level:return
    face('ID plaque',RUB,x,y,z,3.24*h,1.53*h,.18*h)
    glyphs=('abcdef','bc','abged','abgcd','fgbc','afgcd','afgecd','abc','abcdefg','afgbcd')
    bars={'a':(0,.423,.56,.15),'b':(.212,.21,.155,.252),'c':(.212,-.21,.155,.252),
          'd':(0,-.423,.56,.15),'e':(-.212,-.21,.155,.252),'f':(-.212,.21,.155,.252),
          'g':(0,0,.56,.15)}
    for i,k in enumerate(str(code)):
        t=x+h*(i-1)*.769
        if k=='1':
            mark('Stencil',CHALK,[(t+u*h,y-.003,z+h*v) for u,v in
                [(-.226,.159),(.027,.5),(.202,.5),(.202,-.5),(-.009,-.5),(-.009,.207),(-.226,-.016)]],(0,-1,0))
        else:
            for name in glyphs[int(k)]:
                u,v,w,d=bars[name]
                face('Stencil',CHALK,t+h*u,y-.003,z+h*v,h*w,h*d)
    for sign in SIGNS:dot('Rivet',ALLOY,(x+sign*1.35*h,y-.003,z),.083*h,'Y',6)


def pips(t,x,y,z,width,height,paint=GOLD):
    label_top('Tier recess',GUN,x,y,z+.002,width,height,.17*min(width,height))
    step=width/4
    for i in range(t):
        label_top('Tier',paint,x+step*(i-(t-1)/2),y,z+.005,step*.663,height*.595)


def dial(x,y,z,r,material=TEAM):
    """Round enamel boss in the side of a casting."""
    s=1 if x>0 else -1
    c=(x,y,z)
    if rig.level==2:
        dot('Pivot',material,c,r,'X',8,s)
        return
    disc('Socket',[IRON,DARK,GUN,IRON],c,[(-s*.022,r),(.012*s,r),(.026*s,r*.8)],'X',12)
    dot('ID band',material,(x+s*.028,y,z),r*.754,'X',12,s)
    dot('Gasket',GUN,(x+s*.03,y,z),r*.527,'X',10,s)
    if not rig.level:
        disc('Hex cap',[GREY,ALLOY,IRON,ALLOY],c,[(s*.026,r*.392),(s*.042,r*.392),(s*.05,.32*r)],'X',6)
        dot('Recess',DARK,(x+s*.052,y,z),r*.16,'X',6,s)
        for i in range(6):
            a=i*pi/3
            dot('Stud',SILVER,(x+s*.014,y+.883*r*cos(a),z+.883*r*sin(a)),r*.041,'X',6,s)


def plinth(code, l, t, narrow=False):
    """Low stepped ground casting. Keep a deep visible joint between sill and superstructure."""
    part('Foundation')
    w=.81 if narrow else .955
    if l==2:
        box('Bed',GUN,0,0,.133,2*w,2*w,.266,.195)
        return
    plate('Gusset', [GUN,IRON,IRON,IRON],0,[
        (.026,1.78*w,-.89*w,.89*w,.169),(.152,1.94*w,-.97*w,.97*w,.236),
        (.242,1.94*w,-.97*w,.97*w,.236)],.009)
    box('Nickel sill',GREY,0,0,.224,1.997*w,1.997*w,.055,.251,.007,True)
    box('Upper seam',RUB,0,0,.258,1.907*w,1.907*w,.047,.217,.006)
    for s in SIGNS:
        for k in SIGNS:
            x,y=s*w*.717,k*w*.717
            box('Foot',RUB,x,y,.079,.605*w,.605*w,.158,.124,.011)
            box('Shoe',DARK,x,y,.144,.619*w,.619*w,.103,.134,.009)
            if l: continue
            face('Clamp',IRON,x,1.029*w*k,.146,.236,.075,.012,k<0)
            face('Safety light',GOLD,x,1.032*w*k,.146,.142,.033,.009,k<0)
            label_side('Flange',IRON,s*1.029*w,y,.145,.213,.053)
            for a in SIGNS:dot('Key',ALLOY,(1.032*w*s,y+a*.07,.145),.017,'X',6,s)
        if l: continue
        box('Flank lock',GUN,s*.966*w,0,.152,.073,.606,.144,.031,.008)
        label_side('Slatted vent',RUB,s*(.966*w+.039),0,.154,.495,.083,.02)
        for i in range(6):
            label_side('Flute',DARK,s*(.966*w+.042),(i-2.5)*.079,.156,.043,.067)
    if not l:
        cover('Front panel',GREY,0,-.969*w,.151,.528,.073,.195,.042,.008)
        number(code,0,-.969*w-.038,.15,.102)
        face('Recess',RUB,0,.973*w,.169,.684,.088,.016,False)
        for i in range(6):face('Key',ALLOY,(i-2.5)*.102,.978*w,.171,.053,.03,front=False)


def bearings(z,rl,rh):
    """Fixed deck termination, with a separate turntable that starts at z."""
    l=rig.level
    n=[32,16,10][l]
    if l==2:
        disc('Cradle',DARK,(0,0,z),[(-.147,rl),(0,rh)],n=n)
        return
    disc('Cast crown',[GUN,GREY,RUB,GUN,DARK],(0,0,z),
         [(-.162,rl),(-.088,rl),(-.041,rh),(-.001,rh)],n=n)
    if not l:
        ring('Index ring',[GUN,ALLOY,GUN,GUN],(0,0,z),
            [(rl-.018,-.112),(rl+.006,-.112),(rl+.006,-.08),(rl-.018,-.08)],n)
        for i in range(24):
            local((0,0,z),i*15,'Z')
            label_top('Index',GOLD if not i%3 else SILVER,rl+.006,0,-.078,.019,.031)
        local((0,0,0))
