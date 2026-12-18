"""Index untouched full-resolution Player captures for fast local review. No web service required."""
from yard import *
import struct
def index(folder):
    raw=ROOT/'Logs/AtlasBatch3'/folder
    snap=OUT/'Gallery'/'Windows'/folder
    state=(raw/'record.txt').read_text(encoding='utf8').splitlines()
    assert state[-1]=='COMPLETE'
    snap.mkdir(exist_ok=True,parents=True)
    paths={};ships={};rows={}
    def keep(name):
        f=raw/name;dest=snap/name
        digest=sha(f)
        if dest.exists():assert sha(dest)==digest
        else:shutil.copyfile(f,dest)
        paths[name]=digest
    keep('record.txt')
    for line in state:
        if line.startswith('PUT '):
            _,uid,revision,*_=line.split()
            assert revision==ships.setdefault(uid,revision)
        if ' mode=' not in line:continue
        key,*pairs=line.split()
        rec=dict(s.split('=',1) for s in pairs if '=' in s)
        rec['lod']=pairs[1]
        assert rec['tick']=='0'
        if rec['mode']=='native':
            assert float(rec['pitch'])==(55 if '-near' in key else 65)
        if not key.endswith('-raw'):assert float(rec['margin'])>=.0149
        f=raw/(key+'.png')
        with f.open('rb') as fp:
            header=fp.read(24)
            assert header.startswith(b'\x89PNG') and struct.unpack('>2I',header[16:])==(2560,1440)
        keep(f.name)
        rows[key]=rec
    assert len(list(raw.glob('*.png')))==len(rows)
    for uid in ships:
        for mode in ('near','tactical','detail','active','seat'):assert uid+'-'+mode in rows
    desc=dict(folder=folder,session=state[0],ships=ships,rows=rows)
    dump(snap/'index.json',dict(**desc,sha256=paths))
    print(folder,len(rows),ships)
    return desc
def review(*folders):
    records=[index(f) for f in folders]
    page=(HERE/'evidence.html').read_text(encoding='utf8').replace('/*TAKES*/',json.dumps(records,ensure_ascii=False))
    dest=OUT/'Gallery'/'Atlas-URP.html'
    dest.write_text(page,encoding='utf8')
    print(dest)
if __name__=='__main__':review(*sys.argv[1:])
