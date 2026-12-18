"""Read-only linked editions of the accepted ships. Z=0 is the waterline or comparison axis."""
import sys, json, math, hashlib
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
ART=HERE.parent
ROOT=HERE.parents[2]
DOC=ROOT/'docs/replays/atlas/batch3'
OUT=ROOT/'Builds/AtlasBatch3'
sys.path[:0]=[str(HERE),str(ART/'M1a'),str(ART/'T1')]
from workshop import equipment,lighting
from foundry import bpy,Vector,Matrix,swatch,linear,pigment
from math import radians,pi,cos,sin
FILE=ART/'AtlasBatch3.blend'
IDS=[114,117,142,104,120,119,143,144]
AIR={131:('Lancer',.75),138:('Albatross',1.35)}
def read(p):return json.loads(p.read_text(encoding='utf8'))
choice=read(HERE/'decisions.json')
def record(i):
    d=HERE/'Design'/str(i)/choice['design'][str(i)]['version']
    return read(d/'assembly.json')
designs={k:record(k) for k in IDS}
def name(i):return AIR[i][0] if i in AIR else designs[i]['spec']['name']
def source(i):return ART/name(i)/(name(i)+'.blend')
def digest(f):return hashlib.sha256(f.read_bytes()).hexdigest()
def collection(scene,title):
    c=bpy.data.collections.new(title);scene.collection.children.link(c);return c
def instance(c,i,linked,xyz,r,angle):
    item=bpy.data.objects.new(f'{i} / {name(i)}',None)
    c.objects.link(item)
    item['unit_id']=i
    item['receiver']=digest(source(i))
    item['finish']=choice['modeling'][str(i)] if i in IDS else '02 / deck reference'
    item.scale=(r,)*3
    item.location=xyz
    item.rotation_euler.z=angle
    item.empty_display_size=.038
    item.instance_type='COLLECTION'
    item.instance_collection=linked[i]
    return item
def occupy(c,linked,i,x,y,z,angle=pi):
    a=designs[i];sp=a['spec']
    k=instance(c,i,linked,(x,y,z+a['bounds'][1][0]),sp['radius'],angle)
    k['reference_height']=z
    k['display_radius']=sp['radius']
    if i not in (143,144):return
    policy=next(d for d in choice['scale'] if 'deckAircraft' in d)
    air=policy['aircraft'][str(i)]
    r=AIR[air][1]*policy['deckAircraft']
    u,h,f=a['markers']['Stop']['position']
    v=Matrix.Rotation(angle,3,'Z') @ Vector((u,-f,h+.022))
    item=instance(c,air,linked,Vector((x,y,z))+v,r,angle)
    item['display_scale']=policy['deckAircraft']
    item['on_deck']=i
def lampmat(label,color,intensity=1):
    m=bpy.data.materials.new(label);m.use_nodes=True;m.diffuse_color=linear(color)
    m.node_tree.nodes.clear()
    emit=m.node_tree.nodes.new('ShaderNodeEmission')
    emit.inputs[0].default_value=m.diffuse_color
    emit.inputs[1].default_value=intensity
    out=m.node_tree.nodes.new('ShaderNodeOutputMaterial')
    m.node_tree.links.new(emit.outputs[0],out.inputs['Surface'])
    return m
def studio(scene):
    scene.render.resolution_x=2880;scene.render.resolution_y=1728
    scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG'
    scene.render.image_settings.color_mode='RGB'
    scene.cycles.samples=32
    scene.render.film_transparent=False
    scene.view_settings.view_transform='AgX'
    scene.view_settings.look='AgX - Medium High Contrast'
    scene.view_settings.exposure=-.52
