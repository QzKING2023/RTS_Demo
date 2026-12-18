"""Tactical LOD. Trace the approved horizontal frame stations and fittings in the editable unit.
Build connected plating instead of independently collapsing each strip of armour. All pivots retained.
"""
from foundry import *
from collections import defaultdict
def extent(v):
    return [(min(q),max(q)) for q in zip(*v)]
def rows(source,n):
    pts=defaultdict(list)
    for p in source[n]:pts[round(p.z,5)].append(p)
    def loop(ps):return sorted(ps,key=lambda v:atan2(v.x,-v.y))
    return [loop(v) for h,v in sorted(pts.items()) if len(v)>=10]
def sample(source,key,i):
    pts=rows(source,key)[i]
    if len(pts)==32:
        pts=pts[:1]+pts[2:15:2]+pts[15:17]+pts[17:31:2]+pts[31:]
    return pts
def fit(profile,target):
    if len(profile)==len(target):return target
    dims=extent(profile);wanted=extent(target)
    return [Vector([c+(p[i]-a)*(d-c)/(b-a) if b-a>1.e-6 else c
        for i,((a,b),(c,d)) in enumerate(zip(dims,wanted))]) for p in profile]
def hull(uid,src):
    if uid==114:keel,boot,belt,top='Hull.Keel.Gunmetal','Hull.Boot.Ink','Hull.Belt.Mechanism','Hull.Deck.Steel'
    elif uid in (117,142):keel,boot,belt,top=['Hull.Shell.'+m for m in ('Gunmetal','Ink','Mechanism','Steel')]
    else:keel,boot,belt,top='Hull.Run.Gunmetal','Hull.Flare.Ink','Hull.Flare.Mechanism','Hull.Flare.Alloy'
    b=sample(src,boot,0);mid=sample(src,belt,1);cap=sample(src,top,-1)
    mid=fit(b,mid);cap=fit(b,cap)
    z=min(p.z for p in src[keel])
    if uid==114:
        stem=min(p.y for p in src['Hull.Prow.Armor'])
        for p in cap:
            if p.y==min(q.y for q in cap) or p.y<stem+.04:p.y=stem
    # Preserve the actual keel extremum and stern overhang at water level.
    sole=[Vector((p.x*.47,p.y*.87,z)) for p in b]
    loft('Moulded stations',[GUN,DARK,ALLOY,GUN,GREY],[sole,b,mid,cap])
    if uid in (143,144):
        b=sample(src,'Hull.FlightDeck.Gunmetal',0)
        edge=sample(src,'Hull.FlightDeck.Alloy',-1)
        cap=sample(src,'Hull.FlightDeck.Mechanism',-1)
        loft('Flight deck',[GUN,SILVER,GUN,DARK],[b,fit(b,edge),fit(b,cap)])
def bounds_box(label,col,v,taper=1,flat=False,beam=False):
    (x,X),(y,Y),(z,Z)=extent(v)
    w,d,h=X-x,Y-y,Z-z
    if flat:
        if w*d>1.e-7:label_top(label,col,(x+X)/2,(y+Y)/2,Z,w,d)
        return
    if min(w,d,h)<.00001:return
    if beam:
        # Six long faces with the same end planes as the original trainable barrel.
        cross(label,col,(y+Y)*.5,d,[(x,z),(X,z),(X,Z),(x,Z)])
        return
    cx,cy=(x+X)/2,(y+Y)/2
    loft(label,col,[[(cx+u*s,cy+v*s,a) for u,v in octagon(w,d,0)] for a,s in ((z,1),(Z,taper))])
def pieces(o):
    # Keep distinct cheek plates, side paint, portal shutters etc. as distinct silhouettes.
    count=len(o.data.vertices)
    graph=[[] for i in range(count)]
    for e in o.data.edges:
        a,b=e.vertices
        graph[a].append(b);graph[b].append(a)
    seen=set()
    for j in range(count):
        if j in seen:continue
        todo=[j];verts=[];seen.add(j)
        while todo:
            i=todo.pop()
            verts.append(o.matrix_world@o.data.vertices[i].co)
            for k in graph[i]:
                if k not in seen:seen.add(k);todo.append(k)
        yield verts
