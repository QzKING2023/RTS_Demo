"""Sample the exported rigid parts in aircraft coordinates. No simulations or Colliders."""
import math,re
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree
from fleet import *
from motions import chains

def curves(t):
    swing=math.sin(t*2*math.pi)
    def ramp(a,b):
        f=max(0,min(1,(1-abs(2*t-1)-a)/(b-a)))
        return f*f*(3-2*f)
    return dict(Stroke=.5-.5*math.cos(t*2*math.pi),Swing=swing,First=max(0,swing),Second=max(0,-swing),
                Open=ramp(.04,.4),Drop=ramp(.42,.92),Spin=t,Vector=ramp(0,.212),Shutter=ramp(.015,.22)-ramp(.77,.85),
                Transfer=ramp(.23,.43)-ramp(.63,.765),Lower=ramp(.434,.5)-ramp(.561,.626),Park=ramp(.85,1))

def transform(d,queue,values):
    m=Matrix.Identity(4)
    for motion in queue:
        k=motion['axis']
        v=motion['amount']*values[motion['curve']]
        if k in ('X','Y','Z'):
            center=d[motion['part']].origin
            m=Matrix.Translation(center) @ Matrix.Rotation(math.radians(v),4,k) @ Matrix.Translation(-center) @ m
        else:
            shift={'Across':(v,0,0),'Slide':(0,v,0),'Down':(0,0,-v)}
            m=Matrix.Translation(shift[k]) @ m
    return m

def interface(d,a,b,lo,hi):
    """Confine touching triangle pairs to the joint, sleeve or pylon where parts meet."""
    def stem(s):return re.sub(r'(Fore|Rear|Aft)?[LR][123]?$','',s)
    def at(center,x,y,z):
        return all(abs(q-center[i])<=extent for i,extent in enumerate((x,y,z)) for q in (lo[i],hi[i]))
    if 'Hull' in (a,b):
        k=a if b=='Hull' else b
        part=stem(k)
        c=d[k].origin
        if part in ('Elevon','Flap','Tab'):return at(c,.87,.09,.08)
        if part=='Cannon':return at(c,.087,.163,.084)
        if part=='Vector':
            # Shaft is the only contact. Keep the swept nose and nozzle clear.
            return at(c,.353,.112,.112) and (lo[0]>.12+c.x or hi[0]<c.x-.12)
        if part=='Pod':return at(c,.4,.126,.126)
        if part=='Optic':return at(c,.18,.19,.15)
        if part=='Radar':return at(c,.17,.17,.032)
        if part=='Indicator':return at(c,.114,.114,.071)
        if part=='Crown':return at(c,.29,.35,.145)
        if part=='Pitch':return lo[2]>.26 and at(c,.25,.265,.144)
        if part=='Mount':return at(c,.14,.14,.15)
        if part=='Gimbal':return lo[2]>.425 and at(c,.14,.14,.125)
        if part=='Crane':return at(c,.222,.16,.044)
        if part=='Latch':return at(c,.039,1.057,.05) if c.z<.1 else at(c,.091,.142,.171)
        if part=='Bomb':return lo[2]>c.z+.043 and at(c,.11,.38,.114)
        if part=='Torpedo':
            # The rack is under the bridge, aft of the long torpedo's centre.
            return lo[2]>c.z+.075 and at(Vector((0,-.052,c.z)),.11,.418,.144)
        return False
    x,y=sorted((stem(a),stem(b)))
    if (x,y) in [('Crane','Guide'),('Crane','Hook'),('Guide','Hook')]:
        if a[len(stem(a)):]!=b[len(stem(b)):]:return False
        return lo[2]>(.402 if x=='Crane' else .08) and hi[2]<(.48 if x=='Crane' else .29)
    if (x,y) in [('Gimbal','Mount'),('Gimbal','Tube'),('Mount','Tube')]:
        if a[-1]!=b[-1]:return False
        return at(d['Mount'+a[-1]].origin,.218,.213,.137)
    if (x,y) in [('Crown','Pitch'),('Crown','Tube'),('Pitch','Tube')]:
        return at(d['Crown'].origin,.268,.267,.185)
    return False

def exercise(code,level,d):
    commands=chains(code)
    pairs={}
    low=10
    phases=sorted(set([k/40 for k in range(41)]+[.056,.106,.11,.115,.215,.217,.265,.2805,.313,.315,.3825,.385,.425]))
    solid=d['Hull'].hull()
    for t in phases:
        rate=curves(t)
        ms={role:transform(d,commands.get(role,[]),rate) for role in d}
        root=ms['Hull'].inverted()
        if rate['Drop']>0:assert rate['Open']>.999
        if rate['Lower']>0:assert rate['Transfer']>.999
        if rate['Transfer']>0:assert rate['Shutter']>.999
        if rate['Park']>0:assert not any(rate[k] for k in ('Shutter','Transfer','Lower'))
        geom={}
        for role,piece in d.items():
            matrix=root@ms[role]
            points=piece.vertices if role=='Hull' else [matrix@v for v in piece.vertices]
            tree=solid if role=='Hull' else BVHTree.FromPolygons(points,piece.faces,all_triangles=True)
            stand=stand_height(code)/radius(code)
            if family(code)=='lifters':stand*=1-rate['Park']
            low=min(low,min((ms['Hull']@v).z for v in points)+stand)
            for key,(prev,other) in geom.items():
                hit=tree.overlap(other)
                if not hit:continue
                if rate['Drop']>=.13 and any(name in ('Bomb','BombL','Torpedo') for name in (key,role)):
                    raise AssertionError((code,level,t,'released store',key,role))
                pair=pairs.setdefault((key,role),[0,t,t,[99]*3,[-99]*3])
                pair[0]+=1
                pair[2]=t
                for a,b in hit:
                    for axis in range(3):
                        one=[points[n][axis] for n in piece.faces[a]]
                        two=[prev[n][axis] for n in d[key].faces[b]]
                        pair[3][axis]=min(pair[3][axis],max(min(one),min(two)))
                        pair[4][axis]=max(pair[4][axis],min(max(one),max(two)))
            geom[role]=points,tree
    for (a,b),(_,start,end,lo,hi) in pairs.items():
        assert interface(d,a,b,lo,hi),(code,level,a,b,start,end,lo,hi)
    assert low>-.0001,(code,level,'below ground',low)
    if family(code)=='maritime':
        # Check the exit as well as interpenetration. At full travel the top of
        # the store must be visibly clear of both open doors in side elevation.
        def zrange(role):
            m=transform(d,commands[role],curves(.5))
            return [(m@v).z for v in d[role].vertices]
        gap=min(min(zrange(k)) for k in ('LatchL','LatchR'))-max(zrange('Torpedo'))
        assert gap>.035,(code,level,'release gap',gap)
    if code in FREIGHT:
        assert len([r for r in d if r.startswith('Gate')])==len(transfer(code))
        for k,s,y in transfer(code):
            use=curves(.265)
            hook=d['Hook'+k].origin
            below=transform(d,commands['Hook'+k],use)@hook
            assert abs(below.z-hook.z+.322)<.00001 and abs(below.x-hook.x-s*.393)<.00001
            assert s*below.x>FREIGHT[code][0]*.5
            assert (transform(d,commands['Hook'+k],curves(.425))@hook-hook).length<.0001
    return f'minZ {max(0,low):.4f} joints {len(pairs)}'
