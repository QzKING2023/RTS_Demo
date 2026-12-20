"""Repeat the Atlas 122 tool check in a fresh copy, without opening the working project."""
import argparse
import base64
from datetime import datetime, timezone
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
from time import perf_counter

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
LAB = ROOT / "Builds/Atlas122Probe/BlenderLab"
LOCAL_CLI = LAB.parent / "Tools/bin/unity.exe"
ROUTES = ("Blender", "Max", "MaxZ", "MaxMaya", "MaxBaked")
IDS = [111, 113, 123, 124, 102, 115, 116]


def fingerprint(path):
    return sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def run(args):
    stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S-%f")
    out = ROOT / "Builds/Atlas122Probe" / stamp
    out.mkdir(parents=True)
    print(out, flush=True)
    env = dict(os.environ, RTS_PROBE=str(out), RTS_PROBE_SOURCE=str(HERE), PYTHONDONTWRITEBYTECODE="1")
    elapsed = {}

    def launch(label, cmd, extra=None):
        start = perf_counter()
        with (out / (label + ".log")).open("wb") as log, (out / (label + ".err")).open("wb") as err:
            p = subprocess.run(cmd, cwd=out, env={**env, **(extra or {})},
                               stdout=log, stderr=err)
        elapsed[label] = round(perf_counter()-start, 3)
        print(label, p.returncode, elapsed[label], flush=True)
        p.check_returncode()

    # All paths below are under a newly created timestamped directory.
    project = out / "Project"
    for name in ("Assets", "Packages", "ProjectSettings"):
        shutil.copytree(ROOT / name, project / name)
    (project / ".atlas-probe").touch()
    art = project / "Assets/RtsDemo/Presentation"
    editor = project / "Assets/RtsDemo/Editor"
    parts = [editor / "AtlasModelBuilder.cs", art / "UnitAppearance.cs",
             art / "AtlasMobileStudyAppearance.cs", art / "Linebacker/Linebacker.shader",
             art / "Linebacker/Paints.asset", project / "ProjectSettings/ProjectVersion.txt"]
    for unit in IDS:
        prefab, = art.glob(f"*/Resources/*/{unit}.prefab")
        parts += [prefab, *prefab.parents[2].glob("*.fbx")]
    reference = {p.relative_to(project).as_posix(): fingerprint(p) for p in parts}
    base = [args.blender, "--background", "--factory-startup", "--disable-autoexec", "--threads", "3",
            "--python-exit-code", "1"]
    launch("bpy", [*base, "--python", HERE / "blender_probe.py"])
    launch("maxBatch", [args.maxexe, HERE / "max_probe.py", "-safescene", "on", "-dm", "on",
                        "-log", out / "max-system.log", "-listenerlog", out / "listener.log", "-v", "3"])
    mx, bl = read(out / "Max.json"), read(out / "Blender.json")
    for version in ("v1", "v2"):
        if mx[version] != bl[version]:
            raise ValueError(f"Cross-DCC positions differ in {version}")
    launch("mayapy", [args.mayapy, "-B", HERE / "maya_probe.py"],
           dict(MAYA_APP_DIR=str(out / "maya-profile"), MAYA_SKIP_USERSETUP_PY="1", MAYA_DISABLE_CIP="1",
                MAYA_DISABLE_CER="1"))
    if args.lab:
        lab = args.lab.resolve()
        resources = lab / "instance"
        settings = {"BLENDER_USER_RESOURCES":str(resources)}
        for kind in ("CONFIG", "SCRIPTS", "EXTENSIONS", "DATAFILES"):
            settings["BLENDER_USER_"+kind] = str(resources / kind.lower())
        launch("blenderLab", [lab / "venv/Scripts/python.exe", "-B", HERE / "blender_mcp_probe.py",
                              args.blender], settings)
        launch("reopenLab", [*base, out / "Mcp-v02.blend", "--python-expr",
               "import os,sys,bpy;sys.path.insert(0,os.environ['RTS_PROBE_SOURCE']);"
               "from fixture import check;check(lambda n:[v.co[:] for v in bpy.data.objects[n].data.vertices],2)"])

    for route in ROUTES:
        name = "Probe" + route
        folder = art / name
        folder.mkdir()
        shutil.copy2(out / (route + ".fbx"), folder / (name + ".fbx"))
        # Existing texture is a stand-in required by the generator, never an AO quality test.
        shutil.copy2(art / "Linebacker/LinebackerAO.png", folder / (name + "AO.png"))
    shutil.copy2(HERE / "DccProbe.cs", editor / "DccProbe.cs")
    launch("unityCli", [args.cli, "run", project, "--editor-path", args.editor, "--format", "json",
                        "--timeout", "600", "--log-file", out / "unity.log", "--no-tail", "--",
                        "-nographics", "-job-worker-count", "3", "-executeMethod", "RtsDemo.Editor.DccProbe.Run"])
    if not read(out / "unityCli.log")["success"]:
        raise RuntimeError("Unity CLI did not finish successfully")
    unity = read(out / "Unity.json")
    routes = {x["path"]: x for x in unity["routes"]}
    if set(routes) != set(ROUTES) or not all(x["channels"] and x["meshes"] == 6 for x in routes.values()):
        raise ValueError("Missing mesh data")
    for path in ("Blender", "MaxBaked", "MaxMaya"):
        r = routes[path]
        if not r["bound"] or r["poseSamples"] != 24 or r["problem"]:
            raise ValueError(r)
    if routes["MaxMaya"]["clipSamples"] != 31 or routes["MaxMaya"]["replaySamples"] != 183:
        raise ValueError("Missing Maya curve samples")
    if not (routes["Max"]["problem"].startswith("Mesh-local") and
            routes["MaxZ"]["problem"] == "Incorrect hinge position"):
        raise ValueError("Axis controls have changed. Review before reusing the conclusions.")
    if any([r["id"] for r in unity[key]] != IDS for key in ("products", "designScale")):
        raise ValueError("Missing product geometry")
    if any(fingerprint(ROOT / k) != v for k, v in reference.items()):
        raise RuntimeError("One or more source files changed since the project copy was taken")
    maya = read(out / "MaxMaya.json")
    record = dict(utc=stamp, sourceSha256=reference, wallSeconds=elapsed,
                  blender=bl, max=mx, maya={k:maya[k] for k in ("api","python","fbx","units")}, unity=unity)
    if args.lab:
        record["lab"] = read(out / "BlenderMcp.json")
    record["scripts"] = {p.name:fingerprint(p) for p in sorted(HERE.iterdir()) if p.suffix in (".py",".cs")}
    record["exports"] = {p.name:fingerprint(p) for p in sorted(out.iterdir())
                         if p.suffix in (".max",".ma",".fbx",".blend")}
    (out / "evidence.json").write_text(json.dumps(record, indent=2, ensure_ascii=False)+"\n", encoding="utf8")
    if (HERE / "clearance.html").is_file():
        publish(out)
    print("Expected passes and negative controls verified.", flush=True)


