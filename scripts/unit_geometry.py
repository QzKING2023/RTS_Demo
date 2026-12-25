"""只在离线烘焙时读取 Unity 文本预制体和 Blender 导出的二进制 FBX。"""
import hashlib
from pathlib import Path
import re
import struct
import zlib

ROOT = Path(__file__).resolve().parents[1] / "Assets/RtsDemo"


def mesh_bounds(path):
    # Blender 的 Geometry 属性依次为对象标识、名称和类型，只解包局部顶点。
    data = path.read_bytes()
    if not data.startswith(b"Kaydara FBX Binary"):
        raise ValueError(path)
    header = struct.Struct("<QQQB" if struct.unpack_from("<I", data, 23)[0] >= 7500 else "<IIIB")

    def nodes(i, end):
        while i < end - header.size:
            nxt, _, length, size = header.unpack_from(data, i)
            if not nxt:
                break
            i += header.size
            yield data[i:i+size], i+size, i+size+length, nxt
            i = nxt

    result = {}
    for key, _, start, end in nodes(27, len(data)):
        if key != b"Objects":
            continue
        for kind, i, a, b in nodes(start, end):
            if kind != b"Geometry":
                continue
            if data[i:i+1] != b"L" or data[i+9:i+10] != b"S":
                raise ValueError(f"{path} 的几何属性格式已改变")
            name = data[i+14:a].split(b"\0")[0].decode()
            if not re.search(r"_0(?:\.\d+)?$", name):
                continue
            part = name.rsplit("_0", 1)[0]
            for tag, j, _, _ in nodes(a, b):
                if tag != b"Vertices":
                    continue
                count, encoding, size = struct.unpack_from("<III", data, j+1)
                if data[j:j+1] != b"d" or encoding not in (0, 1) or part in result:
                    raise ValueError(name)
                raw = data[j+13:j+13+size]
                v = struct.unpack(f"<{count}d", zlib.decompress(raw) if encoding else raw)
                result[part] = [(min(v[t::3]), max(v[t::3])) for t in range(3)]
    return result


def vector(block, field):
    values = re.search(field + r": \{(.*)\}", block)[1]
    return tuple(float(v.split(": ")[1]) for v in values.split(", "))


def sub(a, b):
    return tuple(x-y for x, y in zip(a, b))


def number(value):
    return f"{round(value, 6):.9g}f"


def xyz(v):
    return "new float3(" + ", ".join(map(number, v)) + ")"


class Prefab:
    def __init__(self, unit, scale, *, vessel=False):
        path, = (ROOT / "Presentation").glob(f"*/Resources/*/{unit}.prefab")
        source = path.read_text(encoding="utf8")
        self.digest = hashlib.sha256(source.encode()).hexdigest()
        self.scale = float(re.search(r"  StudyRadius: (.*)", source)[1]) if "  StudyRadius:" in source else scale
        names, transforms = {}, {}
        for kind, key, block in re.findall(r"--- !u!(\d+) &(-?\d+)\n(.*?)(?=--- !u!|\Z)", source, re.S):
            if kind == "1":
                names[key] = re.search(r"m_Name: (.*)", block)[1]
            elif kind == "4":
                transforms[key] = block
        self.points = {}
        for key, block in transforms.items():
            name = names[re.search(r"m_GameObject: {fileID: (-?\d+)", block)[1]]
            pos = (0, 1, 0)  # 归一化车架原点高出底面一个模型半径
            leaf = key
            while key != "0":
                block = transforms[key]
                # 舰艇的末端发射口可以面向舷侧、舰艉或上方，自身转角不影响原点。
                rotated = vector(block, "m_LocalRotation") != (0, 0, 0, 1)
                if (rotated and not (vessel and leaf == key)) or vector(block, "m_LocalScale") != (1, 1, 1):
                    raise ValueError(f"{path} {name} 含旋转或缩放，请核对坐标系")
                pos = tuple(a+b for a, b in zip(pos, vector(block, "m_LocalPosition")))
                key = re.search(r"m_Father: {fileID: (-?\d+)", block)[1]
            self.points.setdefault(name, []).append(tuple(x*self.scale for x in pos))
        if "Ground" in self.points and self.mean("Ground") != (0, 0, 0):
            raise ValueError(f"{path} 底面已移动")
        self.file, = path.parents[2].glob("*.fbx")
        if vessel:
            self.beam = float(re.search(r"  Beam: (.*)", source)[1])
            datum = (1 + float(re.search(r"  Datum: (.*)", source)[1])) * self.scale
            if abs(self.mean("Hull")[1] - datum) > 1e-5:
                raise ValueError(f"{unit} 船壳原点偏离水线或艇身轴线")

    def mean(self, *names, count=None):
        points = [point for name in names for point in self.points[name]]
        if len(points) != (count or len(names)):
            raise ValueError(names)
        return tuple(sum(axis)/len(axis) for axis in zip(*points))

    def bounds(self, part, axis):
        if not hasattr(self, "meshes"):
            self.meshes = mesh_bounds(self.file)
        return tuple(self.mean(part)[axis] + x*self.scale for x in self.meshes[part][axis])
