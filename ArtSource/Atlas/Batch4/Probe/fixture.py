"""Mechanical coupon only. Native authoring space is right-handed Z-up, nose -Y."""
from pathlib import Path
from hashlib import sha256
import json
import os

OUT = Path(os.environ["RTS_PROBE"])
NAMES = [f"{part}_{level}" for part in ("Bed", "Gate") for level in range(3)]
ORIGINS = {"Bed": (0, 0, 0), "Gate": (0, .76, -.84)}
STRETCH = 1.24 / 1.12


def geometry(name):
    """Three different tessellations. UV0 is just a channel witness, UV1 is the Atlas finish."""
    part, level = name.split("_")
    vertices, triangles, swatches = [], [], []

    def slab(w, y0, y1, z0, z1, cut, slot, offset=0):
        start = len(vertices)
        x = w / 2
        border = [(-x, z0), (x, z0)]
        if cut:
            border += [(x, z1-cut), (x-cut, z1), (cut-x, z1), (-x, z1-cut)]
        else:
            border += [(x, z1), (-x, z1)]
        n = len(border)
        for y in (y0, y1):
            vertices.extend((u+offset, y, v) for u, v in border)
        faces = []
        for j in range(1, n-1):
            faces.extend([(0, j, j+1), (n, n+j+1, n+j)])
        for j in range(n):
            k = (j+1) % n
            faces.extend([(j, j+n, k+n), (j, k+n, k)])
        triangles.extend(tuple(start+i for i in face) for face in faces)
        swatches.extend([((slot+.5)/16, float(level == "0"))]*len(faces))

    bevel = .035 if level != "2" else 0
    if part == "Bed":
        slab(1.8, -.7, .7, -1, -.84, bevel, 2)
        if level == "0":
            slab(.68, -.66, -.57, -.84, -.80, .015, 10, .21)
    else:
        slab(1.12, -.04, .04, 0, .72, bevel, 7)
        if level == "0":
            slab(.86, .04, .06, .29, .39, .015, 4)
    return vertices, triangles, swatches


def signature(points):
    p = sorted(tuple(round(c * 100000) for c in v) for v in points)
    return sha256(json.dumps(p).encode()).hexdigest()


def check(collect, version):
    result = {}
    for name in NAMES:
        vertices, _, _ = geometry(name)
        if version == 2 and name.startswith("Gate_"):
            vertices = [(x*STRETCH, y, z) for x, y, z in vertices]
        points = collect(name)
        assert signature(points) == signature(vertices), (name, points[:3])
        result[name] = signature(points)
    return result


def report(tool, first, second, **info):
    changed = [key for key in NAMES if first[key] != second[key]]
    assert changed == NAMES[3:]
    (OUT / (tool + ".json")).write_text(json.dumps(dict(
        tool=tool, changed=changed, v1=first, v2=second, **info
    ), indent=2), encoding="utf8")
