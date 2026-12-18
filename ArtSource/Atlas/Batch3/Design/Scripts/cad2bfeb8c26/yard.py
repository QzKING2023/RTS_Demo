"""Arachne 0.3.2 CLI authoring. +Y up, +Z bow, +X port. Dimensions in review world units."""
from pathlib import Path
from math import sin,cos,pi,sqrt
import subprocess,json,sys,os,shutil,hashlib,datetime,re
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
OUT=ROOT/'Builds/AtlasBatch3'
WORK=OUT/'Work'
DOC=ROOT/'docs/replays/atlas/batch3'
BENCH=OUT/'Bench'
os.environ.update(ARACHNE_USER_DATA_DIR=str(BENCH),ARACHNE_DATA_DIR=str(BENCH/'data'))
def dump(p,d):
    p.parent.mkdir(exist_ok=True,parents=True)
    p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def stamp():return datetime.datetime.now(datetime.timezone.utc).isoformat(timespec='seconds')
def role(spec,node):
    """An edited stable Arachne node can change assembly role without changing its registration."""
    return spec.get('partRoles',{}).get(node,node.split('.')[0])
def cli(*args):
    result=subprocess.run(['arachne',*map(str,args),'--brief'],capture_output=True,encoding='utf8')
    if result.returncode:raise RuntimeError((args,result.stderr[-1500:],result.stdout[-400:]))
    return json.loads(result.stdout)

tokens=dict(re.findall(r'PaletteToken\.(\w+)\s*=>\s*Rgba\(0x(\w{6})\w{2}\)',(ROOT/'Assets/RtsDemo/Core/Palette.cs').read_text(encoding='utf-8-sig')))
def color(name):return '#'+tokens[name]
def mix(a,b,k):
    return '#'+''.join('%02X'%round(int(tokens[a][i:i+2],16)*(1-k)+int(tokens[b][i:i+2],16)*k) for i in (0,2,4))
# Finish assignments mirror the existing 16-swatch Atlas material, with isolated seat paint, glass and lamps.
MATS={
 'Ink':(0,color('UnitInkOutline'),.23,.48),
 'Gunmetal':(1,color('AtlasHullBase'),.38,.54),
 'Mechanism':(2,mix('AtlasHullBase','WreckageNeutral',.47),.58,.4),
 'Steel':(3,color('WreckageNeutral'),.44,.46),
 'Armor':(4,color('CoastRim'),.19,.54),
 'Ceramic':(5,mix('CoastRim','TurretHighlight',.54),.14,.49),
 'Stencil':(6,color('TurretHighlight'),.03,.55),
 'Seat':(7,color('SeatA1'),.16,.42),
 'Warning':(8,mix('AlertDanger','EnergyAccent',.71),.18,.43),
 'Lamp':(9,color('CoastFoam'),.02,.18),
 'SeatLight':(10,color('SeatA1'),.04,.17),
 'Beacon':(11,mix('AlertDanger','EnergyAccent',.71),.06,.25),
 'Glass':(12,mix('AtlasHullBase','WreckageNeutral',.24),.57,.14),
 'Alloy':(13,mix('WreckageNeutral','CoastRim',.60),.46,.42)}
def mat(m):
    i,c,k,r=MATS[m]
    return dict(name=m,color=c,metallic=k,roughness=r)
def sub(a,b):return [round(x-y,6) for x,y in zip(a,b)]
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):
    x,y,z=a;u,v,w=b
    return (y*w-z*v,z*u-x*w,x*v-y*u)
def avg(ps):return [sum(a)/len(a) for a in zip(*ps)]
def rect(x,z,w,d,c):
    a=w/2;b=d/2;c=min(c,a*.95,b*.95)
    if c==0:return [(x-a,z-b),(x+a,z-b),(x+a,z+b),(x-a,z+b)]
    return [(x+u,z+v) for u,v in ((-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c))]