def mainbody(uid,src,obs):
    hull(uid,src)
    blocks={'Bridge','Citadel','House','Crown','Pilothouse','Mast','Optics','Array','Director','Funnels','Trunks',
            'Trunk','Gallery','Island','Controller','Battery','Cantilever','Sponson','Shield','Shoulder','RadarSeat',
            'Skirt','Barbettes','Barbette','Sash','Davit','PointDefense','Races','Turntable','Race','Engine','Transom','Stow'}
    for k,o in obs.items():
        feat=k.split('.')[1];slot=o['slot']
        if feat in ('Launch','Touchdown','Catapult','WorkPad'):
            for vs in pieces(o):
                if feat in ('Catapult','WorkPad','Touchdown'):bounds_box('Strip',slot,vs,flat=True)
                elif feat=='Launch':
                    ps=[p for p in vs if p.z>=max(q.z for q in vs)-.00002]
                    if len(ps)!=4:continue
                    c=sum(ps,Vector())/4
                    mark('Arrows',slot,sorted(ps,key=lambda p:atan2(p.y-c.y,p.x-c.x)),(0,0,1))
            continue
        if feat in ('Tubes','ASW') and slot==GREY:
            for s in (-1,1):
                tube=[p for p in src[k] if s*p.x>0]
                if tube:bounds_box('Launcher',IRON,tube,.76)
            continue
        if feat not in blocks and slot not in (TEAM,ION):continue
        if feat=='Engine' and slot not in (WHITE,TEAM,ION):continue
        if slot in (RUB,GOLD,CHALK):continue
        if feat in ('Races','Race','Turntable') and slot not in (GUN,SILVER):continue
        for vs in pieces(o):
            span=sorted([b-a for a,b in extent(vs)])
            if span[2]<.079 and slot not in (TEAM,ION,TAIL):continue
            if span[1]<.035 and slot not in (TEAM,ION,TAIL,LED):continue
            if min(span)<.00001:continue
            if feat in ('Citadel','Bridge') and span[2]<.162 and slot not in (TEAM,ION):continue
            if feat in ('Trunks','Trunk','Funnels','Mast','Director','House','Citadel','Bridge','Island','Crown') and slot in (ALLOY,GREY,GUN,DARK):
                bounds_box(feat,slot,vs,.78)
            else:bounds_box(feat,slot,vs,flat=span[0]<.013 and (max(v.z for v in vs)-min(v.z for v in vs))<=span[0]+.0001)
def mechanical(uid,key,src,obs):
    allp=sum(src.values(),[])
    if key.startswith('Jet') or key.startswith('Screw'):
        (x,X),(y,Y),(z,Z)=extent(allp)
        cx,cy,cz=(X+x)*.5,(Y+y)*.5,(Z+z)*.5
        cross('Propeller',ALLOY,cy,Y-y,[(cx,z),(X,cz),(cx,Z),(x,cz)])
    elif key.startswith(('Bay','AftBay')):
        bounds_box('Launch door',SILVER,allp)
        for k,o in obs.items():
            if o['slot']==GOLD:bounds_box('Stripe',GOLD,src[k],flat=True)
    elif key in ('Main','Upper','Fore','MountA','MountB','MountY'):
        bounds_box('Gunhouse',ALLOY,allp,.82)
        for k,o in obs.items():
            if o['slot'] in (TEAM,WHITE):
                for vs in pieces(o):
                    # Tactical roof, with the original pair of seat stripes at the upper face.
                    if o['slot'] in (TEAM,WHITE):
                        Z=max(p.z for p in allp)+(.0015 if o['slot']==TEAM else .0007)
                        if max(p.z for p in vs)-min(p.z for p in vs)<.025:
                            vs=[Vector((p.x,p.y,Z)) for p in vs]
                        else:
                            (x,X),(y,Y),(z,_)=extent(vs)
                            vs=[Vector((x,y,z)),Vector((X,Y,Z))]
                    bounds_box('Casing',o['slot'],vs,flat=True)
    elif 'Pitch' in key or 'Recoil' in key or 'Slide' in key or key.endswith('Elev') or key=='Barrel':
        # Multiple tubes belong to one linked carriage. Keep a separate line for every bore.
        xs=sorted({round((min(p.x for p in vs)+max(p.x for p in vs))*.5,4) for o in obs.values() for vs in pieces(o)})
        if len(xs)>4:xs=[0.]
        chunks={x:[] for x in xs}
        for o in obs.values():
            for vs in pieces(o):
                c=sum(p.x for p in vs)/len(vs)
                chunks[min(xs,key=lambda x:abs(c-x))].extend(vs)
        for vs in chunks.values():
            if vs:bounds_box('Tube',IRON if ('Pitch' in key or key=='Slide') else GREY,vs,beam=True)
    else:
        o=max(obs.values(),key=lambda ob:max(b-a for a,b in extent(src[ob['source_node']])))
        neutral=GUN if key in ('Optic','Radar') else ALLOY if key.startswith('Service') else o['slot']
        bounds_box('Mechanism',neutral,allp,.88 if key.startswith(('AA','Guard','Point')) else 1)
        for k,ob in obs.items():
            if ob['slot'] in (TEAM,ION,TAIL):
                for vs in pieces(ob):bounds_box('Highlight',ob['slot'],vs)
