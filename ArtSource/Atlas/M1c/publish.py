"""Publish review artifacts with Python 3.11+ and ffmpeg. Operates only on completed local captures."""
import sys, json, shutil, subprocess, re
from pathlib import Path

sys.dont_write_bytecode=True
from catalog import *
from layouts import FILES, PLANS
sys.path.insert(0,str(ART))
from M1b.publish import RAW, VIDEO, PALETTE, COLORS, FONT, VIEWS, ffmpeg, jpeg, textlabel, sha, checksum, approved, archive

FIELD=OUT/'Field'
LINES=OUT/'Lines'
ORBIT=OUT/'Orbit'
MASTERS=BUILDS/'Masters'
SITE=BUILDS/'Gallery'
GAME=ROOT/'Assets/RtsDemo/Presentation'
MODELS={str(k):v for k,v in MODEL.items()}
TITLES=[title(i) for i in IDS]
PLATES=[*PLANS,'site-plan','coast-plan']
# Rows T1, T2 and T3 match the five columns of the Blender assembly.
ORDER=[str(b+n) for n in range(3) for b in (145,148,154,157,151)]


def plates():
    for key in PLATES:
        src=OUT/'Site'/(key+'.png')
        jpeg(src,SITE/'art'/(key+'.jpg'),3000 if key not in ('site','coast','water','site-plan','coast-plan') else 3584)
        jpeg(src,DOC/(key+'.jpg'),2304 if key in ('site','coast') else 1728)
    for tag,name in MODELS.items():
        for view in VIEWS:
            src=OUT/name/(view+'.png')
            dest=SITE/'art'/f'{tag}-{view}.jpg'
            jpeg(src,dest,2560)
            if view=='hero':jpeg(src,DOC/f'{tag}.jpg',1600)
    print('Blender views',len(MODELS)*len(VIEWS),'+',len(PLATES),flush=True)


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
    cuts=[]
    for i,tag in enumerate(MODELS):
        video=SITE/(tag+'.mp4')
        turntable(tag,video)
        inputs.extend(['-threads','2','-i',video])
        caption=tag+'   '+title(int(tag))
        cuts.append(f'[{i}:v]'+','.join(textlabel(caption,35,33,375))+f'[f{i}]')
        print('FILM',tag,flush=True)
    stack=[]
    for i,tag in enumerate(ORDER):
        k=list(MODELS).index(tag)
        line=f'[{k}:v]crop=1440:1080,scale=764:574:flags=lanczos,pad=768:640:2:64:color=0x0B131D'
        line+=f",{FONT}:fontsize=31:text='{tag}':fontcolor=0x{COLORS['SeatA1']}:x=30:y=12"
        line+=f",{FONT}:fontsize=30:text='{title(int(tag))}':fontcolor=0x{COLORS['TurretHighlight']}:x=115:y=12"
        stack.append(line+f',setsar=1[s{i}]')
    grid=''.join(f'[s{i}]' for i in range(15))+'xstack=inputs=15:layout='+'|'.join(f'{i%5*768}_{i//5*640}' for i in range(15))
    stack.append(grid)
    ffmpeg(*inputs,'-filter_complex_threads','5','-filter_complex',';'.join(stack),'-g','30',*VIDEO,SITE/'fifteen.mp4')
    jpeg(SITE/'fifteen.mp4',SITE/'fifteen.jpg',2400)
    cuts.append(''.join(f'[f{i}]' for i in range(15))+'concat=n=15:v=1:a=0')
    ffmpeg(*inputs,'-filter_complex_threads','5','-filter_complex',';'.join(cuts),'-g','30',*VIDEO,BUILDS/'Atlas-M1c.mp4')
    for video,count in [(SITE/'fifteen.mp4',240),(BUILDS/'Atlas-M1c.mp4',3600)]+[(SITE/f'{id}.mp4',240) for id in IDS]:
        stream=json.loads(subprocess.check_output(['ffprobe','-loglevel','error','-show_streams','-of','json',video]))['streams'][0]
        assert int(stream['nb_frames'])==count and stream['avg_frame_rate']=='30/1',video
        assert (stream['width'],stream['height'])==((3840,1920) if video.name=='fifteen.mp4' else (1920,1080))
    print('FILM verified 17 cuts',flush=True)


