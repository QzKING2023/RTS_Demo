"""Create and check the source and Unity delta for the 122 art candidate. No sign-off implied."""
from pathlib import Path,PurePosixPath
import sys,hashlib,zipfile,os,tempfile
sys.dont_write_bytecode=True
from audit import HERE,ROOT,ART,DOC,BUILD,GAME,IDS,GALLERY,REV,run,read,rel,digest,emit
from viewer import VENDOR

UNITY="""Atlas · 122 巨像 v03-p02　　Unity 同工程增量
适配 RTS_Demo 的 Unity 6000.7.0f1 / URP 工程，保留原目录和所有 .meta。
主工作区已安装。包内为 23 个项目文件，含两份已有的编辑器脚本和它们的 .meta。
复用同工程的 AtlasModelBuilder、UnitAppearance、Linebacker 着色器、Paints.asset 等。
若在其他工作副本使用，先比对 Shared-Assets.json，在现有 UnitArtPreview.cs 和 UnitArtWindow.cs 上合并巨像部分。
请勿覆盖其他批次的并行修改。包中没有替换 C0 目录、地图、相机、正式外观、模拟或 AI。
通过 RTS Demo → Unit Art → Preview → Atlas 04 · 122 Colossus 查看。
独立美术预览的动画由 C# 计算。只在装有本项目依赖的工程内使用。建模和动画待设计者验收。
"""
SOURCE="""Atlas · 122 巨像 v03-p02　　作者源件与复核数据
先整体解压。用 Blender 5.3.1 打开 ArtSource/Atlas/AtlasBatch4.blend，两个场景使用相对路径。
单件位于 ArtSource/Atlas/Colossus/Colossus.blend。保留原目录，避免相对链接失效。
查看 ArtSource/Atlas/Batch4/README.md 了解尺寸、版本、制作与复跑步骤。
用 Edge 或 Chrome 离线打开 Builds/AtlasBatch4/Gallery/Atlas-Batch4-3D.html。
随包带有同工程 Unity 文件、烘焙结果、授权说明、动作采样和七车出舱数据。完整 Unity 工程、软件和工作环境另备。
独立 Windows 录像及原帧保留在项目的 Builds/AtlasBatch4/Gallery。建模和动画待设计者验收。
"""
def source(files,base):
    sets={p for p in HERE.rglob('*') if p.is_file() and p.suffix in
          ('.py','.cs','.cjs','.js','.css','.md','.ps1','.json','.html','.blend') and p.name!='Colossus-work.blend'}
    sets.update(files|base)
    for name in ['Colossus','Hammer','Linebacker','UniversalFactory','Skipper']:
        sets.add(ART/name/(name+'.blend'))
    sets.update([ART/'AtlasBatch4.blend',ART/'Colossus/Prior/v03-p01/Colossus/Colossus.blend',GAME/'Core/Palette.cs'])
    sets.update(ART/'T1'/n for n in ('skipper.py','packing.py','foundry.py'))
    sets.update(VENDOR/n for n in ['three.min.js','THREE-LICENSE.txt'])
    sets.update(DOC/n for n in ['README.md','evidence.json','clearance.png','Checks/verified.json','Checks/rebuild.json'])
    stamp=read(DOC/'evidence.json')['utc']
    sets.add(BUILD.parent/'Atlas122Probe/Clearance.html')
    sets.update(BUILD.parent/'Atlas122Probe'/stamp/f'{k}.mesh' for k in IDS)
    sets.update(BUILD/'Shape'/n for n in ['v01.json.gz','v02.json.gz','v03.json.gz',
        'v01-sweep.json','v02-sweep.json','v03-sweep.json','egress.json','support.json','passage.json','animation.json'])
    sets.update(BUILD/'Stage'/n for n in ['colossus.bin','108.bin',*(f'{k}.bin' for k in IDS)])
    sets.update(BUILD/n for n in ['Prior/v02/Stage/colossus.bin','Gallery/Atlas-Batch4-3D.html','edit-art-032.xml',
        'Integrated-122.txt','Field-p02b/path.json','Field-p02b/record.txt',
        'Motion-p02b/record.txt','Motion-p02b/path.json','Motion-p02b/stream.json'])
    sets.update(BUILD/'Prior/Editor'/n for n in ['UnitArtWindow.cs','UnitArtPreview.cs'])
    for folder in (BUILD,BUILD/'Prior/v02'):
        sets.update(folder/'Production'/n for n in ['Colossus.fbx','ColossusAO.png','ColossusRig.json','inspection.json'])
    return sets

