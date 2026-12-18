"""Apply recorded Unity mechanical poses to the near workbench in an unsaved background scene."""
from pathlib import Path
import bpy,sys,json
from math import radians
from mathutils import Vector,Quaternion,Matrix
HERE=Path(__file__).resolve().parent
OUT=HERE.parents[2]/'Builds/AtlasBatch4'
sys.dont_write_bytecode=True
sys.path[:0]=[str(HERE),str(HERE.parent/'T1')]
from check_motion import load
import view

def pose(sc,src,mode,frame):
    details=next(g for g in sc.collection.children if g.get('detail')==0)
    mounts={o['role']:o for o in details.all_objects if 'role' in o}
    parts,points,frames=src
    assert set(mounts)==set(parts)
    for k,v in zip(parts,frames[mode][frame,2:].reshape(-1,7)):
        x,y,z,i,j,h,w=v
        ob=mounts[k]
        ob.location=Vector((x,-z,y))*.25
        if k=='Hull':ob.location.z+=1.
        ob.rotation_mode='QUATERNION'
        ob.rotation_quaternion=Quaternion((w,i,-h,j))
    bpy.context.view_layer.update()

def capture(sc,key,src,mode,frame,eye,target,width,res,ref=False):
    pose(sc,src,mode,frame)
    view.camera(sc,Vector(eye)*.25,Vector(target)*.25,width*.25,res)
    item=None
    if ref:
        route=next(row for row in json.loads((OUT/'Shape/egress.json').read_bytes())['vehicles'] if row['id']==115)
        y,z,a=route['stations'][93]
        path=HERE.parent/'Hammer/Hammer.blend'
        with bpy.data.libraries.load(str(path),link=True) as (data,loaded):
            loaded.collections=[next(c for c in data.collections if c.startswith('01 '))]
        item=bpy.data.objects.new('115 Hammer',None)
        sc.collection.objects.link(item)
        item.instance_type='COLLECTION'
        item.instance_collection=loaded.collections[0]
        item.location=Vector((0,y,z))*.25
        item.rotation_euler=(Matrix.Rotation(radians(-a),3,'X')@Matrix.Rotation(radians(180),3,'Z')).to_euler()
        item.scale=(route['radius']*.25,)*3
    dest=OUT/'Gallery'/('122-'+sc['finish']+'-'+key+'.png')
    view.still(sc,dest,30 if key=='hero' else 17)
    if item:bpy.data.objects.remove(item,do_unlink=True)

def main(args):
    sc=bpy.context.scene
    assert sc['finish'] in ('v03-p02','v02-p01')
    new=sc['finish']=='v03-p02'
    source=OUT if new else OUT/'Prior/v02'
    src=load(source/'Stage/colossus.bin',44 if new else 38)
    view.gpu(sc)
    shots={
        'hero':('Operation',0,(17.2,-20.4,14.6),(0,0,2.55),19.62,(2432,1728)),
        'side':('Operation',0,(28,0,5.09),(0,0,3.92),17.865,(2048,1120)),
        'plan':('Operation',0,(0,0,32),(0,0,2.9),17.856,(1856,1856)),
        'aa':('Operation',0,(19,-4.4,10.46),(3.394,0,2.9),6.241,(1776,1184)),
        'exit':('Launch',14,(14.5,24.6,13.6),(0,.85,2.48),19.95,(2160,1520),True),
        'shut':('Sealed',0,(14.5,24.6,13.6),(0,.85,2.48),19.95,(2160,1520))}
    for k in args:capture(sc,k,src,*shots[k])
if __name__=='__main__':main(sys.argv[sys.argv.index('--')+1:])
