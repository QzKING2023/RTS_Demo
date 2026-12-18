"""Clear the aft overhangs. Keep the mounting slots and plate edge aligned."""
import bpy,importlib,view
importlib.reload(view)
sc=bpy.context.scene
assert sc['version']=='v02' and not sc.get('backplate_fit')
view.pose(sc,'rest')
near=next(c for c in sc.collection.children if c.get('detail')==0)
for ob in near.all_objects:
    if ob.type!='MESH' or ob.parent.get('role')!='Plant':continue
    label=ob.name.split('.')[0]
    if label in ('Power spine','Heat sink • blade','Heat sink • rim','Heat sink • cavity','Tail ID') and ob.location.y>1.62:
        ob.location.x-=.065 if ob.location.x>0 else -.065
    if label=='Track datum':
        ob.hide_render=True
        ob.hide_viewport=True
sc['backplate_fit']=True
view.pose(sc,'battery')
view.camera(sc,(13.8,-18.6,14.7),(0,0,2.96),16.64)
bpy.ops.wm.save_as_mainfile(filepath=str(BUILD/'Studio/fit-end.blend'),copy=True,compress=True,relative_remap=True)
result=dict(fit=sc['backplate_fit'])
