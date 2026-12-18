"""Run only inside blender --background --factory-startup."""
import os
import sys
import bpy
sys.path.insert(0, os.environ["RTS_PROBE_SOURCE"])
from fixture import NAMES, ORIGINS, OUT, STRETCH, check, geometry, report


def build(name):
    verts, faces, slots = geometry(name)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = ORIGINS[name.split("_")[0]]
    mesh.uv_layers.new(name="AO")
    mesh.uv_layers.new(name="Finish")
    for idx, slot in enumerate(slots):
        for j, uv in enumerate(((0, 0), (1, 0), (0, 1))):
            mesh.uv_layers[0].data[idx*3+j].uv = uv
            mesh.uv_layers[1].data[idx*3+j].uv = slot
    mesh.update()


def save_reopen(version):
    path = str(OUT / f"Blender-v0{version}.blend")
    bpy.ops.wm.save_as_mainfile(filepath=path)
    bpy.ops.wm.open_mainfile(filepath=path, load_ui=False)
    return check(lambda n: [v.co[:] for v in bpy.data.objects[n].data.vertices], version)


assert bpy.app.background
bpy.ops.wm.read_factory_settings(use_empty=True)
for name in NAMES:
    build(name)
first = save_reopen(1)
for name in NAMES[3:]:
    mesh = bpy.data.objects[name].data
    for v in mesh.vertices:
        v.co.x *= STRETCH
    mesh.update()
second = save_reopen(2)
bpy.ops.export_scene.fbx(filepath=str(OUT / "Blender.fbx"), object_types={'MESH'},
                         axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS',
                         bake_space_transform=True, bake_anim=False, add_leaf_bones=False)
report("Blender", first, second, version=bpy.app.version_string, python=sys.version.split()[0])