def dorsal(orig,far):
    part('Hull')
    # Trace each stationary dorsal lid. The lifting leaf belongs to the separate Hatch part.
    count=0
    for ob in orig.children:
        if ob.get('source_node') not in ('Hull.Recovery.Ink','Hull.Recovery.Alloy'):continue
        for vs in pieces(ob):
            (x,X),(y,Y),(z,Z)=extent(vs)
            w=X-x;d=Y-y
            if w<.086 or d<.069:continue
            u=(X+x)/2;v=(y+Y)/2
            if ob['slot']==RUB:
                if d>.35:continue
                label_top('Well',RUB,u,v,Z,w,d,0 if far else .027)
            elif d<.192:
                count+=1
                if far:label_top('Tube cover',ALLOY,u,v,Z,w,d)
                else:box('Deck closure',ALLOY,u,v,(z+Z)/2,w,d,Z-z,.025)
            elif d>.35:label_top('Service runway',IRON,u,v,Z,w,d,.024)
    assert count==15,count
def submerged(uid,key,src,obs):
    def exact(o):
        low=bpy.data.objects.new(o.name+' tactical',o.data.copy())
        low.parent=rig.mounts[rig.level,key];low.location=o.location
        rig.collections[rig.level,key].objects.link(low)
        if len(low.data.materials)>1:low.data.materials.pop(index=1)
        while low.data.uv_layers:low.data.uv_layers.remove(low.data.uv_layers[0])
    if key=='Hull':
        sections=defaultdict(dict)
        for k,vs in src.items():
            if k.startswith('Hull.Pressure.'):
                for p in vs:sections[round(p.y,5)][round(p.x,5),round(p.z,5)]=p
        rings=[]
        for y,stations in sorted(sections.items()):
            pts=list(stations.values())
            if len(pts)<8:continue
            (x,X),_,(z,Z)=extent(pts)
            def score(p,t):return 2*(p.x*cos(t)/(X-x)+(p.z-(z+Z)/2)*sin(t)/(Z-z))
            ring=[max(pts,key=lambda p:score(p,t*pi/6)) for t in range(12)]
            # Retain a shallow shoulder and both vertical extrema on the keel and back.
            ring[3]=max(pts,key=lambda p:(p.z,-abs(p.x)))
            ring[9]=min(pts,key=lambda p:(p.z,abs(p.x)))
            assert len({tuple(v) for v in ring})==12,(uid,y,len(stations))
            rings.append(ring)
        (x,X),(y,_),(z,Z)=extent(rings[0]);h=(Z+z)/2
        bow=min(v.y for v in src['Hull.Tube.Gunmetal'])
        nose=[[(p.x*a,y+(bow-y)*d,h+(p.z-h)*a) for p in rings[0]] for a,d in ((.092,1),(.721,.31))]
        rows=nose+rings
        hullpaint=[(DARK if j in (0,1) or n<3 else GREY if n<6 else GUN)
            for j in range(len(rows)-1) for n in range(12)]+[GUN,GUN]
        geo('Pressure body',hullpaint,sum(rows,[]),
            [(i*12+j,i*12+(j+1)%12,(i+1)*12+(j+1)%12,(i+1)*12+j)
            for i in range(len(rows)-1) for j in range(12)]+[tuple(range(11,-1,-1)),tuple(range((len(rows)-1)*12,len(rows)*12))])
        if uid==120:dorsal(rig.mounts[0,key],True)
        for k,o in obs.items():
            if not k.startswith('Hull.'):continue
            f=k.split('.')[1]
            if f in ('Spine','Backing','Casing','Fairwater','Fins','Pylon') and o['slot']!=TAIL:exact(o)
            elif f=='Sail' and not k.endswith('Alloy'):
                if k.endswith('Gunmetal'):bounds_box('Fin trunk',GUN,src[k],.78)
                elif k.endswith('Seat') or k.endswith('Ceramic'):bounds_box('Roof',o['slot'],src[k],flat=True)
                else:exact(o)
            elif f=='Stripe':
                for vs in pieces(o):
                    (x,X),(y,Y),(z,Z)=extent(vs)
                    if Z-z>.024:
                        bounds_box('Seat band',TEAM,vs)
                    else:bounds_box('Shoulder stripe',TEAM,vs,flat=True)
            elif k in ('Hull.Chine.Armor','Hull.Chine.Ceramic','Hull.Chine.Seat','Hull.Array.Steel','Hull.Array.Gunmetal','Hull.Array.Alloy'):
                for vs in pieces(o):bounds_box('Lateral plate',o['slot'],vs,.94)
        # Open-ended ring at tactical scale. Use measured radius and endplanes of the approved propulsor.
        duct=sum((v for n,v in src.items() if n.startswith('Hull.Duct.')),[])
        (x,X),(y,Y),(z,Z)=extent(duct)
        cy=(z+Z)*.5;r=(X-x)*.5
        rings=[[(r*d*cos(j*pi/5),t,cy+r*d*sin(j*pi/5)) for j in range(10)] for t,d in ((y,1),(Y,.878),(Y,.7))]
        loft('Duct',[GREY,SILVER],rings,caps=False)
        neck=[p for n,vs in src.items() if n.startswith(('Hull.Tail.','Hull.Nacelle.')) for p in vs]
        disc('Pump collar',[GUN,TEAM,GUN,GUN],(0,y,cy),[(0,r*.78),(-.57*(Y-y),r*.81),(y-min(v.y for v in neck),r*.963)],'Y',10)
    elif key.startswith('Shutter'):
        # The steel skin already follows the curved surface and signed hinge. Keep its outer face.
        for k,o in obs.items():
            if k.endswith('.Steel'):exact(o)
    elif key=='JetC':
        (_,X),(y,Y),(z,Z)=extent(sum(src.values(),[]))
        disc('Rotor',DARK,(0,(Y+y)/2,(Z+z)*.5),[((y-Y)*.13,X),((Y-y)*.2,X*.65)],'Y',8)
    elif key=='Hatch':
        for k,o in obs.items():
            if k.endswith('Steel'):
                bounds_box('Dorsal shutter',ALLOY,max(pieces(o),key=len))
            else:bounds_box('Catch',ION,src[k],flat=True)
    else:
        for o in obs.values():exact(o)
def tactical(uid,key,orig):
    part(key)
    obs={o['source_node']:o for o in orig.children if o.type=='MESH'}
    src={n:[o.matrix_world@v.co for v in o.data.vertices] for n,o in obs.items()}
    if uid in (104,120):return submerged(uid,key,src,obs)
    if key=='Hull':mainbody(uid,src,obs)
    else:mechanical(uid,key,src,obs)
