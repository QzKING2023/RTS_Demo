"""Stage selected studio plates and the original Windows captures. Never marks a design approved."""
from pathlib import Path
import sys,subprocess,json,shutil,struct
sys.dont_write_bytecode=True
from plans import *
from checksums import approved,digest,review_files

GALLERY=BUILDS/'Gallery'
PAIRS={k:v[-2:] for k,v in FAMILIES.items()}
PROOFS=['mech-update','mech-side','flak-update','flak-front','changes']
PLATES=[*PROOFS,'site','parade','site-plan','parade-plan','t2','t3','base','base-plan',*PAIRS]
ORDER=[102,115,116,168,125,126,127,169,118]
VERSIONS={102:2,125:2,115:3,126:3,116:4,127:3,118:5,168:3,169:2}
VIEW=GALLERY/'Atlas-Batch1-3D.html'

def stage(src,key,width=1440):
    assert src.is_file(),src
    original=GALLERY/'png'/(key+'.png')
    thumb=DOC/(key+'.jpg')
    small=GALLERY/'jpg'/thumb.name
    if not original.exists() or src.stat().st_mtime_ns>original.stat().st_mtime_ns or not thumb.exists():
        subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y','-i',str(src),'-vf',
            f'scale={width}:-2:flags=lanczos','-frames:v','1','-pix_fmt','yuvj444p','-q:v','2',str(thumb)],check=True)
        shutil.copy2(src,original)
    if not small.exists() or thumb.stat().st_mtime_ns>small.stat().st_mtime_ns:shutil.copy2(thumb,small)

def proof(path,pair_only):
    lines=(path/'record.txt').read_text(encoding='utf-8-sig').splitlines()
    assert lines[-1]=='COMPLETE' and '2560x1440' in lines[0]
    expected={str(k)+'-near':[k] for k in IDS}
    expected.update({key+'-'+kind:ids for key,ids in PAIRS.items() for kind in ('near','tactical','active','mid')})
    expected['engineers-water']=PAIRS['engineers']
    poses={'support-'+key:(PAIRS['support'],phase,24,357)
           for key,phase in zip(('travel','extend','plant','raise','kick'),(0,.135,.25,.44,.5))}
    poses.update({'air-front':(PAIRS['air'],0,9,24),'walker-arm':([118],0,16,62)})
    poses.update({'air-twin':([116],0,26,349),'walker-cab':([118],0,20,346),'walker-side':([118],0,6,114)})
    expected.update({k:v[0] for k,v in poses.items()})
    if pair_only:
        expected={key:ids for key,ids in expected.items() if 116 in ids or 118 in ids}
    total=len(expected)
    native=0
    for row in lines[1:-1]:
        key,fields=row.split(' ',1)
        values=dict(s.split('=') for s in fields.split(' ') if '=' in s)
        assert expected.pop(key)==list(map(int,values['ids'].split(',')))
        assert values['tick']=='0' and float(values['margin'])>=.018,key
        if key in poses:
            assert values['mode']=='framed' and 'Lod0' in row and values['seat']=='0'
            assert tuple(float(values[v]) for v in ('phase','pitch','yaw'))==poses[key][1:],key
        elif key.endswith(('near','water','tactical')):
            native+=1
            tactical=key.endswith('tactical')
            assert values['mode']=='native' and float(values['pitch'])==(65 if tactical else 55)
            assert ('Lod2' if tactical else 'Lod0') in row and values['seat']=='0'
        else:
            assert values['mode']=='framed'
            assert ('Lod1' in row and values['seat']=='8') if key.endswith('mid') else ('Lod0' in row and values['seat']=='4')
        img=path/(key+'.png')
        with img.open('rb') as f:assert struct.unpack('>II',f.read(24)[16:24])==(2560,1440)
        stage(img,'urp-'+key,1440)
    assert not expected
    # The artillery models and their original clip are frozen for this submission.
    movie=(GALLERY if pair_only else path)/'deployment.mp4'
    stream=json.loads(subprocess.check_output(['ffprobe','-v','error','-select_streams','v:0',
        '-show_entries','stream=codec_name,width,height,nb_frames,r_frame_rate','-of','json',str(movie)]))['streams'][0]
    assert stream==dict(codec_name='h264',width=2560,height=1440,nb_frames='246',r_frame_rate='30/1'),stream
    if not pair_only:shutil.copy2(movie,GALLERY/movie.name)
    (DOC/'native.txt').write_text('\n'.join(lines)+'\n',encoding='utf-8')
    print(f'PASS {total} Windows captures, {native} native, {total-native} framed, 246 deployment frames checked')

def publish():
    approved()
    cache=json.loads((OUT/'Web/models.json').read_text(encoding='utf-8'))
    assert cache['start']=='site' and set(cache['labels'])==set(map(str,ALL)) and VIEW.is_file()
    assert set(cache['prior'])=={'116','118'}
    assert set(cache['scene'])==set(cache['labels'])|set(cache['prior'].values())
    objects={}
    for i in ORDER:
        unit=cache['scene'][str(i)]
        counts=[sum(p['count'] for p in lod)//3 for lod in unit['lods']]
        objects[i]=dict(name=MODEL[i],cn=ALL[i][1],r=radius(i),tier=tier(i),v=VERSIONS[i],
                        tris=counts,parts=len(unit['lods'][0]))
    info=dict(models=objects,order=ORDER,pairs=PAIRS)
    html=(HERE/'gallery.html').read_text(encoding='utf-8')
    assert html.count('/*DATA*/')==1
    (GALLERY/'index.html').write_text(html.replace('/*DATA*/',json.dumps(info,ensure_ascii=False)),encoding='utf-8')

def handoff():
    rows=(OUT/'verify-site.log').read_text(encoding='utf-8-sig',errors='replace').splitlines()
    valid=[row for row in rows if row.startswith('PASS ')]
    assert len(valid)==len(IDS)+len(FILES)
    (DOC/'clearance.txt').write_text('\n'.join(valid)+'\n',encoding='utf-8')
    report=(OUT/'Web/groups.txt').read_text(encoding='utf-8')
    for name in ('models.json','data.gz'):
        assert digest(OUT/'Web'/name)+'  '+name in report,'Rerun check_groups after web full'
    (DOC/'groups.txt').write_text(report,encoding='utf-8')
    files=list(review_files())
    for f in files:
        if f.suffix!='.blend':assert f.with_suffix(f.suffix+'.meta').is_file(),f
    manifest=''.join(f'{digest(f)}  {f.relative_to(ROOT).as_posix()}\n' for f in files)
    (DOC/'review.sha256').write_text(manifest,encoding='utf-8',newline='\n')
    print('PASS',len(files),'review files')

if __name__=='__main__':
    args=sys.argv[1:]
    if 'template' not in args and (DOC/'approved.sha256').exists():
        raise FileExistsError('The reviewed assets are frozen. Use checksums.py for read-only verification.')
    for p in (DOC,GALLERY/'png',GALLERY/'jpg'):p.mkdir(parents=True,exist_ok=True)
    if 'template' not in args:
        approved()
        path=OUT/(args[0] if args else 'FieldPair')
        pair_only='all' not in args
        for key in PLATES:stage(OUT/'Site'/(key+'.png'),key,1920 if key in FILES or key in PROOFS else 1552)
        for code in IDS:stage(OUT/MODEL[code]/'hero.png',str(code),1080)
        proof(path,pair_only)
        handoff()
    if 'images' not in args:publish()
