"""Build the three approved editions in independent packages and verify every entry."""
from pathlib import Path,PurePosixPath
import sys, re, zipfile, hashlib, shutil, json, os
sys.dont_write_bytecode=True
from audit import ROOT,HERE,OUT,DOC,WEB,read,digest,audit
ART=HERE.parent
ASSETS=ROOT/'Assets/RtsDemo'
REPORT=read(DOC/'Checks/verified.json')
CHOICES=read(HERE/'decisions.json')
CODES=[i['id'] for i in REPORT['accepted']]
SCRIPTS=['Editor/AtlasVesselGenerator','Editor/UnitArtPreview','Editor/UnitArtWindow',
         'Presentation/AtlasVesselStudyAppearance','Tests/EditMode/AtlasVesselArtTests']
GROUP={i:r['round'] for r in CHOICES['acceptance'] for i in r['ships']}
KINDS={114:'T1 轻型驱逐舰',117:'T2 驱逐舰',142:'T3 重型驱逐舰',143:'T2 航空母舰',144:'T3 重型航空母舰',
       119:'T3 战列舰',104:'T2 常规潜艇',120:'T3 核潜艇'}
def make_index():
    img=DOC/'naval-register.png'
    shutil.copyfile(img,WEB/img.name)
    rows=[]
    for item in REPORT['accepted']:
        i=item['id'];desc=KINDS[i];name=item['name'];version=item['finish']
        image='Windows/'+GROUP[i]+f'/{i}-detail.png'
        assert (WEB/image).is_file()
        extra='艏盖四帧' if i in (104,120) else '甲板飞机' if i in (143,144) else '动作'
        tag='bow' if i in (104,120) else 'deck' if i in (143,144) else 'active'
        rows.append(f"""<article>
<a href="Atlas-Fleet-3D.html#{i}" title="旋转查看 {name}"><img src="{image}" loading="lazy" alt="{i} {desc} Unity URP 特写"></a>
<div class="body"><div class="caption"><h3><b>{i}</b>{name}</h3><code>{version}</code></div>
<p>{desc}　·　长 {item['length']:.3f}　·　{item['parts']} 分件</p>
<div class="routes"><a href="Atlas-Fleet-3D.html#{i}">三维</a><a href="Atlas-URP.html#{i}/pair">近景与战术</a><a href="Atlas-URP.html#{i}/{tag}">{extra}</a><a href="Atlas-URP.html#{i}/paint">换色</a></div>
</div></article>""")
    page=(HERE/'index.html').read_text(encoding='utf8').replace('<!--UNITS-->','\n'.join(rows))
    for url in re.findall(r'(?:href|src)="([^"]+)"',page):
        assert (WEB/url.split('#')[0]).is_file(),url
    (WEB/'index.html').write_text(page,encoding='utf8',newline='\n')
def collect(folder):
    return {p for p in folder.rglob('*') if p.is_file() and '__pycache__' not in p.parts and not p.name.startswith('.') and p.suffix not in ('.pyc','.blend1')}
def mounted(root,files):return {p.relative_to(root).as_posix():p for p in sorted(files)}
def unity():
    files=set()
    for item in REPORT['accepted']:
        d=ASSETS/'Presentation'/item['name']
        unit=collect(d)|{d.with_suffix('.meta')}
        assert len(unit)==13 and all(p.suffix in ('.mat','.meta','.fbx','.png','.json','.prefab') for p in unit)
        files.update(unit)
    for name in SCRIPTS:
        files.update(ASSETS/(name+ext) for ext in ('.cs','.cs.meta'))
    assert len(files)==114 and all(f.is_file() for f in files)
    refs=set(re.findall(r'guid: ([0-9a-f]{32})','\n'.join(p.read_text(encoding='utf8') for p in files if p.suffix in ('.mat','.prefab','.meta'))))
    allmeta=[q for q in files if q.suffix=='.meta']
    mapped={re.search(r'(?m)^guid: ([0-9a-f]{32})',p.read_text(encoding='utf8'))[1] for p in allmeta}
    assert len(mapped)==len(allmeta)
    base={}
    for name in ('Linebacker.shader','Paints.asset'):
        p=ASSETS/'Presentation/Linebacker'/name
        meta=Path(str(p)+'.meta')
        key=re.search(r'(?m)^guid: ([0-9a-f]{32})',meta.read_text(encoding='utf8'))[1]
        base[key]=dict(path=p.relative_to(ROOT).as_posix(),sha256=digest(p))
    assert {i for i in refs-mapped if not i.startswith('00000000')}==set(base)
    return files,base
