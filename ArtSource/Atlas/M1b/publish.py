"""Build local proofs and a portable source package from Atlas M1b's own exports."""
import json
import re
import hashlib
import shutil
import subprocess
import sys
from pathlib import Path
from zipfile import ZIP_DEFLATED,ZipFile

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
LOG=ROOT/'Logs/AtlasM1b'
OUT=ROOT/'Builds/AtlasM1b'
SITE=OUT/'Gallery'
DOC=ROOT/'docs/replays/atlas/m1b'
FIELD=LOG/'Field'
ORBIT=LOG/'Orbit'
MASTERS=OUT/'Masters'
ART=ROOT/'ArtSource/Atlas'
GAME=ROOT/'Assets/RtsDemo/Presentation'
MODELS={'170':'GeneratorT2','171':'GeneratorT3','172':'MassStorage','172-2':'MassStorageT2',
        '172-3':'MassStorageT3','173':'EnergyStorage','173-2':'EnergyStorageT2',
        '173-3':'EnergyStorageT3','174':'MassFabricator'}
TITLES=['T2 电厂','T3 电厂','T1 物质仓','T2 物质仓','T3 物质仓',
        'T1 能量仓','T2 能量仓','T3 能量仓','物质制造器']
VIEWS=['hero','front','side','plan','rear','turn']
PLATES=['site','site-plan','district','pair','power','power-plan','power-profile','quad','mine',
        'storage','storage-plan','storage-profile','factory','modules','core','bridges','keeps',
        'arrays','offshore','cruise','airborne','cluster','spread','coast']
PALETTE=ROOT/'Assets/RtsDemo/Core/Palette.cs'
COLORS=dict(re.findall(r'PaletteToken\.(\w+) => Rgba\(0x(\w{6})\w\w\)',PALETTE.read_text(encoding='utf-8')))


def ffmpeg(*args):
    subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y',*args],check=True)


def jpeg(source,dest,width):
    dest.parent.mkdir(parents=True,exist_ok=True)
    ffmpeg('-i',source,'-vf',f'scale={width}:-2:flags=lanczos','-frames:v','1','-q:v','2',dest)


def plates():
    for key in PLATES+['rack']:
        src=LOG/'rack.png' if key=='rack' else LOG/'Site'/(key+'.png')
        dest=SITE/'art'/(key+'.jpg')
        jpeg(src,dest,2260 if key not in ('site','district') else 2720)
        if key in ('site','site-plan','district','power','quad','mine','storage','factory','modules',
                   'core','bridges','keeps','arrays','offshore','cruise','airborne','rack','cluster','spread','coast'):
            jpeg(src,DOC/(key+'.jpg'),2080 if key in ('site','district') else 1640)
    for tag,name in MODELS.items():
        for view in VIEWS:
            src=LOG/name/(view+'.png')
            dest=SITE/'art'/f'{tag}-{view}.jpg'
            jpeg(src,dest,2240)
            if view=='hero':jpeg(src,DOC/f'{tag}.jpg',1600)
    print('Blender views',len(MODELS)*len(VIEWS),'+',len(PLATES)+1)


FONT=r"drawtext=fontfile='C\:/Windows/Fonts/msyhbd.ttc'"
VIDEO=['-c:v','libx264','-threads','8','-preset','fast','-crf','16','-pix_fmt','yuv420p',
       '-colorspace','bt709','-color_trc','bt709','-color_primaries','bt709','-movflags','+faststart']


def textlabel(title,x,y,w=280):
    return [f'drawbox=x={x}:y={y}:w={w}:h=62:c=0x0B131D@0.86:t=fill',
           f'drawbox=x={x}:y={y}:w=6:h=62:c=0x{COLORS["SeatA1"]}:t=fill',
           f"{FONT}:fontsize=31:text='{title}':fontcolor=0x{COLORS['TurretHighlight']}:x={x+21}:y={y+13}"]


RAW=['-f','rawvideo','-pixel_format','rgb24','-video_size','1920x1080','-framerate','30']


