"""Freeze the evaluated version. Never overwrite a design snapshot."""
from pathlib import Path
import bpy,view,importlib,hashlib
importlib.reload(view)
sc=bpy.context.scene
version=sc['version']
assert version==ARGS[0]
dest=WORK.parent/(version+'.blend')
assert not dest.exists()
view.pose(sc,'battery')
if version=='v03':view.camera(sc,(17.2,-20.4,14.6),(0,0,2.55),19.62,(1728,1248))
else:view.camera(sc,(13.8,-18.6,14.7),(0,0,2.96),16.64)
sc.render.filepath='//122-'+version+'.png'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(WORK),compress=True)
bpy.ops.wm.save_as_mainfile(filepath=str(dest),copy=True,compress=True,relative_remap=True)
result={'version':version,'file':str(dest),'sha256':hashlib.sha256(dest.read_bytes()).hexdigest()}
