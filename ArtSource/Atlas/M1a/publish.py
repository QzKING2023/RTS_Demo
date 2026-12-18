"""Assemble the M1a review page, local evidence and portable sources. Requires FFmpeg."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import argparse
import json
import re
import shutil
import subprocess

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
LOG = ROOT / 'Logs/AtlasM1a'
OUT = ROOT / 'Builds/AtlasM1a'
SITE = OUT / 'Gallery'
DOC = ROOT / 'docs/replays/atlas/m1a'
FIELD = LOG / 'Field'
MOTION = LOG / 'Orbit'
NAMES = {175:'CoreBase', 108:'UniversalFactory', 107:'MassExtractor', 109:'Generator'}
TITLES = {175:'核心基地', 108:'通用母厂', 107:'矿机', 109:'电厂'}
COLORS = ROOT / 'Assets/RtsDemo/Core/Palette.cs'
VIEWS = ('hero','front','side','plan','rear','turn')


def ffmpeg(*args):
    subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y',*args],check=True)


def thumbnail(source,dest,width):
    dest.parent.mkdir(parents=True,exist_ok=True)
    ffmpeg('-i',source,'-vf',f'scale={width}:-2:flags=lanczos','-frames:v','1','-q:v','2',dest)


def film():
    palette = colors()
    inputs=[]
    labels=[]
    output=['-c:v','libx264','-threads','8','-preset','fast','-crf','16','-pix_fmt','yuv420p',
            '-colorspace','bt709','-color_trc','bt709','-color_primaries','bt709','-movflags','+faststart']
    for idx,unit in enumerate(NAMES):
        source=MOTION/f'{unit}.rgb'
        video=SITE/f'{unit}.mp4'
        assert source.stat().st_size==1920*1080*3*240,source
        ffmpeg('-f','rawvideo','-pixel_format','rgb24','-video_size','1920x1080','-framerate','30',
               '-i',source,'-vf','vflip,scale=out_color_matrix=bt709:out_range=tv',
               '-g','15',*output,video)
        inputs+=['-i',video]
        x,y=(idx%2)*1920+38,(idx//2)*1080+36
        if Path('C:/Windows/Fonts/msyhbd.ttc').is_file():
            label=f'{unit}    {TITLES[unit]}'
            w=326 if unit in (175,108) else 244
            labels.extend([f'drawbox=x={x}:y={y}:w={w}:h=78:c=0x0B131D@0.89:t=fill',
                           f'drawbox=x={x}:y={y}:w=7:h=78:c={palette["SeatA1"]}:t=fill',
                           r"drawtext=fontfile='C\:/Windows/Fonts/msyhbd.ttc':fontsize=42:"
                           +f"text='{label}':fontcolor={palette['TurretHighlight']}:x={x+27}:y={y+17}"])
    stack=['[0:v][1:v][2:v][3:v]xstack=inputs=4:layout=0_0|w0_0|0_h0|w0_h0:shortest=1',
           'drawbox=x=1916:y=0:w=8:h=ih:c=0x0B131D:t=fill',
           'drawbox=x=0:y=1076:w=iw:h=8:c=0x0B131D:t=fill']
    ffmpeg(*inputs,'-filter_complex',','.join(stack+labels),'-g','30',*output,SITE/'four.mp4')
    ffmpeg('-i',SITE/'four.mp4','-frames:v','1','-vf','scale=1920:-2:flags=lanczos',
           '-q:v','2',SITE/'four.jpg')
    ffmpeg('-f','concat','-safe','0','-i',playlist(),'-c','copy','-movflags','+faststart',OUT/'Atlas-M1a.mp4')


def playlist():
    sequence=LOG/'sequence.txt'
    sequence.write_text("".join(f"file '../../Builds/AtlasM1a/Gallery/{unit}.mp4'\n" for unit in NAMES),encoding='utf-8')
    return sequence


def colors():
    return dict(re.findall(r'PaletteToken\.(\w+) => Rgba\(0x(\w{6})\w\w\)',COLORS.read_text(encoding='utf-8')))


def page():
    palette=colors()
    seats=[palette[f'Seat{side}{number}'] for side in 'AB' for number in range(1,5)]
    seats.append(palette['TurretHighlight'])
    binding=(LOG/'bind-final.log').read_text(encoding='utf-8-sig')
    stats={}
    for unit,name in NAMES.items():
        levels=re.findall('Atlas / '+name+r' LOD(\d) / (\d+) triangles',binding)
        assert [n for n,t in levels]==['0','1','2'],name
        stats[unit]=[int(t) for n,t in levels]
    log=(FIELD/'record.txt').read_text(encoding='utf-8-sig')
    orbit=(MOTION/'record.txt').read_text(encoding='utf-8-sig')
    assert 'COMPLETE' in log and 'COMPLETE' in orbit
    assert 'END sought= construction=True production=True expansion=True' in log
    assert re.search(r'guid=(\w+)',log)[1]==re.search(r'guid=(\w+)',orbit)[1]
    ticks={key:int(value) for key,value in re.findall(r'^STATE (\S+) (\d+)',log,re.M)}
    data=json.dumps(dict(seats=seats,stats=stats,ticks=ticks),ensure_ascii=False)
    content=(HERE/'gallery.html').read_text(encoding='utf-8')
    assert content.count('/*REVIEW_DATA*/')==1
    (SITE/'index.html').write_text(content.replace('/*REVIEW_DATA*/',data),encoding='utf-8')


def seat_sheet():
    # One sheet makes adjacent seats comparable without switching views.
    palette=colors()
    seats=[f'{side}{number}' for side in 'AB' for number in range(1,5)]+['公共']
    frames=LOG/'seat-frames.txt'
    frames.write_text("".join(f"file '../../Builds/AtlasM1a/Gallery/urp/{unit}-seat{n}.png'\n"
                              for unit in NAMES for n in range(9)),encoding='utf-8')
    bg='0x0B131D'
    layout=['crop=1800:1440,scale=240:192:flags=lanczos',
            f'tile=9x4:padding=4:color={bg}',f'pad=iw+160:ih+84:148:72:color={bg}']
    chinese=Path('C:/Windows/Fonts/msyhbd.ttc').is_file()
    font=r"drawtext=fontfile='C\:/Windows/Fonts/msyhbd.ttc'" if chinese else "drawtext=font='Sans'"
    def label(text,x,y,size):
        layout.append(f"{font}:text='{text}':x={x}-text_w/2:y={y}-text_h/2:fontsize={size}"
                      f":fontcolor={palette['TurretHighlight']}")
    for i,seat in enumerate(seats):
        x=148+244*i+120
        token='Seat'+seat if i<8 else 'TurretHighlight'
        layout.append(f'drawbox=x={x-56}:y=26:w=24:h=24:c=0x{palette[token]}:t=fill')
        label(seat if chinese or i<8 else 'N',x+20,38,30)
    for i,(unit,title) in enumerate(TITLES.items()):
        y=72+196*i+96
        label(unit,74,y-17 if chinese else y,35)
        if chinese:
            label(title,74,y+23,24)
    ffmpeg('-f','concat','-safe','0','-i',frames,'-vf',','.join(layout),
           '-frames:v','1','-q:v','2',SITE/'seats.jpg')


def assets():
    items=[(FIELD/'record.txt','match.txt'),(MOTION/'record.txt','orbits.txt'),
           (OUT/'Checks/editor.png','urp/editor.png'),(OUT/'Checks/editor-site.png','urp/editor-site.png')]
    for unit,name in NAMES.items():
        items.extend((LOG/name/f'{angle}.png',f'plates/{unit}-{angle}.png') for angle in VIEWS)
        thumbnail(LOG/name/'hero.png',SITE/f'thumb/{unit}.jpg',320)
    for angle in ('site','plan','line','profile'):
        items.append((LOG/'Site'/f'{angle}.png',f'plates/{angle}.png'))
    shots=sorted(FIELD.glob('*.png'))
    assert len(shots)==115,len(shots)
    items.extend((img,'urp/'+img.name) for img in shots)
    for src,name in items:
        target=SITE/name
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(src,target)
    seat_sheet()


def evidence():
    for name,width in [('site',1800),('plan',1800),('line',2080),('profile',2080)]:
        thumbnail(SITE/f'plates/{name}.png',DOC/f'{name}.jpg',width)
    for unit in NAMES:
        thumbnail(SITE/f'plates/{unit}-hero.png',DOC/f'{unit}.jpg',1320)
    for view in ('site','site55','site65','seats','neutral','work','dispatch','delivery','ai-base','ai-exit',
                 'ai-network','ai-plateau','production-hud','production-detail','ai-bravo',
                 'ai-107-detail','ai-109-detail','ai-108-detail'):
        thumbnail(SITE/f'urp/{view}.png',DOC/f'urp-{view}.jpg',1600)
    for label in ('opening','construction','production','ai-111','expansion'):
        for view in ('near','tactical','map'):
            thumbnail(SITE/f'urp/{label}-{view}.png',DOC/f'urp-{label}-{view}.jpg',1440)
    shutil.copyfile(SITE/'four.jpg',DOC/'orbit.jpg')
    shutil.copyfile(SITE/'seats.jpg',DOC/'seats.jpg')
    shutil.copyfile(SITE/'match.txt',DOC/'match.txt')
    shutil.copyfile(SITE/'orbits.txt',DOC/'orbits.txt')


def archive(path,root,files,readme=None):
    with ZipFile(path,'w',compression=ZIP_DEFLATED,compresslevel=2) as out:
        for source in files:
            if not source.is_file() or not source.stat().st_size:
                raise ValueError(source)
            out.write(source,source.relative_to(root).as_posix())
        if readme:
            out.writestr('打开说明.txt',readme.encode('utf-8-sig'))
    with ZipFile(path) as check:
        assert check.testzip() is None
        print('CRC passed',path.name,len(check.namelist()),path.stat().st_size)


def bundle():
    gallery=[SITE/name for name in ('index.html','Atlas-M1a-3D.html','match.txt','orbits.txt','four.mp4','four.jpg','seats.jpg')]
    for unit in NAMES:
        gallery.extend([SITE/f'{unit}.mp4',SITE/f'thumb/{unit}.jpg'])
    gallery.extend(sorted(SITE.glob('plates/*.png')))
    gallery.extend(sorted(SITE.glob('urp/*.png')))
    assert len(gallery)==160,len(gallery)
    archive(OUT/'Atlas-M1a-Gallery.zip',SITE,gallery)
    sources=[HERE.parent/'AtlasM1a.blend',COLORS,HERE/'README.md',HERE.parent/'T1/foundry.py',
             HERE.parent/'T1/packing.py']
    sources.extend(sorted(HERE.glob('*.py')))
    sources.extend([HERE/'gallery.html',HERE/'viewer.html',HERE/'AtlasM1aReview.cs',DOC/'site.jpg'])
    for name in [*NAMES.values(),'Engineer','Linebacker']:
        sources.extend([HERE.parent/name/f'{name}.blend',ROOT/'Assets/RtsDemo/Presentation'/name/f'{name}.fbx'])
        sources.append(ROOT/'Assets/RtsDemo/Presentation'/name/f'{name}AO.png')
    portable=OUT/'Atlas-M1a-Blender.zip'
    archive(portable,ROOT,sources,(
        'Atlas M1a · 开局基地建筑组\r\n\r\n'
        '先完整解压，再用 Blender 打开 ArtSource/Atlas/AtlasM1a.blend。\r\n'
        '总装相对引用同级的四栋建筑与两辆参照车。单体可在各自子目录中修改。\r\n'
        '脚本与制作说明位于 ArtSource/Atlas/M1a。Assets 中附有色板、FBX 和 AO。\r\n'
        '本包用于 Blender 制作。Unity 绑定与测试需要 RTS_Demo 项目。\r\n'))


if __name__=='__main__':
    choices={'film':film,'assets':assets,'page':page,'evidence':evidence,'bundle':bundle}
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('steps',nargs='+',choices=list(choices))
    SITE.mkdir(exist_ok=True,parents=True)
    for step in parser.parse_args().steps:
        choices[step]()
        print('PASS',step,flush=True)
