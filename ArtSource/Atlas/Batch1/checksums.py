"""Read-only checks for the mobile study manifest and its Unity references."""
from pathlib import Path
import hashlib, re, sys
sys.dont_write_bytecode=True
from plans import *

def digest(file):
    with file.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()

def unit_files(i):
    yield source(i)
    for ext in ('.fbx','AO.png','Rig.json'):yield folder(i)/(MODEL[i]+ext)
    yield folder(i)/'Atlas.mat'
    yield folder(i)/'Resources/UnitArtStudies'/f'{i}.prefab'

def review_files():
    for name in FILES.values():yield ART/name
    for i in sorted(IDS):yield from unit_files(i)

def compare(manifest,files):
    expected={p.relative_to(ROOT).as_posix() for p in files}
    count=len(expected)
    for line in (DOC/manifest).read_text(encoding='utf-8-sig').splitlines():
        fingerprint,relative=line.split('  ',1)
        if relative not in expected or digest(ROOT/relative)!=fingerprint:
            raise ValueError('Modified or duplicate file '+relative)
        expected.remove(relative)
    if expected: raise ValueError('Missing entries '+repr(expected))
    print('PASS',count,'files in',manifest)

SUBMISSION='3d8f2e2ddb97af9232e0d2f5a0463a2e276861139d61a8d0d2b1d098789bf4e9'

def approved():
    # Seven models passed first. The final submission adds 116 v4, 118 v5
    # and the three linked assemblies, without changing any of the first seven.
    compare('approved-seven.sha256',
            (f for i in (102,115,125,126,127,168,169) for f in unit_files(i)))
    review=(DOC/'review.sha256').read_bytes()
    frozen=(DOC/'approved.sha256').read_bytes()
    if review!=frozen or hashlib.sha256(frozen.replace(b'\r\n',b'\n')).hexdigest()!=SUBMISSION:
        raise ValueError('The approved batch must match the exact submission.')
    compare('approved.sha256',review_files())
    print('PASS approved and submitted manifests identical')

def check():
    approved()
    known=set()
    def guid(path):
        meta=Path(str(path)+'.meta')
        match=re.search(r'^guid: ([a-f0-9]{32})$',meta.read_text(encoding='utf-8-sig'),re.M)
        assert match and match[1] not in known,meta
        known.add(match[1])
        return match[1]
    script=guid(ROOT/'Assets/RtsDemo/Presentation/AtlasMobileStudyAppearance.cs')
    for i in IDS:
        store=folder(i)
        name=MODEL[i]
        prefab=store/'Resources/UnitArtStudies'/f'{i}.prefab'
        mat=store/'Atlas.mat'
        guid(store)
        guid(store/'Resources')
        guid(store/'Resources/UnitArtStudies')
        guid(store/(name+'Rig.json'))
        guid(prefab)
        raw=prefab.read_text(encoding='utf-8')
        assert script in raw and f'  UnitId: {i}\n' in raw and f'  ModelName: {name}\n' in raw,prefab
        assert guid(store/(name+'.fbx')) in raw and guid(mat) in raw,prefab
        assert guid(store/(name+'AO.png')) in mat.read_text(encoding='utf-8'),mat
        assert not list((ROOT/'Assets/RtsDemo').glob(f'**/Resources/UnitAppearances/{i}.prefab')),i
    print('PASS',len(known),'distinct GUIDs, reference chains and preview-only paths')

if __name__=='__main__':check()
