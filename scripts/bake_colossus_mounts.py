"""离线读取实验级巨像的静止预制体，生成以履带底面为原点、单位为米的挂点目录。"""
from pathlib import Path
import hashlib
import re

root = Path(__file__).resolve().parents[1] / "Assets/RtsDemo"
source = (root / "Presentation/Colossus/Resources/UnitArtStudies/122.prefab").read_text(encoding="utf8")
names, transforms = {}, {}
for kind, key, block in re.findall(r"--- !u!(\d+) &(\d+)\n(.*?)(?=--- !u!|\Z)", source, re.S):
    if kind == "1":
        names[key] = re.search(r"m_Name: (.*)", block)[1]
    elif kind == "4":
        transforms[key] = block


def vector(block, field):
    values = re.search(field + r": \{(.*)\}", block)[1]
    return tuple(float(v.split(": ")[1]) for v in values.split(", "))


def position(name):
    key, = [k for k, b in transforms.items() if names[re.search(r"m_GameObject: {fileID: (\d+)", b)[1]] == name]
    xyz = (0, 0, 0)
    while key != "0":
        block = transforms[key]
        if vector(block, "m_LocalRotation") != (0, 0, 0, 1) or vector(block, "m_LocalScale") != (1, 1, 1):
            raise ValueError(f"{name} 的参考姿态含旋转或缩放，需重新核对坐标系")
        xyz = tuple(a + b for a, b in zip(xyz, vector(block, "m_LocalPosition")))
        key = re.search(r"m_Father: {fileID: (\d+)", block)[1]
    return xyz


scale = float(re.search(r"  StudyRadius: (.*)", source)[1])
height = float(re.search(r"  Height: (.*)", source)[1])


def offset(point, origin):
    return "new float3(" + ", ".join(f"{round((a-b)*scale, 6):g}f" for a, b in zip(point, origin)) + ")"


ground = position("Ground")
rows = []
for index, suffix in enumerate(("FL", "FR", "RL", "RR", "AAL", "AAR")):
    aa = index >= 4
    ring = position(suffix if aa else "Ring" + suffix)
    pivot = position("Flak" + suffix[-1] if aa else "Pitch" + suffix)
    # 三联装取中管，双联装取两管中点。俯仰限位与定稿模型一致。
    muzzle = position("Muzzle" + suffix + "2")
    if aa:
        muzzle = tuple((a+b)/2 for a, b in zip(muzzle, position("Muzzle" + suffix + "1")))
    limits = "0, 65" if aa else "-3, 17"
    rows.append(f"            {index} => new({offset(ring, ground)}, {offset(pivot, ring)}, {offset(muzzle, pivot)}, {limits}),")

output = f"""// 由 scripts/bake_colossus_mounts.py 离线生成。预制体 SHA-256 {hashlib.sha256(source.encode()).hexdigest()}
using Unity.Mathematics;

namespace RtsDemo.Units
{{
    public static class ColossusMounts
    {{
        public const float BodyHeight = {height:g}f;
        public const int Count = {len(rows)};
        public static float3 Observation => {offset(position("Crown"), ground)};
        public static float3 HullTarget => {offset(position("Spire"), ground)};

        // 前左、前右、后左、后右、左防空、右防空，与武器目录顺序一致。
        public static UnitMountProfile Get(int index) => index switch
        {{
{chr(10).join(rows)}
            _ => default
        }};
    }}
}}
"""
(root / "Units/ColossusMounts.cs").write_bytes(output.encode())
