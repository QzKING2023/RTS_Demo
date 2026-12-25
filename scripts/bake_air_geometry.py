"""离线烘焙阿特拉斯飞机。飞行中心与 AtlasModelPose.Align 一致，装卸脚点不作为飞行支撑。"""
import hashlib
import re

from unit_geometry import ROOT, Prefab, number, sub, xyz


def bake():
    source = (ROOT / "Units/DefaultUnitCatalog.asset").read_text(encoding="utf8")
    rows, counts, mounts = [], [], []
    digest = hashlib.sha256()
    for entry in source.split("--- !u!"):
        if not all(f"  {tag}\n" in entry for tag in ("Faction: 0", "Domain: 3", "  IsStructure: 0")):
            continue

        def field(name):
            return float(re.search(rf"^ +{name}: (.*)$", entry, re.M)[1])

        unit = int(field("UnitId"))
        radius = field("ChassisRadius")
        height = field("BodyHeight")
        model = Prefab(unit, radius)
        digest.update(model.digest.encode())
        digest.update(model.file.read_bytes())
        center = model.mean("Center")
        if model.scale != radius or center[::2] != (0, 0) or abs(model.mean("Keel")[1]) > 1e-5:
            raise ValueError(f"{unit} 飞行半径、中心或起落基准不符")
        datum = center[1] - height/2

        def at(name):
            return sub(model.mean(name), (0, datum, 0))

        # 受击点限于机身与既有受击体的交集，保留飞行圆盘，不把机翼当作地面底盘。
        low, high = model.bounds("Hull", 1)
        targets = (height/2, min(height, high-datum), max(0, low-datum))
        eye = at("Sight" if "Sight" in model.points else "Center")[1]
        if not (0 <= eye <= height and targets[2] < targets[0] < targets[1]):
            raise ValueError(f"{unit} 观测点或机身高度不符")

        ends = sorted(k for k in model.points if k.startswith(("Muzzle", "Release")))
        prefix = "Release" if ends and field("RequiresPass") else "Muzzle"
        if bool(field("Mode")) != bool(ends) or any(not k.startswith(prefix) for k in ends):
            raise ValueError(f"{unit} 武器与挂点不符")
        r = number(radius)
        rows.append(f"            {unit} => new({r}, {r}, default, {number(eye)}, "
                    f"{xyz(targets)}, {int(bool(ends))}, DestructionKind.Brief),")
        if ends:
            counts.append(f"            {unit} => {len(ends)},")
        for i, name in enumerate(ends):
            point = at(name)
            if not field("HasTurret"):
                args = f"{xyz(point)}, default, default, 0, 0"
            else:
                side = name[len(prefix):]
                ring, pivot = ("Crown", "Pitch") if "Crown" in model.points else ("Mount"+side, "Gimbal"+side)
                base, joint = at(ring), at(pivot)
                barrel = sub(point, joint)
                if barrel[2] <= 0 or abs(barrel[1]) > 1e-5:
                    raise ValueError(f"{unit} 机炮轴线变化")
                # 现有机炮没有额外仰角限制。保留双管的横向偏移。
                args = f"{xyz(base)}, {xyz(sub(joint, base))}, {xyz(barrel)}, -90, 90"
            mounts.append(f"            ({unit}, {i}) => new({args}),")
    if len(rows) != 16 or len(counts) != 12 or len(mounts) != 17:
        raise ValueError("飞机、武器槽或出口数量变化")
    result = """// 由 scripts/bake_air_geometry.py 生成。预制体与 FBX 的合并 SHA-256 """ + digest.hexdigest() + """
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        // 净空沿用 Space，低空跟随坡度沿用 Flight。飞机不使用地面悬挂和舰艇沉没演出。
        static UnitGeometry Air(ushort id) => id switch
        {
""" + "\n".join(rows) + """
            _ => default
        };

        // 同一武器槽可有多个实际出口，射速与伤害仍由原武器决定。
        public static int AirOutletCount(ushort id) => id switch
        {
""" + "\n".join(counts) + """
            _ => 0
        };

        public static UnitMountProfile AirOutlet(ushort id, int outlet) => (id, outlet) switch
        {
""" + "\n".join(mounts) + """
            _ => default
        };
    }
}
"""
    (ROOT / "Units/UnitGeometryCatalog.Air.cs").write_bytes(result.encode())


if __name__ == "__main__":
    bake()
