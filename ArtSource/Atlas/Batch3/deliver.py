"""Stage validated meshes, raw AO and rig only. Never stage a receiver, design file or study viewer."""
from yard import *
def transfer(uid):
    chosen=read(HERE/'decisions.json')['design'][uid]['version']
    d=HERE/'Design'/uid/chosen
    a=read(d/'assembly.json');name=a['spec']['name']
    source=HERE.parent/name/(name+'.blend')
    folder=WORK/'Production'/uid
    out=folder/'Export';dest=ROOT/'Assets/RtsDemo/Presentation'/name
    rig=read(out/(name+'Rig.json'))
    revision=rig['review']['revision']
    assert rig['review']['design']==chosen and str(rig['id'])==uid
    assert revision.startswith(chosen+'-p')
    log=WORK/('export-'+uid+'-'+revision.split('-')[-1]+'.log')
    content=log.read_text(encoding='utf-16' if log.read_bytes()[:2]==b'\xff\xfe' else 'utf-8-sig',errors='replace')
    assert 'REOPEN '+str(source) in content and 'FBX pass' in content and content.count('Sole ')==3 and 'Error: script' not in content
    counts=[int(s) for s in re.findall(r'Detail \d (\d+)',content)]
    assert len(counts)==3 and counts[0]>counts[1]>counts[2]>0
    files=[name+'.fbx',name+'AO.png',name+'Rig.json']
    results={f:sha(out/f) for f in files}
    export=dict(id=int(uid),version=revision,name=name,receiver=sha(d/'receiver.blend'),source=sha(source),
                triangles=counts,parts=len(rig['parts']),sockets=sum(len(g['sockets']) for g in rig['parts']),files=results)
    oldPath=folder/'delivered.json'
    previous=read(oldPath) if oldPath.exists() else {}
    for f in files:
        assert (out/f).stat().st_mtime>=source.stat().st_mtime
        p=dest/f
        if p.exists() and sha(p) not in (previous.get('files',{}).get(f),results[f]):raise FileExistsError(p)
    dest.mkdir(exist_ok=True)
    for f in files:
        p=dest/f
        if not p.exists() or sha(p)!=results[f]:shutil.copyfile(out/f,p)
        assert sha(p)==results[f]
    dump(oldPath,export)
    print('STAGE',uid,revision,counts,export['parts'],export['sockets'])
if __name__=='__main__':
    for uid in sys.argv[1:]:transfer(uid)