def source(unity_files):
    files=collect(HERE)|collect(DOC)|set(unity_files)
    for item in REPORT['accepted']:files.update(collect(ART/item['name']))
    files.update({ART/'AtlasBatch3.blend',ASSETS/'Core/Palette.cs',OUT.parent/'AtlasBatch2/Gallery/Atlas-Batch2-3D.html'})
    for i in ('Albatross','Lancer'):files.add(ART/i/(i+'.blend'))
    for i in ('M1a/architecture.py','M1a/workshop.py','M1a/webmodel.py','T1/foundry.py','T1/packing.py'):files.add(ART/i)
    files.update(ROOT/'prototype/strategic-zoom/vendor'/i for i in ('three.min.js','THREE-LICENSE.txt'))
    files.update(ASSETS/'Presentation/Linebacker'/k for k in ('Linebacker.shader','Paints.asset'))
    files.update(p for p in WEB.iterdir() if p.is_file() and p.suffix in ('.html','.json','.png') and p.name not in ('index.html','Atlas-URP.html'))
    files.update(OUT/'Checks'/q['file'] for q in REPORT['editMode']['runs'])
    assert len([f for f in files if f.suffix=='.arcd'])==22
    return files
def review():
    files=collect(WEB/'Windows')|{p for p in WEB.iterdir() if p.is_file() and (p.name.startswith('Atlas-') or p.name in ('index.html','naval-register.png'))}
    entries=mounted(WEB,files)
    for p in [HERE/'decisions.json',DOC/'Checks/verified.json']:
        entries['Checks/'+p.name]=p
    for tag in sorted(set(GROUP.values())):
        for name in ('approval.json','captures.json'):
            entries['Checks/'+tag+'/'+name]=DOC/tag/name
    return entries
def getbytes(value):return value if isinstance(value,bytes) else value.read_bytes()
def archive(label,files,guide):
    target=OUT/f'Atlas-Batch3-{label}.zip'
    stage=target.with_suffix('.zip.new')
    files['README.txt']=guide.encode('utf-8-sig')
    h={}
    with zipfile.ZipFile(stage,'w',allowZip64=True) as arc:
        def store(name,b):
            assert '..' not in PurePosixPath(name).parts and not PurePosixPath(name).is_absolute() and '\\' not in name
            info=zipfile.ZipInfo(name,(2026,12,18,0,0,0))
            compression=zipfile.ZIP_STORED if name.endswith(('.png','.blend','.arcd')) else zipfile.ZIP_DEFLATED
            arc.writestr(info,b,compress_type=compression,compresslevel=6)
        for name,val in sorted(files.items()):
            b=getbytes(val)
            h[name]=hashlib.sha256(b).hexdigest()
            store(name,b)
        store('SHA256SUMS.txt',''.join(f'{d}  {name}\n' for name,d in h.items()).encode())
    with zipfile.ZipFile(stage) as arc:
        assert len(arc.namelist())==len(h)+1
        for path,dig in h.items():assert hashlib.sha256(arc.read(path)).hexdigest()==dig,path
    if target.exists() and digest(target)!=digest(stage):
        # Preserve any earlier published package under its digest before switching editions.
        prior=OUT/'Prior'/digest(target)[:16]/target.name
        prior.parent.mkdir(parents=True,exist_ok=True)
        if not prior.exists():shutil.copyfile(target,prior)
        assert digest(prior)==digest(target)
    os.replace(stage,target)
    print(target.name,len(h)+1,'entries',target.stat().st_size,'bytes',digest(target),flush=True)
    return target
