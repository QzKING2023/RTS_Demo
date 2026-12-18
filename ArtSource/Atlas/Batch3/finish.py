"""Refit the approved Blender receiver in place and save a separate production copy. No shape regeneration."""
from pathlib import Path
import sys,math,hashlib,json
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),str(here.parent/'M1a'),str(here.parent/'T1')]
from workshop import lighting,equipment,load_source
from foundry import *
from receive import select_handoff,read,dump,sha,stamp,vec,world,WORK,ROOT
import packing
import numpy as np
from collections import defaultdict
STUDIES={114:('Cutter',1),117:('Depthguard',2),142:('Bulwark',3),119:('Ironclad',3),
         143:('Mariner',2),144:('Harbormaster',3),104:('Sounder',2),120:('Undertow',3)}
def move_to(o,c):
    for old in list(o.users_collection):old.objects.unlink(o)
    c.objects.link(o)
def reset():
    rig.layers.clear();rig.mounts.clear();rig.collections.clear();rig.level=0
    paints.clear()
def bounds(verts):
    return [(min(a),max(a)) for a in zip(*verts)]
def pts(mesh):return [v.co.copy() for v in mesh.vertices]
def delta(v):
    b=bounds(v)
    return Vector([hi-lo for lo,hi in b])
def weld(data):
    # Arachne's GLB stores split corners. Reconnect locally only, retaining marked UV seams.
    bm=bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.0000008)
    bmesh.ops.dissolve_degenerate(bm,edges=bm.edges[:],dist=.0000006)
    bmesh.ops.dissolve_limit(bm,angle_limit=.00028,verts=bm.verts[:],edges=bm.edges[:],use_dissolve_boundaries=False)
    # Keep the imported, independent normals on decals. Do not invert flat unclosed signage.
    bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.calc_area()<2e-10],context='FACES')
    bm.normal_update()
    bm.to_mesh(data);bm.free()
    if data.has_custom_normals:
        data.normals_split_custom_set_from_vertices([(0.,0.,0.) for _ in data.vertices])
    for p in data.polygons:p.use_smooth=False
    data.update()
    assert len(data.polygons),data.name
def finish_shutter(uid,o,group):
    """Keep the original hinge and face curvature. Recessed return faces close the open back."""
    key=o['source_node']
    if uid not in (104,120) or not key.startswith('Shutter'):return
    w,h,cap=(.107134,.107,.122) if uid==120 else (.082806,.071,.086)
    px,_,pz=group['pivot']
    s=math.copysign(1,px)
    z0=pz-.002-cap*(1-.563**2)
    bm=bmesh.new();bm.from_mesh(o.data)
    inner={}
    for v in bm.verts:
        x,y,z=world(v.co)
        ox=x+px;oy=y
        x=(ox-s*w*.362)*.948+s*w*.362
        y*=.975
        depth=z+pz-z0-cap*(1-(ox/w)**2-(oy/h)**2)
        z+=cap*((ox**2-x**2)/(w*w)+(oy**2-y**2)/(h*h))
        v.co=vec((x-px,y,z))
        if abs(depth+.00032)<.000003:inner[v]=v.co+Vector((0,.00168,0))
    if not key.endswith('Warning'):
        leaves=[tuple(reversed(f.verts[:])) for f in bm.faces if all(v in inner for v in f.verts)]
        assert leaves,(uid,key)
        back={v:bm.verts.new(co) for v,co in inner.items()}
        for boundary in leaves:bm.faces.new([back[v] for v in boundary])
        o['return_faces']=len(leaves)
    bm.normal_update()
    bm.to_mesh(o.data);bm.free()
    o['finish_note']='v03 hinge and surface retained. Narrowed gasket, fitted inside lining.'
def notch(uid,o,scale):
    if uid==120 and o.name in ('Hull.Recovery.Ink','Hull.Recovery.Alloy'):
        # Seat the inner cap below the lining of the operable dorsal shutter.
        for v in o.data.vertices:
            x,y,z=world(v.co)
            if abs(x-.081)<.049 and abs(z+.817)<.049 and y>.253:
                v.co.z=min(y,.2554 if o.name.endswith('Ink') else .25592)
        return
    if uid!=142 or o.name!='Hull.Citadel.Alloy':return
    # Trim only the two aft lower corners inside the bridge plating. Keep v03 mount pivots.
    for v in o.data.vertices:
        x,y,z=world(v.co)
        if z<-.48 and y<.55:
            if abs(x)>.30:z+=.074
            else:x*=.84
            v.co=vec((x,y,z))
    o['finish_note']='Clearance behind the bridge at original v03 AA pivots'
