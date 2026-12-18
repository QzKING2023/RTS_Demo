"""Package only the accepted M1d models and their actual review materials."""
import sys
from zipfile import ZipFile
sys.dont_write_bytecode = True
from catalog import ART, BUILDS, DOC, FOLDER, IDS, MODEL, ROOT, folder
from checksums import accepted, digest
from layouts import PLANS
sys.path.insert(0, str(ART))
from M1b.publish import archive, checksum, PALETTE

GALLERY = BUILDS / 'Gallery'


def blender_files(frozen):
    files = frozen | {PALETTE, DOC / 'site.jpg', DOC / 'clearance.txt'}
    files.update(FOLDER / name for name in (
        'README.md', 'catalog.py', 'layouts.py', 'make.py', 'assemble.py', 'verify.py',
        'arc.py', 'vault.py', 'sentinel.py', 'halo.py', 'web.py', 'viewer.html',
        'AtlasM1dReview.cs', 'proof.ps1', 'gallery.html', 'publish.py', 'check-review.cjs',
        'checksums.py', 'bundle.py'))
    for batch, names in {
        'T1': 'foundry packing',
        'M1a': 'architecture workshop webmodel',
        'M1b': 'industrial publish',
        'M1c': 'castings studio studio_support site geometry'
    }.items():
        files.update(ART / batch / (name + '.py') for name in names.split())
    files.add(ART / 'M1c/renderer.js')
    return files


def unity_files():
    files = set()
    def take(file):
        files.update((file, file.with_name(file.name + '.meta')))
    for code in IDS:
        path = folder(code)
        files.update((path.with_suffix('.meta'), path / 'Resources.meta', path / 'Resources/UnitArtStudies.meta'))
        for suffix in ('.fbx', 'AO.png', 'Rig.json'):
            take(path / (MODEL[code] + suffix))
        take(path / 'Atlas.mat')
        take(path / 'Resources/UnitArtStudies' / f'{code}.prefab')
    for relative in ('Editor/AtlasStrategicGenerator', 'Editor/UnitArtPreview', 'Editor/UnitArtWindow',
                     'Presentation/AtlasBuildingStudy', 'Presentation/AtlasStrategicAppearance',
                     'Tests/EditMode/AtlasStrategicArtTests'):
        take(ROOT / 'Assets/RtsDemo' / (relative + '.cs'))
    if len(files) != 116:
        raise ValueError('Unexpected number of Unity files')
    return files


def gallery_files():
    files = {GALLERY / name for name in ('index.html', 'Atlas-M1d-3D.html', 'clearance.txt', 'native.txt',
                                         'native-43.txt', 'states.jpg', 'tactical.jpg')}
    if '8 款建模已验收' not in (GALLERY / 'index.html').read_text(encoding='utf-8'):
        raise ValueError('Refresh the approved gallery with publish.py --template')
    for name in ('clearance.txt', 'native.txt', 'native-43.txt', 'states.jpg', 'tactical.jpg'):
        if digest(GALLERY / name) != digest(DOC / name):
            raise ValueError('Inconsistent review evidence: ' + name)
    for name in ('native.txt', 'native-43.txt'):
        lines = (DOC / name).read_text(encoding='utf-8').splitlines()
        if lines[-1] != 'COMPLETE':
            raise ValueError(name)
        files.update(GALLERY / 'urp' / (row.split()[0] + '.png') for row in lines[1:-1])
    keys = [*PLANS, *map(str, IDS)]
    files.update(GALLERY / 'art' / (k + '.jpg') for k in [*keys, 'site-plan', 'base-plan'])
    files.update(GALLERY / 'thumb' / ('art-' + k + '.jpg') for k in keys)
    files.update(GALLERY / 'thumb' / ('urp-' + k + '.jpg')
                 for k in ('arc-tactical', 'vault-near', 'sentinel-near', 'halo-near'))
    if len(files) != 83:
        raise ValueError('Unexpected number of gallery files')
    return files


def bundle():
    frozen = accepted()
    packages = {
        'Review': (BUILDS, gallery_files(),
            'Atlas M1d · 战略设施 · 2026-12-16 建模验收通过\n\n'
            '完整解压后打开 Gallery/index.html。左右键切换项目，上下键切换画面。\n'
            '点“三维审阅”旋转和点选模型。Gallery/Atlas-M1d-3D.html 也可独立打开，需要 WebGL 2。\n'
            '图集含 18 张 Blender 设计图与 38 张 Windows 原图。另附战术距离和运行、停机对照。\n'
            '161 在宽屏近景上下裁切，选择 4∶3 或同角度拉远可看全貌。\n'
            '160～167 八款及同屏比例按送审版定稿。Windows 画面为独立美术预览。\n'),
        'Blender': (ROOT, blender_files(frozen),
            'Atlas M1d · Blender 5.3 可编辑源工程 · 2026-12-16 定稿\n\n'
            '解压后保留目录结构，先打开 ArtSource/Atlas/AtlasM1d.blend 或 AtlasM1dBase.blend。\n'
            '八份单体工程位于同级模型目录，前序定稿资产供相对链接、比对和三维预览使用。\n'
            '在解压根目录运行 python ArtSource/Atlas/M1d/checksums.py 可核对四批原件。\n'
            '工作间说明见 ArtSource/Atlas/M1d/README.md，Unity 增量和评审图集另包提供。\n'),
        'Unity': (ROOT, unity_files(),
            'Atlas M1d · Unity 增量 · 2026-12-16 定稿\n\n'
            '供具备 T1 和 M1a～M1c 的同一 RTS_Demo 工程基线使用。本机已接入，保留原 .meta 和 GUID。\n'
            '先解压到空目录并核对相对路径。UnitArtWindow、UnitArtPreview、AtlasBuildingStudy 为已有文件。\n'
            '在 Unity 6000.7.0f1 的 RTS Demo → Unit Art → Preview 查看 Atlas M1d 四组。\n'
            '模型使用独立的 UnitArtStudies 路径。未改默认名册、101 开局或 AI。\n')
    }
    outputs = [GALLERY / 'index.html', GALLERY / 'Atlas-M1d-3D.html']
    for key, (base, files, guide) in packages.items():
        dest = BUILDS / f'Atlas-M1d-{key}.zip'
        archive(dest, base, files, guide)
        with ZipFile(dest) as package:
            if len(package.namelist()) != len(files) + 1 or package.read('README.txt').decode('utf-8-sig') != guide:
                raise ValueError(dest)
            for path in files:
                if package.read(path.relative_to(base).as_posix()) != path.read_bytes():
                    raise ValueError(path)
        outputs.append(dest)
    checksum(outputs, BUILDS, BUILDS / 'review.sha256')


if __name__ == '__main__':
    bundle()
