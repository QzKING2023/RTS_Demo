"""Check the independent 122 asset against its tested copy and the captured Unity evidence."""
from pathlib import Path
import gzip, hashlib, json, re, struct, sys, xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
from viewer import ROOT,HERE,BUILD,GALLERY,DOC,read
ART=HERE.parent
GAME=ROOT/'Assets/RtsDemo'
SRC=GAME/'Presentation/Colossus'
STUDY=BUILD/'Integration'
REV='v03-p02'
EDITORS=['UnitArtPreview','UnitArtWindow']
IDS=[111,113,123,124,102,115,116]
DEPS=['Linebacker.shader','Paints.asset']
CHECKS=DOC/'Checks'
CATALOG='f71c634df8e5d0031832e5e037e91cda245b623b3d5ceb17569a105a8d775de4'
def rel(p):return p.relative_to(ROOT).as_posix()
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def emit(v):return json.dumps(v,ensure_ascii=False,indent=2)+'\n'
def record(files):return {rel(p):digest(p) for p in sorted(files)}
def guid(p):return re.search(r'(?m)^guid: ([0-9a-f]{32})',p.read_text(encoding='utf-8-sig'))[1]
def assets():
    paths=set((BUILD/'Integrated-122.txt').read_text(encoding='utf-8-sig').splitlines())
    assert len(paths)==21
    scripts=['Editor/AtlasColossusGenerator','Presentation/AtlasColossusStudyAppearance',
             'Tests/EditMode/AtlasColossusArtTests']+['Editor/'+n for n in EDITORS]
    files={GAME/(n+ext) for n in scripts for ext in ('.cs','.cs.meta')}
    files.update(p for p in SRC.rglob('*') if p.is_file())
    files.add(SRC.with_suffix('.meta'))
    assert len(files)==23 and files=={GAME/k for k in paths}|{GAME/'Editor'/(n+'.cs.meta') for n in EDITORS}
    checks={p for p in files if p.suffix in ('.meta','.mat','.prefab')}
    refs=set(re.findall(r'guid: ([0-9a-f]{32})','\n'.join(p.read_text(encoding='utf-8-sig') for p in checks)))
    meta=[p for p in checks if p.suffix=='.meta']
    keys={guid(p) for p in meta}
    assert len(keys)==len(meta)
    deps={}
    base=set()
    for name in DEPS:
        f=SRC.parent/'Linebacker'/name
        m=Path(str(f)+'.meta')
        deps[guid(m)]={'path':rel(f),'sha256':digest(f),'meta':digest(m)}
        base.update([f,m])
    assert {k for k in refs-keys if not k.startswith('00000000')}==set(deps)
    matches={k:[] for k in keys|deps.keys()}
    for p in (ROOT/'Assets').rglob('*.meta'):
        match=re.search(rb'(?m)^guid: ([0-9a-f]{32})',p.read_bytes()[:1024])
        if match and match[1].decode() in matches:matches[match[1].decode()].append(p)
    assert all(len(v)==1 for v in matches.values()),matches
    assert (STUDY/'.atlas-122').is_file()
    for p in files|base|{GAME/'Core/Palette.cs',GAME/'Units/DefaultUnitCatalog.asset'}:
        assert digest(p)==digest(STUDY/rel(p)),p
    for p,q in [('Atlas122Web.cs','Assets/RtsDemo/Editor/Atlas122Web.cs'),('AtlasBatch4Review.cs','Assets/AtlasBatch4Review.cs')]:
        assert digest(HERE/p)==digest(STUDY/q),p
    prior={n+'.cs':digest(BUILD/'Prior/Editor'/(n+'.cs')) for n in EDITORS}
    assert list(prior.values())==['d5385527f09c5ae0f63bb356470c7f26c0a69c294088964e1311f536036f81ab',
                                  '6b52e09825e50dd0a830658b93a18b3fd3b6724b1d89524bb37ec3105309fa7e']
    assert digest(GAME/'Units/DefaultUnitCatalog.asset')==CATALOG
    return files,base,dict(externalGuids=deps,sharedEditorBefore=prior)
