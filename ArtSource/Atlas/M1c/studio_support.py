"""Common rig contract. Model units are half the site width. Up Z, forward -Y."""
from industrial import *
from catalog import family, tier
import json


def save_rig(path, code, cells):
    def read(level):
        data=[]
        for (l,name),pivot in rig.mounts.items():
            if l!=level: continue
            sockets=[]
            for ob in sorted((c for c in pivot.children if 'socket' in c),key=lambda c:c['socket']):
                x,y,z=ob.location
                sockets.append(dict(name=ob['socket'],point=[round(v,6) or 0.0 for v in (-x,z,-y)]))
            data.append(dict(name=name,parent=pivot.parent['role'] if pivot.parent else '',sockets=sockets))
        return data
    data=read(0)
    assert all(data==read(level) for level in (1,2))
    path.write_text(json.dumps(dict(id=code,cells=cells,parts=data),indent=2)+'\n',encoding='utf-8')

def points(level):
    return [o.matrix_world @ v.co for o in rig.layers[level].all_objects
            if o.type=='MESH' for v in o.data.vertices]


def validate(code):
    for level, layer in rig.layers.items():
        layer.hide_viewport = False
        bpy.context.view_layer.update()
        bounds=[(round(min(a),6),round(max(a),6)) for a in zip(*points(level))]
        print('ENVELOPE',code,level,bounds,flush=True)
        for role in ('Foundation','Upper'):
            assert (rig.mounts[level,role].matrix_world.translation-Vector((0,0,1))).length<.00001
        assert abs(bounds[2][0])<.0001 and all(max(abs(a),abs(b)) <= 1.00001 for a,b in bounds[:2])
        layer.hide_viewport=layer.hide_render=level!=0


def pose(code):
    def pivot(name):return rig.mounts[0,name]
    if (0,'Crown') in rig.mounts:
        pivot('Crown').rotation_euler.z=radians(-47 if family(code)!=3 else -68)
    if (0,'Leaf') in rig.mounts:
        pivot('Leaf').rotation_euler.x=radians(-[9,17,0,0,0][family(code)])
    if (0,'Cap') in rig.mounts:
        pivot('Cap').location.z+=.085
    if (0,'Band') in rig.mounts:
        pivot('Band').rotation_euler.z=radians(43)
    if (0,'Beacon') in rig.mounts:
        for ob in pivot('Beacon').children: ob.hide_render=True
