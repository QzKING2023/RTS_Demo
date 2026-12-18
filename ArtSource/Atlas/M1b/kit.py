"""One editable rack of interchangeable assemblies, outside the approved M1a sources."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from studio import *
import distance

RACK='AtlasRefit'
# (mesh name, site edge, rotation centre in authoring space, construction function)
def jobs():
    import refit
    import citadel
    return [
        ('Float',1,(0,0,1),refit.pontoon),
        ('MineLift',1,(0,0,1),refit.hoist),
        ('MineCrown',1,(0,0,1),refit.crosshead),
        ('AirDeck',3,(2.262,0,1.24),refit.air),
        ('Slipway',3,(2.262,0,1.24),refit.naval),
        ('DockLift',3,(0,0,3),refit.dock_lift),
        ('DockSpine',3,(0,0,3),refit.dock_spine),
        ('DockHull',3,(0,0,3),refit.dock_hull),
        ('BridgeWings',5,(0,0,5),citadel.wings),
        ('BridgeFins',5,(0,0,5),citadel.fins),
        ('SealedBay',5,(0,0,5),citadel.seal),
        ('Bastion',5,(0,0,5),citadel.bastion),
        ('Keep',5,(0,-.03,5.629),citadel.keep),
        ('Aerial',5,(0,0,5),citadel.aerial),
        ('Scanner',5,(0,0,6.1),citadel.scanner),
        ('Parked',5,(0,0,6.1),citadel.parked),
        ('CoreHull',5,(0,0,5),citadel.hull),
    ]


def main(args):
    path=ART/RACK/(RACK+'.blend')
    tasks=jobs()
    if 'load' in args:
        assert 'source' not in args
        scene=load_source(path)
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version=0
        scene=bpy.context.scene
        finishes()
        for l in range(3):
            rig.start(l,[(key,None,pos) for key,_,pos,_ in tasks])
            for i,(key,c,pos,model) in enumerate(tasks):
                part(key)
                if l==2:distance.build(key,c)
                else:model(l)
                normalize(rig.collections[l,key],c)
                pivot=rig.mounts[l,key]
                offset=Vector(((i%5-2)*2.382,(1.5-i//5)*2.34,0))
                pivot.location+=offset
                pivot['rack']=offset
                pivot['cells']=c
            rig.end()
        lighting(scene,3.15,(0,0,.63))
    equipment(scene,args)
    cam=scene.camera
    cam.location=(3,-8,10)
    cam.data.type='ORTHO'
    cam.data.ortho_scale=14.23
    aim(cam,(0,0,.671))
    scene.render.resolution_x,scene.render.resolution_y=(2800,2400) if 'full' in args else (1200,1024)
    for l in range(3):
        lay=rig.layers[l]
        lay.hide_viewport=False
        bpy.context.view_layer.update()
        for i,(key,c,pos,_) in enumerate(tasks):
            p=rig.mounts[l,key]
            offset=Vector(p['rack'])
            assert (p.location-offset-Vector(pos)/c).length<.00001,(l,key,p.location-offset)
            pts=[o.matrix_world @ v.co-offset for o in p.children if o.type=='MESH' for v in o.data.vertices]
            bounds=[(round(min(a),5),round(max(a),5)) for a in zip(*pts)]
            print('KIT',key,l,bounds,flush=True)
            assert bounds[2][0]>=-.00001 and all(max(abs(a),abs(b))<1.0001 for a,b in bounds[:2]),(key,bounds)
        lay.hide_render=lay.hide_viewport=l!=0
    if 'source' in args:
        path.parent.mkdir(parents=True,exist_ok=True)
        scene.render.filepath='//AtlasRefit-preview.png'
        bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
    if 'export' in args or 'pack' in args:
        import packing
        if 'export' in args:assert 'load' in args
        for p in rig.mounts.values():p.location-=Vector(p['rack'])
        target=PRESENTATION/RACK
        if 'export' in args:
            target.mkdir(parents=True,exist_ok=True)
            save_rig(target/(RACK+'Rig.json'),0,0)
        packing.run(RACK,target,'export' in args,isolate=True)
    elif 'render' in args:
        scene.render.filepath=str(OUT/'rack.png')
        bpy.ops.render.render(write_still=True)


if __name__=='__main__':
    main(sys.argv[sys.argv.index('--')+1:])