def near_edges(o,slot,r):
    key=o['source_node']
    if key.startswith(('Shutter','Hull.Pressure.','Hull.Recovery.','Hull.Array.','Hull.Chine.','JetC.','Hull.Sonar.')):return
    if slot not in (GUN,DARK,GREY,SILVER,WHITE,IRON,ALLOY):return
    if any(n in key for n in ('Propulsion','Duct','Tubes','ASW','Hatch.Steel','Vanes.Steel','Engine.Steel','Mullion','Moor','Guard','Whip','Lamp','Rails','Louvres','Cooling','Pin','Hinge','Barrel','Recoil','Slide','Guide','Launch','Fascia','Perimeter','Crossing','Gutter','Touchdown','Fender','Stencil','Sash','Frame','Rail','Name','Crown.Ink','JetL','JetR','Radar.Steel','Wires','Sleeve','Tube.','Safety','Insignia','ForePitch','Pitch.','AftMark','Number','Ports','Quarterdeck.Steel')):return
    if len(o.data.polygons)>180:return
    spans=sorted(delta(pts(o.data)))
    if min(spans)<.007/r or spans[1]<.042/r or spans[2]<.076/r:return
    width=min(.008,.104*spans[0],spans[1]*.031,.0049/r if slot==IRON else .0082/r)
    if 'Shell.' in key or 'Run.' in key or 'Keel.' in key:width=min(width,.0028/r)
    if width<.0006:return
    m=o.modifiers.new('Rolled edge','BEVEL')
    m.limit_method='ANGLE';m.angle_limit=radians(33);m.width=width;m.segments=1;m.harden_normals=False
    m.use_clamp_overlap=True
    o.data.materials.append(paints[slot]);m.material=1
    o['rolled']=1;o['keep']=1
def restore(scene,a,materials,uid):
    radius=a['spec']['radius'];shift=-a['bounds'][1][0]/radius
    level=bpy.data.collections.new('01 • Workbench')
    scene.collection.children.link(level);level['detail']=0;rig.layers[0]=level
    mats={k:v['slot'] for k,v in materials.items()}
    for key,g in a['groups'].items():
        root=scene.objects['Pivot / '+key]
        c=bpy.data.collections.new('0 / '+key);level.children.link(c)
        rig.collections[0,key]=c;rig.mounts[0,key]=root
        move_to(root,c);root.name=key+' pivot 0'
        root.location/=radius
        if not g['parent']:root.location.z+=shift
        if g['axis'] and g['axis'].startswith('linear'):
            root['pose']=g['pose']/radius
            root['range']=[q/radius for q in g['range']]
        root['source_pivot']=g['pivot'];root['detail']=0
        for o in list(root.children):
            if 'role' in o:continue
            move_to(o,c)
            if 'socket' in o:
                o.location/=radius;o.name=o['socket']+' 0';continue
            assert o.type=='MESH' and o['group']==key and o.location.length<.000001,o.name
            slot=mats[o.data.materials[0].name]
            o.data.materials.clear();o.data.materials.append(paints[slot])
            o.data.name=o.name+' editable';o['slot']=slot
            notch(uid,o,radius)
            finish_shutter(uid,o,g)
            o.data.transform(Matrix.Scale(1./radius,4))
            weld(o.data)
            near_edges(o,slot,radius)
    bpy.context.view_layer.update()
    for key,g in a['groups'].items():
        expected=vec(g['pivot'])/radius+Vector((0,0,shift))
        assert (rig.origin(key)-expected).length<.000001,key
    assert len([o for o in level.all_objects if 'source_node' in o])==len(a['parts'])
    for name,pos in [('Center',(0,(a['bounds'][1][0]+a['bounds'][1][1])*.5,0)),('Keel',(0,a['bounds'][1][0],0)),('Wreck',(0,0,-a['size'][2]*.125)),('Bow',(0,0,a['bounds'][2][1])),('Stern',(0,0,a['bounds'][2][0]))]:
        part('Hull');marker(name,vec(pos)/radius+Vector((0,0,shift)))
    bpy.context.view_layer.update()
    return radius,shift
