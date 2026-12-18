"""Assemble a single file viewer with both recorded revisions and eight scale references."""
from pathlib import Path
import base64,gzip,json,re,hashlib
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
BUILD=ROOT/'Builds/AtlasBatch4'
GALLERY=BUILD/'Gallery'
VENDOR=ROOT/'prototype/strategic-zoom/vendor'
DOC=ROOT/'docs/replays/atlas/batch4'
def read(p):return json.loads(p.read_text(encoding='utf8'))
def b64(data):return base64.b64encode(data).decode('ascii')
def pack(p):return b64(gzip.compress(p.read_bytes(),6,mtime=0))
def tokens():
    return dict(re.findall(r'PaletteToken\.(\w+) => Rgba\(0x(\w{6})\w\w\)',(ROOT/'Assets/RtsDemo/Core/Palette.cs').read_text()))
def app():
    photos=GALLERY
    photos.mkdir(parents=True,exist_ok=True)
    repo={}
    for v,base in [('v02',BUILD/'Prior/v02'),('v03',BUILD)]:
        data=read(base/'Production/inspection.json')
        rig=read(base/'Production/ColossusRig.json')
        assert data['revision']==rig['revision'] and rig['design']==v
        for name,checksum in data['files'].items():
            assert hashlib.sha256((base/'Production'/name).read_bytes()).hexdigest()==checksum
        repo[v]=dict(revision=rig['revision'],counts=data['triangles'],model=pack(base/'Stage/colossus.bin'),shoes=rig['shoes'],
             straight=rig.get('straight',3.24),height=rig['height'],radius=rig['radius'],
             ao=b64((base/'Production/ColossusAO.png').read_bytes()),
             bounds=json.loads(gzip.decompress((BUILD/'Shape'/(v+'.json.gz')).read_bytes()))['bounds'])
    data=read(BUILD/'Shape/egress.json')
    vehicles={r['id']:r for r in data['vehicles']}
    vehicles[108]=dict(id=108,radius=2.)
    for k,r in vehicles.items():r['model']=pack(BUILD/'Stage'/f'{k}.bin')
    colors=tokens()
    manifest=json.dumps(dict(revisions=repo,vehicles=vehicles,palette=colors),separators=(',',':'))
    src=(HERE/'viewer.html').read_text(encoding='utf8')
    theme=''.join('--'+k+':#'+v+';' for k,v in colors.items())
    src=src.replace('/*PALETTE*/',theme)
    for key,js in [('/*ENGINE*/','/*'+(VENDOR/'THREE-LICENSE.txt').read_text(encoding='utf8')+'*/\n'+
                   (VENDOR/'three.min.js').read_text(encoding='utf8')),('/*DATA*/',manifest),
                   ('/*VIEWER*/',(HERE/'viewer.js').read_text(encoding='utf8'))]:
        assert key in src
        src=src.replace(key,js.replace('</script','<\\/script'))
    path=photos/'Atlas-Batch4-3D.html'
    path.write_text(src,encoding='utf8')
    print(path,path.stat().st_size)
if __name__=='__main__':app()
