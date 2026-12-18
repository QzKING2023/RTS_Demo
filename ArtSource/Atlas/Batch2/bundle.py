"""Package the accepted aircraft and check every entry without touching the models."""
import hashlib
import sys
from zipfile import ZipFile
sys.dont_write_bytecode=True
from checksums import check, digest, review_files, unit_files
from fleet import ART, BUILDS, DOC, HERE, IDS, MODEL, ROOT, REFERENCES, source, folder, version
from plans import FAMILIES, FILES
from publish import GALLERY, measure
sys.path.insert(0,str(ART))
from M1b.publish import PALETTE, archive, checksum

RECORDS=('first.sha256','review.sha256','approved.sha256','groups.txt',
         'clearance.txt','native.txt','editmode.txt')
SCRIPTS=('Editor/AtlasAircraftGenerator','Editor/UnitArtPreview','Editor/UnitArtWindow',
         'Presentation/AtlasAircraftStudyAppearance','Tests/EditMode/AtlasAircraftArtTests')
INDEX=GALLERY/'index.html'
VIEW=GALLERY/'Atlas-Batch2-3D.html'
MOVIE=GALLERY/'Atlas-02-motion.mp4'

def unity_files():
    assets={ROOT/'Assets/RtsDemo'/(s+'.cs') for s in SCRIPTS}
    for code in IDS:
        path=folder(code)
        assets.update(f for f in unit_files(code) if f.suffix!='.blend')
        assets.update((path,path/'Resources',path/'Resources/UnitArtStudies'))
    files={f for f in assets if f.is_file()}
    files.update(f.with_name(f.name+'.meta') for f in assets)
    if len(files)!=len(IDS)*13+2*len(SCRIPTS):
        raise ValueError('Incomplete Unity delta')
    return files

def blender_files():
    files=set(review_files())|unity_files()|{PALETTE,ART/'M1c/renderer.js',
            folder(111)/'Paints.asset'}
    files.update(DOC/name for name in RECORDS)
    files.update(DOC/(key+'.jpg') for key in ('site',*FAMILIES))
    files.update(HERE/name for name in (
        'README.md','AtlasBatch2Review.cs','proof.ps1','check-review.cjs','gallery.html','viewer.html',
        'compare.cjs','motion.cjs','airframe.py','assemble.py','bombers.py','bundle.py','check_groups.py',
        'checksums.py','clearance.py','comparison.py','fighters.py','fleet.py','gunships.py','lifters.py',
        'make.py','maritime.py','motions.py','plans.py','publish.py','scouts.py','systems.py','verify.py','web.py'))
    # Archived assemblies have their own relative links, independent of this edition.
    history={'.md','.blend','.json','.py','.cjs','.cs','.html','.ps1','.txt','.gz','.sha256'}
    files.update(p for p in (HERE/'Prior').rglob('*') if p.is_file() and p.suffix in history)
    for batch,names in {
        'T1':'foundry packing',
        'M1a':'architecture workshop webmodel',
        'M1b':'industrial publish',
        'M1c':'catalog layouts studio studio_support site geometry',
        'Batch1':'motor comparison'
    }.items():
        files.update(ART/batch/(k+'.py') for k in names.split())
    for code in REFERENCES:
        files.add(source(code))
        files.update(folder(code)/(MODEL[code]+suffix) for suffix in ('.fbx','AO.png'))
    return files

def review_bundle():
    files={INDEX,VIEW,MOVIE}
    if '16 款建模已验收' not in INDEX.read_text('utf-8') or MOVIE.name not in INDEX.read_text('utf-8'):
        raise ValueError('Refresh the final gallery with publish.py template')
    for group,ids in FAMILIES.items():
        rev=max(map(version,ids))
        tag=f'-v{rev}' if rev>1 else ''
        files.add(GALLERY/f'Atlas-{group}{tag}-3D.html')
    for file in files:
        if file.suffix=='.html' and file!=INDEX and '建模定稿' not in file.read_text('utf-8'):
            raise ValueError(file)
    report=(DOC/'native.txt').read_text('utf-8-sig').splitlines()
    if report[-1]!='COMPLETE' or '2560x1440' not in report[0]:raise ValueError('native.txt')
    shots={'urp-'+row.split()[0] for row in report[2:-1]}
    keys=shots|set(FILES)|{'site-plan','apron-plan'}|set(FAMILIES)|set(map(str,IDS))
    keys.update('compare-'+g+s for g in FAMILIES if g!='bombers' for s in ('','-top'))
    if len(shots)!=64 or len(keys)!=100:raise ValueError('Unexpected proof set')
    for key in keys:
        thumb=GALLERY/'jpg'/(key+'.jpg')
        original=GALLERY/'png'/(key+'.png')
        if digest(thumb)!=digest(DOC/thumb.name):raise ValueError(thumb)
        if key in shots and measure(original)!=(2560,1440):raise ValueError(original)
        files.update((thumb,original))
    (GALLERY/'records').mkdir(exist_ok=True)
    for name in RECORDS:
        target=GALLERY/'records'/name
        if not target.exists():
            with target.open('xb') as dst:dst.write((DOC/name).read_bytes())
        if digest(target)!=digest(DOC/name):raise ValueError(target)
        files.add(target)
    return files

