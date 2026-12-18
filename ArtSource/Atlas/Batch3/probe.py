"""Read Blender FBX data and inspect exported normals and degenerate triangles."""
import sys
from pathlib import Path
import bpy
p=Path(__file__).resolve().parents[3]/'Builds/AtlasBatch3/Work/Production'
for uid in sys.argv[sys.argv.index('--')+1:]:
    f=next((p/uid/'Export').glob('*.fbx'))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(f))
    for ob in bpy.context.scene.objects:
        m=ob.data
        q=[v.vector.length for v in m.corner_normals]
        bad=[f for f in m.polygons if f.area<1.e-10 or min(q[i] for i in f.loop_indices)<.98]
        if len(m.uv_layers)!=2 or bad:
            print('ISSUE',uid,ob.name,len(m.uv_layers),min(q),len(bad),'range',min(t.area for t in bad),max(t.area for t in bad))
            for f in bad[:3]:
                print('face',f.index,'normal',list(f.normal),'area',f.area,[(round(m.vertices[v].co.x,7),round(m.vertices[v].co.y,7),round(m.vertices[v].co.z,7)) for v in f.vertices])