def size(p):
    with p.open('rb') as f:head=f.read(24)
    assert head[:8]==b'\x89PNG\r\n\x1a\n'
    return struct.unpack('>II',head[16:])
def run():
    files,base,dependencies=assets()
    data=read(BUILD/'Production/inspection.json')
    rig=read(SRC/'ColossusRig.json')
    assert data['revision']==rig['revision']==REV and data['triangles']==[58307,13299,2902]
    assert len(data['meshes'])==120 and len(rig['parts'])==40
    assert sum(len(v['sockets']) for v in rig['parts'])==32 and rig['shoes']==44
    for p,h in data['files'].items():assert digest(SRC/p)==h==digest(BUILD/'Production'/p)
    assert size(SRC/'ColossusAO.png')==(2048,2048)
    unit=ART/'Colossus/Colossus.blend'
    assert data['blend']==digest(unit)
    drafts={v:digest(HERE/'Design/122'/(v+'.blend')) for v in ['v01','v02','v03']}
    assert data['design']==drafts['v03']
    shape={}
    for v in ('v02','v03'):
        raw=json.loads(gzip.decompress((BUILD/'Shape'/(v+'.json.gz')).read_bytes()))
        assert raw['source']==drafts[v]
        lo,hi=raw['bounds']
        shape[v]=dict(width=round(hi[0]-lo[0],4),length=round(hi[1]-lo[1],4),height=round(hi[2]-lo[2],4))
    assert raw['parts']['AAL']['at']==[-3.35,0,2.907] and raw['parts']['AAR']['at']==[3.35,0,2.907]
    for s in 'LR':
        assert raw['parts']['RingF'+s]['at'][1]==-4.2 and raw['parts']['RingR'+s]['at'][1]==4.2
    sweep=read(BUILD/'Shape/v03-sweep.json')
    arm=min(k[-1] for k in sweep['adjacent'])
    fix=min(r[0] for v in sweep['sweep'].values() for r in v['near'])
    assert sweep['source']==drafts['v03'] and len(sweep['adjacent'])==15 and min(arm,fix)>0
    motion=read(BUILD/'Shape/animation.json')
    assert motion['source']==digest(BUILD/'Stage/colossus.bin') and motion['triangles']==data['triangles']
    assert not any(motion['crossings']) and motion['loopSeam']<.00005
    assert motion['gunPairs']==56 and motion['chamberPairs']==53 and list(motion['poses'].values())==[361]*5
    path=read(BUILD/'Shape/egress.json')
    assert path['opening']['rampMinimum']>=0 and not path['opening']['intrusions']
    egress=[]
    for k,row in zip(IDS,path['vehicles'],strict=True):
        assert row['id']==k and len(row['stations'])==161 and min(row['topMargin'],row['sideMargin'])>0
        egress.append({n:val for n,val in row.items() if n!='stations'})
    passage=read(BUILD/'Shape/passage.json')
    support=read(BUILD/'Shape/support.json')
    assert passage['source']==support['source']==motion['source'] and passage['levels']==3
    assert not passage['intersections'] and passage['substeps']==16
    for code in IDS:
        rec=passage['vehicles'][str(code)]
        assert rec['sha256']==digest(BUILD/'Stage'/f'{code}.bin') and rec['samples']==2561
    passage['maxVerticalCorrection']=max(max(v) for v in support['profile'].values())
    rebuild=read(CHECKS/'rebuild.json')
    assert rebuild['firstFbx']==digest(SRC/'Colossus.fbx') and rebuild['snapshot']==drafts['v03']
    assert all(digest(SRC/n)==v for n,v in rebuild['matchingFiles'].items())
    test=BUILD/'edit-art-032.xml'
    doc=ET.parse(test).getroot()
    cases=doc.findall('.//test-case')
    tests=[t.get('name') for t in cases if 'AtlasColossusArtTests.' in t.get('fullname','')]
    assert len(cases)==141 and len(tests)==11 and all(t.get('result')=='Passed' for t in cases)
    urp=GALLERY/'URP'
    proof=urp/'record.txt'
    assert digest(proof)==digest(BUILD/'Field-p02b/record.txt')
    film=BUILD/'Motion-p02b/record.txt'
    log=proof.read_text(encoding='utf-8-sig')
    movie=film.read_text(encoding='utf-8-sig')
    build=log.split(' | ')[2]
    assert all(build in s and REV in s and s.strip().endswith('COMPLETE') for s in [log,movie])
    assert 'FILM shot=8 frames=960' in movie
    imgs=list(urp.glob('*.png'))
    assert len(imgs)==24 and all(size(p)==(2560,1440) for p in imgs)
    assert sorted(re.findall(r'(?m)^(122-\S+) ids=.* tick=0 ',log))==sorted(p.stem for p in imgs)
    dives={int(d):float(b) for d,b in re.findall(r'DIVE depth=(\d+) topBelow=(\S+)',log)}
    assert dives=={6:.28,8:2.28,14:8.28}
    for r in egress:
        top,side=re.search(rf"PATH {r['id']} stations=161 top=(\S+) side=(\S+) support=0.00000",log).groups()
        assert min(float(top),float(side))>0
        r.update(windowsTop=float(top),windowsSide=float(side))
    pics=[*GALLERY.glob('122-v03-p02-*.png'),*GALLERY.glob('122-v02-p01-*.png')]
    clip=GALLERY/f'Atlas-122-{REV}.mp4'
    assert len(pics)==9 and digest(clip)==digest(film.parent/clip.name)
    stream=read(film.parent/'stream.json')['streams'][0]
    assert (stream['codec_name'],stream['width'],stream['height'],stream['r_frame_rate'],stream['nb_frames'])==('h264',1920,1080,'30/1','960')
    assert float(stream['duration'])==32 and stream['pix_fmt']=='yuv420p'
    for p in imgs:assert digest(p)==digest(BUILD/'Field-p02b'/p.name)
    for folder in ('Field-p02b','Motion-p02b'):
        captured=read(BUILD/folder/'path.json')['vehicles']
        assert len(captured)==7
        for k,r in zip(captured,path['vehicles'],strict=True):
            assert k['id']==r['id'] and [[p['x'],p['y'],p['z']] for p in k['stations']]==r['stations']
    refs=[ART/n/(n+'.blend') for n in ['Hammer','Linebacker','UniversalFactory','Skipper']]
    report=dict(unit=122,version=REV,scope='UnitArtStudies/122',designerAcceptance='pending',
      drafts=drafts,visualWorld=shape,studyRadius=rig['radius'],unchangedCatalog=CATALOG,
      sources=record([unit,ART/'AtlasBatch4.blend',*refs]),triangles=data['triangles'],exportedMeshes=len(data['meshes']),
      minGunEnvelopeGap=arm,minFixedEnvelopeGap=fix,unityAnimation=motion,
      centerlineStationsPerVehicle=161,vehicles=egress,opening=path['opening'],passage=passage,
      editMode=dict(passed=len(cases),dedicated=tests,endedAt=doc.get('end-time'),duration=doc.get('duration'),xml=digest(test)),
      player=dict(id=build,topBelowWater=dives,nativeMargins=dict(re.findall(r'WIDE 122-(\w+) cannot fit preset margin=(\S+)',log)),
                  stream=stream,movieFrames=960,files=record([proof,film,*imgs,clip])),
      pagesAndStills=record([*pics,GALLERY/'index.html',GALLERY/'Atlas-URP.html',GALLERY/'Atlas-Batch4-3D.html']),
      unity=record(files),dependencies=dependencies)
    CHECKS.mkdir(exist_ok=True)
    (CHECKS/'verified.json').write_text(emit(report),encoding='utf8',newline='\n')
    print(f"{REV} passed, {len(files)} Unity files, {len(cases)} tests, {len(imgs)} Windows images, {len(egress)*161} stations")
    return files,base,report
if __name__=='__main__':run()
