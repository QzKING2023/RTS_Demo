"""Assemble the accepted Batch 1 files. No model export, Unity import or render."""
import hashlib
import sys
from zipfile import ZipFile
sys.dont_write_bytecode=True
from checksums import check, digest, review_files, unit_files
from roster import ART, BUILDS, DOC, HERE, IDS, MODEL, ROOT, REFERENCES, BUILDINGS, source, folder
from plans import FAMILIES
from publish import GALLERY, PLATES, VIEW
sys.path.insert(0,str(ART))
from M1b.publish import PALETTE, archive, checksum

RECORDS=('review.sha256','approved.sha256','approved-seven.sha256','groups.txt',
         'clearance.txt','native.txt','native-first.txt')
SCRIPTS=('Editor/AtlasMobileGenerator','Editor/UnitArtPreview','Editor/UnitArtWindow',
         'Presentation/AtlasMobileStudyAppearance','Tests/EditMode/AtlasMobileArtTests')

def unity_files():
    assets=set()
    for code in IDS:
        path=folder(code)
        assets.update(f for f in unit_files(code) if f.suffix!='.blend')
        assets.update((path,path/'Resources',path/'Resources/UnitArtStudies'))
    assets.update(ROOT/'Assets/RtsDemo'/(s+'.cs') for s in SCRIPTS)
    files={file for file in assets if file.is_file()}
    files.update(p.with_name(p.name+'.meta') for p in assets)
    if len(files)!=len(IDS)*13+2*len(SCRIPTS):
        raise ValueError('Incomplete Unity delta')
    return files

def blender_files():
    # The three compositions link to ten references from earlier approved batches.
    files=set(review_files())|{PALETTE,ART/'M1c/renderer.js'}
    files.update(DOC/name for name in RECORDS)
    files.update(DOC/(key+'.jpg') for key in ('site',*FAMILIES))
    files.update(HERE/name for name in (
        'README.md','AtlasBatch1Review.cs','proof.ps1','check-review.cjs','gallery.html','viewer.html',
        'before.web.gz','Prior/pair.web.gz','assemble.py','bundle.py','canopies.py','carriages.py',
        'check_groups.py','checksums.py','comparison.py','gestures.py','make.py','motor.py',
        'outriggers.py','plans.py','publish.py','roster.py','tanks.py','verify.py','walker.py','web.py','works.py'))
    for directory,codes in [('Before',(115,116,118,126,127)),('Prior',(116,118))]:
        files.update(HERE/directory/source(i).name for i in codes)
    for batch,names in {
        'T1':'foundry packing',
        'M1a':'architecture workshop webmodel',
        'M1b':'industrial publish',
        'M1c':'catalog layouts studio studio_support site geometry'
    }.items():
        files.update(ART/batch/(k+'.py') for k in names.split())
    for code in (*REFERENCES,*BUILDINGS):
        files.add(source(code))
        files.update(folder(code)/(MODEL[code]+suffix) for suffix in ('.fbx','AO.png'))
    # Allow the same read-only checksum and GUID verification outside Unity.
    files.update(f for f in unity_files() if '.cs' not in f.name or f.name.startswith('AtlasMobileStudyAppearance.'))
    return files

def review_bundle():
    files={VIEW,GALLERY/'index.html',GALLERY/'deployment.mp4',GALLERY/'Atlas-FirstReview-3D.html'}
    files.update(GALLERY/f'Atlas-{group}-3D.html' for group in FAMILIES)
    if '9 款建模已验收' not in (GALLERY/'index.html').read_text('utf-8'):
        raise ValueError('Refresh the final gallery with publish.py template')
    shots=set()
    for name in ('native-first.txt','native.txt'):
        report=(DOC/name).read_text('utf-8-sig').splitlines()
        if report[-1]!='COMPLETE' or '2560x1440' not in report[0]:raise ValueError(name)
        shots.update('urp-'+row.split()[0] for row in report[1:-1])
    if len(shots)!=40:raise ValueError('Unexpected Windows capture set')
    for key in [*PLATES,*map(str,IDS),'revisions','profiles',*sorted(shots)]:
        thumb=GALLERY/'jpg'/(key+'.jpg')
        if digest(thumb)!=digest(DOC/thumb.name):raise ValueError(thumb)
        files.update((thumb,GALLERY/'png'/(key+'.png')))
    # Keep the historical captures explicitly separate from the final status.
    for name in RECORDS:
        target=GALLERY/'records'/name
        target.parent.mkdir(parents=True,exist_ok=True)
        data=(DOC/name).read_bytes()
        if target.exists() and target.read_bytes()!=data:raise ValueError(target)
        if not target.exists():target.write_bytes(data)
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
    print('PASS',dest.name,len(files)+1,'entries')

