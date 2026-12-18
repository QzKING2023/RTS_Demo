"""Conservative straight-lane check against exported triangles in the proposed 02B layout.
This is an art check, independent of the C0 allocator and its exit reservations.
"""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
folder=Path(__file__).resolve().parent
sys.path[:0]=[str(folder),str(folder.parent/"T1")]
from architecture import *


def read(name, scale):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(PRESENTATION/name/(name+".fbx")))
    parts={}
    for ob in bpy.context.scene.objects:
        key,level=ob.name.split('_')
        pts=[(ob.matrix_world @ v.co + Vector((0,0,1)))*scale for v in ob.data.vertices]
        parts[key,int(level)]=[tuple(pts[i] for i in f.vertices) for f in ob.data.polygons]
    return parts


def clip(poly,axis,bound,sign):
    result=[]
    if not poly: return result
    prev=poly[-1]
    for pt in poly:
        sa=(prev[axis]-bound)*sign>=0
        sb=(pt[axis]-bound)*sign>=0
        if sa!=sb:
            result.append(prev.lerp(pt,(bound-prev[axis])/(pt[axis]-prev[axis])))
        if sb: result.append(pt)
        prev=pt
    return result


def check(unit, detail, vehicle, width, height, name, work):
    # A prism sweeps the complete door depth, from the inside of the recess out to daylight.
    # The actual door/rail strokes are local to the exported parent; no change to simulation.
    # The highest surface marks sit at .204 and .374. Clear both by .001.
    datum, back = ((.205,-1.08) if unit==175 else (.375,3.1))
    side,roof = 10.0,10.0
    for (key, level), triangles in parts.items():
        if level!=detail: continue
        dx=work*{"WestDoor":-1.245, "EastDoor":1.245, "Trolley":-1.039, "Hoist":-1.039}.get(key,0)
        dy=-1.159*work if key in ("Rail","Trolley","Hoist") else 0
        dz=-.219*work if key=="Hoist" else 0
        offset=Vector((dx,dy,dz))
        for tri in triangles:
            poly=clip([v+offset for v in tri],1,back,-1)
            poly=clip(poly,2,datum,1)
            if not poly: continue
            in_path=clip(clip(poly,0,width,-1),0,-width,1)
            if in_path:
                roof=min(roof,min(v.z for v in in_path)-datum-height)
            below=clip(poly,2,datum+height,-1)
            if below:
                side=min(side,max(min(pt.x for pt in below),-max(pt.x for pt in below))-width)
    print("LANE", unit, "LOD", detail, vehicle, name, "side", round(side*2/3,4),
          "roof", round(roof*2/3,4), "world units", flush=True)
    return min(side,roof)>0


vehicles={}
for unit, title in [(106,'Engineer'),(111,'Linebacker')]:
    parts=read(title,.9)  # chassis radius .6, at 2/3 world unit per workshop unit
    points=[v for (key,l),tris in parts.items() if l==0 for tri in tris for v in tri]
    vehicles[unit]=(max(abs(v.x) for v in points), max(v.z for v in points))
    print("VEHICLE",unit,"half-width, height",vehicles[unit])
success=True
for unit in (175,108):
    parts=read(NAMES[unit],CELLS[unit])
    for level in range(3):
        for vehicle,(width,height) in vehicles.items():
            if unit==175:
                if vehicle==106:
                    success &= check(unit,level,vehicle,width,height,"open",1)
                    assert not check(unit,level,vehicle,width,height,"closed (negative control)",0)
            else:
                success &= check(unit,level,vehicle,width,height,"rest",0)
                success &= check(unit,level,vehicle,width,height,"lowered",1)
assert success, "Obstruction above bed in the proposed exit"
print("CLEAR")
