"""Read an exported copy, animate a hinge, save/reopen and write a separate FBX."""
import json
import sys

import maya.standalone
from fixture import OUT, NAMES

maya.standalone.initialize(name="python")
try:
    import maya.cmds as c
    import maya.mel as mel

    c.loadPlugin("fbxmaya", quiet=True)
    c.currentUnit(linear="cm", time="ntsc")
    c.upAxis(axis="y")
    c.file((OUT / "Max.fbx").as_posix(), i=True, type="FBX", ignoreVersion=True,
           mergeNamespacesOnClash=False, namespace=":", importTimeRange="keep")
    data = {}
    for name in NAMES:
        data[name] = dict(shape=c.listRelatives(name, shapes=True),
                          origin=c.xform(name, q=True, ws=True, rp=True),
                          bounds=c.exactWorldBoundingBox(name),
                          rotation=c.getAttr(name+".rotate")[0],
                          scale=c.getAttr(name+".scale")[0],
                          uv=c.polyUVSet(name, q=True, allUVSets=True))
    print(data["Gate_0"], data["Bed_0"])
    assert all(len(d["uv"]) == 2 for d in data.values())
    c.playbackOptions(minTime=0, maxTime=30, animationStartTime=0, animationEndTime=30)
    # Bake incoming conversion into the mesh before keying the local hinge.
    for name in NAMES:
        c.makeIdentity(name, apply=True, rotate=True, scale=True, normal=0)
        if name.startswith("Gate_"):
            for frame, angle in [(0, 0), (15, -75), (30, 0)]:
                c.setKeyframe(name, attribute="rotateX", t=frame, value=angle,
                              inTangentType="linear", outTangentType="linear")
    c.currentTime(0)
    native = (OUT / "MaxMaya.ma").as_posix()
    c.file(rename=native)
    c.file(save=True, type="mayaAscii", force=True)
    c.file(native, open=True, force=True)
    angles = [c.getAttr("Gate_0.rotateX", time=i) for i in range(31)]
    assert max(abs(angle + 5 * min(i, 30-i)) for i, angle in enumerate(angles)) < .0001
    c.select(NAMES, replace=True)
    mel.eval("FBXResetExport; FBXExportUpAxis y; FBXExportBakeComplexAnimation -v true;"
             "FBXExportBakeComplexStart -v 0; FBXExportBakeComplexEnd -v 30;"
             "FBXExportCameras -v false; FBXExportLights -v false; FBXExportInputConnections -v false;")
    mel.eval(f'FBXExport -f "{(OUT / "MaxMaya.fbx").as_posix()}" -s;')
    (OUT / "MaxMaya.json").write_text(json.dumps(dict(
        api=c.about(apiVersion=True), python=sys.version.split()[0], fbx=c.pluginInfo("fbxmaya", q=True, version=True),
        units=c.currentUnit(query=True, linear=True), nodes=data, angles=angles
    ), indent=2), encoding="utf8")
finally:
    maya.standalone.uninitialize()
