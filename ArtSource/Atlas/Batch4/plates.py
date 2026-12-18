"""Render isolated review plates on the live 122 workpiece. No changes to linked comparators."""
from math import radians
from mathutils import Matrix
import bpy,view,importlib
importlib.reload(view)
sc=bpy.context.scene
version=sc['version']
gallery=BUILD/'Gallery'
assert (WORK.parent/(version+'.blend')).exists()
references={111:('Linebacker',.6),115:('Hammer',.9),108:('UniversalFactory',2.)}
temp=bpy.data.collections.new('Temporary scale check')
sc.collection.children.link(temp)
def ref(uid,x,y,z,a,tilt=0):
    name,scale=references[uid]
    path=HERE.parent/name/(name+'.blend')
    with bpy.data.libraries.load(str(path),link=True) as (data,loaded):
        loaded.collections=[next(c for c in data.collections if c.startswith('01 '))]
    ob=bpy.data.objects.new('Scale • '+str(uid),None)
    temp.objects.link(ob)
    ob.instance_type='COLLECTION'
    ob.instance_collection=loaded.collections[0]
    ob.location=(x,y,z)
    ob.rotation_euler=(Matrix.Rotation(radians(tilt),3,'X')@Matrix.Rotation(radians(a),3,'Z')).to_euler()
    ob.scale=(scale,)*3
    return ob
shots={
 'egress':((11.7,21,11.65),(0,.96,2.87),16.82,(1680,1260),[(115,0,5.99,.112,180,-7.19)]),
 'door':((4.8,24,5.7),(0,4.55,1.82),9.91,(1600,950),[(115,0,4.938,.207,180,-5.8)]),
 'seal':((11.7,21,11.65),(0,.96,2.87),16.82,(1680,1260),[]),
 'line':((0,-25,15),(1.52,0,2.79),22.94,(2100,1050),
        [(111,-7.74,-2.15,0,-22),(115,-6.33,1.55,0,-22),(108,9.316,0,0,-17)]),
 'team':((4,-23,19),(.65,0,2.781),22.4,(2240,1260),
        [(111,-6.31,-3.521,0,-17),(115,-6.105,.14,0,-17),(108,8.167,0,0,-12)]),
 'plan':((0,0,30),(0,0,2.44),14.9,(1520,1520),[]),
 'side':((27,0,3.77),(0,0,3.77),14.28,(1810,1200),[]),
 'high':((12,-19,35.9),(0,0,2.97),17.725,(1620,1440),[]),
 'hero':((13.8,-18.6,14.7),(0,0,2.96),16.64,(2160,1620),[]),
 'tail':((0,24,4.05),(0,3.66,3.05),11.74,(1570,1140),[]),
}
if version=='v03':
    import json
    rows=json.loads((BUILD/'Shape/egress.json').read_text(encoding='utf8'))['vehicles']
    hammer=next(q for q in rows if q['id']==115)
    def crossing(y):
        y,z,a=min(hammer['stations'],key=lambda p:abs(p[0]-y))
        return (115,0,y,z,180,-a)
    shots.update({
        'hero':((17.2,-20.4,14.6),(0,0,2.55),19.62,(2304,1664),[]),
        'egress':((14.5,24.6,13.6),(0,.85,2.48),19.95,(1984,1440),[crossing(7.95)]),
        'door':((5.1,25.6,5.84),(0,6.61,1.88),10.19,(1600,1024),[crossing(6.875)]),
        'seal':((14.5,24.6,13.6),(0,.85,2.48),19.95,(1984,1440),[]),
        'team':((4,-25,18),(.97,0,2.42),25.28,(2400,1440),
          [(111,-6.997,-3.962,0,-15),(115,-6.967,.24,0,-15),(108,8.967,0,0,-11)]),
        'side':((27,0,3.05),(0,0,2.86),18.64,(2000,940),[]),
        'profile':((27,0,2.86),(0,0,2.86),16.83,(2020,970),[]),
        'plan':((0,0,33),(0,0,2.44),18.67,(1820,1820),[]),
        'aa':((19,-4.4,10.46),(3.394,0,2.9),6.241,(1620,1080),[]),
        'tail':((0,24,4.05),(0,5.43,2.7),11.74,(1570,1140),[]),
    })
view.gpu(sc)
path=sc.render.filepath
out=[]
try:
    for key in ARGS:
        eye,target,width,res,items=shots[key]
        view.pose(sc,'wet' if key in ('seal','profile') else 'battery')
        view.camera(sc,eye,target,width,res)
        refs=[ref(*p) for p in items]
        dest=gallery/('122-'+version+'-'+key+'.png')
        view.still(sc,dest,19 if key=='hero' else 10)
        out.append(dest.name)
        for ob in refs: bpy.data.objects.remove(ob,do_unlink=True)
finally:
    for ob in list(temp.objects): bpy.data.objects.remove(ob,do_unlink=True)
    bpy.data.collections.remove(temp)
    view.pose(sc,'battery')
    if version=='v03':view.camera(sc,(17.2,-20.4,14.6),(0,0,2.55),19.62,(1728,1248))
    else:view.camera(sc,(13.8,-18.6,14.7),(0,0,2.96),16.64)
    sc.render.filepath=path
result={'written':out}
