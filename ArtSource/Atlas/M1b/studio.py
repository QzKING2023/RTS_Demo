"""M1b authoring, independent proof renders and FBX generation. See README.md."""
import sys
import json
from pathlib import Path
sys.dont_write_bytecode = True
folder = Path(__file__).resolve().parent
sys.path[:0] = [str(folder), str(folder.parent/'M1a'), str(folder.parent/'T1')]
from workshop import aim, lighting, equipment, load_source
from architecture import *

OUT = ROOT / 'Logs/AtlasM1b'
# Stable ID, file stem, square site edge in building cells, default level.
MODELS = {
    170: ('GeneratorT2', 2, 2),
    171: ('GeneratorT3', 3, 3),
    172: ('MassStorage', 1, 1),
    173: ('EnergyStorage', 1, 1),
    174: ('MassFabricator', 2, 3)
}
for base in (172,173):
    for t in (2,3):
        MODELS[f'{base}-{t}']=(MODELS[base][0]+f'T{t}',1,t)


def blueprint(unit,tier):
    if unit in (170, 171):
        import power
        return power
    if unit in (172, 173):
        import storage
        return storage.Warehouse(tier)
    if unit == 174:
        import fabricator
        return fabricator
    raise ValueError(unit)


def validate(unit, cells, design):
    for l, layer in rig.layers.items():
        layer.hide_viewport = False
        bpy.context.view_layer.update()
        points = [o.matrix_world @ v.co for o in layer.all_objects if o.type=='MESH' for v in o.data.vertices]
        bounds = [(round(min(a),5), round(max(a),5)) for a in zip(*points)]
        print('ENVELOPE', unit, l, bounds, flush=True)
        for role in ('Foundation','Upper'):
            assert (rig.mounts[l,role].matrix_world.translation - Vector((0,0,1))).length < .00001
        assert abs(bounds[2][0]) < .0001 and all(max(abs(a),abs(b)) <= 1.00001 for a,b in bounds[:2])
        layer.hide_viewport = layer.hide_render = l != 0


def save_rig(path, unit, cells):
    """Positions after FBX axis conversion. Mesh origins come from the FBX itself."""
    def location(v):
        return [round(a,6) or 0.0 for a in (-v.x,v.z,-v.y)]
    def records(level):
        items = []
        for key, pivot in rig.mounts.items():
            if key[0] != level: continue
            children = sorted([c for c in pivot.children if 'socket' in c],key=lambda c:c['socket'])
            items.append(dict(name=key[1],parent=pivot.parent['role'] if pivot.parent else '',
                sockets=[dict(name=c['socket'],point=location(c.location)) for c in children]))
        return items
    data = records(0)
    assert all(data == records(l) for l in (1,2))
    path.write_text(json.dumps(dict(id=unit,cells=cells,parts=data),indent=2)+'\n',encoding='utf-8')


def main(args):
    unit = int(args[0].split('-')[0])
    name, cells, tier = MODELS[args[0] if '-' in args[0] else unit]
    design = blueprint(unit,tier)
    path = ART/name/(name+'.blend')
    work = OUT/name
    work.mkdir(parents=True,exist_ok=True)
    if 'export' in args: assert 'load' in args
    focus = design.focus(unit, tier)
    if 'load' in args:
        assert 'source' not in args
        scene = load_source(path)
        assert scene['unit_id']==unit and scene['cells']==cells and scene['tier']==tier
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version=0
        scene = bpy.context.scene
        finishes()
        for level in range(3):
            rig.start(level,design.pivots(unit))
            design.build(unit,level)
            normalize(rig.layers[level],cells)
            rig.end()
        lighting(scene,center=(0,0,focus))
        scene['unit_id'],scene['cells'],scene['tier']=unit,cells,tier
    equipment(scene,args)
    validate(unit,cells,design)
    if 'rig' in args:
        assert 'load' in args
        save_rig(PRESENTATION/name/(name+'Rig.json'),unit,cells)
        return
    if 'export' in args or 'pack' in args:
        import packing
        if 'export' in args:
            target = PRESENTATION/name
            target.mkdir(parents=True,exist_ok=True)
            save_rig(target/(name+'Rig.json'),unit,cells)
        packing.run(name,PRESENTATION/name,'export' in args)
        return
    cam=scene.camera
    full='full' in args
    scene.render.resolution_x,scene.render.resolution_y=(2560,1920) if full else (1024,768)
    scene.cycles.samples=48 if full else 7
    def shot(key,pos,scale=None,z=None):
        center=Vector((0,0,focus if z is None else z))
        cam.location=Vector(pos)+center
        aim(cam,center)
        cam.data.type='ORTHO' if scale else 'PERSP'
        cam.data.ortho_scale=scale or 3.4
        cam.data.lens=design.lens(unit,tier)
        if 'source' in args and key=='hero':
            path.parent.mkdir(exist_ok=True)
            scene.render.filepath='//'+name+'-preview.png'
            bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
            print('SAVED',path,flush=True)
        if 'render' in args and ('only' not in args or key in args[args.index('only')+1:]):
            scene.render.filepath=str(work/(key+'.png'))
            bpy.ops.render.render(write_still=True)
            print('VIEW',unit,key,flush=True)
    shot('hero',(3.93,-5.48,3.80))
    if 'views' in args:
        shot('front',(0,-7,0),3.06,design.profile(unit,tier))
        shot('side',(7,0,0),3.06,design.profile(unit,tier))
        shot('plan',(0,0,7),3.13)
        shot('rear',(-4.18,5.43,3.45))
        recolor('SeatB1')
        design.pose(unit)
        shot('turn',(-3.21,-6.44,2.47))


if __name__=='__main__':
    main(sys.argv[sys.argv.index('--')+1:])
