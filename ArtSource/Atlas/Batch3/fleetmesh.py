"""Read each delivered FBX, validate its LOD counts and pivot positions against the accepted source."""
from pathlib import Path
import sys, json, math, gzip
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),str(here.parent/'M1a'),str(here.parent/'T1')]
from webmodel import parts,occlusion,STRIDE,AO_SIZE
from yard import read,dump,sha,ROOT,DOC,WORK
def build():
    records=read(here/'decisions.json')
    stream=bytearray()
    meta={};maps={}
    for code,version in records['modeling'].items():
        folder=here/'Design'/code/records['design'][code]['version']
        a=read(folder/'assembly.json')
        r=a['spec']['radius'];name=a['spec']['name']
        report=read(next(DOC/accept['round']/(code+'.json') for accept in records['acceptance'] if int(code) in accept['ships']))
        dest=ROOT/'Assets/RtsDemo/Presentation'/name
        assert report['version']==version
        for p,digest in report['files'].items():assert sha(dest/p)==digest
        meshes=parts(name,stream)
        dimensions=[sum(item['count'] for item in lod)//3 for lod in meshes]
        assert dimensions==report['triangles']
        error=0.
        for lod in meshes:
            assert set(o['name'] for o in lod)==set(a['groups'])
            for item in lod:
                x,y,z=item['pivot']
                want=a['groups'][item['name']]['pivot']
                delta=math.dist([x*r,z*r+a['bounds'][1][0],-y*r],want)
                error=max(error,delta)
                assert delta<.00002,(code,item['name'],delta,[x*r,z*r+a['bounds'][1][0],-y*r],want)
        maps[code]=occlusion(name)
        meta[code]=dict(lods=meshes,counts=dimensions,version=version,offset=a['bounds'][1][0],mapSize=AO_SIZE,
            pivotMax=error,fbx=sha(dest/(name+'.fbx')),ao=sha(dest/(name+'AO.png')))
        print(code,dimensions,'pivot',round(error,9),flush=True)
    for code,raw in maps.items():
        meta[code]['mapStart']=len(stream);stream.extend(raw)
    dump(WORK/'fleet.json',meta)
    (WORK/'fleet.bin.gz').write_bytes(gzip.compress(stream,compresslevel=6,mtime=0))
if __name__=='__main__':build()
