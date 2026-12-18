"""Workbench inspection of the actual production mesh at each level, before Unity translation."""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from finish import *
def render(uid,args):
    name,_=STUDIES[uid]
    out=WORK/'Production'/str(uid)
    src=out/(name+'-evaluate.blend') if 'trial' in args else here.parent/name/(name+'.blend')
    reset()
    scene=load_source(src)
    scene.render.engine='BLENDER_WORKBENCH'
    sh=scene.display.shading
    sh.light='STUDIO';sh.color_type='MATERIAL'
    sh.show_shadows=True;sh.show_specular_highlight=True;sh.show_cavity=True;sh.cavity_type='BOTH'
    scene.view_settings.view_transform='Standard'
    scene.render.resolution_x=1080;scene.render.resolution_y=640;scene.render.resolution_percentage=100
    scene.render.film_transparent=True
    scene.render.image_settings.file_format='PNG'
    scene.render.image_settings.color_mode='RGBA'
    scene.objects['Slate'].hide_render=True
    for level in range(3):
        for i,c in rig.layers.items():c.hide_viewport=c.hide_render=i!=level
        z=.41 if uid not in (104,120) else .223
        view=Vector((5,-2.62,3.35)) if 'side' not in args else Vector((6,0,.23))
        camera=scene.camera
        camera.data.ortho_scale=6.92 if uid==120 else 5.96 if uid in (143,144) else 4.74
        camera.location=Vector((0,0,z))+view
        camera.rotation_euler=(-view).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath=str(out/('Inspect'+str(level)+('-side' if 'side' in args else '')+'.png'))
        bpy.ops.render.render(write_still=True)
if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:]
    for uid in (int(x) for x in args if x.isdigit()):render(uid,args)
