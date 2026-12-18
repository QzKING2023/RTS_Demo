"""Independent passes for an editable source, stills, and an export from disk."""
import sys
from importlib import import_module
from pathlib import Path
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),*(str(here.parent/k) for k in ('M1c','M1b','M1a','T1','Batch1'))]
from workshop import lighting, equipment, load_source
from studio import compose
from studio_support import points, save_rig
from foundry import bpy, rig, finishes, recolor, Vector
from fleet import *

def main(args):
    code=int(args[0])
    name=MODEL[code]
    path=source(code)
    out=OUT/name
    out.mkdir(parents=True,exist_ok=True)
    if 'load' in args:
        assert 'source' not in args
        scene=load_source(path)
        assert (scene['unit_id'],scene['tier'])==(code,tier(code))
    else:
        assert 'export' not in args,'Use load export to deliver a saved source'
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version=0
        scene=bpy.context.scene
        finishes()
        design=import_module(family(code))
        for l in range(3):
            rig.start(l,design.pivots(code))
            design.build(code,l)
            rig.end()
        scene['unit_id']=code
        scene['tier']=tier(code)
        scene['revision']=version(code)
        scene['review_radius']=radius(code)
        scene['flight_band']=PRODUCTS[code][5]
        lighting(scene,center=(0,0,.36))
        scene.objects['Slate'].location.z=-.38
    equipment(scene,args)
    for l,layer in rig.layers.items():
        layer.hide_viewport=False
        bpy.context.view_layer.update()
        bounds=[(round(min(a),5),round(max(a),5)) for a in zip(*points(l))]
        print('ENVELOPE',code,l,bounds,flush=True)
        assert abs(bounds[2][0])<.0011
        layer.hide_viewport=layer.hide_render=l!=0
    if 'export' in args or 'pack' in args:
        import packing
        dest=folder(code)
        if 'export' in args:
            from motions import annotate
            dest.mkdir(exist_ok=True,parents=True)
            save_rig(dest/(name+'Rig.json'),code,0)
            annotate(code)
        packing.run(name,dest,'export' in args)
        return
    full='full' in args
    scene.render.resolution_x,scene.render.resolution_y=(2160,1620) if full else (1280,960)
    scene.cycles.samples=34 if full else 10
    def shot(key,direction,ortho=False):
        save=key=='hero' and 'source' in args
        write='render' in args and (key in args[args.index('only')+1:] if 'only' in args else key=='hero')
        if not (save or write):return
        bpy.context.view_layer.update()
        compose(scene,direction,points(0),ortho,.074)
        if save:
            if path.exists() and 'replace' not in args:raise FileExistsError(path)
            path.parent.mkdir(exist_ok=True)
            scene.render.filepath='//'+name+'-preview.png'
            bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
            print('SAVED',path,flush=True)
        if write:
            if key=='belly':
                scene.objects['Slate'].visible_camera=False
                scene.objects['Slate'].visible_shadow=False
                scene.world.color=(.295,.356,.428)
            scene.render.filepath=str(out/(key+'.png'))
            bpy.ops.render.render(write_still=True)
            print('VIEW',code,key,flush=True)
    shot('hero',(4.52,-6.17,4.87))
    shot('plan',(0,0,1),True)
    shot('side',(1,0,.05),True)
    shot('front',(0,-1,.04),True)
    shot('rear',(-4,5.25,3.85))
    shot('belly',(-3,-4,-3.85))

if __name__=='__main__':main(sys.argv[sys.argv.index('--')+1:])

