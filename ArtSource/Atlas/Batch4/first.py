import bpy,view,importlib
importlib.reload(view)
sc=bpy.context.scene
snap=WORK.parent/'v01.blend'
image=BUILD/'Gallery/122-v01.png'
assert not snap.exists() and not image.exists()
if not sc.camera: view.setup(sc)
view.gpu(sc)
view.pose(sc,'battery')
view.camera(sc,(13.8,-18.6,14.7),(0,0,2.96),16.64)
sc.render.filepath='//122-v01.png'
bpy.ops.wm.save_as_mainfile(filepath=str(WORK),compress=True)
bpy.ops.wm.save_as_mainfile(filepath=str(snap),copy=True,relative_remap=True,compress=True)
view.still(sc,image,10)
result=dict(path=str(image),device=sc.cycles.device)
