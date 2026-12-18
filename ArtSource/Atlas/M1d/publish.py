"""Build the local stills index and small review images from validated renders. No archive."""
import argparse
import json
from pathlib import Path
import re
from shutil import copyfile
import struct
import subprocess
import sys
sys.dont_write_bytecode = True
from catalog import BUILDS, DOC, OUT, FOLDER, IDS, MODEL, GROUPS, SIZES, family, title
from layouts import PLANS

DEST = BUILDS / "Gallery"
NOTES = {
    "site": "前排 T2，后排 T3。左起长程火炮、双井、导弹防御、护盾发生器。格角按统一尺度标出。",
    "base": "以 175 核心、108 母厂、171 电厂、147 地面塔和两辆车为参照。母厂前方两排没有建筑。",
    "scale": "左侧 147 和中间 160 均占三格见方，右侧 161 占五格见方。留意上部斜线和肩部高度。",
    "arc": "160 用一层斜肩，161 的高肩向后抬起。侧转图能看清两侧装甲和中间的留白。",
    "vault": "162 的八角盖带有双箭纹。163 用更宽的圆盖和三瓣标记。切换运行、停机查看开合。",
    "sentinel": "164 的两块侧板留出中缝，165 用三面支架围住高柱。停机时中柱收回，席位色保留。",
    "halo": "可透视的斜环抬离底座。166 留有简洁的开口，167 的外圈加宽，前部盾徽标明职能。",
    "power": "左起是 156 雷达、167 护盾和 171 电厂。看斜环、横盘和厚实体在同一格宽下的差异。",
}

def dimensions(file):
    with file.open("rb") as png:
        assert png.read(8) == b"\x89PNG\r\n\x1a\n", file
        png.seek(16)
        return struct.unpack(">II", png.read(8))

def jpeg(source, dest, width, quality=2):
    subprocess.run(["ffmpeg", "-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-i", source,
                    "-vf", f"scale={width}:-1:flags=lanczos", "-q:v", str(quality), dest], check=True)
    assert dest.stat().st_size > 1000, dest

def comparison(name, shots):
    """Lay out pairs of Windows captures at the same pixel scale, without cropping."""
    args = ["ffmpeg","-nostdin","-hide_banner","-loglevel","error","-y"]
    width, height = 896, 504
    filters = []
    for i, shot in enumerate(shots):
        args += ["-i", DEST/"urp"/(shot+".png")]
        filters.append(f"[{i}:v]scale={width}:{height}:flags=lanczos[a{i}]")
    inputs = "".join(f"[a{i}]" for i in range(len(shots)))
    positions = "|".join(f"{i%2*(width+6)}_{i//2*(height+6)}" for i in range(len(shots)))
    filters.append(f"{inputs}xstack=inputs={len(shots)}:layout={positions}:fill=0x152233[out]")
    subprocess.run(args+["-filter_complex",";".join(filters),"-map","[out]","-frames:v","1",
                         "-q:v","2",DOC/(name+".jpg")], check=True)

