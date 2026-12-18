"""M1c Blender workbench. Explicitly separate procedural construction, inspection and delivery."""
import sys
from pathlib import Path
from importlib import import_module
sys.dont_write_bytecode = True
here = Path(__file__).resolve().parent
sys.path[:0] = [str(here), *(str(here.parent/k) for k in ('M1b','M1a','T1'))]
from catalog import *
from workshop import aim, lighting, equipment, load_source
from studio_support import *
from bpy_extras.object_utils import world_to_camera_view


def compose(scene, direction, points, ortho=False, margin=.105):
    camera = scene.camera
    camera.data.type = 'ORTHO' if ortho else 'PERSP'
    camera.data.lens = 78
    camera.data.ortho_scale = 3
    lower, upper = [Vector([op(v) for v in zip(*points)]) for op in (min,max)]
    target = (lower+upper)/2
    forward = Vector(direction).normalized()
    camera.location = target + forward * 8
    aim(camera,target)
    # Frame the true vertex silhouette at each view. Keep perspective constant for sibling assets.
    rotation = camera.rotation_euler.to_matrix()
    right, up = rotation.col[0],rotation.col[1]
    ratios = scene.render.resolution_x/scene.render.resolution_y
    limit = 1-2*margin
    dist=8.
    coords = [(v.dot(right),v.dot(up),v.dot(forward)) for v in points]
    t = target.dot(forward)
    for _ in range(6):
        if ortho:
            scale = camera.data.ortho_scale
        else:
            scale = dist*camera.data.sensor_width/camera.data.lens
        x,y = target.dot(right),target.dot(up)
        p,q = zip(*[((u-x)*k,(v-y)*ratios*k) for u,v,w in coords
                   for k in [1/scale if ortho else dist/(scale*(dist+t-w))]])
        target += right*((min(p)+max(p))*.5*scale)+up*((min(q)+max(q))*.5*scale/ratios)
        factor=max(max(p)-min(p),max(q)-min(q))/limit
        if ortho: camera.data.ortho_scale *= factor
        else: dist *= factor**.85
    camera.location=target+forward*dist
    bpy.context.view_layer.update()
    edges=[world_to_camera_view(scene,camera,v) for v in points[::7]]
    assert all(min(p.x,p.y,1-p.x,1-p.y)>margin-.012 for p in edges)


def main(args):
    code=int(args[0])
    path=source(code)
    assets=folder(code)
    output=OUT / MODEL[code]
    output.mkdir(parents=True,exist_ok=True)
    read='load' in args
    if read:
        assert 'source' not in args
        scene=load_source(path)
        assert scene['unit_id']==code and scene['cells']==SIZES[code] and scene['tier']==tier(code)
    else:
        assert 'export' not in args, 'Export from the saved Blender source with load'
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
        scene['water_only']=code in WATER
        lighting(scene, center=(0,0,.73))
    equipment(scene,args)
    validate(code)
    if 'export' in args or 'pack' in args:
        import packing
        if 'export' in args:
            assets.mkdir(parents=True,exist_ok=True)
            save_rig(assets/(MODEL[code]+'Rig.json'),code,SIZES[code])
        packing.run(MODEL[code],assets,'export' in args)
        return
    full='full' in args
    scene.render.resolution_x,scene.render.resolution_y=(2560,1920) if full else (1024,768)
    scene.cycles.samples=40 if full else 7
    def shot(label,direction,flat=False):
        write='render' in args and ('only' not in args or label in args[args.index('only')+1:])
        save=label=='hero' and 'source' in args
        if not (write or save): return
        bpy.context.view_layer.update()
        compose(scene,direction,points(0),flat,.08 if flat else .095)
        if save:
            if path.exists() and 'replace' not in args: raise FileExistsError(path)
            path.parent.mkdir(exist_ok=True)
            scene.render.filepath='//'+MODEL[code]+'-preview.png'
            bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
            print('SAVED',path,flush=True)
        if write:
            scene.render.filepath=str(output/(label+'.png'))
            bpy.ops.render.render(write_still=True)
            print('VIEW',code,label,flush=True)
    shot('hero',(3.68,-5.8,3.55))
    if 'views' in args:
        shot('front',(0,-1,0),True)
        shot('side',(1,0,0),True)
        shot('plan',(0,0,1),True)
        shot('rear',(-4,5.1,3.6))
        recolor('SeatB1')
        pose(code)
        shot('turn',(-3.85,-6.5,2.94))


if __name__=='__main__':
    main(sys.argv[sys.argv.index('--')+1:])