def simplify(layer,key,o,level,spec):
    # Retain primary layers and every independent moving part. Remove fine fittings by purpose.
    name=o['source_node'];slot=o['slot']
    tri=len(o.data.loop_triangles)
    pieces=name.split('.');feature=pieces[1] if key=='Hull' else pieces[0]
    plate=feature in ('Shell','Keel','Boot','Deck','Belt','Cuirass','Run','Flare','FlightDeck','Lane','Gutter','Launch','Catapult','Touchdown','WorkPad','Sash') and key=='Hull'
    sub=spec['id'] in (104,120)
    if sub:
        if feature in ('Cooling','Grille','Hinge','Pivot','Access','JetR') or name in ('Hull.Array.Mechanism','Hull.Sonar.Mechanism','Hull.Nacelle.Gunmetal','Hull.Tail.Gunmetal'):return
        if name.startswith('Hull.Recovery.') and key=='Hull':return
        if name.startswith('Shutter') and name.endswith('.Warning'):return

        plate=True
    if key=='Hull' and not plate:
        if feature in ['Numeral','Gutter','Name','Ports','Lettering','Perimeter','Mullions','Frames','Frame','Fascia','Moor','Cleats','Walk','Hatch','Stow','Bollard','Wires','Safety','Crossing','Catwalk','Rail','Rails','Underframe','Fender','Trim','Guide','Mooring','AftMark','Lane','Whip']:return
        if name in ('Hull.Engine.Steel','Hull.Vanes.Steel','Hull.Tubes.Ink','Hull.ASW.Ink'):
            if name.endswith('Steel') or level==2:return
        if slot==CHALK and feature not in ('Insignia','Sigil','Launch','Touchdown','Number'):return
        if level==2:
            if feature in ('Cooling','TrunksExtra','Louvers','Louvres','Tubes','Intakes','Optics','Quarterdeck','Propulsion','Duct','Cells','Truss','Vanity','Outrigger','Hinge','Signal','Lift','Apron','Insignia','Number','Letters','Sigil','Launch','Touchdown','Thickness','Races','Race','Bollards','Name','Plate','ASW','PointDefense','Nose','MastLight','Walk','Hooks','Engine','Vanes','Casing','Anchor','Mark','TrunkTop','Support','Davit','WorkPad','Turntable','Lamps','Guides','Stabilizer','Edge','Caps','Port','Rim','DeckLights','Cleat','Gate','Vents','Fittings','FinsDetail','Intake','Scope','Badges'):return
            if slot in (CHALK,GOLD,LED,TAIL) and not any(k in name for k in ['Mast.Beacon','Beacon','Light.Lamp','Whip','Crown.','Signal.']):return
            if slot==RUB and feature not in ('Shell','Boot','Flare'):return
            if feature in ('Catapult','Sash') and slot not in (TEAM,ION):return
    if level==2 and key!='Hull':
        if key.startswith('Bay') and slot!=SILVER:return
        if key.startswith('AftBay') and slot!=SILVER:return
        if key.startswith('Service') and slot in (GOLD,TEAM,ION,ALLOY) and not key.endswith('Wrist'):return
        if key.startswith('Guard') or key.startswith('AA') or key.startswith('Point'):
            if slot in (TEAM,):return
        if 'Recoil' in key or 'Slide' in key or 'Barrel' in key:
            if slot in (TEAM,RUB):return
        if key in ('Main','Fore','Upper','MountA','MountB','MountY') and slot not in (SILVER,WHITE,GUN,DARK,TEAM):return
        if key in ('Radar','Optic') and slot not in (GUN,DARK,WHITE,ION):return
    width=delta(pts(o.data))
    size=max(width)
    if level==2 and key=='Hull' and size<.108 and slot not in (TEAM,ION,TAIL):return
    obj=bpy.data.objects.new(name+' L'+str(level),o.data.copy())
    obj['source_node']=name;obj['group']=key;obj['slot']=slot
    obj.parent=rig.mounts[level,key];obj.location=o.location
    layer.objects.link(obj)
    data=obj.data
    if len(data.materials)>1:data.materials.pop(index=1)
    while data.uv_layers:data.uv_layers.remove(data.uv_layers[0])
    if plate or slot in (TEAM,ION,IRON) and key=='Hull':return
    bm=bmesh.new();bm.from_mesh(data)
    bmesh.ops.dissolve_limit(bm,angle_limit=radians(8 if level==1 else 19),verts=bm.verts[:],edges=bm.edges[:])
    bm.to_mesh(data);bm.free()
    data.update()
    count=len(data.loop_triangles)
    if count<10:return
    ratio=.68 if level==1 else .23
    if key.startswith('Jet'):ratio=.285 if level==1 else .056
    elif key=='Hull' and feature in ('Shell','Flare','Deck','Run','Boot','Keel','FlightDeck'):
        ratio=.78 if level==1 else .33
    elif key=='Hull' and feature in ('Cooling','Tubes','ASW','Propulsion','Duct','Cuirass','Skirt','Cells','Turntable'):
        ratio=.405 if level==1 else .145
    elif key.startswith(('Service','Guard','Point','AA','Bay')):ratio=.54 if level==1 else .18
    elif slot in (TEAM,ION):ratio=.79 if level==1 else .33
    if level==2 and spec['id'] in (119,142,144):ratio*=.81
    if level==1 and spec['id'] in (119,142,144):ratio*=.81
    if count*ratio<10:ratio=min(1.,10/count)
    if ratio<.98:
        mod=obj.modifiers.new('Distance reduction','DECIMATE');mod.ratio=ratio;mod.use_collapse_triangulate=True
