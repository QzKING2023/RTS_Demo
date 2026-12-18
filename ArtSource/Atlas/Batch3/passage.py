"""Geometric art checks against the mesh stored in a native Arachne snapshot. No simulation data changes."""
from review import *
sys.path.insert(0,str(OUT/'lib'))
import numpy as np
from shapely.geometry import Polygon,LineString,Point
from shapely.ops import unary_union,nearest_points
from shapely import get_parts,make_valid
from open_deck import DECK
def clip(face,h,side):
    q=[]
    for u,w in zip(face[-1:]+face[:-1],face):
        a,b=side*(u[1]-h),side*(w[1]-h)
        if (a<0)!=(b<0):q.append(u+(w-u)*a/(a-b))
        if b>=0:q.append(w)
    return q
def footprint(tris,lo,hi):
    valid=tris[(tris[:,:,1].max(axis=1)>lo)&(tris[:,:,1].min(axis=1)<hi)]
    polygons=[]
    for tri in valid:
        face=clip(clip(list(tri),lo,1),hi,-1)
        if len(face)<3:continue
        pts=[(p[0],p[2]) for p in face]
        f=Polygon(pts)
        if f.area>1e-12:polygons.append(f if f.is_valid else make_valid(f))
    return unary_union(polygons)
def path_on_free(free,ref,margin,sign):
    # Trace a continuous path from bow to stern while staying inside a deck inset.
    safe=free.buffer(-margin,quad_segs=8)
    zs=np.linspace(ref[0][1],ref[-1][1],130)
    paths=[g for g in get_parts(safe) if g.bounds[1]<zs[-1] and g.bounds[3]>zs[0]]
    if not paths:return None
    radius=np.interp(zs,[t for x,t in ref[::-1]],[x for x,t in ref[::-1]])
    candidates=[]
    for z,u in zip(zs,radius):
        scan=LineString([(sign*.05,z),(sign*1.,z)])
        segs=[a for g in paths for a in get_parts(scan.intersection(g)) if a.geom_type=='LineString' and a.length>.001]
        row=[]
        for seg in segs:
            left,_,right,_=seg.bounds
            xs=[(right+left)/2,np.clip(sign*u,left+.0003,right-.0003),left+.0004,right-.0004]
            for X in xs:
                coord=(float(X),float(z))
                bias=abs(abs(X)-u)
                if not candidates:row.append((bias,[coord]));continue
                options=[]
                for cost,trail in candidates[-1]:
                    if abs(trail[-1][0]-X)>.048:continue
                    score=cost+bias+abs(trail[-1][0]-X)*1.12
                    options.append((score,trail))
                for score,trail in sorted(options,key=lambda p:p[0]):
                    if safe.covers(LineString([trail[-1],coord])):
                        row.append((score,trail+[coord]));break
        if not row:return None
        candidates.append(row)
    return LineString(min(candidates[-1],key=lambda p:p[0])[1]).simplify(.00015)
def analyse(uid,ver):
    d=HERE/'Design'/str(uid)/ver
    rig=read(d/'rig.json')
    objects={}
    for name,m,p,vs,idx,uv in unpack_glb(registered(d)):
        objects[name]=(np.array(vs).reshape(-1,3)+p)[np.array(idx).reshape(-1,3)]
    return routes(uid,ver,rig,objects)
def routes(uid,ver,rig,objects):
    deck,ref=DECK[uid]
    # Prove a route to the forward mooring stations. At 142 the first decorative
    # guide point is beyond both bollards, in the taper under the barrel.
    if uid==142:ref=[(.221,2.745)]+ref[1:]
    guns=np.vstack([tris.reshape(-1,3) for name,tris in objects.items() if name.startswith(('Main','Slide.','Barrel.','Fore','Upper','Hull.Barbettes.'))])
    glass=objects['Hull.Citadel.Glass' if uid==142 else 'Hull.Bridge.Glass'].reshape(-1,3)
    h0=float(glass[:,1].min());h1=float(min(y for y in glass[:,1] if y>h0+.035))
    eye=(h0+h1)*.5
    front=float(glass[glass[:,1]<=h1+.001,2].max())+.002
    bow=max(tris[:,:,2].max() for tris in objects.values())
    clear=eye-guns[:,1];sight=clear-(eye-deck-.028)*(guns[:,2]-front)/(bow-front)
    horizon=round(float(clear.min()),4)
    stem=round(float(sight.min()),4)
    top=float(guns[:,1].max());zTop=float(guns[guns[:,1]>top-.00001,2].max())
    length=bow-min(tris[:,:,2].min() for tris in objects.values())
    far=round(float((clear-eye*(guns[:,2]-front)/(bow+length-front)).min()),5)
    result=dict(id=uid,version=ver,deck=deck,eye=[round(front,5),round(eye,5)],bow=[round(float(bow),4),round(deck+.028,4)],top=[round(zTop,4),round(top,4)],horizontal=horizon,stem=stem,seaOneLengthAhead=far)
    if ver=='v01':return result
    footprints={}
    for name,tris in objects.items():
        poly=footprint(tris,deck+.009,deck+.104)
        if not poly.is_empty:footprints[name]=poly
    obstacles=unary_union(list(footprints.values()))
    deckkey='Hull.Deck.Steel' if uid==114 else 'Hull.Shell.Steel'
    support=footprint(objects[deckkey],deck-.0025,deck+.0005).convex_hull
    free=support.difference(obstacles)
    result['walking']={}
    result['limits']={'zExtent':[ref[0][1],ref[-1][1]],'aboveDeck':[.009,.104],'pose':'rest'}
    for sign,side in [(1,'L'),(-1,'R')]:
        line=LineString([(sign*x,z) for x,z in ref])
        bad={k:round(g.distance(line),4) for k,g in footprints.items() if g.distance(line)<.023}
        print(uid,side,'near route',bad,flush=True)
        record={}
        for radius in (.025,.022,.019,.016,.014,.011):
            path=path_on_free(free,ref,radius,sign)
            if path is not None:
                gap=free.boundary.distance(path)
                assert free.covers(path) and gap>=radius-.0005
                record=dict(width=round(gap*2,4),length=round(path.length,4),path=[[round(x,5),round(z,5)] for x,z in path.coords])
                break
        result['walking'][side]=record
    result['launchers']={name:ref['position'] for name,ref in rig['markers'].items() if name.startswith('Tube.')}
    result['exhaust']={k:[np.round(t.reshape(-1,3).min(axis=0),5).tolist(),np.round(t.reshape(-1,3).max(axis=0),5).tolist()] for k,t in objects.items() if k.startswith(('Hull.Trunks','Hull.Cooling','Hull.Funnels'))}
    return result
if __name__=='__main__':
    ver=sys.argv[1] if len(sys.argv)>1 else 'v02'
    data=[]
    for uid in [114,117,142]:
        for version in ['v01',ver]:
            r=analyse(uid,version);data.append(r)
            print(uid,version,'eye',r['eye'],'gun',r['top'],'horizon',r['horizontal'],'bow',r['stem'],'paths',[a.get('width') for a in r.get('walking',{}).values()],flush=True)
        print(r['exhaust'])
    dump(DOC/('passage-'+ver+'.json'),data)