def native(directory, standard):
    record = (directory / "record.txt").read_text(encoding="utf-8-sig").splitlines()
    size = (1920, 1440) if standard else (2560, 1440)
    suffix = "-43" if standard else ""
    assert f"{size[0]}x{size[1]}" in record[0] and record[-1]=="COMPLETE"
    shots = {}
    for row in record[1:-1]:
        if row.startswith("WIDE "): continue
        name = row.split()[0]
        assert name not in shots and " tick=0 " in row and " fov=40.0 " in row, row
        if name.endswith("-raw"):
            assert "mode=native" in row and "margin=-" in row
        else:
            assert float(row.split("margin=")[1].split()[0]) >= .018, row
        if name.endswith("-tactical"):
            assert "Lod2" in row and "pitch=65.00" in row and "mode=native" in row
        if "-near" in name or "-profile" in name:
            assert "Lod0" in row and "pitch=55.00" in row
            assert ("mode=framed" in row) == name.endswith("-fit")
        shots[name] = row
    assert len(shots) == (30 if standard else 34), directory
    selected = ["arc-near", "arc-profile", "161-near", "161-profile"] if standard else list(shots)
    rows = [record[0]]
    for name in selected:
        file = directory / (name+".png")
        assert dimensions(file)==size, file
        label = name+suffix
        rows.append(label+" "+shots[name].split(" ",1)[1])
        copyfile(file, DEST / "urp" / (label+".png"))
        jpeg(file,DOC/("urp-"+label+".jpg"),1280)
        if label in ("arc-tactical", "vault-near", "sentinel-near", "halo-near"):
            jpeg(file, DEST / "thumb" / ("urp-"+label+".jpg"), 320, 4)
    rows.append("COMPLETE")
    log = "native"+suffix+".txt"
    (DOC/log).write_text("\n".join(rows)+"\n", encoding="utf-8", newline="\n")
    copyfile(DOC/log,DEST/log)
    print("Windows", size, len(selected), "frames")
    return record[0].split(" | ")[2]

def details():
    rows = (DOC / "clearance.txt").read_text(encoding="utf-8").splitlines()
    products = []
    for code in IDS:
        row = next(r for r in rows if r.startswith("PASS "+str(code)+" "))
        fields = re.fullmatch(r"PASS (\d+) (\w+) triangles (\d+) (\d+) (\d+) parts (\d+) sockets (\d+) .*",row)
        assert fields and fields[2] == MODEL[code],code
        products.append(dict(id=str(code), title=title(code), cells=SIZES[code], parts=int(fields[6]),
                             ports=int(fields[7]), tri=[int(fields[i]) for i in range(3,6)],
                             note=NOTES[GROUPS[family(code)]]))
    copyfile(DOC/"clearance.txt",DEST/"clearance.txt")
    return dict(products=products,groups=GROUPS,plans=[(key, plan["label"], NOTES[key]) for key,plan in PLANS.items()])

def studio():
    shots = {k:OUT/"Site"/(k+".png") for k in [*PLANS,"site-plan","base-plan"]}
    shots.update({str(i):OUT/MODEL[i]/"hero.png" for i in IDS})
    for name,file in shots.items():
        w,h = dimensions(file)
        single = name.isnumeric()
        assert ((w,h)==(2400,1800) if single else w>=3000), file
        jpeg(file, DEST/"art"/(name+".jpg"), w)
        jpeg(file, DOC/(name+".jpg"), 1600 if single else 2160)
        if not name.endswith("-plan"):
            jpeg(file, DEST/"thumb"/("art-"+name+".jpg"),320,4)
    print("Blender",len(shots),"stills")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--wide",type=Path,default=OUT/"Field2")
    parser.add_argument("--standard",type=Path,default=OUT/"Field43")
    parser.add_argument("--template",action="store_true",help="Reuse generated images")
    cli = parser.parse_args()
    for dest in (DOC,DEST/"art",DEST/"urp",DEST/"thumb"):
        dest.mkdir(exist_ok=True,parents=True)
    data = details()
    if not cli.template:
        first = native(cli.wide,False)
        second = native(cli.standard,True)
        assert first == second, "Use both captures from one build"
        comparison("states",[k+"-"+state for k in GROUPS for state in ("active","off")])
        comparison("tactical",[k+"-tactical" for k in GROUPS])
        studio()
    for sheet in ("states.jpg", "tactical.jpg"):
        copyfile(DOC / sheet, DEST / sheet)
    template = (FOLDER/"gallery.html").read_text(encoding="utf-8")
    assert template.count("/*REVIEW_DATA*/") == 1
    rendered = template.replace("/*REVIEW_DATA*/",json.dumps(data,ensure_ascii=False,separators=(",",":")))
    (DEST/"index.html").write_text(rendered,encoding="utf-8")
    print("Local review",DEST/"index.html")
