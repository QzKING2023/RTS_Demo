"""Edit only affected Arachne nodes on a registered copy of a frozen design."""
from yard import *
from review import registered,unpack_glb
import copy,zipfile
def remap(v,condition,fn):
    for key,faces in list(v.parts.items()):
        if condition(key):
            v.parts[key]=[[fn(*p) for p in face] for face in faces]
def reshape(v,names,fn):
    names=tuple(names.split(' '))
    remap(v,lambda name:name.startswith(names),fn)
def empty(v,*names):
    for key in names:v.parts[key]=[]
def rigmove(v,groups,fn):
    groups=set(groups)
    for group,props in v.rig.items():
        if group in groups:props['pivot']=list(fn(*props['pivot']))
    for name,marker in v.tags.items():
        if marker['group'] in groups:marker['position']=list(fn(*marker['position']))
    remap(v,lambda name:name.split('.')[0] in groups,fn)
def patch(v,old,registered_id=None):
    prev=HERE/'Design'/str(v.uid)/old.ver
    base=read(prev/'source.json')
    old_geometry={name:(material,pivot,vs,idx,uv) for name,material,pivot,vs,idx,uv in unpack_glb(registered(prev))}
    assert list(v.parts)==list(old.parts) and set(old_geometry)==set(old.parts)
    folder=WORK/str(v.uid)/v.ver
    folder.mkdir(exist_ok=True,parents=True)
    anchors={name:g['pivot'] for name,g in v.rig.items()}
    # Original GLB nodes retain their immutable transforms. Append deltas to local vertices.
    # Kinematic pivots/parents use the revised rig in the review and at handoff.
    node_pivots={};edits={}
    for (part,op),(before,original) in zip(v.ops(),old.ops()):
        name=part['name'];p0=old_geometry[name][1]
        node_pivots[name]=p0
        shift=sub(part['position'],p0)
        if any(shift):
            op['positions']=[[round(c+d,6) for c,d in zip(pt,shift)] for pt in op['positions']]
        if v.parts[name]!=old.parts[name]:
            if original['triangles']==op['triangles'] and len(op['uv'])==len(original['uv']):
                # Read the actual previous chart, including the one retained through an earlier edit.
                indices,chart=old_geometry[name][-2:]
                cornerUV=[None]*len(op['uv'])
                assert len(indices)==3*len(original['triangles'])
                for i,j in zip((i for face in original['triangles'] for i in face),indices):
                    pair=list(chart[2*j:2*j+2])
                    assert cornerUV[i] in (None,pair)
                    cornerUV[i]=pair
                assert None not in cornerUV
                op['uv']=cornerUV
            edits[name]=op
    print(stamp(),'revision',v.uid,v.ver,'of',old.ver,'edit',len(edits),'keep',len(v.parts)-len(edits),flush=True)
    fp=hashlib.sha256(json.dumps(edits).encode()).hexdigest()
    state=folder/'progress.json'
    if not state.exists():
        if not registered_id:registered_id=cli('project','open',prev/base['file'])['project']
        i=info(registered_id)
        assert i['revision']==0 and i['objects']==base['nodes']
        c=cli('part','list','--project',registered_id)
        m=cli('material','inspect','--project',registered_id)
        assert c['partCount']==len(v.parts) and m['revision']==0
        dump(folder/'before.json',dict(studio=i,parts=c,materials=m))
        dump(state,dict(project=registered_id,revision=0,started=stamp(),next=0,fingerprint=fp,previous=base['sha256']))
    s=read(state);p=s['project']
    print('copy',p,flush=True)
    i=info(p)
    if i['revision']==s['revision']==0 and not s['next']:
        s['fingerprint']=fp
    assert i['revision']==s['revision'] and s['fingerprint']==fp and s['previous']==base['sha256']
    ids={name:idx for idx,name,slots in i['objects']}
    for j,(name,op) in enumerate(edits.items()):
        if j<s['next']:continue
        fn=folder/'operations'/(name+'.json')
        dump(fn,dict(revision=s['revision'],operation=dict(node=ids[name],**op)))
        r=cli('mesh','--request',fn,'--project',p)
        assert r['revision']==s['revision']+1
        s.update(next=j+1,revision=r['revision']);dump(state,s)
        if j%15==0:print(stamp(),s['next'],name,flush=True)
    verify(v,folder,s)
    dest=HERE/'Design'/str(v.uid)/v.ver
    output={name:(material,pivot,vs,idx,uv) for name,material,pivot,vs,idx,uv in unpack_glb(registered(dest))}
    same=[];keptuv=[];updateduv=[]
    for name,(mat,pivot,vs,idx,uv) in output.items():
        assert mat==old_geometry[name][0] and pivot==old_geometry[name][1],name
        if name not in edits:
            assert output[name]==old_geometry[name],name
            same.append(name)
        else:
            assert len(idx)==3*len(edits[name]['triangles'])
            expected=(c for tri in edits[name]['triangles'] for ix in tri for c in edits[name]['positions'][ix])
            actual=(vs[3*i+j] for i in idx for j in range(3))
            assert max(abs(x-y) for x,y in zip(actual,expected))<2e-6,name
            (keptuv if uv==old_geometry[name][-1] else updateduv).append(name)
    delta=dict(fromVersion=old.ver,sourceHash=base['sha256'],sameNodes=same,geometryOnly=keptuv,localUV=updateduv,materials='identical',camera=read(dest/'source.json')['camera']==base['camera'])
    dump(dest/'diff.json',delta)
    print('verified',len(same),'unchanged,',len(keptuv),'retained UV,',len(updateduv),'new local UV; materials identical')