def publish(out):
    info = read(out / "Unity.json")
    info["models"] = {str(i): base64.b64encode((out / f"{i}.mesh").read_bytes()).decode() for i in IDS}
    paints = ROOT / "Assets/RtsDemo/Presentation/Linebacker/Paints.asset"
    data = re.search(r"_typelessdata: ([\da-fA-F]{128})", paints.read_text(encoding="utf8"))[1]
    info["palette"] = [data[i:i+6] for i in range(0,128,8)]
    source = (HERE / "clearance.html").read_text(encoding="utf8")
    if source.count("/*DATA*/") != 1:
        raise ValueError("Unexpected clearance template")
    (out / "Clearance.html").write_text(source.replace("/*DATA*/",json.dumps(info,ensure_ascii=False)),encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", default=str(LOCAL_CLI) if LOCAL_CLI.is_file() else "unity")
    parser.add_argument("--editor", default=r"D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe")
    parser.add_argument("--blender", default=r"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe")
    parser.add_argument("--maxexe", default=r"D:\Autodesk\3ds Max\3ds Max 2027\3dsmaxbatch.exe")
    parser.add_argument("--mayapy", default=r"D:\Autodesk\Maya\Maya2027\bin\mayapy.exe")
    parser.add_argument("--lab", type=Path, nargs="?", const=LAB, help="Isolated Blender Lab venv + extension")
    parser.add_argument("--page", type=Path, help="Only rebuild the interactive page from existing measurements")
    args = parser.parse_args()
    if args.page:
        publish(args.page)
    else:
        sys.path.insert(0, str(ROOT / "scripts"))
        import spec_budget
        spec_budget.require("clearance")
        if not __debug__:
            sys.exit("Run without -O so scene checks are enabled")
        run(args)
