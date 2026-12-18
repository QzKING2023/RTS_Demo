"""Parametric assemblies used by the Arachne design scripts. Y up; bow at +Z."""
from yard import rect,cos,sin,pi
SIDES=[(-1,'R'),(1,'L')]
def stack(v,k,m,levels):
    v.plates(k,m,[(y,rect(x,z,w,d,c)) for y,x,z,w,d,c in levels])
def core(v,outline,deck,depth):
    # Each station is (half-beam, forward distance). Close both sides at the stem.
    def shell(s,rake):
        edge=[(a*s,b*rake) for a,b in outline]
        return edge+[(-a,b) for a,b in edge[::-1]]
    for m,seq in [
        ('Gunmetal',[(-depth,.41,.858),(-depth*.68,.76,.931),(-.026,.944,.972)]),
        ('Ink',[(-.046,.946,.973),(.022,.956,.978)]),
        ('Mechanism',[(.018,.955,.977),(deck*.61,1,.999),(deck*.93,.972,1)]),
        ('Alloy',[(deck*.89,.977,.999),(deck,.945,.996)]),
        ('Steel',[(deck-.004,.909,.978),(deck+.011,.896,.97)])]:
        v.plates('Hull.Shell',m,[(y,shell(s,rake)) for y,s,rake in seq])
    v.marker('Waterline','Hull',(0,0,0))
def jets(v,z,x,y,r):
    for s,side in SIDES:
        u=x*s;k='Jet'+side
        for material,offset,rad,d in [('Alloy',.79,1.1,2.15),('Gunmetal',-.28,1,.31),('Ink',-.45,.86,.11)]:
            v.drum('Hull.Propulsion',material,u,y,z+offset*r,rad*r,r*d,16,'z')
        v.group(k,'Hull',(u,y,z-.56*r),'Z',[-360,360],s*145)
        v.drum(k,'Steel',u,y,z-.59*r,.24*r,.35*r,10,'z')
        for j in range(6):
            a=j*pi/3
            v.loft(k,'Steel',[[(u+r*(dx*cos(a)-dy*sin(a)),y+r*(dx*sin(a)+dy*cos(a)),z+dz*r) for dx,dy in [(.11,-.09),(.715,.065),(.703,.265),(.16,.133)]] for dz in [-.599,-.525]])
        v.marker('Wake.'+side,'Hull',(u,y,z-.77*r),(0,0,-1))
def tubes(v,x,y,z,r,count=2):
    for s,side in SIDES:
        for j in range(count):
            t=z+(j-(count-1)/2)*r*2.27
            for m,rad,off,d in [('Steel',1,0,.89),('Ink',.785,.42,.126),('Mechanism',.532,.49,.04)]:
                v.drum('Hull.ASW',m,s*(x+r*off),y,t,r*rad,r*d,12,'x')
        v.marker('ASW.'+side,'Hull',(s*(x+.54*r),y,z),(s,0,0))
def gun(v,key,x,y,z,k=1,count=2,length=.91,preview=46):
    # y is the deck. All shields rotate; trunnion, sleeves and recoil move with their own axis.
    elev=key+'Pitch';slide=key+'Recoil'
    h=y+.19*k;reach=length/k
    for m,r,t,q in [('Ink',.285,.033,.085),('Steel',.26,.075,.035)]:
        v.drum('Hull.Races',m,x,y+t*k,z,r*k,q*k,16)
    v.group(key,'Hull',(x,y+.087*k,z),'Y',[-180,180],preview)
    v.group(elev,key,(x,h,z+.128*k),'X',[-36,0],-14)
    v.group(slide,elev,(x,h,z+.128*k),'linearZ',[-.065*k,0],-.04*k)
    def b(m,X,Y,Z,w,a,d,c=.026):
        v.box(key,m,x+X*k,y+Y*k,z+Z*k,w*k,a*k,d*k,c*k,min(c*.32,.008,a*.2)*k)
    b('Gunmetal',0,.187,-.032,.451,.198,.448,.063)
    b('Armor',0,.286,-.096,.354,.066,.273,.048)
    b('Glass',0,.321,-.142,.198,.03,.101,.022)
    b('Lamp',0,.326,-.092,.146,.017,.009,.004)
    for s,_ in SIDES:
        stack(v,key,'Ceramic',[(y+a*k,x+s*q*k,z+t*k,w*k,d*k,.04*k) for a,q,t,w,d in [(.105,.213,0,.127,.501),(.233,.211,-.014,.135,.454),(.332,.188,-.044,.101,.324)]])
        b('Seat',s*.19,.333,-.054,.068,.007,.235,.01)
        v.drum(key,'Warning',x+s*.278*k,h,z+.088*k,.042*k,.021*k,10,'x')
    for j in range(count):
        X=x+(j-(count-1)/2)*(.129 if count<3 else .107)*k
        for m,a,end,r in [('Mechanism',.094,.333,.056),('Alloy',.318,.405,.045),('Gunmetal',.372,reach-.08,.029),('Seat',reach-.164,reach-.138,.037),('Steel',reach-.114,reach,.043),('Ink',reach-.001,reach+.005,.027)]:
            v.drum(elev if a==.094 else slide,m,X,h,z+(a+end)*k/2,k*r,k*(end-a),10,'z')
        v.marker(key+'.Muzzle.'+str(j+1),slide,(X,h,z+length+k*.005))
