"""Read-only archive audit with Python 3.11+. Use --collect only in the source checkout."""
from pathlib import Path
import hashlib,json,re,sys,shutil
import xml.etree.ElementTree as ET
from zipfile import ZipFile
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
DOC=ROOT/'docs/replays/atlas/batch3'
OUT=ROOT/'Builds/AtlasBatch3'
WEB=OUT/'Gallery'
DES=HERE/'Design'
def digest(path):
    with path.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def check(path,h):
    assert path.resolve().is_relative_to(ROOT) and path.is_file() and digest(path)==h,path
def record(path,data):
    if path.is_file():
        assert read(path)==data,path
        return
    path.parent.mkdir(exist_ok=True,parents=True)
    path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf8',newline='\n')
def checked_manifest(path):
    rows=path.read_text(encoding='utf8').splitlines()
    for row in rows:
        h,file=row.split('  ',1)
        check(ROOT/file,h)
    return len(rows)
def tests():
    cases=set();runs=[]
    for tag in ('edit-art','edit-inspector'):
        p=OUT/'Checks'/(tag+'.xml')
        suite=ET.parse(p).getroot()
        assert suite.get('result')=='Passed' and suite.get('total')==suite.get('passed')
        names={t.get('fullname') for t in suite.iter('test-case') if t.get('result')=='Passed'}
        assert len(names)==int(suite.get('passed'))
        cases.update(names)
        groups={t.get('name'):int(t.get('passed')) for t in suite.iter('test-suite') if t.get('type')=='TestFixture'}
        runs.append(dict(file=p.name,sha256=digest(p),durationSeconds=float(suite.get('duration')),groups=groups,passed=len(names)))
    assert len(cases)==87 and sorted(q['passed'] for q in runs)==[85,86]
    return dict(runs=runs,distinct=len(cases))
def audit(collect=False):
    choices=read(HERE/'decisions.json')
    assert set(choices['design'])==set(choices['modeling'])=={str(k) for k in (114,117,142,143,144,119,104,120)}
    cover=read(WEB/'Atlas-Fleet-3D.json')
    check(WEB/cover['page'],cover['sha256'])
    snapshots=sorted(DES.glob('[0-9]*/v*/snapshot.json'))
    assert len(snapshots)==22
    for path in snapshots:
        for k,h in read(path)['hashes'].items():check(path.parent/k,h)
        data=read(path.parent/'source.json')
        check(path.parent/data['file'],data['sha256'])
        with ZipFile(path.parent/data['file']) as z:
            assert z.testzip() is None and 'registration/model.glb' in z.namelist()
    manifests=0;total=0;seen=set();out=[]
    for r in choices['acceptance']:
        tag=r['round'];base=DOC/tag
        manifests+=checked_manifest(base/'approved.sha256')
        frames=read(base/'captures.json')
        assert r['sameScale'] and read(base/'approval.json')==dict(**r,versions=frames['ships'])
        total+=len(frames['rows'])
        take=WEB/'Windows'/tag
        if collect or take.exists():
            assert read(take/'index.json')==frames
            for k,h in frames['sha256'].items():check(take/k,h)
        for s in r['ships']:
            uid=str(s)
            assert uid not in seen
            seen.add(uid)
            before=choices['design'][uid]['version'];after=choices['modeling'][uid]
            assert after.startswith(before+'-p') and frames['ships'][uid]==after
            for mode,angle in [('near','55.00'),('tactical','65.00')]:
                item=frames['rows'][uid+'-'+mode]
                assert item['mode']=='native' and item['pitch']==angle and item['tick']=='0'
            d=DES/uid/before
            receipt=read(d/'receive-check.json');validate=read(d/'export-check.json')
            for k,h in read(d/'handoff.json')['hashes'].items():check(d/k,h)
            for k,h in receipt['files'].items():check(d/k,h)
            assert validate['check']['valid'] and validate['geometryIdentical'] and validate['uvIdentical']
            assert validate['check']['materialCount']==14
            assert [t['frame'] for t in receipt['checks'] if t['stage']=='reopen']==[0,1]
            err=max(x['maxPositionError'] for x in receipt['checks'])
            uv=max(x['maxUVError'] for x in receipt['checks'])
            assert err<.00001 and uv<.00001
            design=read(d/'assembly.json')
            delivery=read(base/(uid+'.json'))
            assert delivery['version']==after and delivery['receiver']==receipt['files']['receiver.blend']
            name=delivery['name']
            check(HERE.parent/name/(name+'.blend'),delivery['source'])
            dest=ROOT/'Assets/RtsDemo/Presentation'/name
            for k,h in delivery['files'].items():check(dest/k,h)
            assert (dest/'Resources/UnitArtStudies'/(uid+'.prefab')).is_file()
            rig=read(dest/(name+'Rig.json'))
            asset=cover['units'][uid]
            assert asset['version']==after and asset['counts']==delivery['triangles'] and asset['pivotMax']<1.e-6
            assert rig['id']==s and rig['review']['revision']==after
            assert len(rig['parts'])==delivery['parts']==receipt['groups']
            assert sum(len(a['sockets']) for a in rig['parts'])==delivery['sockets']==receipt['markers']+5
            report=DOC/'Checks'/(uid+'-sweep.json')
            if collect:record(report,read(OUT/'Work/Production'/uid/'sweep.json'))
            sweep=read(report)
            assert sweep['version']==after and sweep['frames']==41
            assert all('Added' not in k for k in sweep['contacts'])
            if s in (104,120):
                assert all(not d['contacts'] for d in sweep['hinges'].values())
                assert sweep['hinges']['bow']['poses']==211
                assert design['spec']['bowPorts']==(4 if s==104 else 6)
                if s==120:assert sweep['hinges']['dorsal']['poses']==193
            if s in (143,144):
                assert not sweep['parked'] and rig['review']['parkScale']==.55
                assert rig['review']['parked']==(131 if s==143 else 138)
            if s in (114,117,142):
                p=sweep['passage']
                assert p['seaOneLengthAhead']>0 and min(q['width'] for q in p['walking'].values())>.038
            out.append(dict(id=s,design=before,finish=after,name=name,triangles=asset['counts'],
                            length=design['size'][2],parts=delivery['parts'],sockets=delivery['sockets'],
                            transferTriangles=validate['triangles'],nodes=validate['nodeCount'],positionError=err,
                            uvError=uv,fbxPivotError=asset['pivotMax']))
    assert seen==set(choices['modeling']) and total==83 and manifests==261
    batch=dict(snapshots=len(snapshots),accepted=out,frames=total,pinEntries=manifests,
               totalParts=sum(x['parts'] for x in out),totalSockets=sum(x['sockets'] for x in out),
               triangles=[sum(x['triangles'][j] for x in out) for j in range(3)],editMode=tests())
    assert batch['triangles']==[130619,41243,7964]
    if collect:record(DOC/'Checks'/'verified.json',batch)
    assert read(DOC/'Checks'/'verified.json')==batch
    print('PASS',len(out),'approved ships,',total,'URP frames indexed,',manifests,'pin entries,',
          batch['totalParts'],'parts,',batch['totalSockets'],'sockets,',batch['editMode']['distinct'],'distinct EditMode cases')
    print('Transfer maxima',max(i['positionError'] for i in out),max(i['uvError'] for i in out),
          'FBX pivots',max(i['fbxPivotError'] for i in out))
if __name__=='__main__':
    if not __debug__:raise SystemExit('Run without -O')
    audit('--collect' in sys.argv)
