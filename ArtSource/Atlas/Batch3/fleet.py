"""Offline viewer for shipped FBX, the three detail levels and approved Arachne snapshots."""
import json,copy,gzip,base64
from review import model,read,WORK,HERE,OUT,ROOT,sha,color,dump
from flight import references,web
def build():
    meta=read(WORK/'fleet.json')
    accepted=read(HERE/'decisions.json')
    units=[]
    for uid,choice in accepted['modeling'].items():
        version=accepted['design'][uid]['version']
        asset=model(HERE/'Design'/uid/version)
        asset['confirmed']=False
        data=meta[uid]
        assert data['version']==choice
        dest=ROOT/'Assets/RtsDemo/Presentation'/asset['spec']['name']
        for f,k in [(asset['spec']['name']+'.fbx','fbx'),(asset['spec']['name']+'AO.png','ao')]:
            assert sha(dest/f)==data[k]
        ship={k:copy.deepcopy(v) for k,v in asset.items() if k!='meshes'}
        ship['spec']['version']=choice
        ship.update(delivery=data,meshes=[],confirmed=True,swatches=web()[0]['pigments'])
        units.extend((ship,asset))
    units[0]['aircraft']=references()
    payload=base64.b64encode(gzip.compress(json.dumps(units,ensure_ascii=False,separators=(',',':')).encode(),mtime=0)).decode()
    vendor=ROOT/'prototype/strategic-zoom/vendor'
    license=(vendor/'THREE-LICENSE.txt').read_text(encoding='utf8')
    lib=(vendor/'three.min.js').read_text(encoding='utf8')
    meshes=base64.b64encode((WORK/'fleet.bin.gz').read_bytes()).decode()
    module=(HERE/'fleet.js').read_text(encoding='utf8').replace('FBX_STREAM',meshes)
    page=(HERE/'gallery.html').read_text(encoding='utf8')
    def change(a,b):
        nonlocal page
        assert a in page,a
        page=page.replace(a,b)
    change('舰艇造型审阅','八舰定稿')
    change('正在读取原稿','正在载入交付网格')
    change('独立造型预览　·　水面与灯光只供比例判断','交付 FBX 预览')
    change('ARACHNE &nbsp; / &nbsp; 0.3.2','<a id="evidence" target="_blank" href="Atlas-URP.html">Unity 实机对照 ↗</a>')
    change('</style>','''nav button span:last-child{font-size:11px}nav button{padding-left:6px;padding-right:6px;gap:6px}
header a{text-decoration:none;color:var(--a);letter-spacing:.02em}
.tools{gap:6px;flex-wrap:wrap}.tools .row{gap:4px;flex-wrap:wrap}.tools button,.tools select{padding:6px 10px}
#head{max-width:92%}#serial{max-width:100%;font-size:12px;line-height:1.45}
@media(max-width:1050px){.tools{padding:6px 9px}.panel{padding:7px 12px;gap:8px}#serial{max-width:100%;font-size:10px}}
@media(max-width:690px){.tools .row{flex-wrap:nowrap}.tools{overflow:auto}.panel{font-size:12px}#serial{max-height:19px;overflow:hidden}}
</style>''')
    change('单位为世界单位，尺寸取自原稿外包范围','尺寸沿用确认稿　·　按 V 对照精修前后')
    change('所有舰艇沿用原稿尺寸。','舰艇按确认尺寸显示。')
    change('SEAT_B',color('SeatB1'))
    change('/*THREE*/','/*'+license+'*/\n'+lib)
    change('/*SHIPS*/',(HERE/'scene.js').read_text(encoding='utf8').replace('DATA_GZ',payload)+'\n'+module)
    dest=OUT/'Gallery'/'Atlas-Fleet-3D.html'
    dest.write_text(page,encoding='utf8',newline='\n')
    dump(dest.with_suffix('.json'),dict(page=dest.name,sha256=sha(dest),units={
        i:{k:v for k,v in m.items() if k not in ('mapStart','lods','offset')} for i,m in meta.items()}))
    print(dest.name,len(page),sha(dest))
if __name__=='__main__':build()
