"""One copy of each replaced aircraft from the first review, for matching camera A/B views."""
import gzip, hashlib, json, sys
from pathlib import Path
sys.dont_write_bytecode=True
from fleet import HERE, ART, OUT, IDS, MODEL, radius, version
sys.path.insert(0,str(ART))
from Batch1.comparison import copy_meshes

FIRST=HERE/'Prior/Round1'
BUFFER=FIRST/'aircraft.web.gz'
REPLACED=tuple(i for i in IDS if version(i)>1)

NOTES={
    105:'单垂尾、短三角翼，机首安装一门机炮。双进气肩分出枪灰色机身与浅色翼面，左右升降副翼反向联动。',
    129:'两侧升力舱，无武装。运载量 4，单批交接 1 个实体。悬停收放吊架，落地后才能维修。',
    130:'窄翼与机鼻光学镜组。可检查转动的镜头，机身不带雷达或武器。',
    131:'后掠双翼分出两片独立尾翼。侧面进气，翼根下压，外翼端向后伸展。',
    133:'四座升力舱与两侧重机枪。运载量 12，单批交接 2 个实体。姿态演示不判定乘员占位。',
    134:'短雷达板横跨肩部。机首保留光学舱，供电状态与扫描分开查看。',
    135:'两个带风扇的涵道环和一门独立下颌炮。切到机腹可看俯仰、转向与后坐。',
    136:'一枚鱼雷藏在两道浮梁间，外侧设低位水线。检查开放式腹挂与下落路径。',
    137:'细长机首配并列炮口。长箭翼向后收尖，从机腹可查看左右炮口交替后坐。',
    139:'长箱体与六座升力舱，侧置机炮和背部护盾装置。运载量 32，单批交接 4 个实体。',
    121:'长翼、大背盘和前伸的光学舱。此版按 02B 取消火力，原 C0 对局不变。',
    140:'四个涵道围绕重型中舱。腹炮共用转台与俯仰架，两管轮流后坐。',
    141:'加宽的双浮梁围住单枚重型鱼雷。切到机腹查看吊耳与稳定翼。',
}

def snapshot(cache):
    # Validate the archived bytes against the first review's group proof before
    # extracting. Never overwrite a submitted reference from a later build.
    checks=(cache/'groups.txt').read_text(encoding='utf-8').splitlines()
    for filename in ('models.json','data.gz'):
        digest=hashlib.sha256((cache/filename).read_bytes()).hexdigest()
        assert f'{digest}  {filename}' in checks
    original=json.loads((cache/'models.json').read_text(encoding='utf-8'))
    full=gzip.decompress((cache/'data.gz').read_bytes())
    info={k:original[k] for k in ('stride','aoSize','seats','pigments')}
    shapes=info['scene']={}
    data=bytearray()
    copy_meshes(original['scene'],full,REPLACED,info['stride'],data,shapes)
    for key,model in shapes.items():
        i=int(key)
        assert (model['name'],model['size'],model['version'])==(MODEL[i],radius(i),version(i)-1)
        pos=model['ao']
        model['ao']=len(data)
        data.extend(full[pos:pos+info['aoSize']**2])
    header=json.dumps(info,separators=(',',':')).encode('utf-8')+b'\n'
    with BUFFER.open('xb') as dest:dest.write(gzip.compress(header+data,compresslevel=6,mtime=0))
    print('PASS',len(shapes),'previous meshes and AO maps',BUFFER.stat().st_size)

def append_before(scene,stream,stride,size,chosen):
    ids=sorted(set(REPLACED)&chosen)
    if not ids:return {},{}
    head,raw=gzip.decompress(BUFFER.read_bytes()).split(b'\n',1)
    src=json.loads(head)
    assert src['stride']==stride and src['aoSize']==size
    copy_meshes(src['scene'],raw,ids,stride,stream,scene,'old')
    prior,images={},{}
    for i in ids:
        key='old'+str(i)
        prior[str(i)]=key
        previous,current=scene[key],scene[str(i)]
        assert all(previous[k]==current[k] for k in ('name','size','family','tier','band'))
        assert previous['version']+1==current['version']
        previous['note']=NOTES[i]
        a=previous['ao']
        images[key]=raw[a:a+size**2]
        assert len(images[key])==size**2
    return prior,images

if __name__=='__main__':snapshot(Path(sys.argv[1]))