def masters():
    """Keep the original RGB samples in upright lossless files. Never remove the raw captures."""
    MASTERS.mkdir(parents=True,exist_ok=True)
    raw=[]
    encoded=[]
    for tag in MODELS:
        src=ORBIT/(tag+'.rgb')
        out=MASTERS/(tag+'.mkv')
        assert src.stat().st_size==1920*1080*3*240,src
        digest=sha(src)
        if not out.exists():
            ffmpeg(*RAW,'-i',src,'-vf','vflip','-c:v','libx264rgb','-threads','8',
                   '-preset','fast','-crf','0','-pix_fmt','rgb24','-g','30',out)
        check=subprocess.check_output(['ffmpeg','-loglevel','error','-xerror','-i',out,'-vf','vflip',
            '-pix_fmt','rgb24','-f','hash','-hash','sha256','-'],text=True).strip()
        if check!='SHA256='+digest:raise ValueError('Check original frames and master '+tag)
        raw.append(digest+'  '+src.name)
        encoded.append(out)
        print('RGB MATCH',tag,out.stat().st_size,flush=True)
    (MASTERS/'bottom-up-rgb.sha256').write_text('\n'.join(raw)+'\n',encoding='utf-8',newline='\n')
    checksum(encoded,MASTERS,MASTERS/'masters.sha256')


def turntable(tag,video):
    src=ORBIT/(tag+'.rgb')
    if src.is_file():
        assert src.stat().st_size==1920*1080*3*240,src
        inputs=[*RAW,'-i',src]
        filter='vflip'
    else:
        master=MASTERS/(tag+'.mkv')
        hashes=(MASTERS/'masters.sha256').read_text(encoding='utf-8').splitlines()
        assert sha(master)+'  '+master.name in hashes,master
        inputs=['-i',master]
        filter='format=rgb24'
    ffmpeg(*inputs,'-vf',filter+',scale=out_color_matrix=bt709:out_range=tv','-g','15',*VIDEO,video)


