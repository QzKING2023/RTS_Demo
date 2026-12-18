"""Run in a fresh 3dsmaxbatch process only."""
import os
import sys
from pymxs import runtime as rt
sys.path.insert(0, os.environ["RTS_PROBE_SOURCE"])
from fixture import NAMES, ORIGINS, OUT, STRETCH, check, geometry, report


def build(name):
    pts, faces, slots = geometry(name)
    obj = rt.mesh(vertices=[rt.point3(*(100*x for x in v)) for v in pts],
                  faces=[rt.point3(*(i+1 for i in face)) for face in faces])
    obj.name = name
    obj.pos = rt.point3(*(100*x for x in ORIGINS[name.split("_")[0]]))
    rt.meshop.setNumMaps(obj, 3)
    for channel in (1, 2):
        op = rt.meshop
        op.setMapSupport(obj, channel, True)
        op.setNumMapVerts(obj, channel, len(faces)*3)
        for i, slot in enumerate(slots):
            for j, witness in enumerate(((0, 0), (1, 0), (0, 1))):
                u, v = slot if channel == 2 else witness
                op.setMapVert(obj, channel, 3*i+j+1, rt.point3(u, v, 0))
            op.setMapFace(obj, channel, i+1, rt.point3(3*i+1, 3*i+2, 3*i+3))
    rt.update(obj)


def points(name):
    obj = rt.getNodeByName(name)
    origin = obj.pos
    return [tuple((v[j]-origin[j])/100 for j in range(3))
            for v in (rt.getVert(obj, i+1) for i in range(rt.getNumVerts(obj)))]


def save_reopen(version):
    path = str(OUT / f"Max-v0{version}.max")
    assert rt.saveMaxFile(path, quiet=True)
    assert rt.loadMaxFile(path, quiet=True)
    return check(points, version)


def prepare_export(axis):
    rt.FBXExporterSetParam("ResetExport")
    for key, value in (("Animation", False), ("Cameras", False), ("Lights", False),
                       ("SmoothingGroups", True), ("UpAxis", axis), ("ConvertUnit", "cm")):
        rt.FBXExporterSetParam(key, value)
    rt.select([rt.getNodeByName(n) for n in NAMES])


assert not len(rt.objects), "Use an empty batch instance"
rt.units.SystemType = rt.name("centimeters")
rt.units.SystemScale = 1.0
for key in NAMES:
    build(key)
first = save_reopen(1)
for key in NAMES[3:]:
    obj = rt.getNodeByName(key)
    for i in range(1, rt.getNumVerts(obj)+1):
        p = rt.getVert(obj, i)
        p.x *= STRETCH
        rt.setVert(obj, i, p)
    rt.update(obj)
second = save_reopen(2)
rt.pluginManager.loadClass(rt.FBXEXP)
prepare_export("Y")
assert rt.exportFile(str(OUT / "Max.fbx"), rt.name("noPrompt"), selectedOnly=True, using=rt.FBXEXP)
prepare_export("Z")
assert rt.exportFile(str(OUT / "MaxZ.fbx"), rt.name("noPrompt"), selectedOnly=True, using=rt.FBXEXP)
# Change the local basis only in this disposable export scene, after saving the source.
# The node rotation cancels the FBX exporter's implicit Z-up to Y-up transform.
assert rt.loadMaxFile(str(OUT / "Max-v02.max"), quiet=True)
for key in NAMES:
    obj = rt.getNodeByName(key)
    origin = obj.pos
    for i in range(1, rt.getNumVerts(obj)+1):
        p = rt.getVert(obj, i) - origin
        rt.setVert(obj, i, origin + rt.point3(p.x, p.z, -p.y))
    obj.transform = rt.matrix3(rt.point3(1,0,0), rt.point3(0,0,1), rt.point3(0,-1,0), origin)
    rt.update(obj)
prepare_export("Y")
assert rt.exportFile(str(OUT / "MaxBaked.fbx"), rt.name("noPrompt"), selectedOnly=True, using=rt.FBXEXP)
report("Max", first, second, version=str(rt.maxVersion()), units=str(rt.units.SystemType),
       fbx=str(rt.FBXExporterGetParam("FileVersion")), python=sys.version.split()[0])