def verify_package(dest,base,files,guide):
    entries={p.relative_to(base).as_posix():p for p in files}
    with ZipFile(dest) as z:
        if sorted(z.namelist())!=sorted([*entries,'README.txt']):raise ValueError(dest)
        if z.read('README.txt').decode('utf-8-sig')!=guide:raise ValueError('Readme mismatch')
        for name,file in entries.items():
            with z.open(name) as item:
                if hashlib.file_digest(item,'sha256').hexdigest()!=digest(file):raise ValueError(name)
    print('PASS',dest.name,len(files)+1,'entries',flush=True)

def bundle():
    if not (DOC/'approved.sha256').is_file():raise ValueError('Missing approval manifest')
    check()
    packages={
        'Review':(BUILDS,review_bundle(),
            'Atlas 移动单位第 2 批 · 16 款空军建模已验收 · 2026-12-17\n\n'
            '完整解压后打开 Gallery/index.html。图集有 26 张 Blender 图、10 张两轮对照、64 张 Windows 实机预览及对应原图。\n'
            'Gallery/Atlas-Batch2-3D.html 可单独离线打开。使用支持 WebGL 2 的浏览器，拖动旋转，点选单机，按 Esc 返回。\n'
            '按 V 在同一机位切换首轮与定稿。128、132、138 沿用首轮。六个系列另有单独的三维页。\n'
            'Atlas-02-motion.mp4 用 20 秒演示 136 和 141 的鱼雷收放、129 的喷口偏转和 140 的火箭巢俯瞄。\n'
            'Gallery/records 含两轮清单、验收清单与复核记录。动作只用于观察分件，尚未接入对局或 AI。\n'),
        'Blender':(ROOT,blender_files(),
            'Atlas 移动单位第 2 批 · Blender 5.3 源工程 · 2026-12-17 定稿\n\n'
            '完整解压并保留目录层次。打开 ArtSource/Atlas/AtlasBatch2.blend 查看 16 款空军编队。\n'
            '同级 AtlasBatch2Apron.blend 为运输机与四款地面参照。单体位于 ArtSource/Atlas/<名称>/<名称>.blend。\n'
            'Batch2/Prior/Round1 为首轮历史快照。定稿为轰炸机 v1、131 和 137 v3、三款运输机 v4，其余八款 v2。\n'
            '在解压根目录使用 Python 3.11 或更新版本运行 python -B ArtSource/Atlas/Batch2/checksums.py 可只读复核。\n'
            'Batch2/README.md 为原工作间说明，图集和项目文档链接指向完整工作区。Assets 文件供复核，迁移预览请使用 Unity 增量包。\n'),
        'Unity':(ROOT,unity_files(),
            'Atlas 移动单位第 2 批 · Unity 预览增量 · 2026-12-17 定稿\n\n'
            '适用于 Unity 6000.7.0f1 的同一 RTS_Demo 基线，依赖第 0、1 批和 M1a～M1d 的共享组件、调色板与材质。\n'
            '当前项目已有这些文件。迁移时先解压到空目录，核对 UnitArtPreview.cs、UnitArtWindow.cs 的改动，保留原 .meta。\n'
            '在 RTS Demo → Unit Art → Preview 选择 Atlas 02 的六组预览。16 款位于各自的 Resources/UnitArtStudies。\n'
            '140 已预留两座六联装火箭巢的挂点。实战武器、默认目录、对局外观和 AI 保持原状。\n')
    }
    outputs=[INDEX,VIEW,MOVIE]
    for label,(base,files,guide) in packages.items():
        path=BUILDS/f'Atlas-Batch2-{label}.zip'
        if not path.exists():archive(path,base,files,guide)
        verify_package(path,base,files,guide)
        outputs.append(path)
    manifest=BUILDS/'review.sha256'
    if not manifest.exists():checksum(outputs,BUILDS,manifest)
    expected=sorted(digest(f)+'  '+f.relative_to(BUILDS).as_posix() for f in outputs)
    if sorted(manifest.read_text('utf-8-sig').splitlines())!=expected:raise ValueError(manifest)
    print('PASS',len(outputs),'delivery checksums')

if __name__=='__main__':bundle()
