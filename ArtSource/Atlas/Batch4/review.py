"""Local review hub for the 122 candidate. Keep renderer output in original form."""
from pathlib import Path
import sys,re,html
sys.dont_write_bytecode=True
from viewer import GALLERY,HERE,tokens
REV='v03-p02'
CSV='122-'+REV
def plate(name,caption,alt=None):
    n=html.escape(name+'.png')
    lazy='eager' if name.startswith('URP/122-near') else 'lazy'
    return f'<figure><a href="{n}"><img loading="{lazy}" decoding="auto" src="{n}" alt="{html.escape(alt or caption)}"></a><figcaption>{caption}</figcaption></figure>'
def doc(title,main):
    css=(HERE/'gallery.css').read_text(encoding='utf8')
    theme=''.join('--'+k+':#'+v+';' for k,v in tokens().items())
    return f'''<!DOCTYPE html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title} · 122 巨像</title><style>:root{{{theme}}}{css}</style></head>
<body><header><div class="wrap"><a class="brand" href="index.html"><svg aria-hidden="true" viewBox="0 0 54 33"><path fill="currentColor" d="M1 30 18 2h10L11 30Zm15 0L33 2l18 28H40l-7-12-7 12Z"/><path fill="var(--SeatA1)" d="M0 30 3 25h10l-3 5Z"/></svg>ATLAS</a>
<nav><a href="index.html">总览</a><a href="Atlas-Batch4-3D.html">三维</a><a href="index.html#motion">动作片</a><a href="Atlas-URP.html">实机原帧</a></nav>
<span class="number">04　/　{REV}</span></div></header><main class="wrap">{main}</main>
<footer class="wrap"><small>ATLAS　/　122　 ·　{REV}</small><a href="#top">回到顶部 ↑</a></footer></body></html>'''
def gallery():
    field=GALLERY/'URP'
    meta=(field/'record.txt').read_text(encoding='utf8')
    assert REV in meta and meta.strip().endswith('COMPLETE')
    groups=[
        ('原生镜头与完整取景','默认镜头只平移对中，保持 16∶9、40° 视场角及原有距离。配对画面保持同一方位，单独拉远展示相机。两种原生距离都会裁切车体。',[
            ('near-raw','55° 近景 · 原生距离'),('near-fit','55° 近景 · 完整取景'),
            ('tactical-raw','65° 战术 · 原生距离'),('tactical-fit','65° 战术 · 完整取景')]),
        ('三档网格','同角度查看车体、主炮、侧置双联机炮和顶盖。战术档保留轮廓与机械枢轴，使用整条简化履带。',[
            ('Lod0','近景　58,307 三角面'),('Lod1','中景　13,299 三角面'),('Lod2','战术　2,902 三角面')]),
        ('同屏与机械细节','选取不同席位和公用色。机炮图为局部特写，其余为完整取景。',[
            ('lineup','111、115、122 和 108 同屏'),('side','侧面履带与 B1 席位色'),
            ('top','俯视与公用色'),('twin','双联装 · 机炮侧轴与护罩'),
            ('assembly','顶盖打开和装配横梁'),('hangar','机械臂收回，坡道放下')]),
        ('七车出舱','每种车辆记录 161 个中心线位置，在相邻位置之间加密取样，对照三档母厂网格复核坡道接触。下列余量来自 Windows 预览的近景网格，数值为世界单位。',[]),
        ('封舱与海床剖面','收炮封舱后实测车高 5.72。剖面以专门的正交相机和刻度标出水面、海床，车体按水深贴底放置。',[
            ('sealed','收炮、关闭顶盖与尾门'),('depth-6','水深 6 · 车顶低于水面 0.28'),
            ('depth-8','水深 8 · 车顶低于水面 2.28'),('depth-14','水深 14 · 车顶低于水面 8.28')])]
    names={111:'轻型坦克',113:'地面侦察车',123:'轻型机动火炮',124:'轻型防空车',102:'主战坦克',115:'机动火炮',116:'自行防空系统'}
    for k,t in names.items():
        top,side=re.search(rf'PATH {k} stations=161 top=(\S+) side=(\S+)',meta).groups()
        groups[3][2].append((f'launch-{k}',f'{k} {t}　·　侧边 {float(side):.3f}　顶部 {float(top):.3f}'))
    assert {f'122-{n}.png' for _,_,entries in groups for n,_ in entries}=={p.name for p in field.glob('*.png')}
    lead='''<section class="intro"><small>02　/　WINDOWS · UNITY URP</small><h1>巨像实机原帧</h1>
    <p>独立 Windows 构建，PC_RPAsset，Direct3D 12。24 张 2560 × 1440 原图可点开查看。对局时钟固定在第 0 帧，所有动作由预览输入驱动。</p>
    <div class="actions"><a class="strong" href="Atlas-Batch4-3D.html">查看三维</a><a href="URP/record.txt">查看取景数据 ↗</a></div></section>'''
    page=lead
    for i,(title,caption,entries) in enumerate(groups,1):
        page+=f'<section id="group{i}"><h2>{title}</h2><p>{caption}</p><div class="grid '+('three' if i==2 else '')+'">'
        page+=''.join(plate('URP/122-'+key,q) for key,q in entries)+'</div></section>'
    (GALLERY/'Atlas-URP.html').write_text(doc('Windows URP 原帧',page),encoding='utf8')
    cover=f'''<section class="hero"><a class="picture" href="{CSV}-hero.png"><img src="{CSV}-hero.png" alt="122 巨像精修版，前方三分之四视角"></a>
    <div class="heroText"><small>122　/　COLOSSUS</small><h1>巨像</h1><h3>实验级移动工厂</h3><p>四座三联装主炮分守四角。左右各一座双联机炮，位于同侧前后主炮之间，沿用 124 的细炮管和白色护罩。</p>
    <div class="actions"><a class="strong" href="Atlas-Batch4-3D.html">旋转查看 ↗</a><a href="#motion">播放动作片</a></div>
    <div class="facts"><span>车长<b>14.12</b></span><span>车宽<b>8.57</b></span><span>车高<b>5.72</b></span></div></div></section>
    <section class="compare"><small>01　/　PROFILE</small><h2>同机位看车身比例</h2>
    <p>保持原宽，前后履带中心距从 5.72 增至 8.40。每组履带从 38 节增至 44 节，负重轮从 7 只增至 9 只。尺寸按静止姿态的世界单位记录。</p>
    <div class="grid">
    {plate('122-v02-p01-side','v02　·　长 10.65　　宽 8.57　　高 8.00')}
    {plate(CSV+'-side','v03　·　长 14.12　　宽 8.57　　高 5.72')}
    </div><div class="actions"><a href="Atlas-Batch4-3D.html#camera=side">按 V 切换两版侧视 ↗</a>
    <a href="122-v02-p01-plan.png">旧版俯视</a><a href="{CSV}-plan.png">修订版俯视</a></div></section>
    <section id="motion"><small>02　/　MOTION</small><h2>从行进到水下贴底</h2>
    <p>32 秒无声短片，来自 Windows 独立预览。可直接跳到各段，最后一段用剖面展示完全没入水中的姿态。</p>
    <video controls preload="metadata" playsinline poster="URP/122-Lod0.png" src="Atlas-122-{REV}.mp4"></video>
    <div class="chapters">'''
    for t,label in [(0,'行进'),(135,'转向'),(225,'防空'),(313,'装配'),(415,'115 出舱'),(607,'收舱'),(709,'收炮'),(810,'跨海剖面')]:
        cover+=f'<button data-t="{t}"><span>{t/30:04.1f}s</span> {label}</button>'
    cover+='''</div><script>
    const v=document.querySelector("video");
    for (const el of document.querySelectorAll('[data-t]')) el.onclick=()=>{v.currentTime=Number(el.dataset.t)/30;v.play().catch(()=>{})};
    </script></section>'''
    cover+=f'''<section><small>03　/　MECHANISMS</small><h2>炮架、尾舱与总装</h2>
    <div class="grid">
    {plate(CSV+'-aa','侧置双联机炮　·　两根炮管独立后坐')}
    {plate(CSV+'-assembly','按原比例链接 111、115、124、122 和 108')}
    {plate(CSV+'-exit','尾舱开启　·　115 驶离坡道')}
    {plate(CSV+'-shut','封舱　·　压低炮管并关闭顶盖')}
    </div><div class="actions"><a href="Atlas-Batch4-3D.html#mode=exit">试七车出舱 ↗</a><a href="Atlas-Batch4-3D.html#mode=dive">切换水深 ↗</a></div></section>
    <section><small>04　/　UNITY URP</small><h2>战场中的取景</h2><p>现有 55° 近景和 65° 战术预设均有裁切。保留原生画面，另拍完整取景以备下一轮比例讨论。本轮沿用地图、相机默认参数和对局数值。</p>
    <div class="grid">
    {plate('URP/122-near-raw','55° 近景　·　原生距离')}{plate('URP/122-near-fit','55° 近景　·　仅展示镜头拉远')}
    {plate('URP/122-tactical-raw','65° 战术　·　原生距离')}{plate('URP/122-tactical-fit','65° 战术　·　仅展示镜头拉远')}
    </div><div class="actions"><a class="strong" href="Atlas-URP.html">全部 24 张原帧 ↗</a><a href="Atlas-122-{REV}.mp4">单独打开视频</a></div></section>'''
    (GALLERY/'index.html').write_text(doc('移动工厂',cover),encoding='utf8')
if __name__=='__main__':gallery()