def film():
    inputs=[]
    labels=[]
    cuts=[]
    order=['170','171','174','172','172-2','172-3','173','173-2','173-3']
    for i,tag in enumerate(order):
        video=SITE/(tag+'.mp4')
        turntable(tag,video)
        inputs.extend(['-i',video])
        label=tag[:3]+'    '+TITLES[list(MODELS).index(tag)]
        labels.extend(textlabel(label,1280*(i%3)+24,720*(i//3)+24))
        cuts.append(f'[{i}:v]'+','.join(textlabel(label,35,33))+f'[f{i}]')
        print('FILM',tag,flush=True)
    stack=[f'[{i}:v]scale=1280:720:flags=lanczos[s{i}]' for i in range(9)]
    grid=''.join(f'[s{i}]' for i in range(9))+'xstack=inputs=9:layout='+'|'.join(f'{i%3*1280}_{i//3*720}' for i in range(9))
    lines=[f'drawbox=x={x-3}:y=0:w=6:h=ih:c=0x0B131D:t=fill' for x in [1280,2560]]
    lines.extend(f'drawbox=x=0:y={y-3}:w=iw:h=6:c=0x0B131D:t=fill' for y in [720,1440])
    stack.append(','.join([grid]+lines+labels))
    ffmpeg(*inputs,'-filter_complex',';'.join(stack),'-g','30',*VIDEO,SITE/'nine.mp4')
    jpeg(SITE/'nine.mp4',SITE/'nine.jpg',1920)
    cuts.append(''.join(f'[f{i}]' for i in range(9))+'concat=n=9:v=1:a=0')
    ffmpeg(*inputs,'-filter_complex',';'.join(cuts),'-g','30',*VIDEO,OUT/'Atlas-M1b.mp4')
    print('FILM combined',flush=True)


def seat_sheet():
    labels=[f'{side}{number}' for side in 'AB' for number in range(1,5)]+['公共']
    frames=LOG/'seat-frames.txt'
    frames.write_text("".join(f"file 'Field/{tag}-seat{i}.png'\n" for tag in MODELS for i in range(9)),encoding='utf-8')
    layout=['crop=1800:1440,scale=240:192:flags=lanczos','tile=9x9:padding=4:color=0x0B131D',
            'pad=iw+211:ih+84:199:72:color=0x0B131D']
    for i,seat in enumerate(labels):
        x=199+244*i+120
        token='Seat'+seat if i<8 else 'TurretHighlight'
        layout.append(f'drawbox=x={x-56}:y=26:w=24:h=24:c=0x{COLORS[token]}:t=fill')
        layout.append(f"{FONT}:text='{seat}':x={x+20}-text_w/2:y=38-text_h/2:fontsize=29:fontcolor=0xf8fafc")
    for i,tag in enumerate(MODELS):
        y=72+196*i+96
        layout.append(f"{FONT}:text='{tag[:3]}':x=25:y={y-42}:fontsize=23:fontcolor=0x96b1be")
        layout.append(f"{FONT}:text='{TITLES[i]}':x=25:y={y-3}:fontsize=26:fontcolor=0xf8fafc")
    ffmpeg('-f','concat','-safe','0','-i',frames,'-vf',','.join(layout),'-frames:v','1','-q:v','2',DOC/'seats.jpg')
    shutil.copyfile(DOC/'seats.jpg',SITE/'seats.jpg')


def native():
    (SITE/'urp').mkdir(parents=True,exist_ok=True)
    for source in FIELD.glob('*.png'):
        shutil.copyfile(source,SITE/'urp'/source.name)
    for name in ('site','site55','site65','near','common','factory1','factory3','core3','core3-65',
                 'transfer-Ground','transfer-Flight','transfer-keel','transfer-Water','water','float','quad65',
                 'ai-360-detail','ai-482-detail','ai-482-hud','ai-exit','ai-network','ai-1560-tactical',
                 'ai-1560-map','ai-final','storage65','power65'):
        jpeg(FIELD/(name+'.png'),DOC/('urp-'+name+'.jpg'),1920)
    for src,dest in [(FIELD/'record.txt','match.txt'),(ORBIT/'record.txt','orbits.txt')]:
        assert src.read_text(encoding='utf-8-sig').strip().endswith('COMPLETE')
        shutil.copyfile(src,DOC/dest)
        shutil.copyfile(src,SITE/dest)
    seat_sheet()
    print('Native frames',len(list(FIELD.glob('*.png'))),flush=True)


def thumbs():
    files=[SITE/'art'/(tag+'-hero.jpg') for tag in MODELS]
    files.extend(SITE/'art'/(tag+'.jpg') for tag in PLATES+['rack'])
    files.extend(SITE/'urp'/f.name for f in FIELD.glob('*.png') if not f.name[:3].isdigit())
    files.append(SITE/'seats.jpg')
    for p in files:
        name=p.relative_to(SITE).with_suffix('.jpg').as_posix().replace('/','-')
        dest=SITE/'thumb'/name
        if not dest.exists() or dest.stat().st_mtime<p.stat().st_mtime:
            jpeg(p,dest,360)
        yield dest


def page():
    mesh_data=json.loads((LOG/'Web/models.json').read_text(encoding='utf-8'))
    log=LOG/'rebind.log'
    report=log.read_text(encoding='utf-8',errors='ignore') if log.exists() else ''
    panels=[]
    for tag,stem in MODELS.items():
        rig=json.loads((GAME/stem/(stem+'Rig.json')).read_text(encoding='utf-8'))
        model=mesh_data['scene'][tag]
        counts=[sum(part['count'] for part in lod)//3 for lod in model['lods']]
        parts=rig['parts']
        assert int(tag[:3])==rig['id'] and rig['cells']==model['cells']
        assert all({p['name'] for p in lod}=={p['name'] for p in parts} for lod in model['lods'])
        if report:
            rows=re.findall('Atlas / '+stem+r' LOD(\d) / (\d+) triangles',report)
            assert all((str(i),str(n)) in rows for i,n in enumerate(counts)),(tag,counts,rows)
        panels.append(dict(tag=tag,name=stem,title=TITLES[len(panels)],cells=rig['cells'],tri=counts,
                     parts=len(parts),ports=sum(len(p['sockets']) for p in parts)))
    # Show the two power stations with the fabricator first, as in the nine-way film.
    panels.insert(2,panels.pop())
    info=dict(products=panels,colors=mesh_data['seats'],views=VIEWS)
    template=(HERE/'gallery.html').read_text(encoding='utf-8')
    assert template.count('/*REVIEW_DATA*/')==1
    out=SITE/'index.html'
    out.write_text(template.replace('/*REVIEW_DATA*/',json.dumps(info,ensure_ascii=False)),encoding='utf-8')
    print('PAGE',out,len(panels),'thumbs',len(list(thumbs())),flush=True)


def sha(src):
    with src.open('rb') as fp:return hashlib.file_digest(fp,'sha256').hexdigest()


def checksum(paths,base,dest):
    rows=[sha(p)+'  '+p.relative_to(base).as_posix() for p in sorted(paths,key=str)]
    dest.write_text('\n'.join(rows)+'\n',encoding='utf-8',newline='\n')


def approved(path):
    sources=set()
    for row in path.read_text(encoding='utf-8-sig').splitlines():
        digest,rel=row.split('  ',1)
        src=ROOT/rel
        if sha(src)!=digest:raise ValueError('Changed approved asset: '+rel)
        sources.add(src)
    return sources


def manifest():
    parts={ART/'AtlasM1b.blend',ART/'AtlasM1bUpgrades.blend'}
    for stem in [*MODELS.values(),'AtlasRefit']:
        parts.add(ART/stem/(stem+'.blend'))
        for suffix in ('.fbx','AO.png','Rig.json'):
            parts.add(GAME/stem/(stem+suffix))
    # Never rewrite the designer-approved manifest when publishing later packages.
    if parts!=approved(DOC/'approved.sha256'):
        raise ValueError('M1b asset list differs from the approved release')
    return parts


def archive(dest,base,sources,guide=None):
    tmp=dest.with_suffix('.stage.zip')
    with ZipFile(tmp,'w',ZIP_DEFLATED,compresslevel=4) as out:
        if guide:out.writestr('README.txt',guide.encode('utf-8-sig'))
        for src in sorted(sources,key=str):
            assert src.is_file() and src.stat().st_size,src
            out.write(src,src.relative_to(base).as_posix())
    with ZipFile(tmp,'r') as out:
        assert out.testzip() is None
    tmp.replace(dest)
    print('ZIP',dest.name,len(sources)+int(bool(guide)),dest.stat().st_size,flush=True)


def source():
    old=DOC.parent/'m1a/approved.sha256'
    files=approved(old)|manifest()|{old,PALETTE,DOC/'approved.sha256',DOC/'site.jpg'}
    files.update(p for p in HERE.iterdir() if p.is_file() and p.suffix in
                 ('.py','.cs','.md','.html','.js','.ps1'))
    files.update(ART/'M1a'/(key+'.py') for key in ['architecture','workshop','clearance','webmodel'])
    files.update(ART/'T1'/(key+'.py') for key in ['foundry','packing'])
    for key in ['CoreBase','UniversalFactory','Generator','MassExtractor','Engineer','Linebacker']:
        rig=GAME/key/(key+'Rig.json')
        if rig.is_file():files.add(rig)
    archive(OUT/'Atlas-M1b-Blender.zip',ROOT,files)


def unity_assets():
    # Only the bindings and exports for this batch. Keep the existing project's GUIDs.
    files=set()
    def take(p):
        files.add(p)
        files.add(p.with_name(p.name+'.meta'))
    for tag in [*MODELS,'kit']:
        name='AtlasRefit' if tag=='kit' else MODELS[tag]
        directory=GAME/name
        files.add(GAME/(name+'.meta'))
        files.add(directory/'Resources.meta')
        for tail in ['.fbx','AO.png','Rig.json']:take(directory/(name+tail))
        take(directory/'Atlas.mat')
        if tag=='kit':
            take(directory/'Resources/AtlasRefit.asset')
            take(directory/'AtlasRefitLibrary.cs')
        else:
            collection='AtlasVariants' if '-' in tag else 'UnitArtStudies'
            files.add(directory/'Resources'/(collection+'.meta'))
            take(directory/'Resources'/collection/(tag+'.prefab'))
    take(GAME/'UniversalFactory/Resources/UnitAppearances/108.prefab')
    for folder,names in {
        'Editor':'AtlasExpansionGenerator AtlasModelBuilder AtlasStructureGenerator UnitArtPreview UnitArtWindow',
        'Presentation':'AtlasBuildingStudy AtlasIndustryAppearance EconomyVisualMeshLibrary EconomyVisualSystem UnitAppearanceSystem UniversalFactory/UniversalFactoryAppearance',
        'Tests/EditMode':'AtlasExpansionArtTests AtlasStructureArtTests',
        'Tests/PlayMode':'AtlasStructurePlayModeTests MixedSpectatorPlayModeTests'
    }.items():
        for name in names.split():take(GAME.parent/folder/(name+'.cs'))
    archive(OUT/'Atlas-M1b-Unity.zip',ROOT,files,
        'Atlas M1b · Unity 项目增量备份\n\n'
        '本机工程已经包含这些文件。此包适用于相同基线的 RTS_Demo，依赖已有 T1、M1a、外观材质和项目程序集。\n'
        '将文件解压到空目录，按相对路径比较或合并，连同 .meta 一起保留。108 的 Prefab 和现有代码有改动。\n'
        '打开 Unity 6000.7.0f1，通过 RTS Demo → Unit Art → Preview 选择 Atlas M1b。\n'
        '170～175 只用于独立预览，普通对局保留 101。原始 Blender 工程在单独的源包。\n')


def review():
    expected={SITE/name for name in ['index.html','Atlas-M1b-3D.html','match.txt','orbits.txt',
                                      'nine.jpg','nine.mp4','seats.jpg']}
    expected.update(SITE/(tag+'.mp4') for tag in MODELS)
    expected.update(SITE/'art'/(key+'.jpg') for key in PLATES+['rack'])
    expected.update(SITE/'art'/f'{key}-{view}.jpg' for key in MODELS for view in VIEWS)
    frames={SITE/'urp'/f.name for f in FIELD.glob('*.png')}
    assert len(frames)==193,len(frames)
    expected.update(frames)
    expected.update(thumbs())
    expected.add(OUT/'Atlas-M1b.mp4')
    archive(OUT/'Atlas-M1b-Review.zip',OUT,expected)


def bundle():
    source()
    if (GAME/'AtlasBuildingStudy.cs').exists():unity_assets()
    review()
    files=[OUT/('Atlas-M1b'+s) for s in ['-Blender.zip','-Review.zip','.mp4']]
    if (GAME/'AtlasBuildingStudy.cs').exists():files.append(OUT/'Atlas-M1b-Unity.zip')
    files.extend([SITE/'Atlas-M1b-3D.html',SITE/'index.html'])
    if (MASTERS/'masters.sha256').exists():
        files.extend([MASTERS/'masters.sha256',MASTERS/'bottom-up-rgb.sha256'])
    checksum(files,OUT,OUT/'SHA256SUMS.txt')


if __name__=='__main__':
    stages={fn.__name__:fn for fn in [plates,native,masters,film,page,manifest,source,unity_assets,review,bundle]}
    if len(sys.argv)<2 or any(name not in stages for name in sys.argv[1:]):
        raise SystemExit('publish.py '+' | '.join(stages))
    for name in sys.argv[1:]:stages[name]()
