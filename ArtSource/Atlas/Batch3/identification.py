"""Local p02 change to Cutter's existing side stencil on its production single, preserving p01."""
from pathlib import Path
import sys,shutil
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from finish import *
name='Cutter';uid=114
base=here.parent/name
src=base/(name+'.blend')
dest=base/'Prior'/'v03-p01'
old=read(WORK/'Production'/'114'/'delivered.json')
assert old['source']==sha(src)
scene=load_source(src)
assert scene['finish']=='v03-p01'
o=scene.objects['Hull.Sigil.Stencil']
assert len(o.data.materials)==1 and o.data.materials[0]['paint']==CHALK
o.data.materials.append(paints[GUN])
changed=0
for face in o.data.polygons:
    if abs((o.matrix_world@face.center).x*scene['review_radius'])>.42:
        face.material_index=1
        changed+=len(face.vertices)-2
assert changed==40,changed
scene['finish']='v03-p02'
scene['revision_note']='Side numerals: dark ink on pale armour. White deck passage strokes unchanged.'
dest.mkdir(exist_ok=False,parents=True)
for f,h in old['files'].items():
    p=PRESENTATION/name/f
    assert sha(p)==h
    shutil.copy2(p,dest/f)
shutil.copy2(src,dest/src.name)
assert sha(dest/src.name)==old['source']
dump(dest/'delivered.json',old)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(src),copy=True,compress=True,relative_remap=True)
reset();scene=load_source(src)
assert scene['finish']=='v03-p02' and scene.objects['Hull.Sigil.Stencil'].data.materials[1]['paint']==GUN
print('Verified, 40 stencil triangles. No position changes.')
