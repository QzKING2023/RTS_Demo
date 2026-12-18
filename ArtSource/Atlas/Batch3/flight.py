"""Read the fixed Batch 2 viewer buffers. No recentering, rescaling or authoring on the aircraft."""
from pathlib import Path
import sys,base64,gzip,struct,json,re,functools,hashlib
from yard import ROOT,WORK,HERE,OUT,DOC,dump,read,role
SOURCE=ROOT/'Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html'
@functools.lru_cache()
def web():
    html=SOURCE.read_bytes()
    meta=json.loads(re.search(rb"const meta=(\{.*?\});\r?\n",html)[1])
    data=gzip.decompress(base64.b64decode(re.search(rb"const zipped=Uint8Array.from\(atob\('([^']+)'\)",html)[1]))
    assert meta['stride']==20 and len(data)>=meta['vertexBytes']
    return meta,data
@functools.lru_cache()
def airframe(uid):
    meta,data=web()
    unit=meta['scene'][str(uid)]
    scale=unit['size']
    coords={};colors={}
    keys=['Ink','Gunmetal','Mechanism','Steel','Armor','Ceramic','Stencil','Seat','Warning','Lamp','SeatLight','Beacon','Glass','Alloy']
    for group in unit['lods'][0]:
        start=group['start']*20;end=start+group['count']*20
        for x,y,z,u,v,w,paint,a,b in struct.iter_unpack('<fffbbbBHH',data[start:end]):
            # Model (X,Y,Z) from the FBX reader -> world (X,Z,-Y), exactly the Batch 2 viewer radius.
            key=keys[paint%16]
            colors[key]=meta['pigments'][paint%16]
            pos=coords.setdefault(key,[])
            pos.extend([round(scale*x,6),round(scale*z,6),round(-scale*y,6)])
    meshes=[['Plane.'+k,k,v,list(range(len(v)//3))] for k,v in coords.items()]
    bounds=[[min(min(v[j::3]) for v in coords.values()),max(max(v[j::3]) for v in coords.values())] for j in range(3)]
    return dict(spec=dict(id=uid,radius=scale,version=unit['version'],name=unit['name']),bounds=bounds,
        groups={'Plane':dict(parent=None,pivot=[0,0,0],axis=None,pose=0)},colors=colors,meshes=meshes,
        size=[round(b-a,6) for a,b in bounds])
def references():
    return {str(i):airframe(i) for i in (131,138)}
def reference_point(m,plane,scale=1.,lane=False):
    p=list(m['markers']['WideStop' if not lane and plane['spec']['id']==138 else 'Stop']['position'])
    p[1]+= .022-scale*plane['bounds'][1][0]
    return p
def scenery(m,t=0.):
    from math import pi,sin,cos
    import numpy as np
    transforms={}
    for key,g in m['groups'].items():
        parent=g['parent'];ax=g['axis']
        offset=np.array(g['pivot'],dtype='float64')
        if parent:offset-=np.array(m['groups'][parent]['pivot'])
        R=np.eye(3)
        if ax:
            j='XYZ'.index(ax[-1]);f=g['pose']*t
            if ax.startswith('linear'):offset[j]+=f
            else:
                a,b=(j+1)%3,(j+2)%3
                f*=pi/180
                R[a,a]=R[b,b]=cos(f);R[a,b]=-sin(f);R[b,a]=sin(f)
        if parent:
            r0,q0=transforms[parent]
            R,offset=r0@R,q0+r0@offset
        transforms[key]=(R,offset)
    for name,material,vs,ind in m['meshes']:
        r,q=transforms[role(m.get('spec',{}),name)]
        v=np.array(vs).reshape(-1,3)[np.asarray(ind)]@r.T+q
        yield name,v.reshape(-1,3,3)
def aircraft_check(ship,uid,scale=1.,lane=False,approachLift=0.):
    import numpy as np
    from shapely import polygons,union_all
    from shapely.geometry import Polygon
    from shapely.ops import nearest_points
    aircraft=airframe(uid)
    offset=reference_point(ship,aircraft,scale,lane)
    offset[1]+=approachLift
    tr=np.concatenate([p for name,p in scenery(aircraft)])*scale+np.array(offset)
    def union(q):
        tris=polygons(q[:,:,:2])
        return union_all([t for t in tris if t.area>1.e-12])
    plane=union(tr)
    y=ship['spec']['deckY']
    parts={};fixed={}
    for name,t in scenery(ship):
        if t[:,:,1].max()<y-.001:continue
        footprint=union(t)
        if not footprint.is_empty:parts[name]=footprint
        if name.startswith(('Hull.Island','Hull.Mast','Hull.Pilothouse','Hull.Signal','Hull.Crown','Hull.Walk','Hull.Exhaust','Hull.Controller','Radar','Hull.Mullion','Hull.Roof')):fixed[name]=footprint
    risks={k:round(v.intersection(plane).area,7) for k,v in parts.items() if v.intersects(plane)}
    dist,name=min((v.distance(plane),k) for k,v in parts.items())
    tower=union_all(list(fixed.values()))
    lo,hi=tr.min(axis=(0,1)),tr.max(axis=(0,1))
    band=tr[tr[:,:,1].min(axis=1)<y+.071]
    low=tr.reshape(-1,3);low=low[low[:,1]<y+.071]
    deck=Polygon(ship['spec']['flightOutline'])
    from shapely.geometry import MultiPoint
    contact=MultiPoint(low[:,[0,2]]).convex_hull
    return dict(id=uid,aircraftVersion=aircraft['spec']['version'],radius=aircraft['spec']['radius'],size=[scale*d for d in aircraft['size']],stoppedOrigin=offset,
        lowFootprintInsideAtStop=deck.covers(contact),stopMargin=round(contact.distance(deck.exterior),6),minSweptSeparation=round(dist,6),nearest=name,
        islandClearance=round(tower.distance(plane),6),overlap=risks,portOverhang=round(max(0.,hi[0]-deck.bounds[2]),6),starboardOverhang=round(max(0.,deck.bounds[0]-lo[0]),6))
if __name__=='__main__':
    from review import model
    sys.path.insert(0,str(OUT/'lib'))
    rows={}
    for key in sys.argv[1:]:
        uid,ver=key.split('-')
        carrier=model(HERE/'Design'/uid/ver)
        checks=[aircraft_check(carrier,plane) for plane in (131,138)]
        print(key,checks,flush=True);rows[key]=checks
    if rows:
        dump(WORK/'flight.json',dict(source=str(SOURCE.relative_to(ROOT)),sha256=hashlib.sha256(SOURCE.read_bytes()).hexdigest(),
            method='Orthographic X,Y swept silhouettes at +0.022 over deck, stowed equipment. Strictly constant offset. Stop footprint uses the bottom 0.049 of the mesh.',checks=rows))