def triangulated(data):
    """Tessellate the evaluated surface exactly once. Thin fins can collapse on the last LOD."""
    tris=[];coats=[];seen=set()
    co=pts(data)
    for t in data.loop_triangles:
        key=tuple(sorted(t.vertices))
        if key in seen or t.area<3e-10:continue
        # A long bevel sliver can pass an area threshold with its width below FBX float precision.
        a,b,c=(co[i] for i in key)
        if (t.area*2)**2 < max((a-b).length_squared,(b-c).length_squared,(a-c).length_squared)*1.e-12:continue
        seen.add(key);tris.append(tuple(t.vertices));coats.append(t.material_index)
    if not tris:return None
    used=sorted({v for tri in tris for v in tri})
    index={n:i for i,n in enumerate(used)}
    surface=bpy.data.meshes.new(data.name+' surface')
    surface.from_pydata([data.vertices[i].co for i in used],[],[tuple(index[v] for v in tri) for tri in tris])
    for m in data.materials:surface.materials.append(m.original)
    for f,slot in zip(surface.polygons,coats):f.material_index=slot
    assert not surface.validate(verbose=True),data.name
    return surface
def prepare_export():
    # Work only on the ephemeral reopened copy. Keep bevel widths editable in the production file.
    for group in rig.layers.values():
        group.hide_viewport=False
    bpy.context.view_layer.update()
    graph=bpy.context.evaluated_depsgraph_get()
    swaps={o:triangulated(o.evaluated_get(graph).data) for g in rig.layers.values() for o in g.all_objects if o.type=='MESH'}
    for o,clean in swaps.items():
        assert clean is not None,o.name
        o.modifiers.clear()
        o.data=clean
    bpy.context.view_layer.update()
