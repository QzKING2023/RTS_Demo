"""One-way GLB receive. Save every raw import before touching anything. Never rebuild the design."""
from pathlib import Path
import sys,math
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy,numpy as np
from mathutils import Vector,Matrix
from transfer import get
from yard import *
from review import unpack_glb
def vec(a):return Vector((a[0],-a[2],a[1]))
def world(p):return (p[0],p[2],-p[1])
def select_handoff(uid):
    rec,d=get(uid)
    data=read(d/'assembly.json');mats=read(d/'materials.json')
    assert data['design']==rec
    for file,h in read(d/'handoff.json')['hashes'].items():
        assert sha(d/file)==h,file
    return d,data,mats['materials']
def native_save(path):
    assert not path.exists(),path
    bpy.ops.wm.save_as_mainfile(filepath=str(path),copy=True,compress=True,relative_remap=True)
def arrange(assembly):
    scene=bpy.context.scene
    groups=assembly['groups'];mounts={}
    for name,g in groups.items():
        pivot=bpy.data.objects.new('Pivot / '+name,None)
        scene.collection.objects.link(pivot)
        pivot.empty_display_size=.055
        pivot['role']=name
        if g['axis']:
            pivot['axis']=g['axis'];pivot['range']=g['range'];pivot['pose']=g['pose']
        pivot.parent=mounts.get(g['parent'])
        origin=vec(groups[g['parent']]['pivot']) if pivot.parent else Vector()
        pivot.location=vec(g['pivot'])-origin
        mounts[name]=pivot
    bpy.context.view_layer.update()
    for part in assembly['parts']:
        obj=scene.objects[part['name']]
        root=mounts[part['group']]
        orig=obj.matrix_world.copy()
        obj.data.transform(root.matrix_world.inverted()@orig)
        obj.parent=root;obj.matrix_parent_inverse=Matrix.Identity(4)
        obj.matrix_basis=Matrix.Identity(4)
        obj['source_node']=part['name'];obj['group']=part['group']
    for name,m in assembly['markers'].items():
        parent=mounts[m['group']]
        anchor=bpy.data.objects.new('Socket / '+name,None)
        scene.collection.objects.link(anchor)
        anchor.parent=parent;anchor.empty_display_type='ARROWS';anchor.empty_display_size=.032
        anchor['socket']=name;anchor['direction']=m['direction']
        anchor.location=vec(m['position'])-vec(groups[m['group']]['pivot'])
        anchor.rotation_euler=vec(m['direction']).to_track_quat('Y','Z').to_euler()
    bpy.context.view_layer.update()
    for g in groups:
        assert (mounts[g].matrix_world.translation-vec(groups[g]['pivot'])).length<1.e-6
    for name,tag in assembly['markers'].items():
        assert (scene.objects['Socket / '+name].matrix_world.translation-vec(tag['position'])).length<1e-6,name
    scene['unit_id']=assembly['spec']['id'];scene['approved_version']=assembly['spec']['version']
    scene['source_sha256']=sha(HERE/'Design'/str(scene['unit_id'])/scene['approved_version']/assembly['source'])
def stage_pose(a,t):
    for name,g in a['groups'].items():
        p=bpy.data.objects['Pivot / '+name];axis=g['axis']
        home=vec(g['pivot'])-(vec(a['groups'][g['parent']]['pivot']) if g['parent'] else Vector())
        p.location=home;p.rotation_euler=(0,0,0)
        if not axis:continue
        vector=vec([int(q==axis[-1]) for q in 'XYZ'])
        if axis.startswith('linear'):p.location=home+vector*(g['pose']*t)
        else:p.rotation_euler=vector*math.radians(g['pose']*t)
    bpy.context.view_layer.update()
