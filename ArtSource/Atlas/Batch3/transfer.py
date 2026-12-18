"""Arachne native version -> checked one-way handoff. Refuse an ID without a recorded design selection."""
from yard import *
from review import registered,unpack_glb,model
from pin import freeze
import struct
def get(uid):
    record=read(HERE/'decisions.json')['design'][str(uid)]
    ver=record['version']
    d=HERE/'Design'/str(uid)/ver
    assert d.name==ver
    freeze(d)
    return record,d
def write_once(p,doc):
    if p.exists():
        assert read(p)==json.loads(json.dumps(doc)),p
    else:dump(p,doc)
def receive(uid):
    rec,d=get(uid);ver=rec['version']
    src=read(d/'source.json');s=read(d/'rig.json')
    assert src['sha256']==sha(d/src['file']) and s['spec']['version']==ver and s['spec']['id']==uid
    copy=WORK/str(uid)/ver
    state=copy/'export-copy.json'
    filename=d/f'{uid}-{ver}.glb'
    if not state.exists():
        p=cli('project','open',d/src['file'])['project']
        dump(state,dict(project=p,revision=0))
    p=read(state)['project']
    i=info(p)
    assert i['revision']==0 and i['objects']==src['nodes'] and i['camera']==src['camera']
    parts=cli('part','list','--project',p); mats=cli('material','inspect','--project',p)
    assert parts['partCount']==len(src['nodes']) and parts['revision']==mats['revision']==0
    dump(copy/'export-state.json',dict(studio=i,parts=parts,materials=mats))
    if not filename.exists():
        r=cli('export','glb','--if-revision',0,'--size',2048,'--project',p,'--output',filename)
        dump(copy/'export.json',r)
    result=read(copy/'export.json')
    assert result['project']==p and result['revision']==0 and result['sha256']==sha(filename)
    c=cli('part','check-materials','--glb',filename)
    assert c['valid'] and not c['issues'] and not c['unusedSlots'] and not c['defaultMaterialPrimitives'],c
    native=registered(d);data=filename.read_bytes()
    g=json.loads(data[20:20+struct.unpack_from('<I',data,12)[0]])
    assert not g.get('images') and not g.get('textures')
    origin=list(unpack_glb(native));exported=list(unpack_glb(data))
    assert len(origin)==len(exported)==parts['partCount']
    names=['ink / seals','submerged hull / dark steel','mechanism / dark deck','deck / steel','armor plating','ceramic composite','fixed stencils and numerals','seat paint','fixed warnings','fixed navigation light','seat light','fixed amber beacon','tinted glass','exposed alloy']
    bindings={};nodes=[]
    for (a,b) in zip(origin,exported):
        name,m,t,vs,idx,uv=b
        assert name==a[0] and a[2:]==b[2:] and m['name']==a[1]['name'],name
        key=m['name'];slot,hex,metal,rough=s['materials'][key]
        prm=m['pbrMetallicRoughness']
        assert max(abs(t-u) for t,u in zip(prm['baseColorFactor'],a[1]['pbrMetallicRoughness']['baseColorFactor']))<.00001
        assert abs(prm['metallicFactor']-metal)<=1/510+1e-6 and abs(prm['roughnessFactor']-rough)<=1/510+1e-6
        bindings[key]=dict(slot=slot,role=names[slot],seat=slot in (7,10),sRGB=hex,authoredMetallic=metal,authoredRoughness=rough,glb=prm)
        nodes.append(dict(name=name,group=role(s['spec'],name),material=key,translation=t,triangles=len(idx)//3,
          uvBounds=[[min(uv[i::2]),max(uv[i::2])] for i in range(2)]))
    m=model(d)
    write_once(d/'assembly.json',dict(design=rec,project=src['project'],revision=src['revision'],file=filename.name,source=src['file'],
        units='Atlas world units at review scale',forward='+Z',up='+Y',port='+X',neutral='all group deltas zero',
        groupsConvention='absolute neutral pivots, in parent order. Rotations degrees right handed, linear axes in world units.',
        blender='(x,-z,y), Z=0 waterline or submarine centre',unity='(-x,y,z) before division by display radius',
        spec=s['spec'],bounds=m['bounds'],size=m['size'],groups=s['groups'],markers=s['markers'],parts=nodes,camera=src['camera']))
    write_once(d/'materials.json',dict(textures=[],authoring='Constant PBR channels. GLB quantizes roughness and metallic to 8-bit. No external texture maps.',
        delivery='Shared Atlas finish. AO in UV0, palette index and flags in UV1. Only 7 and 10 may change seats.',
        materials=bindings,markings=[o['name'] for o in nodes if o['material'] in ('Stencil','Warning','Seat','SeatLight','Lamp','Beacon')]))
    write_once(d/'export-check.json',dict(snapshot=src['sha256'],registeredGLB=hashlib.sha256(native).hexdigest(),exportedGLB=sha(filename),
        workingCopy=p,revision=0,check=c,nodeCount=len(nodes),triangles=sum(n['triangles'] for n in nodes),geometryIdentical=True,uvIdentical=True,
        glbOptions=['--if-revision','0','--size','2048']))
    scripts={}
    for name in ['transfer.py','pin.py','review.py','yard.py']:
        script=HERE/name;digest=sha(script);dest=HERE/'Design/Scripts'/digest[:12]/name
        dest.parent.mkdir(exist_ok=True,parents=True)
        if not dest.exists():shutil.copyfile(script,dest)
        scripts[os.path.relpath(dest,d).replace('\\','/')]=digest
    files=[d/'snapshot.json',filename,d/'assembly.json',d/'materials.json',d/'export-check.json']
    frozen=d/'handoff.json'
    if not frozen.exists():dump(frozen,dict(hashes={**read(d/'snapshot.json')['hashes'],**scripts,**{p.name:sha(p) for p in files}}))
    for path,h in read(frozen)['hashes'].items():assert sha(d/path)==h,path
    print(stamp(),uid,ver,len(nodes),'nodes',sum(t['triangles'] for t in nodes),'triangles, geometry and UV identical, materials',len(bindings),flush=True)
if __name__=='__main__':
    for uid in map(int,sys.argv[1:]):receive(uid)
