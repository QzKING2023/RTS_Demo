"""Conservative 360-degree turret clearances on the actual evaluated pieces.
Test the full radius of each moving subcomponent against each fixed convex hull.
Each height slice includes all edge intersections on both slab boundaries. Report
possible overlaps, not an assertion that all nearby solids actually interpenetrate.
"""
import sys, json, gzip, itertools, math
from pathlib import Path
import numpy as np

ROOT=Path(__file__).resolve().parents[3]
OUT=ROOT/'Builds/AtlasBatch4/Shape'
def read(key):
    return json.loads(gzip.decompress((OUT/(key+'.json.gz')).read_bytes()))
def shapes(g):
    for label,coords,tri in g['meshes']:
        v=np.array(coords)
        a=np.array(tri)[:,:3]
        e=np.concatenate([a[:,[0,1]],a[:,[1,2]],a[:,[2,0]]])
        yield label,v,e
def separation(v,e,pivot,low,high):
    z=v[:,2]
    bits=[v[(z>=low)&(z<=high),:2]]
    for h in [low,high]:
        mask=(z[e[:,0]]<h)!=(z[e[:,1]]<h)
        if not mask.any():continue
        a,b=v[e[mask,0]],v[e[mask,1]]
        t=(h-a[:,2])/(b[:,2]-a[:,2])
        bits.append(a[:,:2]+(b[:,:2]-a[:,:2])*t[:,None])
    p=np.vstack(bits)-pivot[:2]
    if not len(p):return 100
    angle=np.arange(0,2*math.pi,math.pi/128)
    # Distance to an inscribed supporting plane is a lower bound on XY clearance.
    return max(0.,float((p@np.array([np.sin(angle),np.cos(angle)])).min(0).max()))

def turn(parts,aa,id):
    yaw,tilt,bore,ang,stroke=('AA','Flak','Flak',(0,65),.0) if aa else ('Ring','Pitch','Bore',(-3,17),.135)
    root=np.array(parts[yaw+id]['at'])
    hinge=np.array(parts[tilt+id]['at'])
    sweep=[]
    twin=aa and 'Auto'+id+'1' in parts
    if twin:stroke=.05
    roles=[yaw+id,tilt+id]
    if twin:roles.extend(['Auto'+id+'1','Auto'+id+'2'])
    elif not aa:roles.append(bore+id)
    for group in roles:
        for label,v,e in shapes(parts[group]):
            if group==yaw+id:
                sweep.append((label,np.hypot(*(v[:,:2]-root[:2]).T).max(),min(v[:,2]),max(v[:,2])))
                continue
            q=np.deg2rad(-np.arange(ang[0],ang[1]+.1,.5))[:,None]
            p=v-hinge
            if group in roles[2:] and stroke:
                p=np.concatenate([p,p+[0,stroke,0]])
            rr=np.hypot(p[:,1],p[:,2]).max()
            padding=2*rr*math.sin(math.radians(.125))
            y=p[:,1]*np.cos(q)-p[:,2]*np.sin(q)+hinge[1]-root[1]
            z=p[:,1]*np.sin(q)+p[:,2]*np.cos(q)+hinge[2]
            r=np.hypot(p[:,0],y)
            # Limit excess conservatism for long barrels by using individual pitch intervals.
            for i in range(0,len(q),6):
                a=slice(i,i+6)
                sweep.append((label,float(r[a].max()+padding),float(z[a].min()-padding),float(z[a].max()+padding)))
    size=max(row[1] for row in sweep)
    floor=min(row[2] for row in sweep)
    ceiling=max(row[3] for row in sweep)
    result={}
    for group in ['Plant','Hull','Spire','Ramp','Hatch']:
        for name,v,e in shapes(parts[group]):
            if v[:,2].max()<floor or v[:,2].min()>ceiling:continue
            d=np.linalg.norm(root[:2]-np.clip(root[:2],v[:,:2].min(0),v[:,:2].max(0)))
            if d>=size+.16: continue
            # Exclude only the mating bearing surfaces, not ribs or adjacent housings.
            if name.split('.')[0] in ('Armoured turntable','Flak seating','AA lip','AA seat'):continue
            lo,hi=v[:,2].min(),v[:,2].max()
            near=[(a,r,z,b) for a,r,z,b in sweep if z<=hi and b>=lo and r+.16>d]
            if not near:continue
            last={}
            for a,r,z,b in sorted(near,key=lambda r:-r[1]):
                slab=(math.floor(z*25)/25,math.ceil(b*25)/25)
                if slab not in last:last[slab]=separation(v,e,root,*slab)
                gap=last[slab]-r
                if gap<result.get(name,[10])[0]:result[name]=[round(float(gap),5),name,a]
    contacts=sorted(row for row in result.values() if row[0]<.14)
    return dict(radius=round(float(size),5),minZ=round(float(floor),5),maxZ=round(float(ceiling),5),
                range=list(ang),recoil=stroke,near=contacts)

def main(key):
    geom=read(key)
    parts=geom['parts']
    report=dict(source=geom['source'],version=key)
    sides='LR' if 'AAL' in parts else 'FR'
    turns={k:turn(parts,len(k)==1,k) for k in ('FR','FL','RR','RL',*sides)}
    report['sweep']=turns
    for name,row in turns.items():print(name,row['radius'],row['minZ'],row['maxZ'],len(row['near']),row['near'][:6],flush=True)
    gaps=[]
    for a,b in itertools.combinations(turns,2):
        x,y=turns[a],turns[b]
        if x['maxZ']<y['minZ'] or y['maxZ']<x['minZ']:continue
        def xy(s):return np.array(parts[('AA' if len(s)==1 else 'Ring')+s]['at'][:2])
        gaps.append([a,b,round(float(np.linalg.norm(xy(a)-xy(b))-x['radius']-y['radius']),5)])
    print('PAIRS',gaps)
    report['adjacent']=gaps
    (OUT/(key+'-sweep.json')).write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding='utf8')
if __name__=='__main__': main(sys.argv[1])