def build():
    audit()
    make_index()
    files,base=unity()
    delivery=mounted(ROOT,files)
    delivery['Shared-Assets.json']=(json.dumps(base,ensure_ascii=False,indent=2)+'\n').encode()
    titles='Atlas 移动单位第 3 批 · 八舰 2026-12-18 定稿\n114 v03-p02，117、142、104、120 v03-p01，143、144、119 v02-p01。\n\n'
    editions={'Review':(review(),titles+
        '完整解压后用 Edge 或 Chrome 打开 index.html。无需网络或安装 Unity。\n'
        'Atlas-Fleet-3D.html 使用实际交付 FBX 的三档网格，网页灯光供结构检查。V 对比单舰确认稿，空格切换姿态。\n'
        'Atlas-URP.html 及 Windows 子目录保留全部实机原帧，材质、席位色与战术画面以此为准。\n'
        'Atlas-Batch3-3D.html 可查看 22 份造型快照。Atlas-Surface-Review.html 专用于历史比例试排。\n'
        '八舰为独立外观预览。航母搭载 131、138 沿线显示 55%。两艇按固定深度剖视。\n'),
        'Source':(mounted(ROOT,source(files)),titles+
        '完整解压后打开 ArtSource/Atlas/AtlasBatch3.blend。保留目录结构，使用 Blender 5.3.1。\n'
        '场景 01 用统一基准比较艇长，场景 02 将两艇放在实际潜深。十个相对外链包含 131 和 138。\n'
        '单体在 ArtSource/Atlas/<英文名>/，22 份原稿及八套接收稿在 ArtSource/Atlas/Batch3/Design/。\n'
        '用 Python 3.11 或更高版本在解压根目录执行 python -B ArtSource/Atlas/Batch3/audit.py。\n'
        '工作间说明和仓库文档中的相对链接按完整项目布局编写。查看实机帧请使用独立 Review 包。\n'
        '如需让定稿三维页直接跳到实机帧，将 Review 包解压到 Builds/AtlasBatch3/Gallery/。\n'
        '这里的 Assets 为核验用副本。移入同一项目基线时使用 Unity 增量包。\n'),
        'Unity':(delivery,titles+
        '适用于同一 RTS_Demo 基线和 Unity 6000.7.0f1 URP。当前工作区已有本批资源。\n'
        '往其他副本迁移时先解压至空目录，对比 Assets 下的共享编辑器文件，再连同 .meta 合入项目。\n'
        '需保留既有项目代码、Palette、AtlasModelBuilder、UnitAppearance、Linebacker 着色器与 Paints、第二批飞机等依赖。\n'
        'Shared-Assets.json 记录外部材质依赖。菜单 RTS Demo → Unit Art → Preview → Atlas 03 · Vessels。\n'
        '本批均属 Resources/UnitArtStudies，现役目录、玩法绑定、模拟尺寸、AI 与旧回放保持原状。\n')}
    paths=[]
    for tag,(data,guide) in editions.items():
        paths.append(archive(tag,data,guide))
    sums=OUT/'SHA256SUMS.txt'
    sums.write_text(''.join(f'{digest(p)}  {p.relative_to(OUT).as_posix()}\n' for p in paths+[WEB/'index.html',WEB/'Atlas-Fleet-3D.html',WEB/'Atlas-URP.html']),encoding='utf8',newline='\n')
if __name__=='__main__':
    if not __debug__:raise SystemExit('Run without -O')
    if '--index' in sys.argv:make_index()
    else:build()
