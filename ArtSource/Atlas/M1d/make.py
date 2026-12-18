"""M1d. Reuse the art kit and camera framing, never save over a manual edit by default."""
import sys
from pathlib import Path
from importlib import import_module
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here), *(str(here.parent/k) for k in ('M1c','M1b','M1a','T1'))]
from catalog import *
from workshop import aim, lighting, equipment, load_source
from studio_support import save_rig, points, validate
from studio import compose
from industrial import *

def main(args):
    code=int(args[0])
    assert code in IDS
    path=source(code)
    output=OUT / MODEL[code]
    output.mkdir(parents=True,exist_ok=True)
    if 'load' in args:
        assert 'source' not in args
        scene=load_source(path)
        assert (scene['unit_id'],scene['cells'],scene['tier'])==(code,SIZES[code],tier(code))
    else:
        assert 'export' not in args, 'Use load export to deliver the saved version'
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version=0
        scene=bpy.context.scene
        finishes()
        design=import_module(GROUPS[family(code)])
        for level in range(3):
            rig.start(level,design.pivots(tier(code)))
            design.build(code,tier(code),level)
            rig.end()
        scene['unit_id']=code
        scene['cells']=SIZES[code]
        scene['tier']=tier(code)
        scene['land_only']=True
        lighting(scene,center=(0,0,.78))
    equipment(scene,args)
    validate(code)
    if 'export' in args or 'pack' in args:
        import packing
        assets=folder(code)
        if 'export' in args:
            assets.mkdir(parents=True,exist_ok=True)
            save_rig(assets/(MODEL[code]+'Rig.json'),code,SIZES[code])
        packing.run(MODEL[code],assets,'export' in args)
        return
    full='full' in args
    scene.render.resolution_x,scene.render.resolution_y=(2400,1800) if full else (1280,960)
    scene.cycles.samples=36 if full else 8
    def shot(key,direction,flat=False):
        save=key=='hero' and 'source' in args
        write='render' in args and ('only' not in args or key in args[args.index('only')+1:])
        if not (save or write): return
        bpy.context.view_layer.update()
        compose(scene,direction,points(0),flat,.082)
        if save:
            if path.exists() and 'replace' not in args: raise FileExistsError(path)
            path.parent.mkdir(exist_ok=True)
            scene.render.filepath='//'+MODEL[code]+'-preview.png'
            bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
            print('SAVED',path,flush=True)
        if write:
            scene.render.filepath=str(output/(key+'.png'))
            bpy.ops.render.render(write_still=True)
            print('VIEW',code,key,flush=True)
    shot('hero',(5.05,-5.8,3.5) if code<162 else (3.68,-5.8,4.85 if code<164 else 3.65))
    shot('side',(1,0,0),True)
    shot('plan',(0,0,1),True)
    shot('rear',(-4,5.1,3.65))

if __name__=='__main__':
    main(sys.argv[sys.argv.index('--')+1:])