def bundle():
    check()
    packages={
        'Review':(BUILDS,review_bundle(),
            'Atlas 移动单位第 1 批 · 九款建模验收通过 · 2026-12-16\n\n'
            '完整解压后打开 Gallery/index.html。浏览总装、三阶家族、Windows 原图与支腿部署演示。\n'
            'Gallery/Atlas-Batch1-3D.html 可单独离线打开，需要 WebGL 2。拖动旋转，滚轮缩放，点模型进入单体，Esc 返回。\n'
            '按 V 对照 116 v4 双联装和 118 v5 单炮机甲的上轮稿。FirstReview 是五款首轮修订的历史记录。\n'
            '共 29 张 Blender 比例图与单体图、40 张 Windows 独立预览、8.2 秒部署演示。\n'
            'Gallery/records 内保留两轮取景记录与工程文件校验清单。建模验收不包含实战接入或 AI。\n'),
        'Blender':(ROOT,blender_files(),
            'Atlas 移动单位第 1 批 · Blender 5.3 源工程 · 2026-12-16 定稿\n\n'
            '保持解压目录结构，打开 ArtSource/Atlas/AtlasBatch1.blend 查看九款总装。\n'
            '同级 AtlasBatch1Parade.blend 含五辆 T1，AtlasBatch1Base.blend 含基地参照。\n'
            '单体位于 ArtSource/Atlas/<名称>/<名称>.blend。Batch1/Before 和 Batch1/Prior 存放历史版本。\n'
            '在根目录运行 python -B ArtSource/Atlas/Batch1/checksums.py 可只读核对定稿。详见 Batch1/README.md。\n'
            'Assets 中的文件用于模型复查。移入原 Unity 项目请使用单独的 Unity 增量包。\n'),
        'Unity':(ROOT,unity_files(),
            'Atlas 移动单位第 1 批 · Unity 预览增量 · 2026-12-16 定稿\n\n'
            '适用于 Unity 6000.7.0f1 的同一 RTS_Demo 基线，依赖已有的第 0 批、M1a～M1d 和共享材质。\n'
            '当前工作区已有这些文件。迁移时先解压至空目录，对照 UnitArtPreview.cs、UnitArtWindow.cs 的改动，保留原 .meta。\n'
            '在 RTS Demo → Unit Art → Preview 选择 Atlas 01 的五组预览。九款位于各自的 Resources/UnitArtStudies。\n'
            '116 定稿为双联装 40 mm，118 定稿为右臂长管单炮。没有替换默认目录、实战绑定和 AI。\n')
    }
    outputs=[GALLERY/'index.html',VIEW]
    for label,(base,files,guide) in packages.items():
        path=BUILDS/f'Atlas-Batch1-{label}.zip'
        if not path.exists():archive(path,base,files,guide)
        verify_package(path,base,files,guide)
        outputs.append(path)
    manifest=BUILDS/'review.sha256'
    if not manifest.exists():checksum(outputs,BUILDS,manifest)
    expected={digest(f)+'  '+f.relative_to(BUILDS).as_posix() for f in outputs}
    if set(manifest.read_text('utf-8-sig').splitlines())!=expected:raise ValueError(manifest)
    print('PASS',len(outputs),'delivery checksums')

if __name__=='__main__':bundle()