def levels(scene,a):
    # Build distance variants from the edited LOD0 before adding close-only mechanical detailing.
    rig.level=0
    pivots=[(n,g['parent'],rig.origin(n)) for n,g in a['groups'].items()]
    for level in (1,2):
        rig.start(level,pivots)
        for key in a['groups']:
            c=rig.collections[level,key];mount=rig.mounts[level,key]
            orig=rig.mounts[0,key]
            far=level==2
            if not far and key=='Hull' and a['spec']['id']==120:
                from distance import dorsal
                dorsal(orig,False)
            if far:
                from distance import tactical
                tactical(a['spec']['id'],key,orig)
            for k in orig.keys():
                if k!='detail':mount[k]=orig[k]
            for o in list(orig.children):
                if 'socket' in o:
                    marker=o.copy();marker.name=o['socket']+' '+str(level)
                    c.objects.link(marker);marker.parent=mount;marker.location=o.location
                if o.type=='MESH' and not far:
                    simplify(c,key,o,level,a['spec'])
            if not any(ob.type=='MESH' for ob in c.objects):
                fallback=max((ob for ob in orig.children if ob.type=='MESH'),key=lambda p:delta(pts(p.data)).length)
                simple=fallback.copy();simple.data=fallback.data.copy();simple.modifiers.clear()
                c.objects.link(simple);simple.parent=mount;simple.location=fallback.location
        bpy.context.view_layer.update()
        dg=bpy.context.evaluated_depsgraph_get()
        reduced={}
        for ob in list(rig.layers[level].all_objects):
            if ob.type!='MESH' or not ob.modifiers:continue
            evaluated=ob.evaluated_get(dg)
            reduced[ob]=bpy.data.meshes.new_from_object(evaluated)
        for ob,mesh in reduced.items():
            ob.modifiers.clear()
            if not mesh.polygons:continue
            # Restore each reduced node's extent, especially waterline, transom and muzzle planes.
            b0=bounds(pts(scene.objects[ob['source_node']].data));b1=bounds(pts(mesh))
            for v in mesh.vertices:
                for j,((lo,hi),(a1,b1p)) in enumerate(zip(b0,b1)):
                    if b1p-a1>1e-6:v.co[j]=lo+(hi-lo)*(v.co[j]-a1)/(b1p-a1)
            mesh.update();ob.data=triangulated(mesh) or ob.data
        rig.end()
    rig.level=0
def save_rig_file(scene,a,path):
    uid=a['spec']['id'];r=a['spec']['radius']
    def unity(v):return [round(x,7) or 0. for x in (-v.x,v.z,-v.y)]
    def read_parts(level):
        rows=[]
        for g in a['groups']:
            p=rig.mounts[level,g]
            sockets=[dict(name=x['socket'],point=unity(x.location),forward=list(x.get('direction',[0,0,1]))) for x in sorted(p.children,key=lambda x:x.name) if 'socket' in x]
            for rec in sockets:rec['forward'][0]*=-1
            rows.append(dict(name=g,parent=p.parent['role'] if p.parent else '',sockets=sockets))
        return rows
    parts=read_parts(0)
    for level in (1,2):assert read_parts(level)==parts
    drives=[]
    for key,info in a['groups'].items():
        axis=info['axis']
        if not axis:continue
        # Y-up, +Z forward in both worlds. Reflection X changes the signs of yaw and roll.
        sign=(-1 if axis[-1]=='X' else 1)/r if axis.startswith('linear') else (1 if axis=='X' else -1)
        drives.append(dict(part=key,axis=axis,amount=round(info['pose']*sign,7),limits=sorted(t*sign for t in info['range'])))
    review=dict(radius=r,depth=a['spec'].get('depth',0),waterline=-a['bounds'][1][0]/r-1,design=a['spec']['version'],
        revision=scene['finish'],model=a['spec']['name'],tier=scene['tier'],height=a['size'][1],draft=a['spec'].get('draft',0),
        length=a['size'][2],width=a['size'][0],gestures=drives,
        parked={143:131,144:138}.get(uid,0),parkScale=.55 if uid in (143,144) else 0.)
    dump(path,dict(id=uid,cells=0,parts=parts,review=review))
def audit(scene,a):
    out={}
    for level,group in rig.layers.items():
        group.hide_viewport=False;bpy.context.view_layer.update()
        dg=bpy.context.evaluated_depsgraph_get()
        vs=[];triangles=0;labels=set()
        for o in group.all_objects:
            if o.type!='MESH':continue
            mesh=o.evaluated_get(dg).data
            assert mesh.polygons and len(mesh.materials) and all('paint' in t for t in mesh.materials)
            vs.extend([o.matrix_world@v.co for v in mesh.vertices])
            triangles+=len(mesh.loop_triangles);labels.add(o.parent['role'])
        b=bounds(vs)
        print('CHECK',a['spec']['id'],'detail',level,triangles,'bounds',[(round(p,4),round(q,4)) for p,q in b],'roles',len(labels),flush=True)
        assert set(a['groups'])==labels
        assert abs(b[2][0])<.0011,b
        out[level]=dict(triangles=triangles,bounds=b)
        group.hide_viewport=group.hide_render=level!=0
    return out
