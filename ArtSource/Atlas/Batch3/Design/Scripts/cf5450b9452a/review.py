"""Read registered GLB from each frozen Arachne copy for local review only."""
from yard import *
import struct,zipfile,base64,gzip
NAMES={114:'T1 轻型驱逐舰',117:'T2 驱逐舰',142:'T3 重型驱逐舰',143:'T2 航空母舰',144:'T3 重型航空母舰',119:'T3 战列舰',104:'T2 常规潜艇',120:'T3 核潜艇'}
def registered(d):
    src=read(d/'source.json');arc=d/src['file']
    assert sha(arc)==src['sha256'],arc
    with zipfile.ZipFile(arc) as f:return f.read('registration/model.glb')
def unpack_glb(file):
    assert file[:4]==b'glTF'
    n=struct.unpack_from('<I',file,12)[0];meta=json.loads(file[20:20+n]);buf=file[28+n:]
    def array(a):
        acc=meta['accessors'][a]
        b=meta['bufferViews'][acc['bufferView']]
        dt={5121:'B',5123:'H',5125:'I',5126:'f'}[acc['componentType']]
        count={'VEC3':3,'SCALAR':1,'VEC2':2}[acc['type']]*acc['count']
        assert not b.get('byteStride')
        return struct.unpack_from('<'+str(count)+dt,buf,b.get('byteOffset',0)+acc.get('byteOffset',0))
    for node in meta['nodes']:
        if 'mesh' not in node:continue
        assert node.get('rotation',[0,0,0,1])==[0,0,0,1] and node.get('scale',[1,1,1])==[1,1,1],node
        for pr in meta['meshes'][node['mesh']]['primitives']:
            attr=pr['attributes'];m=meta['materials'][pr['material']]
            yield node['name'],m,node.get('translation',[0,0,0]),array(attr['POSITION']),array(pr['indices']),array(attr['TEXCOORD_0'])
def model(d):
    r=read(d/'rig.json');r.pop('materials')
    r['name']=NAMES[r['spec']['id']]
    r['meshes']=[];r['colors']={};xyz=[[],[],[]]
    for name,m,pivot,vs,ind,uv in unpack_glb(registered(d)):
        key=m['name']
        assert name.split('.')[-1]==key
        group=role(r['spec'],name)
        difference=sub(pivot,r['groups'][group]['pivot'])
        if any(difference):
            vs=[u+difference[i%3] for i,u in enumerate(vs)]
        r['colors'][key]=m['pbrMetallicRoughness']['baseColorFactor'][:3]
        r['meshes'].append([name,key,[round(x,6) for x in vs],ind])
        for j in range(3):xyz[j].extend(x+r['groups'][group]['pivot'][j] for x in vs[j::3])
    r['bounds']=[[min(a),max(a)] for a in xyz]
    r['size']=[round(max(a)-min(a),4) for a in xyz]
    return r
def make():
    targets=[d for uid in NAMES for d in sorted((HERE/'Design'/str(uid)).glob('v*')) if (d/'source.json').is_file()]
    units=[model(d) for d in targets]
    confirmed=read(HERE/'decisions.json')['design']
    for u in units:
        selected=confirmed.get(str(u['spec']['id']))
        u['confirmed']=bool(selected and selected['version']==u['spec']['version'])
    if any(m['spec']['id'] in (143,144) for m in units):
        from flight import references
        units[0]['aircraft']=references()
    out=OUT/'Gallery';out.mkdir(exist_ok=True,parents=True)
    vendor=ROOT/'prototype/strategic-zoom/vendor'
    header=(vendor/'THREE-LICENSE.txt').read_text(encoding='utf8')
    lib=(vendor/'three.min.js').read_text(encoding='utf8')
    data=base64.b64encode(gzip.compress(json.dumps(units,ensure_ascii=False,separators=(',',':')).encode(),mtime=0)).decode()
    for name in ['plate','gallery']:
        template=HERE/(name+'.html')
        if not template.exists():continue
        s=template.read_text(encoding='utf8')
        s=s.replace('/*THREE*/','/*'+header+'*/\n'+lib).replace('/*SHIPS*/',(HERE/'scene.js').read_text(encoding='utf8')).replace('DATA_GZ',data).replace('SEAT_B',color('SeatB1'))
        if name=='plate' and (DOC/'passage-v03.json').exists():
            s=s.replace('/*PROOF*/',(HERE/'proof.js').read_text(encoding='utf8').replace('CHECK_DATA',json.dumps(read(DOC/'passage-v03.json'))))
        if name=='plate' and (HERE/'deck.js').is_file():
            s=s.replace('/*DECK*/',(HERE/'deck.js').read_text(encoding='utf8'))
        if name=='plate' and (HERE/'alignment.js').is_file():
            capture={}
            for uid in confirmed:
                p=WORK/'Reception'/uid
                if not (p/'pose.json').exists():continue
                capture[uid]={k:read(p/(k+'.json')) for k in ['rest','pose']}
            payload=base64.b64encode(gzip.compress(json.dumps(capture,separators=(',',':')).encode(),mtime=0)).decode()
            s=s.replace('/*ALIGNMENT*/',(HERE/'alignment.js').read_text(encoding='utf8').replace('RECEIVE_GZ',payload))
        target=WORK/'plate.html' if name=='plate' else out/'Atlas-Batch3-3D.html'
        target.write_text(s,encoding='utf8')
    print([(m['spec']['id'],m['spec']['version'],m['size']) for m in units])
if __name__=='__main__':make()
