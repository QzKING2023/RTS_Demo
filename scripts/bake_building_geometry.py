"""按正式建筑子格烘焙地基、主体、代表炮口与发射井。只读取离线资源。"""
import hashlib
import math
import re

from unit_geometry import ROOT, Prefab, mesh_bounds, number, sub, vector, xyz


def bake():
    catalog = (ROOT / "Units/DefaultUnitCatalog.asset").read_text(encoding="utf8")
    refit = ROOT / "Presentation/AtlasRefit"
    library = (refit / "Resources/AtlasRefit.asset").read_text(encoding="utf8")
    digest = hashlib.sha256(library.encode())
    digest.update((refit / "AtlasRefit.fbx").read_bytes())
    sides, rows, mounts, ports = {}, [], [], []
    for entry in catalog.split("--- !u!"):
        if not all(f"  {tag}\n" in entry for tag in ("Faction: 0", "  IsStructure: 1")):
            continue
        unit = int(re.search(r"  UnitId: (.*)", entry)[1])
        height = float(re.search(r"    BodyHeight: (.*)", entry)[1])
        armed = int(re.search(r"    Mode: (.*)", entry)[1]) != 0
        for tier in ((3, 2, 1) if unit in (172, 173) else (1,)):
            key = unit if tier == 1 else f"{unit}-{tier}"
            path, = (ROOT / "Presentation").glob(f"*/Resources/*/{key}.prefab")
            source = path.read_text(encoding="utf8")
            cells = int(re.search(r"  SiteCells: (.*)", source)[1])
            scale = cells * 2 / 3
            model = Prefab(key, scale)
            digest.update(model.digest.encode())
            digest.update(model.file.read_bytes())
            if (sides.setdefault(unit, cells) != cells or model.scale != scale or
                    int(re.search(r"  UnitId: (.*)", source)[1]) != unit or
                    abs(model.bounds("Foundation", 1)[0]) > 1e-5 or
                    any(abs(v) > scale for j in (0, 2) for v in model.bounds("Foundation", j))):
                raise ValueError(f"{key} 地基与占地不符")

            # 排除天线、活动吊臂、炮管和升级附件。核心始终保留舰桥。
            top = "Bridge" if unit == 175 else "Crown" if armed else "Upper"
            low = model.bounds("Upper", 1)[0]
            high = model.bounds(top, 1)[1]
            marine = 151 <= unit <= 153 or 157 <= unit <= 159
            water = -model.mean("Waterline")[1] if marine else None
            if not 0 <= low < min(high, height):
                raise ValueError(f"{key} 主体高度不符")
            guard = f" when tier == {tier}" if tier > 1 else ""
            shift = number(water) if water is not None else "radius * FloatOffset"
            rows.append(f"            {unit}{guard} => Structure(radius, {number(low)}, {number(high)}, "
                        f"{number(height)}, water ? {shift} : 0, {int(armed)}),")

            if armed:
                ring = model.mean("Crown")
                pivot = ring if marine else model.mean("Leaf" if unit < 151 else "Spine")
                # 同一武器槽的成组出口取重心，保留实际炮架和俯仰轴。
                ends = sorted(k for k in model.points if k.startswith(("Accent", "East", "West", "Crest")))
                count = {146: 2, 148: 2, 149: 2, 150: 4, 152: 2, 153: 3}.get(unit, 1)
                point = model.mean(*ends, count=count)
                barrel = sub(point, pivot)
                if barrel[2] <= 0 or abs(barrel[0]) > 1e-5:
                    raise ValueError(key)
                rest = math.degrees(math.atan2(barrel[1], barrel[2]))
                # 鱼雷塔只转向。其余武器保留原有完整俯仰范围，角度相对静止炮管。
                limits = "0, 0" if marine else f"{number(-90-rest)}, {number(90-rest)}"
                mounts.append(f"            {unit} => new({xyz(ring)}, {xyz(sub(pivot, ring))}, {xyz(barrel)}, {limits}),")
            elif unit in (162, 163, 164, 165):
                ports.append(f"            {unit} => {xyz(model.mean('Crest'))},")
            elif unit == 175:
                keep = library.split("  - Name: Keep\n")[1].split("\n  - Name: ")[0]
                if "    - Name: Crest\n" not in keep:
                    raise ValueError("要塞主炮缺少出口")
                ring = tuple(a+b*scale for a, b in zip(model.mean("Upper"), vector(keep, "Origin")))
                barrel = tuple(v*scale for v in vector(keep, "Offset"))
                # 主炮只有水平转台。防空共用一槽，模型未另设炮口，取两侧堡垒上缘的代表点。
                bounds = mesh_bounds(refit / "AtlasRefit.fbx")["Bastion"]
                bastion = library.split("  - Name: Bastion\n")[1]
                aa = tuple(a+(b+(axis[1] if j == 1 else sum(axis)/2))*scale
                           for j, (a, b, axis) in enumerate(zip(model.mean("Upper"), vector(bastion, "Origin"), bounds)))
                fortress = (f"            0 => new({xyz(ring)}, default, {xyz(barrel)}, 0, 0),\n"
                            f"            1 => new({xyz(aa)}, default, default, 0, 0),")

    if len(sides) != 32 or len(rows) != 36 or len(mounts) != 11 or len(ports) != 4:
        raise ValueError("建筑、储仓等级、武器或发射口数量有变")
    groups = [f"            {' or '.join(str(k) for k in sorted(sides) if sides[k] == n)} => {n},"
              for n in sorted(set(sides.values()))]
    output = f"""// 由 scripts/bake_building_geometry.py 生成。预制体、FBX 与改装库 SHA-256 {digest.hexdigest()}
using Unity.Mathematics;

namespace RtsDemo.Units
{{
    public static partial class UnitGeometryCatalog
    {{
        public static int BuildingSide(ushort id) => id switch
        {{
{chr(10).join(groups)}
            _ => 0
        }};

        static UnitGeometry Building(ushort id, int tier, bool water, float radius) => id switch
        {{
{chr(10).join(rows)}
            _ => default
        }};

        static UnitMountProfile BuildingMount(ushort id) => id switch
        {{
{chr(10).join(mounts)}
            _ => default
        }};

        static UnitMountProfile FortressMount(int index) => index switch
        {{
{fortress}
            _ => default
        }};

        // 发射井与反导设施独立于常规炮位。拦截仍按防区进入时刻结算。
        public static float3 StrategicPort(ushort id) => id switch
        {{
{chr(10).join(ports)}
            _ => default
        }};
    }}
}}
"""
    (ROOT / "Units/UnitGeometryCatalog.Buildings.cs").write_text(output, encoding="utf8", newline="\n")


if __name__ == "__main__":
    bake()
