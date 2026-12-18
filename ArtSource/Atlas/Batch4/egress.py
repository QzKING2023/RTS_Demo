"""Use every approved vehicle LOD to compute and verify the cutaway exit pose on the real 122 ramp."""
import sys, json, struct, gzip, math, hashlib, os
from pathlib import Path
import numpy as np
ROOT=Path(__file__).resolve().parents[3]
BUILD=ROOT/'Builds/AtlasBatch4'
PRE=ROOT/'Builds/Atlas122Probe'
META=json.loads((ROOT/'docs/replays/atlas/batch4/evidence.json').read_text(encoding='utf8'))
SRC=PRE/META['utc']
FLOOR=.282
END=1.76
EDGE=4.81+END
LENGTH=1.472
ANGLE=math.radians(10.5)

def data_for(uid):
    raw=(SRC/f'{uid}.mesh').read_bytes()
    pos=0
    all_pts=[]
    tris=[]
    rest=[]
    while pos<len(raw):
        draw,n=struct.unpack_from('<?i',raw,pos)
        pos+=5
        points=np.frombuffer(raw,dtype='<f4',offset=pos,count=n*3).reshape(-1,3)
        pos+=n*12
        if draw:
            f,=struct.unpack_from('<i',raw,pos)
            pos+=4
            tri=np.frombuffer(raw,dtype=[('vertices','<i4',(3,)),('paint','u1')],offset=pos,count=f)
            tris.append([points,tri])
            pos+=13*f
        all_pts.append(points)
    assert pos==len(raw)
    return np.unique(np.concatenate(all_pts),axis=0),tris

def deck(y):
    return np.where(y<=EDGE,FLOOR,np.where(y<=EDGE+LENGTH*math.cos(ANGLE),
        .284-(y-EDGE)*math.tan(ANGLE),0))

def check(unit,support=None):
    uid=unit['id']
    pts,_=data_for(uid)
    radius=unit['radius']
    pts=pts.astype(float)*radius
    pts[:,1]+=radius
    assert abs(pts[:,1].min())<.004
    # Wheelbase bounds use only the sole. Each unit turns 180 degrees in the bay.
    sole=pts[pts[:,1]<.039,2]
    nose,tail=max(.155,sole.max()),min(-.155,sole.min())
    poses=[]
    correction=support or [0.]*161
    assert len(correction)==161 and min(correction)>=0 and max(correction)<.065
    minRoof=10
    minSide=10
    worstPenetration=0
    maxLift=0
    for pos in np.linspace(2.407+END,8.63+END,161):
        pitch=math.atan2(float(deck(pos+tail)-deck(pos+nose)),nose-tail)
        c,s=math.cos(pitch),math.sin(pitch)
        z=pts[:,2]*c+pts[:,1]*s+pos
        y=pts[:,1]*c-pts[:,2]*s
        # Keep all LOD points on or above the support plane at each station.
        lift=float(np.max(deck(z)-y))+correction[len(poses)]
        poses.append([round(pos,6),round(lift,6),round(math.degrees(pitch),5)])
        y+=lift
        visible=(z<=5.04+END)
        if np.any(visible):
            minRoof=min(minRoof,float(2.437-y[visible].max()))
            minSide=min(minSide,float(1.3-np.abs(pts[visible,0]).max()))
        worstPenetration=max(worstPenetration,float(np.max(deck(z)-y)))
        maxLift=max(maxLift,lift)
    assert minRoof>0 and minSide>0 and worstPenetration<1.e-5
    return dict(id=uid,radius=round(radius,5),fore=round(float(nose),5),aft=round(float(tail),5),
                topMargin=round(minRoof,5),sideMargin=round(minSide,5),stations=poses)
def check_body():
    part=json.loads(gzip.decompress((BUILD/'Shape/v03.json.gz').read_bytes()))['parts']
    # Conservative box of the clear corridor after parking and opening the two doors.
    hits=[]
    lo=np.array([-1.30,.857+END,.289])
    hi=np.array([1.30,5.01+END,2.432])
    def transform(k,v):
        if k.startswith('Leaf'):v[:,0]+=-.866 if k=='LeafL' else .866
        if k in ('Ramp','Hatch'):
            q=np.array(part[k]['at'])
            a=math.radians(-100.5 if k=='Ramp' else -90)
            c,s=math.cos(a),math.sin(a)
            v=(v-q)@np.array([[1,0,0],[0,c,s],[0,-s,c]])+q
        return v
    margin=10
    for k,actor in part.items():
        for label,points,indices in actor['meshes']:
            v=transform(k,np.array(points))
            if k=='Ramp':margin=min(margin,float(v[:,2].min()))
            if (v.min(0)<hi).all() and (v.max(0)>lo).all():hits.append([k,label])
    print('parked corridor intrusions',hits[:12],'ramp bottom',margin)
    assert margin>=-1e-5 and not hits
    return dict(min=lo.tolist(),max=hi.tolist(),intrusions=hits,rampMinimum=round(margin,7))

if __name__=='__main__':
    path=BUILD/'Shape/support.json'
    profile={}
    if path.is_file():
        corrections=json.loads(path.read_bytes())
        assert corrections['source']==hashlib.sha256((BUILD/'Stage/colossus.bin').read_bytes()).hexdigest()
        profile=corrections['profile']
        assert set(profile)=={str(row['id']) for row in META['unity']['designScale']}
    report=[check(row,profile.get(str(row['id']))) for row in META['unity']['designScale']]
    for row in report:print(row['id'],row['sideMargin'],row['topMargin'],max(p[2] for p in row['stations']))
    proof=check_body()
    out=dict(vehicles=report,opening=proof)
    (BUILD/'Shape/egress.json').write_text(json.dumps(out,separators=(',',':'))+'\n',encoding='utf8')
