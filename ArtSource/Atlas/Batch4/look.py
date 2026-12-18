"""A non-destructive working view before freezing the revision."""
import bpy,view,importlib
importlib.reload(view)
sc=bpy.context.scene
assert sc['version']=='v03'
view.pose(sc,'battery')
view.camera(sc,(17.2,-20.4,14.6),(0,0,2.55),19.62,(1728,1248))
view.gpu(sc)
path=BUILD/'Gallery'/('122-v03'+(('-'+ARGS[0]) if ARGS else '')+'.png')
view.still(sc,path,12)
result=dict(path=str(path))