def plate(scene,linked):
    scene.name='01 | Naval register - common scale'
    scene['layout']='Compare lengths. Waterlines and the two submarine axes align at Z=0 here.'
    sea=collection(scene,'01 / Surface ships and embarked aircraft')
    subs=collection(scene,'02 / Submarines at comparison datum')
    panel=collection(scene,'03 / Identification and scale')
    lighting(scene,scale=4.98,center=(0,0,.36))
    studio(scene)
    scene.objects['Slate'].location.z=-.54
    scene.objects['Slate'].data.materials[0]=pigment('Shipyard deck',swatch('TerrainSeabed')*.71,.14,.78)
    theta=radians(17)
    cam=scene.camera
    cam.data.type='ORTHO';cam.data.ortho_scale=26.4
    cam.rotation_euler=(theta,0,0)
    cam.location=Vector((0,-sin(theta),cos(theta)))*36
    ink=lampmat('Text',swatch('TurretHighlight'),2.32)
    accent=lampmat('Signal',swatch('SeatA1'),1.9)
    soft=lampmat('Muted',swatch('CoastRim'),1.15)
    hair=lampmat('Ruling',swatch('CoastWater'),.325)
    minor=lampmat('Ticks',swatch('CoastRim'),.52)
    gold=lampmat('Deck signal',swatch('EnergyAccent'),1.7)
    def text(body,x,y,height,color,align='LEFT'):
        curve=bpy.data.curves.new('Lettering','FONT');curve.body=body;curve.size=height
        curve.align_x=align;curve.align_y='CENTER';curve.space_character=1.05
        item=bpy.data.objects.new(body,curve);panel.objects.link(item)
        item.location=(x,y/cos(theta),.005)
        item.rotation_euler.x=theta
        item.visible_shadow=False
        curve.materials.append(color)
    outlines={}
    def bar(x,y,w,h,color):
        points,faces=outlines.setdefault(color,([],[]))
        n=len(points)
        points.extend([(x+u*w,(y+v*h)/cos(theta),0) for u,v in ((-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5))])
        faces.append(tuple(range(n,n+4)))
    # Group equal roles, leave a readable label space under each hull.
    widths={i:max(1.37,designs[i]['size'][0]) for i in IDS}
    gap=(24.38-sum(widths.values()))/7
    left=-12.19
    centers={}
    for i in IDS:
        a=designs[i];w=widths[i];x=left+w/2
        centers[i]=x
        occupy(subs if i in (104,120) else sea,linked,i,x,-sum(a['bounds'][2])*.5,0)
        left+=w+gap
        if i!=144:
            y=left-gap*.5
            for edge in (-1,1):bar(y,edge*5.456,.014,.18,minor)
        label=name(i).upper()
        text(str(i),x,-5.914,.401,accent,'CENTER')
        text(label,x,-6.37,.216,ink,'CENTER')
        text(f"{a['size'][2]:.2f} u",x,-6.764,.217,soft,'CENTER')
        if i in (143,144):
            text('131   /   55%' if i==143 else '138   /   55%',x,5.316,.217,gold,'CENTER')
    for i,j,group in [(114,142,'D E S T R O Y E R S'),(104,120,'S U B M A R I N E S'),(119,119,'B A T T L E S H I P'),(143,144,'C A R R I E R S')]:
        x1=centers[i]-widths[i]/2;x2=centers[j]+widths[j]/2
        text(group,(x1+x2)/2,5.986,.20,soft,'CENTER')
        bar((x1+x2)/2,5.674,x2-x1,.017,hair)
        bar((x1+x2)/2,-5.595,x2-x1,.017,hair)
    text('ATLAS',-12.19,6.99,.72,ink)
    text('/   03',-9.50,6.986,.58,accent)
    text('NAVAL REGISTER',-7.24,6.944,.412,ink)
    text('HULLS     08       /       DECK AIRCRAFT     02',12.19,6.96,.263,soft,'RIGHT')
    bar(0,6.439,24.38,.019,minor)
    bar(-11.19,-7.306,2,.018,soft)
    for n in range(11):bar(-12.19+n*.2,-7.306,.016,.16 if not n%5 else .082,soft)
    text('2 u',-9.994,-7.30,.222,soft)
    text('LINKED SOURCES     /     COMMON SCALE     /     AXES ALIGNED',12.19,-7.296,.202,soft,'RIGHT')
    for m,(points,faces) in outlines.items():
        mesh=bpy.data.meshes.new('Scale');mesh.from_pydata(points,[],faces);mesh.materials.append(m)
        obj=bpy.data.objects.new('Registration',mesh);panel.objects.link(obj);obj.visible_shadow=False
    panel.hide_select=True
    return scene
