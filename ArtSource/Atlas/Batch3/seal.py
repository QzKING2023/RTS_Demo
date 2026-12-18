"""Check or freeze accepted individual files, separately from batch assembly and mutable gallery index."""
from yard import *
def seal(tag):
    decisions=read(HERE/'decisions.json')
    approved=next(r for r in decisions['acceptance'] if r['round']==tag)
    captures=OUT/'Gallery/Windows'/tag
    index=read(captures/'index.json')
    files=set()
    folder=DOC/tag
    folder.mkdir(exist_ok=True)
    manifest=folder/'approved.sha256'
    for uid in map(str,approved['ships']):
        revision=decisions['modeling'][uid]
        assert revision==index['ships'][uid]
        d=HERE/'Design'/uid/revision.split('-')[0]
        name=read(d/'rig.json')['spec']['name']
        files.update(d.rglob('*'))
        files.update(d/file for file in read(d/'snapshot.json')['hashes'])
        src=HERE.parent/name/(name+'.blend')
        files.add(src)
        dest=ROOT/'Assets/RtsDemo/Presentation'/name
        rig=read(dest/(name+'Rig.json'))
        assert rig['review']['revision']==revision
        files.update(dest.rglob('*'))
        files.add(dest.with_suffix('.meta'))
        record=read(WORK/'Production'/uid/'delivered.json') if (WORK/'Production'/uid/'delivered.json').is_file() else read(folder/(uid+'.json'))
        assert record['source']==sha(src)
        for p,digest in record['files'].items():assert digest==sha(dest/p)
        for path,content in [(folder/(uid+'.json'),record),(folder/'approval.json',dict(**approved,versions=index['ships']))]:
            if path.exists():assert read(path)==content
            else:dump(path,content)
    files.update(p for p in folder.glob('*.json') if p.name!='captures.json')
    assert all(p.exists() for p in files)
    files=sorted({p.resolve().relative_to(ROOT).as_posix() for p in files if p.is_file()})
    result=''.join(sha(ROOT/p)+'  '+p+'\n' for p in files)
    if manifest.exists():assert manifest.read_text()==result
    else:manifest.write_text(result,encoding='utf8',newline='\n')
    print(tag,len(files),'files',sha(manifest))
    for f,h in index['sha256'].items():assert sha(captures/f)==h
    pin=folder/'captures.json'
    if pin.exists():assert read(pin)==index
    else:dump(pin,index)
if __name__=='__main__':
    for tag in sys.argv[1:]:seal(tag)
