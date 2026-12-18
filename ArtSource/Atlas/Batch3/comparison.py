"""One-file, offline carrier proportions desk. No authoring, no live links, no writes back."""
from review import *
from flight import references
SET=['143-v02','144-v02','119-v02','114-v03','117-v03','142-v03']
def publish():
    data=[];manifest={}
    for uidv in SET:
        d=HERE/'Design'/Path(*uidv.split('-'));m=model(d)
        manifest[uidv]=read(d/'source.json')['sha256']
        data.append(m)
    data[0]['aircraft']=references()
    vendor=ROOT/'prototype/strategic-zoom/vendor'
    readtxt=lambda p:p.read_text(encoding='utf-8')
    lib='/*'+readtxt(vendor/'THREE-LICENSE.txt')+'*/\n'+readtxt(vendor/'three.min.js')
    body=readtxt(HERE/'comparison.html')
    body=body.replace('/*THREE*/',lib).replace('/*CORE*/',readtxt(HERE/'scene.js')).replace('/*UI*/',readtxt(HERE/'comparison.js')).replace('SEAT_B',color('SeatB1'))
    body=body.replace('DATA_GZ',base64.b64encode(gzip.compress(json.dumps(data,separators=(',',':'),ensure_ascii=False).encode(),mtime=0)).decode())
    target=OUT/'Gallery/Atlas-Surface-Review.html'
    target.write_text(body,encoding='utf-8')
    dump(OUT/'Gallery/Atlas-Surface-Review.json',dict(sources=manifest,extraAircraft=['131-v3','138-v1'],file=target.name,sha256=sha(target)))
    print(target,target.stat().st_size)
if __name__=='__main__':publish()
