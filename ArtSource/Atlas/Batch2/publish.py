"""Publish the original Windows frames and Blender plates beside the offline viewer. No archives."""
import sys,struct,shutil,json,subprocess
from pathlib import Path
sys.dont_write_bytecode=True
from plans import *
from checksums import check

GALLERY=BUILDS/'Gallery'
for directory in [GALLERY/'png',GALLERY/'jpg',DOC]:directory.mkdir(parents=True,exist_ok=True)
ships=[
 ('vector',129,'喷口转向',[('cruise','平飞'),('tilt','转向'),('hover','悬停')]),
 ('salvo',140,'双六联装火箭巢',[('cruise','平飞'),('aim','俯攻')]),
 ('cradle',136,'半埋式挂架',[('held','巡航'),('open','松扣'),('released','离架')]),
 ('fish',141,'内置鱼雷舱',[('held','巡航'),('open','开门'),('released','离舱')]),
 ('cargo',139,'吊架交接',[('hover','平飞'),('open','开舱'),('transfer','交接'),('stowed','回收'),('landed','落地')]),
 ('bay',138,'中央弹舱',[('held','巡航'),('open','开门'),('released','投放')]),
 ('radar',121,'机载雷达',[('on','通电'),('off','停机')]),
 ('chin',140,'双管炮架',[('left','首管'),('right','次管')])
]

def measure(p):
    with p.open('rb') as f:
        header=f.read(24)
    assert header[:8]==b'\x89PNG\r\n\x1a\n',p
    return struct.unpack('>II',header[16:24])

def stage(src,key,width=1440):
    large=GALLERY/'png'/(key+'.png')
    small=GALLERY/'jpg'/(key+'.jpg')
    thumb=DOC/small.name
    if not large.exists() or src.stat().st_mtime_ns>large.stat().st_mtime_ns or not thumb.is_file():
        subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y','-i',str(src),'-vf',
            f'scale={width}:-2:flags=lanczos','-frames:v','1','-pix_fmt','yuvj444p','-q:v','2',str(thumb)],check=True)
        shutil.copy2(src,large)
    if not small.is_file() or thumb.stat().st_mtime_ns>small.stat().st_mtime_ns:shutil.copy2(thumb,small)

def proof(field):
    lines=(field/'record.txt').read_text(encoding='utf-8-sig').splitlines()
    assert '2560x1440' in lines[0] and 'Direct3D12' in lines[0] and lines[-1]=='COMPLETE'
    expected={f'{i}-near':[i] for i in IDS}
    expected.update({k+'-'+p:ids for k,ids in FAMILIES.items() for p in ('near','tactical','mid','active')})
    expected.update({key+'-'+frame:[i] for key,i,_,steps in ships for frame,label in steps})
    expected['bands']=[105,121]
    assert len(expected)==64
    n=0
    for line in lines[2:-1]:
        name,rest=line.split(' ',1)
        r=dict(t.split('=') for t in rest.split() if '=' in t)
        assert expected.pop(name)==list(map(int,r['ids'].split(','))),name
        assert r['tick']=='0' and float(r['margin'])>=.018 and float(r['fov'])==40,name
        assert (r['power']=='False')==(name=='radar-off') and (r['bands']=='True')==(name=='bands')
        assert ('Lod2' if name.endswith('tactical') else 'Lod1' if name.endswith('mid') else 'Lod0') in line
        assert r['seat']==('8' if name.endswith('mid') else '4' if name.endswith('active') else '0')
        if name.endswith(('near','tactical')):
            assert r['mode']=='native' and float(r['pitch'])==(55 if name.endswith('near') else 65)
            n+=1
        else:assert r['mode']=='framed'
        img=field/(name+'.png')
        assert measure(img)==(2560,1440)
        stage(img,'urp-'+name)
    assert not expected and n==28
    shutil.copy2(field/'record.txt',DOC/'native.txt')
    print('PASS 64 Windows shots, 28 native')

def plates():
    for i in IDS:
        img=OUT/MODEL[i]/'hero.png'
        assert measure(img)==(2160,1620),img
        stage(img,str(i),960)
    for key in [*FILES,'site-plan','apron-plan',*FAMILIES]:
        img=OUT/'Site'/(key+'.png')
        assert measure(img)[0]>=3000,key
        stage(img,key,1836 if key.startswith(('site','apron')) else 1440)
    print('PASS 16 individual plates and 10 comparison views')

def pairs():
    for group in FAMILIES:
        if group=='bombers':continue
        for suffix in ('','-top'):
            key='compare-'+group+suffix
            src=OUT/'Comparisons'/(key+'.png')
            assert measure(src)==(2164,652),src
            stage(src,key,1836)
    print('PASS 5 matched views and 5 plan silhouette pairs')

def html():
    data=json.loads((OUT/'Web/models.json').read_text(encoding='utf-8'))
    assert data['start']=='site'
    info=[]
    for i in IDS:
        obj=data['scene'][str(i)]
        info.append(dict(id=i,t=tier(i),name=PRODUCTS[i][1],alias=MODEL[i],r=radius(i),v=version(i),k=family(i),
                         band='高空' if obj['band']=='high' else '低空',n=len(obj['lods'][0]),
                         tris=[sum(m['count'] for m in lod)//3 for lod in obj['lods']]))
    d=dict(roster=info,groups=NAMES,cards=FAMILIES,poses=ships,
           clip=(GALLERY/'Atlas-02-motion.mp4').is_file())
    page=(HERE/'gallery.html').read_text(encoding='utf-8').replace('/*RECORDS*/',json.dumps(d,ensure_ascii=False))
    dest=GALLERY/'index.html'
    dest.write_text(page,encoding='utf-8')
    print('PASS',dest)

if __name__=='__main__':
    args=sys.argv[1:]
    check()
    if 'template' not in args:
        proof(OUT/next(iter(args),'FieldFlight'))
        if 'field-only' in args:sys.exit()
        plates()
        pairs()
        shutil.copy2(OUT/'Web/groups.txt',DOC/'groups.txt')
    html()
