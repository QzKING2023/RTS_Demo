"""Build an artist's scale reference and verify all external file paths after reopening."""
import bpy, sys, hashlib, math
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
ART=HERE.parent
OUT=HERE.parents[2]/'Builds/AtlasBatch4'
sys.path[:0]=[str(HERE),str(ART/'T1')]
import view
from mathutils import Vector
MODEL=ART/'AtlasBatch4.blend'
UNITS={122:('Colossus',4.),111:('Linebacker',.6),115:('Hammer',.9),108:('UniversalFactory',2.),124:('Skipper',.55)}
def path(i):
    name=UNITS[i][0]
    return ART/name/(name+'.blend')
def scene(s,name,eye,center,width,frame):
    bpy.context.window.scene=s
    s.name=name
    view.setup(s)
    view.camera(s,eye,center,width,frame)
    s.render.filepath='//Atlas04.png'
    s['note']='1 Blender unit = 1 world unit. Library instances retain their own source scale.'
    s.cycles.samples=14
    s.world.color=(.155,.227,.302)
    return s
def build():
    assert not MODEL.exists()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    refs={}
    for uid in UNITS:
        with bpy.data.libraries.load(str(path(uid)),link=True) as (src,dst):
            dst.collections=[next(c for c in src.collections if c.startswith('01 '))]
        refs[uid]=dst.collections[0]
    for uid,c in refs.items():c.library.filepath='//'+path(uid).relative_to(ART).as_posix()
    def add(s,uid,x,y,a=0):
        n,r=UNITS[uid]
        o=bpy.data.objects.new(str(uid)+' / '+n,None)
        s.collection.objects.link(o)
        o.empty_display_size=.06
        o.instance_type='COLLECTION'
        o.instance_collection=refs[uid]
        o['unit_id']=uid
        o['sha256']=hashlib.sha256(path(uid).read_bytes()).hexdigest()
        o['radius']=r
        o.scale=(r,)*3
        o.location=(x,y,0)
        o.rotation_euler.z=math.radians(a)
    one=scene(bpy.context.scene,'01 | Factory and convoy',(4,-25,18),(.97,0,2.42),25.28,(2400,1440))
    add(one,122,0,0)
    add(one,111,-6.997,-3.962,-15)
    add(one,115,-6.967,.24,-15)
    add(one,108,8.967,0,-11)
    add(one,124,-6.97,3.63,-15)
    two=scene(bpy.data.scenes.new('Side'),'02 | AA and side elevation',(28,0,5.44),(0,0,2.3),17.8,(2150,1040))
    add(two,122,0,0)
    add(two,124,5.39,0)
    bpy.context.window.scene=one
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            v=area.spaces.active
            v.region_3d.view_perspective='CAMERA'
            v.region_3d.view_camera_zoom=0
            v.region_3d.view_location=Vector((0,0,2))
            v.region_3d.view_distance=20
    bpy.context.view_layer.update()
    bpy.ops.wm.save_as_mainfile(filepath=str(MODEL),compress=True,relative_remap=False)
def verify(file):
    bpy.ops.wm.open_mainfile(filepath=str(file),load_ui=False)
    assert len(bpy.data.libraries)==5
    for lib in bpy.data.libraries:assert lib.filepath.startswith('//') and not lib.is_missing
    assert len(bpy.data.scenes)==2
    for s in bpy.data.scenes:
        bpy.context.window.scene=s
        bpy.context.view_layer.update()
        units={o['unit_id']:o for o in s.objects if 'unit_id' in o}
        assert set(units)==(set(UNITS) if s.name.startswith('01') else {122,124})
        for uid,o in units.items():
            col=o.instance_collection
            f=Path(bpy.path.abspath(col.library.filepath)).resolve()
            assert f==(file.parent/path(uid).relative_to(ART)).resolve(),f
            assert hashlib.sha256(f.read_bytes()).hexdigest()==o['sha256']
            assert abs(o.scale.x-UNITS[uid][1])<1e-6 and abs(o.location.z)<1e-6
            assert sum(ob.type=='MESH' for ob in col.all_objects)>0
        print('Verified',s.name,sorted(units),flush=True)
if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:]
    if 'create' in args:build()
    if 'update' in args:
        bpy.ops.wm.open_mainfile(filepath=str(MODEL),load_ui=False)
        for scene in bpy.data.scenes:
            for o in scene.objects:
                if o.get('unit_id')!=122:continue
                assert o['sha256']==hashlib.sha256((ART/'Colossus/Prior/v03-p01/Colossus/Colossus.blend').read_bytes()).hexdigest()
                o['sha256']=hashlib.sha256(path(122).read_bytes()).hexdigest()
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(MODEL),compress=True,relative_remap=False)
    verify(Path(args[args.index('path')+1]) if 'path' in args else MODEL)
    if 'render' in args:
        s=next(s for s in bpy.data.scenes if s.name.startswith('01'))
        bpy.context.window.scene=s
        view.gpu(s)
        view.still(s,OUT/'Gallery/122-v03-p02-assembly.png',18)
