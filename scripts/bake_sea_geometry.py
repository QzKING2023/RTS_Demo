"""按舰艇水线或潜艇轴线烘焙。原通行吃水包含安全余量，不能用美术龙骨替换。"""
import hashlib
import math
import re

from unit_geometry import ROOT, Prefab, number, sub, xyz

# 来自 UnitPlacement.Draft。潜艇按整艇高度和 UnitSpace 上下间隙调深。
DRAFT = {114: .4, 117: .6, 119: 1.1, 142: .8, 143: .7, 144: 1}
STAGED = (119, 142, 143, 144)


def gun(base, pivot, outlets):
    return base, pivot, outlets.split()


def twin(base, pivot=None):
    return gun(base, pivot or base+"Pitch", f"{base}.L {base}.R")


def fixed(*names):
    return None, None, names


# 每行对应一个武器槽。齐射炮管取平均，分立炮塔和左右舷入水点按目标位置选最近的一组。
asw = [fixed("ASW.L"), fixed("ASW.R")]
guards = [twin("GuardL"), twin("GuardR")]
SLOTS = {
    104: [[fixed(*(f"Tube.{s}.{j}" for s in "LR" for j in (1, 2)))]],
    114: [asw, [gun("Main", "Slide", "Muzzle")], [twin("AA", "AAElev")]],
    117: [asw, [gun("Main", "MainPitch", "Main.Muzzle.1 Main.Muzzle.2")], [twin("AA")]],
    119: [[gun("Mount"+p, "Mount"+p+"Pitch", f"{p}.Muzzle.1 {p}.Muzzle.2 {p}.Muzzle.3")
           for p in "ABY"], guards],
    120: [[fixed(*(f"Tube.{s}.{j}" for s in "LR" for j in (1, 2, 3)))]],
    142: [asw, [gun(p, p+"Pitch", f"{p}.Muzzle.1 {p}.Muzzle.2") for p in ("Fore", "Upper")],
          guards, [fixed(*(f"VLS.{s}{j}" for j in (1, 2, 3))) for s in "LR"]],
    143: [[twin("PointFore")]],
    144: [[twin("PointFore"), twin("PointAft")],
          [fixed(*(f"Support.{s}.{j}" for j in range(3))) for s in (-1, 1)]],
}


def bake():
    source = (ROOT / "Units/DefaultUnitCatalog.asset").read_text(encoding="utf8")
    rows, mounts, drafts, counts = [], [], [], []
    digest = hashlib.sha256()
    for unit, slots in SLOTS.items():
        entry = source.split(f"  UnitId: {unit}\n")[1].split("--- !u!")[0]
        height = float(re.search(r"    BodyHeight: (.*)", entry)[1])
        radius = float(re.search(r"    ChassisRadius: (.*)", entry)[1])
        model = Prefab(unit, radius, vessel=True)
        digest.update(model.digest.encode())
        digest.update(model.file.read_bytes())
        submersible = unit not in DRAFT
        datum = height/2 if submersible else DRAFT[unit]
        if not submersible:
            drafts.append(f"            {unit} => {number(datum)},")
        anchor = model.mean("Axis" if submersible else "Waterline")
        if model.scale != radius or anchor != model.mean("Hull"):
            raise ValueError(unit)

        def point(*names):
            return sub(model.mean(*names), (anchor[0], anchor[1]-datum, anchor[2]))

        # 以轴线为中心，包住不对称的甲板和前后端。按原有 5 厘米档向外取整。
        def extent(axis, minimum):
            limit = max(minimum, *(abs(x-anchor[axis]) for x in model.bounds("Hull", axis)))
            return number(math.ceil(round(limit, 5)*20)/20)

        width = extent(0, model.beam/2)
        length = extent(2, max(point("Bow")[2], -point("Stern")[2]))
        low = point("Keel")[1]
        center = point("Center")[1]
        eye = point("Lookout" if submersible else "BridgeEye")[1]
        if not -1e-5 <= low < center < eye <= height:
            raise ValueError(unit)
        if submersible and any(abs(a-b) > 1e-5 for a, b in zip(model.bounds("Hull", 1), (0, height))):
            raise ValueError(f"{unit} 整艇高度与净空计算不符")
        if unit == 120:
            strategic = xyz(point("Strategic"))
        targets = xyz((center, eye, (low+datum)/2))
        death = "Staged" if unit in STAGED else "Brief"
        rows.append(f"            {unit} => new({width}, {length}, default, {number(eye)}, "
                    f"{targets}, {len(slots)}, DestructionKind.{death}),")
        modes = re.findall(r"    Waterborne: (\d+)\n    Mode: (\d+)", entry)
        if len(modes) != len(slots):
            raise ValueError(unit)
        for index, group in enumerate(slots):
            counts.append(f"            ({unit}, {index}) => {len(group)},")
            for variant, (base, pivot, outlets) in enumerate(group):
                end = point(*outlets)
                water, mode = modes[index]
                if (water == "1") != (end[1] < datum) or (base is None) != (water == "1" or mode == "2"):
                    raise ValueError((unit, index))
                if base is None:
                    args = f"{xyz(end)}, default, default, 0, 0"
                else:
                    ring = point(base)
                    joint = point(pivot)
                    # 向后安装的炮管转到局部 +Z，保留实际耳轴前伸量和炮长。
                    sign = 1 if end[2] > joint[2] else -1
                    offset = sub(joint, ring)
                    barrel = sub(end, joint)
                    if abs(barrel[0])+abs(barrel[1])+abs(offset[0]) > 1e-5:
                        raise ValueError(base)
                    args = f"{xyz(ring)}, {xyz((0, offset[1], sign*offset[2]))}, " \
                           f"{xyz((0, 0, sign*barrel[2]))}, -90, 90"
                mounts.append(f"            ({unit}, {index}, {variant}) => new({args}),")
    result = """// 由 scripts/bake_sea_geometry.py 生成。预制体与 FBX 的合并 SHA-256 """ + digest.hexdigest() + """
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        public static float3 NuclearHatch => """ + strategic + """;

        public static float Draft(ushort id) => id switch
        {
""" + "\n".join(drafts) + """
            _ => 0
        };

        static UnitGeometry Sea(ushort id) => id switch
        {
""" + "\n".join(rows) + """
            _ => default
        };

        public static int SeaMountCount(ushort id, int index) => (id, index) switch
        {
""" + "\n".join(counts) + """
            _ => 0
        };

        public static UnitMountProfile SeaMount(ushort id, int index, int variant) => (id, index, variant) switch
        {
""" + "\n".join(mounts) + """
            _ => default
        };
    }
}
"""
    (ROOT / "Units/UnitGeometryCatalog.Sea.cs").write_bytes(result.encode())


if __name__ == "__main__":
    bake()
