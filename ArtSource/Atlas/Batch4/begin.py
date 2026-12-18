"""Create only on a verified, new Blender instance. The studio loads existing work on restart."""
import bpy,importlib,colossus
assert not WORK.exists() and not bpy.data.filepath
scene=bpy.context.scene
assert (not bpy.data.is_dirty and {o.name for o in scene.objects}=={'Cube','Light','Camera'}) or scene.get('creating')==122
scene['creating']=122
for o in list(scene.objects): bpy.data.objects.remove(o,do_unlink=True)
for c in list(bpy.data.collections): bpy.data.collections.remove(c)
scene.name='Atlas • 122 Colossus'
importlib.reload(colossus)
scene=colossus.create()
del scene['creating']
scene['version']='v01'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(WORK),compress=True)
result=dict(objects=len(scene.objects), mesh=sum(o.type=='MESH' for o in scene.objects), version=scene['version'])
