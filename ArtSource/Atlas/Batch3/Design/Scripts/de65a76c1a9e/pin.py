"""Pin native snapshots and their authoring dependencies without editing any saved design."""
from yard import *
import zipfile
def freeze(folder):
    src=read(folder/'source.json')
    archive=folder/src['file']
    assert sha(archive)==src['sha256']
    meta=read(folder/'rig.json')
    uid=meta['spec']['id']
    ver=meta['spec']['version']
    manifest=folder/'snapshot.json'
    if manifest.is_file():
        record=read(manifest)
        for p,h in record['hashes'].items():
            assert sha(folder/p)==h,p
        return
    snap={'yard.py','Palette.cs'}
    if uid in (114,117,142):
        snap.update(('cutter.py','depthguard.py','bulwark.py','shipfit.py'))
    if uid in (143,144,119):
        snap.update(('cutter.py','depthguard.py','bulwark.py','shipfit.py','open_deck.py','revision.py','review.py','runoff.py','naval.py'))
        snap.add('flattop.py' if uid in (143,144) else 'ironclad.py')
    if uid in (104,120):snap.update(('shipfit.py','submarine.py'))
    if uid in (104,120) and ver>='v02':snap.update(('fins.py',))
    if uid in (143,144) and ver>='v02':snap.add('refit.py')
    if (uid==142 and ver>='v04') or (uid==119 and ver>='v02'):
        snap.update(('ironclad.py','gunnery.py','runoff.py','naval.py'))
    if ver>='v02':snap.update(('open_deck.py','revision.py','review.py'))
    if ver>='v03':
        if uid in (104,120):snap.add('fairing.py')
        else:snap.add('runoff.py')
    srcDir=HERE/'Design'/'Scripts'
    srcDir.mkdir(parents=True,exist_ok=True)
    deps={}
    for name in sorted(snap):
        script=HERE/name if name!='Palette.cs' else ROOT/'Assets/RtsDemo/Core/Palette.cs'
        digest=sha(script)
        dest=srcDir/digest[:12]/name
        dest.parent.mkdir(exist_ok=True,parents=True)
        if not dest.exists():shutil.copyfile(script,dest)
        assert sha(dest)==digest
        deps[os.path.relpath(dest,folder).replace('\\','/')]=digest
    files=[archive,folder/'source.json',folder/'rig.json',folder/'diff.json',DOC/f'{uid}-{ver}-quick.png']
    deps.update({os.path.relpath(p,folder).replace('\\','/'):sha(p) for p in files if p.is_file()})
    dump(manifest,dict(id=uid,version=ver,project=src['project'],revision=src['revision'],hashes=deps))
    print(uid,ver,len(deps),'checksums')
if __name__=='__main__':
    for src in sorted((HERE/'Design').glob('[0-9]*/v*/source.json')):freeze(src.parent)
