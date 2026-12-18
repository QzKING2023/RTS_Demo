"""v03-p02. Recess the folded hatch, guide rails and the non-rotating bearings in all LODs.
Works on an unposed v03-p01 production file. All measurements below are in world units.
"""
import bpy,sys
from pathlib import Path
from mathutils import Vector
from math import copysign
HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))

def repair(sc,rig):
    assert sc['finish']=='v03-p01'
    for level,layer in rig.layers.items():
        layer.hide_viewport=False
        bpy.context.view_layer.update()
        plant=rig.mounts[level,'Plant']
        def move_to_frame(ob):
            # A fixed hinge pin is part of the frame, not the moving door.
            world=ob.matrix_world.copy()
            for old in list(ob.users_collection):old.objects.unlink(ob)
            rig.collections[level,'Plant'].objects.link(ob)
            ob.parent=plant
            ob.matrix_world=world
        for ob in list(layer.all_objects):
            if ob.type!='MESH' or ob.hide_render:continue
            role=ob.parent.get('role')
            k=ob.name.split('.')[0]
            if role=='Ramp' and k in ('Ramp hinge','Hinge boss'):
                move_to_frame(ob)
                continue
            if role=='Hatch' and k=='Hinge':
                move_to_frame(ob)
                ob.location.x+=copysign(.214/4,ob.location.x)
                continue
            if role not in ('Plant','Crane'):continue
            if role=='Plant' and k=='Ramp jamb':
                ob.location.x+=copysign(.028/4,ob.location.x)
            if role=='Plant' and k=='Running light':
                ob.location.x=copysign(1.227/4,ob.location.x)
                ob.location.z-=.143/4
            if k not in ('Yard floor','Crown rail','Running light','Overhead trolley','Crossbar',
                          'Fore deck','Rear deck','Rail'):continue
            matrix=ob.matrix_world.copy()
            inv=matrix.inverted()
            for vertex in ob.data.vertices:
                x,y,z=4*(matrix@vertex.co)
                if k=='Yard floor' and y>6.52:
                    y=6.519+.033*min(1,max(0,(z-.195)/.081))
                elif k=='Crown rail' and y>5.61:y-=.631
                elif k=='Running light' and y>5.61:y-=.744
                elif k in ('Overhead trolley','Crossbar') and abs(x)>1.11:x-=copysign(.137,x)
                elif k in ('Fore deck','Rail') and level==2:
                    if k=='Fore deck':z=2.66 if z<2.7 else 2.834
                    else:z=2.666 if z<2.65 else 2.832
                elif k=='Rear deck' and level==2 and z<2.65:z=2.665
                vertex.co=inv@Vector((x*.25,y*.25,z*.25))
            ob.data.update()
        layer.hide_viewport=layer.hide_render=level!=0
        bpy.context.view_layer.update()
    sc['finish']='v03-p02'

if __name__=='__main__':
    from finish import attach,rig,hashfile,MODEL,NEAR_SOURCE,OUT
    sc=bpy.context.scene
    previous=MODEL.parent/'Prior/v03-p01/Colossus/Colossus.blend'
    assert Path(bpy.data.filepath)==previous and sc['design_hash']==hashfile(NEAR_SOURCE)
    attach(sc)
    repair(sc,rig)
    bpy.context.preferences.filepaths.save_version=0
    dest=OUT.parent/'Studio'/'Colossus-p02.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(dest),compress=True,relative_remap=True)
    print('REVISED',dest,hashfile(dest))
