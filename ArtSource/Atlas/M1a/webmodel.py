"""Run with Blender. Build a self-contained design viewer from the six delivery FBXs."""
import base64
import gzip
import json
from pathlib import Path
import struct
import sys

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent/'T1'))
from foundry import ROOT, PRESENTATION, palette, finishes, paints

SITE = ROOT/'Builds/AtlasM1a/Gallery'
NAMES = {175:'CoreBase', 108:'UniversalFactory', 107:'MassExtractor', 109:'Generator',
         106:'Engineer', 111:'Linebacker'}
STRIDE = struct.Struct('<fffbbbBHH')
AO_SIZE = 1024
Z = Vector((0, 0, 1))


def parts(name, stream):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(PRESENTATION/name/(name+'.fbx')))
    output = [[], [], []]
    for obj in sorted(bpy.context.scene.objects, key=lambda o:o.name):
        role, level = obj.name.rsplit('_', 1)
        mesh = obj.data
        ao, finish = mesh.uv_layers
        transform = obj.matrix_world
        pivot = transform.translation + Z
        normal = transform.to_3x3().inverted().transposed()
        base = len(stream)
        # Positions and pivots are kept in FBX space, with the sole translated to z=0.
        coords = [transform @ vertex.co + Z for vertex in mesh.vertices]
        rows = []
        for i, loop in enumerate(mesh.loops):
            n = (normal @ mesh.corner_normals[i].vector).normalized()
            uv = ao.data[i].uv
            paint, flags = finish.data[i].uv
            index = int(paint*16)
            assert 0 <= index < 14 and round(flags) in (0, 1, 2)
            assert -.001 < min(uv) and max(uv) < 1.001
            rows.append(STRIDE.pack(*coords[loop.vertex_index], *(round(a*127) for a in n),
                                    index+16*round(flags),
                                    *(max(0,min(65535,round(a*65535))) for a in uv)))
        for t in mesh.loop_triangles:
            for i in t.loops:
                stream.extend(rows[i])
        count = len(mesh.loop_triangles)*3
        assert len(stream)-base == count*STRIDE.size
        output[int(level)].append(dict(name=role, pivot=list(pivot), start=base//STRIDE.size, count=count))
    assert all({p['name'] for p in lod} == {p['name'] for p in output[0]} for lod in output)
    return output


def occlusion(name):
    img=bpy.data.images.load(str(PRESENTATION/name/(name+'AO.png')))
    img.colorspace_settings.name='Non-Color'
    assert tuple(img.size)==(2048,2048) and img.channels==4
    channel=np.empty(2048*2048*4,dtype=np.float32)
    img.pixels.foreach_get(channel)
    # A 2x2 box filter preserves coverage of UV islands. Source textures stay untouched.
    red=channel.reshape(AO_SIZE,2,AO_SIZE,2,4)[...,0].mean(axis=(1,3))
    return np.round(red.clip(0,1)*255).astype(np.uint8).tobytes()


def build():
    bpy.ops.wm.open_mainfile(filepath=str(HERE.parent/'AtlasM1a.blend'))
    scene = {int(o.name.split()[0]):dict(pos=list(o.location),size=o.scale.x,yaw=o.rotation_euler.z)
             for o in bpy.context.scene.objects if o.instance_collection}
    assert scene.keys()==NAMES.keys()
    stream=bytearray()
    for key,name in NAMES.items():
        lods=parts(name,stream)
        scene[key]['lods']=lods
        print('WEB',key,[sum(p['count'] for p in lod)//3 for lod in lods],flush=True)
    vertex_bytes=len(stream)
    for key,name in NAMES.items():
        scene[key]['ao']=len(stream)
        stream.extend(occlusion(name))
    finishes()
    meta=dict(scene=scene, aoSize=AO_SIZE, vertexBytes=vertex_bytes, stride=STRIDE.size,
              seats=[palette['Seat'+side+str(n)] for side in 'AB' for n in range(1,5)]
                    +[palette['TurretHighlight']],
              pigments=[list(p.diffuse_color[:3]) for p in paints])
    compressed=gzip.compress(stream,compresslevel=6,mtime=0)
    cache=ROOT/'Logs/AtlasM1a/Web'
    cache.mkdir(exist_ok=True,parents=True)
    (cache/'data.gz').write_bytes(compressed)
    (cache/'models.json').write_text(json.dumps(meta,separators=(',',':')),encoding='utf-8')
    print('WEB packed',vertex_bytes,len(stream),len(compressed),flush=True)


def publish():
    cache=ROOT/'Logs/AtlasM1a/Web'
    html=(HERE/'viewer.html').read_text(encoding='utf-8')
    for k,v in {
        '/*META*/':(cache/'models.json').read_text(encoding='utf-8'),
        '/*DATA*/':base64.b64encode((cache/'data.gz').read_bytes()).decode('ascii'),
        '/*STILL*/':base64.b64encode((ROOT/'docs/replays/atlas/m1a/site.jpg').read_bytes()).decode('ascii')
    }.items():
        assert html.count(k)==1
        html=html.replace(k,v)
    SITE.mkdir(exist_ok=True,parents=True)
    out=SITE/'Atlas-M1a-3D.html'
    out.write_text(html,encoding='utf-8')
    print('WEB delivered',out.stat().st_size,flush=True)


if __name__=='__main__':
    if 'template' not in sys.argv:
        build()
    if 'data' not in sys.argv:
        publish()