def surface_copy(scene,a,folder):
    # Exact evaluated triangles in the approved local coordinate frames, with each original name.
    root=rig.layers[0]
    root.hide_viewport=False
    bpy.context.view_layer.update()
    graph=bpy.context.evaluated_depsgraph_get()
    report=defaultdict(list)
    for o in root.all_objects:
        if o.type!='MESH':continue
        data=o.evaluated_get(graph).data
        mat=o.parent.matrix_world.inverted() @ o.matrix_world
        vertices=np.array([world(mat@v.co) for v in data.vertices])*a['spec']['radius']
        key=o.get('source_node',o.parent['role']+'.Added.'+o.name.split('.')[0])
        indices=np.array([t.vertices[:] for t in data.loop_triangles])
        report[key].append(vertices[indices])
    np.savez_compressed(folder/'evaluated.npz',**{k:np.concatenate(v) for k,v in report.items()})
def create(uid,stage):
    reset()
    d,a,mats=select_handoff(uid)
    report=read(d/'receive-check.json')
    for file,h in report['files'].items():assert sha(d/file)==h,file
    name,tier=STUDIES[uid];assert a['spec']['name']==name
    bpy.ops.wm.open_mainfile(filepath=str(d/'receiver.blend'))
    scene=bpy.context.scene;assert scene['unit_id']==uid and scene['approved_version']==a['spec']['version']
    scene['tier']=tier;scene['finish']=a['spec']['version']+'-p01';scene['review_radius']=a['spec']['radius']
    scene['receiver_sha256']=report['files']['receiver.blend']
    finishes()
    r,offset=restore(scene,a,mats,uid)
    levels(scene,a)
    from engraving import refine
    refine(uid,a,r,offset)
    bpy.context.view_layer.update()
    lighting(scene,scale=1.42,center=(0,0,offset+.21))
    scene.objects['Slate'].location.z=-.20
    scene.render.resolution_x=1728;scene.render.resolution_y=1152
    scene.camera.data.type='ORTHO';scene.camera.data.ortho_scale=6.26
    scene.camera.location=(5.1,-3.61,4.52)
    scene.camera.rotation_euler=(Vector((0,0,offset+.19))-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    stats=audit(scene,a)
    folder=WORK/'Production'/str(uid);folder.mkdir(exist_ok=True,parents=True)
    dump(folder/'audit.json',stats)
    surface_copy(scene,a,folder)
    save_rig_file(scene,a,folder/(name+'Rig.json'))
    path=folder/(name+'-evaluate.blend') if stage=='trial' else here.parent/name/(name+'.blend')
    path.parent.mkdir(exist_ok=True,parents=True)
    if stage!='trial' and path.exists():raise FileExistsError(path)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(path),copy=True,compress=True,relative_remap=True)
    print(stamp(),'PRODUCTION',uid,path,flush=True)
def reopen(uid,stage,args):
    reset();d,a,mats=select_handoff(uid)
    name,tier=STUDIES[uid]
    src=WORK/'Production'/str(uid)/(name+'-evaluate.blend') if 'trial' in args else here.parent/name/(name+'.blend')
    scene=load_source(src)
    assert scene['unit_id']==uid and scene['receiver_sha256']==sha(d/'receiver.blend')
    audit(scene,a)
    out=WORK/'Production'/str(uid)
    surface_copy(scene,a,out)
    if stage in ('export','pack'):
        equipment(scene,args)
        dest=out/'Export'
        dest.mkdir(exist_ok=True,parents=True)
        save_rig_file(scene,a,dest/(name+'Rig.json'))
        prepare_export()
        packing.run(name,dest,stage=='export')
        return
    raise ValueError(stage)
if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:]
    stage=args[0]
    for uid in (int(q) for q in args[1:] if q.isdigit()):
        if stage in ('create','trial'):create(uid,stage)
        else:reopen(uid,stage,args)
