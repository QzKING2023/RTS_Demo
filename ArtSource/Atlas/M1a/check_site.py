"""Run from Blender in the original project or in the extracted Blender package."""
from pathlib import Path
import bpy
import math

root = Path(__file__).resolve().parent.parent
assembly = root / 'AtlasM1a.blend'
names = {175:'CoreBase', 108:'UniversalFactory', 107:'MassExtractor', 109:'Generator',
         106:'Engineer', 111:'Linebacker'}
sizes = {175:5, 108:3, 107:1, 109:1}
parts = {175:10, 108:6, 107:4, 109:4}

bpy.ops.wm.open_mainfile(filepath=str(assembly))
sources = set()
for library in bpy.data.libraries:
    source = Path(bpy.path.abspath(library.filepath)).resolve()
    assert source.is_relative_to(root) and source.is_file(), source
    assert library.filepath.startswith('//'), library.filepath
    sources.add(source.stem)
assert sources == set(names.values()), sources
instances = {int(obj.name.split()[0]): obj for obj in bpy.context.scene.objects if obj.instance_collection}
assert instances.keys() == names.keys()
for key, instance in instances.items():
    expected = sizes[key]*2/3 if key in sizes else .6
    assert all(abs(v-expected)<1e-5 for v in instance.scale)
    assert abs(instance.location.z)<1e-5 and len(instance.instance_collection.all_objects)>20
    print('LINK', key, instance.instance_collection.library.filepath, round(expected,4))
assert bpy.context.scene.camera and bpy.context.scene.render.engine=='CYCLES'
for key in sizes:
    name=names[key]
    bpy.ops.wm.open_mainfile(filepath=str(root/name/(name+'.blend')))
    assert not [p for p in bpy.utils.blend_paths(absolute=True) if p and not Path(p).exists()]
    scene=bpy.context.scene
    assert scene['unit_id']==key and scene['cells']==sizes[key]
    assert sorted(m['paint'] for m in bpy.data.materials if 'paint' in m)==list(range(14))
    details = {c['detail']: c for c in scene.collection.children if 'detail' in c}
    assert set(details)=={0,1,2}
    transforms={}
    for level in range(3):
        c=details[level]
        assert c.hide_render==(level!=0) and c.hide_viewport==(level!=0)
        c.hide_viewport=False
        bpy.context.view_layer.update()
        pivots={o['role']:o for o in c.all_objects if 'role' in o}
        assert len(pivots)==parts[key]
        for role, pivot in pivots.items():
            location=pivot.matrix_world.translation
            if level==0:
                transforms[role]=location.copy()
            else:
                assert (location-transforms[role]).length<.0001
            assert any(child.type=='MESH' for child in pivot.children)
        points=[o.matrix_world @ v.co for o in c.all_objects if o.type=='MESH' for v in o.data.vertices]
        assert all(math.isfinite(k) for v in points for k in v)
        assert abs(min(v.z for v in points))<.0001
        assert max(max(abs(v.x),abs(v.y)) for v in points)<1.001
        if level==0:
            sockets=sorted(o['socket'] for o in c.all_objects if 'socket' in o)
            assert len(sockets)>=2
            print('SOURCE',key,'pivots',len(pivots),'sockets',sockets)
print('PASS 6 relative links, 4 editable sources, 12 detail groups')
