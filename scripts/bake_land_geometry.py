"""重烘陆军。先运行 bake_colossus_mounts.py 更新巨像六炮座，随后运行本脚本。"""
import hashlib
import math
import re

from unit_geometry import ROOT, Prefab, number, sub, xyz

# 按静止模型的炮座、俯仰轴、炮口分组。交替击发取同组均值；弹炮共用炮位，分开烘焙。
WEAPONS = {
    102: ("Crown", ("Spine",), ("Pulse",), 1),
    111: ("Turret", ("Slide",), ("EffectOrigin",), 1),
    115: ("Crown", ("Cradle",), ("Pulse",), 1),
    116: ("Crown", ("Flak",), ("Pulse",), 2),
    118: ("Crown", ("Beam",), ("Pulse",), 1),
    123: ("Yoke", ("Pod",), ("Pulse",), 1),
    124: ("Crown", ("Port", "Starboard"), ("PortLight", "StarboardLight"), 2),
    125: ("Crown", ("East", "West"), ("Pulse",), 2),
    126: ("Crown", ("Cradle",), ("Pulse",), 1),
    127: ("Crown", ("PairL", "PairR"), ("PulseHigh", "PulseLow"), 4),
}
ROCKET = ("Crown", ("PodL", "PodR"), ("RocketHigh", "RocketLow"), 4)


def mount(model, group):
    base, joints, outlets, count = group
    ring, pivot = model.mean(base), model.mean(*joints)
    barrel = sub(model.mean(*outlets, count=count), pivot)
    # 普通模型只给静止姿态与演出行程，未标注机械硬限位。俯角下限取炮口触底，
    # 上限取竖直。按相对静止姿态的转角存储，不能把炮管原有仰角叠加两次。
    rest = math.degrees(math.atan2(barrel[1], barrel[2]))
    depression = math.degrees(math.asin(min(1, pivot[1]/math.hypot(*barrel[1:]))))
    return f"new({xyz(ring)}, {xyz(sub(pivot, ring))}, {xyz(barrel)}, {number(-depression-rest)}, {number(90-rest)})"


def dimensions(unit, model, radius, height):
    # 已核定的长底盘保留向外取整余量，未覆盖的车轮、履带以近景静止网格的投影补齐。
    parts = {111: ("Tracks",), 113: ("Fore", "Aft"), 124: ("Fore", "Middle", "Aft"),
             118: ("BootL", "BootR")}.get(unit, ("Frame",))
    width = max(radius, *(abs(x) for p in parts for x in model.bounds(p, 0)))
    length = max(width, {102: 1, 115: 1.2, 125: 1.25, 126: 1.75}.get(unit, 0),
                 *(abs(z) for p in parts for z in model.bounds(p, 2)))
    # 近圆的轻型底盘沿用圆盘，将实测宽、长两轴的半径平均，避免车轮转向时产生额外阻挡。
    if unit in (106, 111, 113, 123, 124):
        width = length = (width+length)/2
    # 有效结构取车体内部，保持原中心、上部、下部的顺序。排除炮管、机械臂与天线。
    low, high = model.bounds("Body" if unit == 118 else "Hull", 1)
    high = min(high, height)
    center = (low+high)/2
    if unit == 118:
        # 机甲保留涉水时的上部受击高度。中心取腰部旋座，下部取两腿之间的承力框架。
        center = model.mean("Crown")[1]
        low = sum(model.bounds("Frame", 1))/2
        high = min(high, height*.9)
    elif unit in WEAPONS:
        _, joints, _, _ = WEAPONS[unit]
        high = max(high, model.mean(*joints)[1])
    if not 0 < low < center < high <= height:
        raise ValueError(unit)
    eye = model.mean("Eye")[1] if unit == 113 else high
    if unit in (106, 168, 169):
        support = "LandSupport.Floating"
    elif unit == 118:
        support = "LandSupport.Walker"
    else:
        support = f"LandSupport.Tracked({number(min(low, .32*radius))}, {number(.16*radius)})"
    return f"{number(width)}, {number(length)}, {support}, {number(eye)}, {xyz((center, high, low))}"


def bake():
    catalog = (ROOT / "Units/DefaultUnitCatalog.asset").read_text(encoding="utf8")
    rows, mounts = [], []
    digest = hashlib.sha256()
    for unit in sorted([*WEAPONS, 106, 113, 122, 168, 169]):
        entry = catalog.split(f"  UnitId: {unit}\n")[1].split("--- !u!")[0]
        radius = float(re.search(r"    ChassisRadius: (.*)", entry)[1])
        height = float(re.search(r"    BodyHeight: (.*)", entry)[1])
        model = Prefab(unit, radius)
        digest.update(model.digest.encode())
        digest.update(model.file.read_bytes())
        if unit == 122:
            if model.digest not in (ROOT / "Units/ColossusMounts.cs").read_text(encoding="utf8"):
                raise ValueError("请先重烘巨像挂点")
            rows.append("            122 => UnitGeometry.Colossus,")
            continue
        armed = unit in WEAPONS
        if armed != (int(re.search(r"    Mode: (\d+)", entry)[1]) != 0):
            raise ValueError(unit)
        geometry = dimensions(unit, model, radius, height)
        rows.append(f"            {unit} => new({geometry}, {int(armed)}, DestructionKind.Brief),")
        if armed:
            if unit == 127:
                mounts.append(f"            127 when missile => {mount(model, ROCKET)},")
            mounts.append(f"            {unit} => {mount(model, WEAPONS[unit])},")
    result = """// 由 scripts/bake_land_geometry.py 生成。预制体与 FBX 的合并 SHA-256 """ + digest.hexdigest() + """
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        static UnitGeometry Land(ushort id) => id switch
        {
""" + "\n".join(rows) + """
            _ => default
        };

        static UnitMountProfile LandMount(ushort id, bool missile) => id switch
        {
""" + "\n".join(mounts) + """
            _ => default
        };
    }
}
"""
    (ROOT / "Units/UnitGeometryCatalog.Land.cs").write_bytes(result.encode())


if __name__ == "__main__":
    bake()