def check(d,a,mats,stage,frame=0):
    scene=bpy.context.scene
    mesh={ob.name:ob for ob in scene.objects if ob.type=='MESH'}
    assert set(mesh)=={p['name'] for p in a['parts']}
    vs_worst=uv_worst=0.;count=0
    if stage!='raw':stage_pose(a,frame)
    from flight import scenery
    reg=list(unpack_glb((d/a['file']).read_bytes()))
    sim=dict(groups=a['groups'],meshes=[],spec=a['spec'])
    for name,mat,p,vs,idx,uv in reg:
        home=a['groups'][role(a['spec'],name)]['pivot']
        sim['meshes'].append([name,mat,np.asarray(vs).reshape(-1,3)+np.asarray(p)-np.asarray(home),idx])
    view=dict(spec=a['spec'],materials=mats,parts=[])
    for (name,mat,p,vs,idx,uv),(key,source) in zip(reg,scenery(sim,frame)):
        assert key==name
        obj=mesh[name];data=obj.data;paint=data.materials[0]
        assert paint and len(data.materials)==1 and paint.name==mat['name'],name
        assert len(data.uv_layers)==1 and len(data.loops)==len(idx)
        verts=np.empty(len(data.vertices)*3,dtype=np.float32)
        data.vertices.foreach_get('co',verts)
        rot=np.array(obj.matrix_world)
        points=(verts.reshape(-1,3)@rot[:3,:3].T+rot[:3,3])[:,(0,2,1)]
        points[:,2]*=-1
        li=np.empty(len(idx),dtype=np.int32);data.loops.foreach_get('vertex_index',li)
        actual=points[li]
        tex=np.empty(len(idx)*2,dtype=np.float32)
        data.uv_layers[0].data.foreach_get('uv',tex)
        tex=tex.reshape(-1,2);tex[:,1]=1.-tex[:,1]
        uvError=float(np.abs(tex-np.asarray(uv).reshape(-1,2)[np.asarray(idx)]).max())
        err=float(np.abs(actual-source.reshape(-1,3)).max())
        assert err<3.e-6 and uvError<2.e-6,(name,err,uvError,actual[:2],source[0,:2])
        assert not data.shape_keys and not obj.modifiers
        vs_worst=max(vs_worst,err);uv_worst=max(uv_worst,uvError)
        count+=len(idx)//3
        if stage=='reopen':
            rgb=paint.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value[:3]
            assert max(abs(v-w) for v,w in zip(rgb,mats[paint.name]['glb']['baseColorFactor']))<1e-5
            view['parts'].append([name,paint.name,actual.flatten().round(7).tolist(),list(rgb)])
    if stage=='reopen':dump(WORK/'Reception'/str(a['spec']['id'])/('pose.json' if frame else 'rest.json'),view)
    print('PASS',stage,frame,count,'triangles',vs_worst,uv_worst,flush=True)
    return dict(stage=stage,frame=frame,meshes=len(mesh),triangles=count,maxPositionError=vs_worst,maxUVError=uv_worst)
def run(uid):
    d,a,mats=select_handoff(uid)
    raw=d/'import.blend';received=d/'receiver.blend'
    if not raw.exists():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=str(d/a['file']),merge_vertices=False)
        native_save(raw)
    bpy.ops.wm.open_mainfile(filepath=str(raw))
    checks=[check(d,a,mats,'raw')]
    if not received.exists():
        arrange(a);checks.append(check(d,a,mats,'parented'))
        native_save(received)
    bpy.ops.wm.open_mainfile(filepath=str(received))
    for t in [0,1]:checks.append(check(d,a,mats,'reopen',t))
    assert not bpy.data.libraries and not [im.name for im in bpy.data.images if im.filepath and not im.packed_file]
    manifest=d/'receive-check.json'
    result=dict(application=bpy.app.version_string,files={p.name:sha(p) for p in (raw,received,d/'handoff.json')},groups=len(a['groups']),markers=len(a['markers']),source=sha(d/a['source']),checks=checks)
    if not manifest.exists():dump(manifest,result)
    else:assert result['files']==read(manifest)['files']
    print(stamp(),'RECEIVED',uid,a['spec']['version'],len(a['groups']),len(a['markers']),flush=True)
if __name__=='__main__':
    for uid in map(int,sys.argv[sys.argv.index('--')+1:]):run(uid)