def offshore(links):
    scene=bpy.data.scenes.new('02 | Operational depth references')
    bpy.context.window.scene=scene
    scene['layout']='Reference heights only. Water at Z=0, 104 at -2.5 and 120 at -9.0.'
    scene['water_z']=0.
    sea=collection(scene,'11 / Six at waterline')
    sub=collection(scene,'12 / Two under water')
    lighting(scene,scale=5.22,center=(0,0,-1.5))
    studio(scene)
    for obs in scene.objects:
        if obs.name.startswith('Slate'):
            obs.location.z=-9.7
            obs.data.materials[0]=pigment('Depth field',swatch('TerrainSeabed')*.62,.05,.91)
    for i,x in [(114,-9.3),(117,-7.35),(142,-4.95),(119,-1.88),(143,2.23),(144,7.874)]:
        occupy(sea,links,i,x,1.4,0)
    for i,x in [(104,-5.25),(120,2.64)]:
        occupy(sub,links,i,x,-2.91,-designs[i]['spec']['depth'],pi/2)
    cam=scene.camera;cam.data.type='ORTHO';cam.data.ortho_scale=27
    cam.rotation_euler=(radians(57),0,0)
    cam.location=Vector((0,0,-2.05))+cam.rotation_euler.to_quaternion()@Vector((0,0,39))
    return scene
def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    links={}
    for i in IDS+list(AIR):
        with bpy.data.libraries.load(str(source(i)),link=True) as (data,loaded):
            loaded.collections=[next(c for c in data.collections if c.startswith('01 '))]
        links[i]=loaded.collections[0]
    # Subsequent library reads re-normalise pre-save paths on Windows. Relativise only once after the last read.
    for i in links:
        links[i].library.filepath='//'+source(i).relative_to(ART).as_posix()
    sheet=plate(bpy.context.scene,links)
    offshore(links)
    bpy.context.window.scene=sheet
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            s=area.spaces.active
            s.overlay.show_overlays=False
            s.shading.color_type='MATERIAL'
            s.shading.show_cavity=True
            s.region_3d.view_perspective='CAMERA'
            s.region_3d.view_camera_zoom=0
    bpy.context.view_layer.update()
    bpy.ops.wm.save_as_mainfile(filepath=str(FILE),compress=True,relative_remap=False)
def verify(path):
    bpy.ops.wm.open_mainfile(filepath=str(path),load_ui=False)
    assert len(bpy.data.libraries)==10
    for lib in bpy.data.libraries:
        assert lib.filepath.startswith('//') and not lib.is_missing,lib.filepath
    for scene in bpy.data.scenes:
        bpy.context.window.scene=scene
        bpy.context.view_layer.update()
        ships={o['unit_id']:o for o in scene.objects if 'unit_id' in o}
        assert sorted(ships)==sorted(IDS+list(AIR)),scene.name
        for i,group in ships.items():
            sourcefile=Path(bpy.path.abspath(group.instance_collection.library.filepath))
            assert sourcefile.resolve()==(path.parent/name(i)/(name(i)+'.blend')).resolve()
            assert digest(sourcefile)==group['receiver'],sourcefile
            assert sum(o.type=='MESH' for o in group.instance_collection.all_objects)>0
            if i in IDS:
                meta=designs[i]
                assert abs(group.scale.x-meta['spec']['radius'])<1e-6
                h=group.location.z-meta['bounds'][1][0]
                wanted=-meta['spec'].get('depth',0) if scene.name.startswith('02') else 0
                assert abs(h-wanted)<1e-5
            else:
                r=AIR[i][1]*.55
                s=group['on_deck'];carrier=ships[s]
                stop=designs[s]['markers']['Stop']['position']
                delta=carrier.matrix_world.to_quaternion().inverted()@(group.location-carrier.location)
                assert abs(group.scale.x-r)<1e-6 and abs(delta.x-stop[0])<1e-5 and abs(delta.y+stop[2])<1e-5
                assert abs(group.location.z-(stop[1]+.022))<1e-5
        print('Verified',scene.name,len(ships),'referenced units',flush=True)
def run(args):
    if 'create' in args:
        if FILE.exists():raise FileExistsError(FILE)
        build()
    verify(Path(args[args.index('path')+1]) if 'path' in args else FILE)
    if 'render' in args:
        scene=next(s for s in bpy.data.scenes if s.name.startswith('01'))
        bpy.context.window.scene=scene
        equipment(scene,args)
        if 'proof' in args:
            scene.render.resolution_percentage=55
            scene.cycles.samples=6
            dest=OUT/'Work/plate-proof.png'
        else:
            scene.cycles.samples=48
            dest=DOC/'naval-register.png'
        scene.render.filepath=str(dest)
        bpy.ops.render.render(write_still=True)
if __name__=='__main__':run(sys.argv[sys.argv.index('--')+1:])