def seat_sheet():
    labels=[f'{side}{number}' for side in 'AB' for number in range(1,5)]+['公共']
    frames=OUT/'seat-frames.txt'
    frames.write_text("".join(f"file 'Field/{tag}-seat{i}.png'\n" for tag in MODELS for i in range(9)),encoding='utf-8')
    layout=['crop=1800:1440,scale=240:192:flags=lanczos','tile=9x15:padding=4:color=0x0B131D',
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
    dest=SITE/'urp'
    dest.mkdir(parents=True,exist_ok=True)
    for directory,count in [(FIELD,272),(LINES,14)]:
        frames=list(directory.glob('*.png'))
        assert len(frames)==count,(directory,len(frames))
        for src in frames:
            shutil.copyfile(src,dest/src.name)
    assert len(list(dest.glob('*.png')))==286
    chosen=['land55','sea55','land-tactical','sea-tactical','float55','float-tactical','core','on','off',
            'ai-540-hud','ai-1560-near','ai-1560-tactical','ai-1560-map','ai-final']
    chosen.extend(f'{key}-{tag}' for key in GROUPS for tag in ['near','tactical'])
    chosen.extend(f'{key}-tactical-off' for key in ['radar','sonar'])
    for name in chosen:jpeg(dest/(name+'.png'),DOC/('urp-'+name+'.jpg'),1920)
    for directory,name in [(FIELD,'match'),(LINES,'lines'),(ORBIT,'orbits')]:
        src=directory/'record.txt'
        assert src.read_text(encoding='utf-8-sig').strip().endswith('COMPLETE')
        for target in (DOC,SITE):shutil.copyfile(src,target/(name+'.txt'))
    source=OUT/'geometry-site-.log'
    summary=[line for line in source.read_text(encoding='utf-8-sig').splitlines() if line.startswith(('PASS','CLEAR'))]
    assert len(summary)==36,len(summary)
    for target in (DOC,SITE):(target/'clearance.txt').write_text('\n'.join(summary)+'\n',encoding='utf-8',newline='\n')
    seat_sheet()
    print('Native frames',len(list(dest.glob('*.png'))),flush=True)


def thumbs():
    files=[SITE/'art'/(tag+'-hero.jpg') for tag in MODELS]
    files.extend(SITE/'art'/(tag+'.jpg') for tag in PLATES)
    files.extend(SITE/'urp'/f.name for location in (FIELD,LINES) for f in location.glob('*.png') if not f.name[:3].isdigit())
    files.append(SITE/'seats.jpg')
    for p in files:
        name=p.relative_to(SITE).with_suffix('.jpg').as_posix().replace('/','-')
        dest=SITE/'thumb'/name
        if not dest.exists() or dest.stat().st_mtime<p.stat().st_mtime:
            jpeg(p,dest,360)
        yield dest


def page():
    mesh_data=json.loads((OUT/'Web/models.json').read_text(encoding='utf-8'))
    log=OUT/'rebind.log'
    report=log.read_text(encoding='utf-8',errors='ignore') if log.exists() else ''
    panels=[]
    for tag,stem in MODELS.items():
        rig=json.loads((GAME/stem/(stem+'Rig.json')).read_text(encoding='utf-8'))
        model=mesh_data['scene'][tag]
        counts=[sum(part['count'] for part in lod)//3 for lod in model['lods']]
        parts=rig['parts']
        assert int(tag)==rig['id'] and rig['cells']==model['cells']
        assert all({p['name'] for p in lod}=={p['name'] for p in parts} for lod in model['lods'])
        if report:
            rows=re.findall('Atlas / '+stem+r' LOD(\d) / (\d+) triangles',report)
            assert all((str(i),str(n)) in rows for i,n in enumerate(counts)),(tag,counts,rows)
        panels.append(dict(tag=tag,name=stem,title=TITLES[len(panels)],cells=rig['cells'],tri=counts,
                     parts=len(parts),ports=sum(len(p['sockets']) for p in parts)))
    info=dict(products=panels,colors=mesh_data['seats'],views=VIEWS,groups=GROUPS,labels=LABELS)
    template=(FOLDER/'gallery.html').read_text(encoding='utf-8')
    assert template.count('/*REVIEW_DATA*/')==1
    out=SITE/'index.html'
    out.write_text(template.replace('/*REVIEW_DATA*/',json.dumps(info,ensure_ascii=False)),encoding='utf-8')
    print('PAGE',out,len(panels),'thumbs',len(list(thumbs())),flush=True)


def manifest():
    results={ART/f for f in FILES.values()}
    for id,name in MODEL.items():
        results.add(source(id))
        for suffix in ('.fbx','AO.png','Rig.json'):
            results.add(folder(id)/(name+suffix))
    if len(results)!=62:raise ValueError('Expected 62 M1c source and export files')
    for previous,count in [('m1a',19),('m1b',42)]:
        if len(approved(DOC.parent/previous/'approved.sha256'))!=count:
            raise ValueError('Unexpected asset count for '+previous)
    # The accepted models are exactly the submitted models. Neither list is regenerated here.
    if results!=approved(DOC/'approved.sha256'):
        raise ValueError('M1c asset list differs from the approved release')
    if (DOC/'review.sha256').read_bytes()!=(DOC/'approved.sha256').read_bytes():
        raise ValueError('M1c submission and acceptance lists differ')
    print('M1a 19 + M1b 42 unchanged. M1c',len(results),'source and export files checked.',flush=True)
    return results


def blender():
    files=manifest()|{PALETTE,DOC/'site.jpg'}
    for name in ('m1a','m1b'):
        path=DOC.parent/name/'approved.sha256'
        files.add(path)
        files.update(approved(path))
    files.update({DOC/'review.sha256',DOC/'approved.sha256'})
    files.update(p for p in FOLDER.iterdir() if p.is_file() and p.suffix in ('.py','.cs','.md','.ps1','.html','.js','.cjs'))
    for batch,names in [('M1b',['industrial','publish']),('M1a',['architecture','workshop','webmodel']),('T1',['foundry','packing'])]:
        files.update(ART/batch/(name+'.py') for name in names)
    archive(BUILDS/'Atlas-M1c-Blender.zip',ROOT,files,
        'Atlas M1c · Blender 5.3 可编辑源工程\n\n'
        '请完整解压，保留目录结构。先打开 ArtSource/Atlas/AtlasM1c.blend 或 AtlasM1cCoast.blend。\n'
        '单体位于同级名称文件夹。两份总装使用相对链接，包含前序定稿参照件。\n'
        '复检、手改后导出与审阅说明见 ArtSource/Atlas/M1c/README.md。Unity 工程增量另包提供。\n')


def unity():
    files=set()
    def take(path):
        files.add(path)
        files.add(path.with_name(path.name+'.meta'))
    for code,name in MODEL.items():
        directory=GAME/name
        files.add(GAME/(name+'.meta'))
        files.add(directory/'Resources.meta')
        files.add(directory/'Resources/UnitArtStudies.meta')
        for tail in ('.fbx','AO.png','Rig.json'):take(directory/(name+tail))
        take(directory/'Atlas.mat')
        take(directory/'Resources/UnitArtStudies'/(str(code)+'.prefab'))
    for area,names in {
        'Editor':'AtlasModelBuilder AtlasExpansionGenerator AtlasDefenseGenerator UnitArtPreview UnitArtWindow',
        'Presentation':'AtlasBuildingStudy AtlasDefenseAppearance',
        'Tests/EditMode':'AtlasDefenseArtTests'
    }.items():
        for item in names.split():take(GAME.parent/area/(item+'.cs'))
    assert len(files)==211,len(files)
    archive(BUILDS/'Atlas-M1c-Unity.zip',ROOT,files,
        'Atlas M1c · Unity 项目增量备份\n\n'
        '本机工程已包含这些文件。使用相同基线的 RTS_Demo、M1a、M1b 与 T1 材质、程序集和分件库。\n'
        '先解压到空目录，按相对路径对照改动，保留 .meta 和 GUID。预览与生成器共用五份现有代码。\n'
        '在 Unity 6000.7.0f1 的 RTS Demo → Unit Art → Preview 选择 Atlas M1c。\n'
        '145～159 均为独立预览，普通对局保留当前目录。取景脚本只在源包中。\n')


def review():
    files={SITE/n for n in ('index.html','Atlas-M1c-3D.html','match.txt','orbits.txt','lines.txt',
                             'clearance.txt','fifteen.jpg','fifteen.mp4','seats.jpg')}
    files.update(SITE/(tag+'.mp4') for tag in MODELS)
    files.update(SITE/'art'/(key+'.jpg') for key in PLATES)
    files.update(SITE/'art'/f'{key}-{view}.jpg' for key in MODELS for view in VIEWS)
    frames={SITE/'urp'/p.name for loc in (FIELD,LINES) for p in loc.glob('*.png')}
    assert len(frames)==286,len(frames)
    files.update(frames)
    files.update(thumbs())
    files.add(BUILDS/'Atlas-M1c.mp4')
    archive(BUILDS/'Atlas-M1c-Review.zip',BUILDS,files,
        'Atlas M1c · 防御与探测\n\n'
        '先解压，打开 Gallery/index.html。点“三维审阅”可切换到离线模型，支持鼠标、触控和键盘。\n'
        '15 款建筑及同屏比例已于 2026-12-16 通过建模验收。普通对局以现役 C0 为准，未接入这批新建筑。\n'
        '三维页需要 WebGL 2。原生截图、环绕、六视图和同屏比例可在图集分页查看。\n')


def checksums():
    files=[BUILDS/('Atlas-M1c-'+key+'.zip') for key in ['Blender','Unity','Review']]
    files.extend([BUILDS/'Atlas-M1c.mp4',SITE/'fifteen.mp4',SITE/'index.html',SITE/'Atlas-M1c-3D.html'])
    checksum(files,BUILDS,BUILDS/'review.sha256')


def bundle():
    blender()
    unity()
    review()
    checksums()


if __name__=='__main__':
    DOC.mkdir(parents=True,exist_ok=True)
    SITE.mkdir(parents=True,exist_ok=True)
    tasks={f.__name__:f for f in [plates,native,masters,film,page,manifest,review,blender,unity,checksums,bundle]}
    if len(sys.argv)<2:raise SystemExit('Choose one or more of '+', '.join(tasks))
    for key in sys.argv[1:]:tasks[key]()