class Vessel:
    def __init__(self,uid,ver,label,radius,high,depth):
        self.uid=uid;self.ver=ver;self.label=label
        self.spec=dict(id=uid,version=ver,name=label,radius=radius,height=high,draft=depth)
        self.parts={};self.rig={};self.tags={};self.group('Hull',None,(0,0,0))
        self.cam=dict(eye=[4.9,3.2,3.65],target=[0,.194,0],projection='orthographic',orthoHeight=2.32,fov=30)
    def group(self,name,parent,pivot,axis=None,limits=None,preview=0):
        self.rig[name]=dict(parent=parent,pivot=pivot,axis=axis,range=limits,pose=preview)
    def marker(self,name,group,point,forward=(0,0,1)):
        self.tags[name]=dict(group=group,position=point,direction=forward)
    def face(self,k,m,p,interior):
        node=k+'.'+m
        group=role(self.spec,node)
        assert group in self.rig,group
        verts=self.parts.setdefault(node,[])
        if dot(cross(sub(p[1],p[0]),sub(p[2],p[0])),sub(avg(p),interior))<0:p=p[::-1]
        verts.append(p)
    def loft(self,k,m,rings):
        N=len(rings[0])
        self.face(k,m,rings[0],avg(rings[1]))
        for a,b in zip(rings,rings[1:]):
            interior=avg(a+b)
            for j in range(N):
                i=(j+1)%N
                self.face(k,m,[a[j],a[i],b[i],b[j]],interior)
        self.face(k,m,rings[-1],avg(rings[-2]))
    def plates(self,k,m,rings):
        self.loft(k,m,[[(x,y,z) for x,z in xy] for y,xy in rings])
    def plate(self,k,m,coords,y,t):
        self.plates(k,m,[(y,coords),(y+t,coords)])
    def box(self,k,m,x,y,z,w,h,d,c=0,b=0):
        lower=rect(x,z,w,d,c)
        if b==0:return self.plate(k,m,lower,y-h/2,h)
        assert b<min(c,h/2,w/2,d/2)
        rim=rect(x,z,w-2*b,d-2*b,c-.55*b)
        self.plates(k,m,[(y-h/2,rim),(y-h/2+b,lower),(y+h/2-b,lower),(y+h/2,rim)])
    def drum(self,k,m,x,y,z,r,h,n=12,axis='y',r2=None):
        rings=[]
        for t,rad in [(-h/2,r),(h/2,r if r2 is None else r2)]:
            ring=[]
            for j in range(n):
                a=2*pi*(j+.5)/n; u=rad*cos(a);v=rad*sin(a)
                ring.append(dict(x=(x+t,y+u,z+v),y=(x+u,y+t,z+v),z=(x+u,y+v,z+t))[axis])
            rings.append(ring)
        self.loft(k,m,rings)
    def ops(self):
        slot={}
        for name,faces in self.parts.items():
            g=role(self.spec,name);m=name.split('.')[-1];pivot=self.rig[g]['pivot']
            pos=[];uv=[];ts=[]
            # Deterministic cells per material and node. Reserve spare cells for local edits.
            tile=slot.get(m,0);slot[m]=tile+1
            assert tile<32 and len(faces)<=2048,(name,tile,len(faces))
            for fi,face in enumerate(faces):
                n=len(face);start=len(pos)
                pos.extend(sub(p,pivot) for p in face)
                normal=cross(sub(face[1],face[0]),sub(face[2],face[0]))
                major=max(range(3),key=lambda j:abs(normal[j]))
                axes=[i for i in range(3) if i!=major]
                if normal[major]*(-1 if major==1 else 1)<0:axes.reverse()
                for i in range(1,n-1):
                    tri=[start,start+i,start+i+1]
                    cr=cross(sub(pos[tri[1]],pos[start]),sub(pos[tri[2]],pos[start]))
                    assert dot(cr,cr)>1e-19,(name,face,tri)
                    ts.append(tri)
                bounds=[(min(p[i] for p in face),max(p[i] for p in face)) for i in axes]
                for p in face:
                    u,v=[(p[i]-a)/(b-a) for i,(a,b) in zip(axes,bounds)]
                    uv.append([round(((tile%4)*64+fi%64+.08+.84*u)/256,7),round(((tile//4)*32+fi//64+.08+.84*v)/256,7)])
            yield dict(name=name,shape='cube',size=[2,2,2],position=pivot,material=mat(m)),dict(type='replaceTriangles',primitive=0,positions=pos,triangles=ts,uv=uv)
def info(p):return cli('studio','inspect','--project',p)
def build(v):
    folder=WORK/str(v.uid)/v.ver
    folder.mkdir(exist_ok=True,parents=True)
    parts,ops=zip(*v.ops())
    print(stamp(),v.uid,v.ver,'nodes',len(parts),'triangles',sum(len(op['triangles']) for op in ops),flush=True)
    plan=dict(parts=parts,camera=v.cam,lighting='daylight',appearance=dict(viewTransform='AgX',exposure=.45))
    state=folder/'progress.json'
    fp=hashlib.sha256(json.dumps([plan,ops]).encode()).hexdigest()
    if not state.exists():
        dump(folder/'plan.json',plan)
        r=cli('studio','run','--new',f'Atlas-{v.uid}-{v.label}-{v.ver}','--from',folder/'plan.json')
        s=dict(project=r['project'],revision=r['revision'],started=stamp(),next=0,fingerprint=fp)
        dump(state,s)
    s=read(state);p=s['project']
    print('Project',p,flush=True)
    i=info(p);assert i['revision']==s['revision'] and s['fingerprint']==fp, 'Work copy changed. Inspect before editing.'
    ids={name:idx for idx,name,slots in i['objects']}
    assert set(ids)==set(v.parts)
    for j in range(s['next'],len(parts)):
        name=parts[j]['name'];op=ops[j]
        request=dict(revision=s['revision'],operation=dict(node=ids[name],**op))
        fn=folder/'operations'/(name+'.json')
        dump(fn,request)
        r=cli('mesh','--request',fn,'--project',p)
        assert r['revision']==s['revision']+1
        s.update(next=j+1,revision=r['revision']);dump(state,s)
        if j%10==0:print(stamp(),s['next'],name,flush=True)
    verify(v,folder,s)
def verify(v,folder,s):
    p=s['project'];i=info(p)
    parts=cli('part','list','--project',p);mats=cli('material','inspect','--project',p)
    assert s['revision']==i['revision']==parts['revision']==mats['revision']
    print(stamp(),s['revision'],i['bounds']['subject'],parts['partCount'],len(mats['slots']),flush=True)
    dump(folder/'inspection.json',dict(studio=i,parts=parts,materials=mats))
    dump(folder/'rig.json',dict(spec=v.spec,groups=v.rig,markers=v.tags,materials=MATS))
    dest=HERE/'Design'/str(v.uid)/v.ver
    dest.mkdir(parents=True,exist_ok=True)
    arcd=dest/f'{v.uid}-{v.ver}.arcd'
    if not arcd.exists():
        saved=cli('project','save','--project',p,'--output',arcd)
        assert saved['revision']==s['revision']
        dump(dest/'source.json',dict(project=p,revision=s['revision'],file=arcd.name,sha256=sha(arcd),tool=i['follow']['cliVersion'],camera=i['camera'],nodes=i['objects'],created=stamp()))
        shutil.copy2(folder/'rig.json',dest/'rig.json')
    print(stamp(),arcd,flush=True)
    quick=DOC/f'{v.uid}-{v.ver}-quick.png'
    if not quick.exists():
        cli('view','--project',p,'--views','hero','--compare-materials','--size',832,'--output',quick)
    out=DOC/f'{v.uid}-{v.ver}.png'
    if '--trace' in sys.argv and not out.exists():
        print(str(cli('render','start','--project',p,'--use-project-camera','--width',1440,'--height',940,'--samples',10,'--if-revision',s['revision'],'--output',out))[:250])