def aa(v,key,x,y,z,k=1,preview=-52):
    v.drum('Hull.PointDefense','Gunmetal',x,y+.048*k,z,.178*k,.118*k,14)
    v.group(key,'Hull',(x,y+.103*k,z),'Y',[-180,180],preview)
    h=y+.192*k
    v.group(key+'Pitch',key,(x,h,z-.034*k),'X',[0,70],42)
    v.box(key,'Armor',x,y+.182*k,z+.031*k,.283*k,.147*k,.242*k,.04*k,.013*k)
    v.box(key,'Seat',x,y+.256*k,z+.046*k,.172*k,.01*k,.052*k,.009*k)
    for s,side in SIDES:
        u=x+s*.067*k
        v.drum(key+'Pitch','Mechanism',u,h,z-.126*k,.041*k,.168*k,8,'z')
        v.drum(key+'Pitch','Ink',u,h,z-.239*k,.021*k,.21*k,8,'z')
        v.marker(key+'.'+side,key+'Pitch',(u,h,z-.344*k),(0,0,-1))
def lettering(v,key,text,p,dx,dy,height,m='Stencil'):
    # Narrow stencil stroke polygons, centered on p. dx follows reading direction, dy points up.
    digits={'0':'abcedf','1':'bc','2':'abged','3':'abgcd','4':'fgbc','5':'afgcd','6':'afgcde','7':'abc','8':'abcdefg','9':'abfgcd'}
    segments={'a':(0,.44,.51,.12),'b':(.205,.22,.123,.46),'c':(.205,-.22,.123,.46),'d':(0,-.44,.51,.12),'e':(-.205,-.22,.123,.46),'f':(-.205,.22,.123,.46),'g':(0,0,.51,.12),'tick':(.12,.374,.19,.13)}
    def tr(x,y):return tuple(a+height*(b*x+c*y) for a,b,c in zip(p,dx,dy))
    for i,char in enumerate(str(text)):
        for seg in list(digits[char])+(['tick'] if char=='1' else []):
            x,y,w,h=segments[seg]
            x+=(i-(len(str(text))-1)/2)*.68-(.085 if char=='1' else 0)
            face=[tr(x+u*w/2,y+a*h/2) for u,a in [(-1,-1),(1,-1),(1,1),(-1,1)]]
            v.parts.setdefault(key+'.'+m,[]).append(face)
def topsign(v,x,y,z,k=1):
    v.plate('Hull.Insignia','Stencil',[(x+u*k,z+t*k) for u,t in [(-.074,-.055),(0,.117),(.074,-.055)]],y,.004)
    for j,m in enumerate(['Stencil','Warning']):
        v.box('Hull.Insignia',m,x,y+.002,z-(.104+.066*j)*k,.202*k,.005,.047*k,.008)
def vents(v,x,y,z,w,d,n=5):
    v.box('Hull.Cooling','Ink',x,y,z,w,.026,d,.026,.004)
    for j in range(n):
        v.box('Hull.Cooling','Alloy',x,y+.016,z+(j-(n-1)/2)*d/(n+.2),w*.84,.017,d/(2.1*n),.007)
