"""Keep the immediately preceding submission of each model still under review.

The reference buffer holds render data extracted from the original local HTML. It is
not a Blender source, an accepted asset pack or a second set of runtime prefabs.
"""
import base64, gzip, json, re, sys
from pathlib import Path
from copy import deepcopy

VERSIONS={116:3,118:4}
REFERENCE=Path(__file__).with_name('Prior')/'pair.web.gz'

def copy_meshes(src,raw,ids,stride,dest,scene,prefix=''):
    for code in ids:
        old=src[str(code)]
        item=scene[prefix+str(code)]=deepcopy(old)
        for lod in item['lods']:
            for part in lod:
                begin=part['start']*stride
                length=part['count']*stride
                assert len(dest)%stride==0 and length>0 and begin+length<=len(raw)
                part['start']=len(dest)//stride
                dest.extend(raw[begin:begin+length])

def snapshot(html):
    raw=html.read_text(encoding='utf-8')
    source=json.loads(re.search(r'const meta=(.*);',raw)[1])
    assert set(source['prior'])=={'115','116','118','126','127'}
    assert {code:source['scene'][str(code)]['name'] for code in VERSIONS}=={116:'Flakguard',118:'Taskmaster'}
    stream=gzip.decompress(base64.b64decode(raw.split("from(atob('",1)[1].split("')",1)[0]))
    info={k:source[k] for k in ('stride','aoSize','seats','pigments')}
    scene=info['scene']={}
    data=bytearray()
    copy_meshes(source['scene'],stream,VERSIONS,info['stride'],data,scene)
    for i,model in scene.items():
        a=model['ao']
        model['ao']=len(data)
        data.extend(stream[a:a+info['aoSize']**2])
        model['version']=VERSIONS[int(i)]
    header=json.dumps(info,separators=(',',':')).encode('utf-8')+b'\n'
    with REFERENCE.open('xb') as dest:dest.write(gzip.compress(header+data,compresslevel=6,mtime=0))
    print('Earlier models',list(scene),REFERENCE.stat().st_size)

def append_before(scene,stream,stride,size,chosen):
    ids=sorted(set(VERSIONS)&chosen)
    if not ids:return {},{}
    header,raw=gzip.decompress(REFERENCE.read_bytes()).split(b'\n',1)
    src=json.loads(header)
    assert src['stride']==stride and src['aoSize']==size
    copy_meshes(src['scene'],raw,ids,stride,stream,scene,'old')
    labels,occlusions={},{}
    for code in ids:
        k='old'+str(code)
        labels[str(code)]=k
        model=scene[k]
        assert model['name']==scene[str(code)]['name'] and model['size']==scene[str(code)]['size']
        a=model['ao']
        occlusions[k]=raw[a:a+size**2]
        assert len(occlusions[k])==size**2
    return labels,occlusions

if __name__=='__main__':snapshot(Path(sys.argv[1]))
