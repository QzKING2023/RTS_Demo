"""Localized change to the first saved source, also included in fresh finish.py builds."""
from pathlib import Path
import bpy,sys
sys.dont_write_bytecode=True
base=Path(__file__).resolve().parent
sys.path.insert(0,str(base))
from finish import attach,MODEL,rig
assert Path(bpy.data.filepath)==MODEL
sc=bpy.context.scene
attach(sc)
changed=[]
for level,layer in rig.layers.items():
    layer.hide_viewport=False
    bpy.context.view_layer.update()
    dg=bpy.context.evaluated_depsgraph_get()
    for ob in layer.all_objects:
        if ob.type!='MESH' or ob.hide_render:continue
        mesh=ob.evaluated_get(dg).data
        if min((v.area for v in mesh.loop_triangles),default=10)<1e-9:
            print('SMALL',level,ob.name,min(v.area for v in mesh.loop_triangles),flush=True)
        if ob.name.split('.')[0]=='Warning bezel' and level==0:
            ob.modifiers['Rolled edge'].width=.005/4
            changed.append(ob.name)
    layer.hide_viewport=layer.hide_render=level!=0
assert len(changed)==2
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(MODEL),compress=True,relative_remap=True)
print('REPAIRED',changed)
