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

def submit():
    # A reviewed snapshot is never touched by normal checks or publication.
    if (DOC/'approved.sha256').exists():raise ValueError('Protect the approved submission')
    lines=[digest(p)+'  '+p.relative_to(ROOT).as_posix() for p in review_files()]
    with (DOC/'review.sha256').open('x',encoding='utf-8',newline='\n') as out:
        out.write('\n'.join(lines)+'\n')

def check():
    compare("review.sha256",review_files())
    approved=DOC/'approved.sha256'
    if approved.exists():
        if approved.read_bytes()!=(DOC/'review.sha256').read_bytes():
            raise ValueError('The approved list differs from the reviewed submission')
        print('PASS approved.sha256 matches the second submission byte for byte')
    archive=HERE/'Prior/Round1'
    first=(DOC/'first.sha256').read_bytes()
    assert first==(archive/'review.sha256').read_bytes()
    original={p:h for h,p in (row.split('  ') for row in first.decode('utf-8-sig').splitlines())}
    assert len(original)==98
    for path,expected in original.items():
        if path.endswith('.blend'):
            assert digest(archive/Path(path).relative_to('ArtSource/Atlas'))==expected,path
    for i in FAMILIES['bombers']:
        for p in unit_files(i):
            assert digest(p)==original[p.relative_to(ROOT).as_posix()],p
    print('PASS first-round Blender files and all 18 unchanged bomber files')
    known=set()
    def guid(path):
        meta=Path(str(path)+'.meta')
        match=re.search(r'^guid: ([a-f0-9]{32})$',meta.read_text(encoding='utf-8-sig'),re.M)
        assert match and match[1] not in known,meta
        known.add(match[1])
        return match[1]
    script=guid(ROOT/'Assets/RtsDemo/Presentation/AtlasAircraftStudyAppearance.cs')
    guid(ROOT/"Assets/RtsDemo/Editor/AtlasAircraftGenerator.cs")
    guid(ROOT/"Assets/RtsDemo/Tests/EditMode/AtlasAircraftArtTests.cs")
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
        assert f'  Revision: {version(i)}\n' in raw,prefab
        assert guid(store/(name+'.fbx')) in raw and guid(mat) in raw,prefab
        assert guid(store/(name+'AO.png')) in mat.read_text(encoding='utf-8'),mat
        assert not list((ROOT/'Assets/RtsDemo').glob(f'**/Resources/UnitAppearances/{i}.prefab')),i
    print('PASS',len(known),'distinct GUIDs, reference chains and preview-only paths')

if __name__=='__main__':
    if sys.argv[1:]==['submit']:submit()
    check()