def content(p):return p if isinstance(p,bytes) else p.read_bytes()
def hashsum(b):return hashlib.sha256(b).hexdigest()
def make(label,files,extra,guide,unpack):
    dest=BUILD/f'Atlas-122-{REV}-{label}.zip'
    rows={rel(p):p for p in files}
    assert all(p.is_file() and p.resolve().is_relative_to(ROOT) for p in files)
    rows.update(extra)
    rows['README.txt']=guide.encode('utf-8-sig')
    assert len(rows)==len({p.lower() for p in rows})
    rows['SHA256SUMS']=''.join(hashsum(content(rows[n]))+'  '+n+'\n' for n in sorted(rows)).encode()
    stage=dest.with_suffix('.zip.tmp')
    with zipfile.ZipFile(stage,'w') as z:
        for name,value in sorted(rows.items()):
            info=zipfile.ZipInfo(name,(2026,12,18,0,0,0))
            info.create_system=0
            info.external_attr=32
            z.writestr(info,content(value),compress_type=zipfile.ZIP_DEFLATED,compresslevel=6)
    target=unpack/label
    target.mkdir()
    with zipfile.ZipFile(stage) as z:
        assert z.testzip() is None and sorted(z.namelist())==sorted(rows)
        for name in rows:
            path=PurePosixPath(name)
            assert not path.is_absolute() and '\\' not in name and ':' not in name and '..' not in path.parts
            assert (target/path).resolve().is_relative_to(target.resolve())
        z.extractall(target)
    listing={entry[66:]:entry[:64] for entry in (target/'SHA256SUMS').read_text(encoding='utf8').splitlines()}
    assert listing.keys()==rows.keys()-{'SHA256SUMS'}
    for name,sha in listing.items():assert digest(target/name)==sha==hashsum(content(rows[name])),name
    assert (target/'SHA256SUMS').read_bytes()==rows['SHA256SUMS']
    os.replace(stage,dest)
    print(label,len(files),'project files,',len(rows),'entries,',dest.stat().st_size,'bytes',digest(dest),flush=True)
    return dest

def main():
    if not __debug__:raise RuntimeError('Enable Python assertions for delivery')
    files,base,report=run()
    parent=BUILD/'Unpack'
    parent.mkdir(exist_ok=True)
    unpack=Path(tempfile.mkdtemp(prefix='122-',dir=parent))
    print('Checked in',unpack,flush=True)
    packs=[make('Unity',files,{'Shared-Assets.json':emit(report['dependencies']).encode()},UNITY,unpack),
           make('Source',source(files,base),{},SOURCE,unpack)]
    for p in files:assert digest(unpack/'Unity'/rel(p))==digest(unpack/'Source'/rel(p))==digest(p)
    paths=packs+[GALLERY/'Atlas-Batch4-3D.html',GALLERY/'index.html',GALLERY/'Atlas-URP.html',
                 GALLERY/f'Atlas-122-{REV}.mp4',GALLERY/f'122-{REV}-hero.png']
    sums=''.join(digest(p)+'  '+p.relative_to(BUILD).as_posix()+'\n' for p in paths)
    (BUILD/'SHA256SUMS').write_text(sums,encoding='utf8',newline='\n')
    (BUILD/'Unpack/last.txt').write_text(unpack.name+'\n',encoding='ascii')

if __name__=='__main__':main()
