"""Atlas 111. Run inside Blender 5.3. Negative Y is the nose, Z=0 the soles.
The source keeps individual plates and live bevels. Only evaluated duplicates are packed.
"""
import bpy
import bmesh
from math import pi, sin, cos, hypot, atan2, radians
from mathutils import Vector, Matrix
from pathlib import Path
import re
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
OUTPUT = ROOT / 'Assets/RtsDemo/Presentation/Linebacker'
WORK = ROOT / 'Logs/Atlas111'
WORK.mkdir(exist_ok=True, parents=True)
args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.context.preferences.filepaths.save_version = 0
palette = dict(re.findall(r'PaletteToken\.(\w+) => Rgba\(0x(\w{6})\w\w\)', (ROOT/'Assets/RtsDemo/Core/Palette.cs').read_text()))

def swatch(key):
    return Vector([v / 255 for v in bytes.fromhex(palette[key])])

def make_paint(name, tint, metal=.28, rough=.41, emit=0):
    m = bpy.data.materials.new(name)
    if not m.node_tree:
        m.use_nodes = True
    bsdf = m.node_tree.nodes['Principled BSDF']
    col = tuple(max(0, (v+.055)/1.055)**2.4 for v in tint)+(1,)
    m.diffuse_color = col
    for key,val in [('Base Color',col), ('Metallic',metal), ('Roughness',rough),
                    ('Emission Color',col), ('Emission Strength',emit)]:
        bsdf.inputs[key].default_value = val
    return m

ink = swatch('UnitInkOutline')
base = swatch('AtlasHullBase')
steel = swatch('WreckageNeutral')
rim = swatch('CoastRim')
ice = swatch('TurretHighlight')
amber = swatch('AlertDanger').lerp(swatch('EnergyAccent'),.71)
# The order is the FBX finish index used by LinebackerGenerator.
paints = [
    make_paint('01 / Gaskets',ink,.1,.59),
    make_paint('02 / Manganese',base,.58,.35),
    make_paint('03 / Basalt',base.lerp(steel,.47)),
    make_paint('04 / Slate',steel),
    make_paint('05 / Brushed rims',rim,.7,.26),
    make_paint('06 / Frost',rim.lerp(ice,.54),.21,.33),
    make_paint('07 / Porcelain',ice,.1,.38),
    make_paint('08 / Seat',swatch('SeatA1')*.88,.23,.38,.12),
    make_paint('09 / Inspection',amber,.19,.4),
    make_paint('10 / LED',swatch('CoastFoam'),.03,.2,3.2),
    make_paint('11 / Ion',swatch('SeatA1'),.06,.24,2.2),
    make_paint('12 / Tail',amber,.04,.28,1.45),
    make_paint('13 / Cast iron',base.lerp(steel,.24),.64,.38),
    make_paint('14 / Nickel',steel.lerp(rim,.6),.53,.31),
]
RUB, GUN, DARK, GREY, SILVER, WHITE, CHALK, TEAM, GOLD, LED, ION, TAIL, IRON, ALLOY = range(len(paints))
pivot = Vector((0,.16,.92))
origins = {'Tracks':Vector((0,0,1)), 'Hull':Vector((0,0,1)), 'Turret':pivot, 'Slide':pivot}
groups = {}
parts = {}
def new_lod(level):
    global lod, shell, mounts
    lod = level
    shell = bpy.data.collections.new(['01 • Workbench','02 • Distance','03 • Tactical'][lod])
    scene.collection.children.link(shell)
    groups[lod] = shell
    mounts = {}
    for key, origin in origins.items():
        c = bpy.data.collections.new(key+' / '+str(lod))
        shell.children.link(c)
        e = bpy.data.objects.new(key+' pivot '+str(lod),None)
        c.objects.link(e)
        e.empty_display_size = .085
        if mounts:
            e.parent = list(mounts.values())[-1]
            e.location = origin - list(origins.values())[len(mounts)-1]
        else:
            e.location = origin
        mounts[key] = e
        parts[lod,key] = []
    marker = bpy.data.objects.new('EffectOrigin '+str(lod),None)
    marker.parent = mounts['Slide']
    marker.location = Vector((0,-1.84,1.115))-pivot
    marker.empty_display_type = 'ARROWS'
    marker.empty_display_size = .1
    shell.objects.link(marker)

def part(key):
    global current
    current = key

def mesh(name, finish, verts, faces, bevel=0):
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts,[],faces)
    if len(faces)>1:
        bm = bmesh.new()
        bm.from_mesh(data)
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
        bm.to_mesh(data)
        bm.free()
    data.materials.append(paints[finish])
    ob = bpy.data.objects.new(name,data)
    shell.children[list(origins).index(current)].objects.link(ob)
    ob.parent = mounts[current]
    centre = sum(map(Vector,verts),Vector())/len(verts)
    data.transform(Matrix.Translation(-centre))
    ob.location = centre-origins[current]
    if bevel and lod==0:
        mod = ob.modifiers.new('Paint break','BEVEL')
        mod.width = bevel
        mod.segments = 1
        mod.limit_method = 'ANGLE'
        mod.angle_limit = radians(28)
        mod.harden_normals = True
        data.materials.append(paints[finish])
        mod.material = 1
    parts[lod,current].append(ob)
    return ob

def loft(name, finish, rings, b=0, caps=True):
    n = len(rings[0])
    fs = []
    for r in range(len(rings)-1):
        for i in range(n):
            a = r*n+i
            d = r*n+(i+1)%n
            fs.append((a,d,d+n,a+n))
    if caps:
        fs.extend([tuple(reversed(range(n))),tuple(range((len(rings)-1)*n,len(rings)*n))])
    return mesh(name, finish, sum(rings,[]),fs,b)

def octagon(w,h,c):
    a,d=w*.5,h*.5
    if not c:
        return [(-a,-d),(a,-d),(a,d),(-a,d)]
    return [(-a+c,-d),(a-c,-d),(a,-d+c),(a,d-c),(a-c,d),(-a+c,d),(-a,d-c),(-a,-d+c)]

def block(name, finish, x,y,z, w,d,h, c=0,b=0):
    return loft(name,finish,[[(x+i,y+j,k) for i,j in octagon(w,d,c)] for k in (z-h/2,z+h/2)],b)

def armour(name, finish, x, slices, b=0):
    # Height, full width, fore and aft extremes, corner cut.
    return loft(name,finish,[[(x+i,(f+a)/2+j,z) for i,j in octagon(w,a-f,c)] for z,w,f,a,c in slices],b)

def across(name, finish, x,w, profile, b=0):
    return loft(name,finish,[[(i,y,z) for y,z in profile] for i in (x-w/2,x+w/2)],b)

def disc(name, finish, center, rings, axis='Z', n=12):
    m = {'X':Matrix.Rotation(pi/2,3,'Y'),'Y':Matrix.Rotation(pi/2,3,'X'),'Z':Matrix.Identity(3)}[axis]
    return loft(name,finish,[[Vector(center)+m@Vector((radius*cos((i+.5)*2*pi/n),radius*sin((i+.5)*2*pi/n),pos))
            for i in range(n)] for pos,radius in rings])

def patch(name, finish, verts, normal):
    # Thin painted markings. Give each face explicit winding even on the mirrored side.
    if (Vector(verts[1])-Vector(verts[0])).cross(Vector(verts[2])-Vector(verts[0])).dot(Vector(normal))<0:
        verts = list(reversed(verts))
    return mesh(name,finish,verts,[tuple(range(len(verts)))])

def running_gear():
    part('Tracks')
    armour('Keel',GUN,0,[(.125,1.11,-.85,.87,.1),(.42,1.43,-1.08,1.05,.15),(.56,1.35,-1.01,1,.12)])
    if not lod:
        for j in range(6):
            block('Belly rib',IRON,0,-.66+j*.26,.122,.89,.085,.045,.015)
    for s in (-1,1):
        x = s*.785
        profile = [(-.86,.035),(.85,.035),(1.142,.207),(1.142,.39),(.99,.53),(-.97,.53),(-1.165,.36),(-1.165,.225)]
        if lod:
            profile[:2]=[(-.86,0),(.85,0)]
        across('Continuous belt',RUB,x,.414,profile)
        if lod == 2:
            continue
        if not lod:
            across('Recessed link bed',IRON,x,.425,[(y*.965,(z-.28)*.73+.28) for y,z in profile])
            across('Wheel well',RUB,x,.435,[(y*.932,(z-.28)*.60+.28) for y,z in profile])
        for i in range(5):
            y = (i-2)*.379
            center = (s*.998,y,.235)
            if lod:
                disc('Road wheel',DARK,center,[(-s*.013,.158),(s*.032,.15)],'X',7)
            else:
                disc('Road wheel',DARK,center,[(s*0,.163),(s*.026,.163),(s*.04,.145)],'X',10)
            if not lod:
                disc('Inner rim',GUN,center,[(s*.039,.121),(s*.048,.109)],'X',10)
                disc('Bearing',ALLOY if i in (0,4) else GREY,center,[(s*.047,.069),(s*.058,.06)],'X',8)
                disc('Cap',GUN,center,[(s*.057,.031),(s*.062,.031)],'X',6)
        if lod:
            continue
        # Oriented individual shoes along the exposed contour, including the climbing runs.
        for (y0,z0),(y1,z1) in zip(profile,profile[1:]+profile[:1]):
            if min(z0,z1)>.36:
                continue
            length = hypot(y1-y0,z1-z0)
            dy,dz = (y1-y0)/length,(z1-z0)/length
            count = round(length/.148)
            for j in range(count):
                t = length*(j+.5)/count
                def tread(a,h):
                    return (y0+dy*(a+t)+dz*h,z0+dz*(a+t)-dy*h)
                span = length/count*.448
                across('Cast shoe',DARK,x,.457,[tread(a,h) for a,h in [(-span,-.018),(span,-.018),(span,.026),(-span,.026)]])
                across('Rubber pad',GUN,x,.35,[tread(a,h) for a,h in [(-span*.72,.025),(span*.72,.025),(span*.72,.035),(-span*.72,.035)]])

def shoulder(s):
    x = s*.798
    armour('Fender subframe',GUN,x,[(.407,.48,-1.15,1.135,.09),(.605,.51,-1.194,1.18,.088),(.70,.484,-1.12,1.135,.072)])
    # A continuous top and side wrap, cut off just above the wheels.
    armour('Split shoulder / fore',WHITE,x,[(.424,.549,-1.13,-.063,.076),
           (.63,.549,-1.224,-.028,.088),(.833,.465,-1.018,-.02,.082)],.016)
    for y,width,paint in [(-.642,.397,GUN),(-.722,.186,TEAM),(-.528,.116,TEAM)]:
        delta = .0018 if paint==TEAM else 0
        for i,points in enumerate([
          [(-.2325,.835+delta),(.234+delta,.835+delta)],
          [(.234+delta,.835+delta),(.276+delta,.629)],[(.276+delta,.629),(.276+delta,.426)]]):
            a,z=points[0]
            b,h=points[1]
            patch('Ownership wrap',paint,[(x+s*p,y+v*width/2,t) for p,t,v in [(a,z,-1),(a,z,1),(b,h,1),(b,h,-1)]],
                  [(0,0,1),(s,0,.2),(s,0,0)][i])
    armour('Quarter shell',DARK,x,[(.414,.54,.145,1.086,.065),(.65,.55,.114,1.201,.09),(.781,.493,.157,1.077,.056)],.014)
    if lod == 2:
        return
    # Split at the dark flexible saddle.
    if lod:
        block('Lamp',LED,x,-1.21,.606,.276,.068,.067)
        block('Intake shadow',RUB,x,.647,.79,.342,.665,.032,.025)
        block('Rear identity',TEAM,x+s*.272,.79,.556,.009,.496,.077)
        return
    block('Saddle',RUB,x,.048,.606,.565,.131,.221,.019,.009)
    block('Saddle lock',GREY,x,.05,.711,.358,.092,.088,.018,.007)
    block('Saddle catch',GOLD,x+s*.286,.052,.603,.018,.075,.107,0,.005)
    block('Recessed lamp',RUB,x,-1.205,.611,.335,.084,.119,.027,.012)
    block('Lamp rim',ALLOY,x,-1.246,.62,.267,.018,.072,0,.004)
    block('Headlight',LED,x,-1.258,.62,.221,.012,.041)
    block('Intake border',IRON,x,.647,.78,.402,.743,.04,.043,.009)
    block('Intake shadow',RUB,x,.647,.802,.342,.665,.012,.025)
    block('Rear identity',TEAM,x+s*.269,.79,.556,.009,.496,.077)
    block('Taillight',TAIL,x,1.193,.615,.259,.023,.064)
    if lod:
        return
    for j in range(8):
        y=.388+j*.073
        across('Louvre',GREY,x,.32,[(y-.031,.806),(y+.013,.807),(y+.031,.839),(y-.003,.835)])
    for k in (-1,1):
        block('Rail guard',GREY,x+k*.18,.648,.809,.02,.594,.019)
        block('Lamp guard',IRON,x+k*.139,-1.234,.62,.023,.077,.102,0,.005)
    block('Side access',GUN,s*1.074,.371,.541,.033,.328,.179,0,.009)
    for i in range(4):
        block('Side flute',GREY,s*1.094,.282+i*.057,.541,.018,.024,.11)
    for j in range(3):
        block('Fore notch',DARK,x,-.331+j*.046,.835,.191,.019,.005)
    for y in (-.915,-.154):
        for dx in (-.158,.158):
            disc('Hex socket',DARK,(x+dx,y,.832),[(0,.023),(.006,.023)],n=6)
            disc('Hex',ALLOY,(x+dx,y,.838),[(0,.012),(.002,.012)],n=6)
    block('Return bumper',IRON,x,1.155,.467,.34,.119,.083,.023,.009)
    for j in range(3):
        y=.657+j*.103
        patch('Jacking marks',GOLD,[(s*(1.068-v*.218),y+u,.675+v) for u,v in [(0,0),(.048,0),(.076,.05),(.028,.05)]],(s,0,0))
    for i in (-1,1):
        block('Shoulder clasp',GREY,x+i*.131,-.046,.806,.057,.119,.049,.007,.006)
    # Two underside lips extend around the front curve.
    block('Toe trim',GREY,x,-1.158,.433,.345,.101,.058,.021,.006)
    block('Side running light',TAIL,s*1.074,-.958,.576,.008,.105,.031)

def chassis():
    part('Hull')
    armour('Monocoque',DARK,0,[(.28,1.124,-1.016,1.018,.096),(.563,1.404,-1.172,1.132,.121),(.75,1.331,-.96,1.01,.11)],.016)
    armour('Brow',GREY,0,[(.535,1.04,-1.232,-.325,.117),(.769,.978,-.957,-.312,.073)],.017)
    for side in (-1,1):
        shoulder(side)
    disc('Turntable',RUB,(0,.16,0),[(.734,.562),(.897,.562)],n=16 if lod<2 else 8)
    if lod == 2:
        return
    disc('Race',GREY,(0,.16,0),[(.802,.571),(.849,.571)],n=16)
    block('Bumper',GUN,0,-1.13,.406,.951,.144,.137,.052,.015)
    block('Front identification',TEAM,0,-1.207,.417,.531,.013,.052)
    block('Rear grille',GUN,0,1.104,.56,.981,.11,.324,.035,.009)
    for s in (-1,1):
        across('Glacis runner',GUN,.428*s,.094,[(-1.14,.581),(-.918,.794),(-.39,.795),(-.35,.748),(-.925,.724)],.008)
        if not lod: block('Tail cap',WHITE,s*.415,1.141,.582,.122,.123,.29,.024,.012)
    if lod:
        return
    for s in (-1,1):
        # Industrial keys in the shoulder seam and protection plates on the rear deck.
        block('Deck rail',IRON,s*.428,.933,.748,.118,.243,.046,.015,.005)
        block('Rear clasp',ALLOY,s*.426,.96,.775,.065,.078,.016)
        for j in range(3):
            block('Panel slit',GUN,s*(.141+.053*j),.971,.756,.021,.077,.012)
        block('Brow stud',GUN,s*.347,-1.082,.672,.06,.042,.035,.009)
        for j in range(3):
            patch('Fender stencil',GUN,[(s*1.075,-.264+u+j*.04,.543+v)
                  for u,v in [(0,0),(.02,0),(.02,.085),(0,.085)]],(s,0,0))
        patch('Maintenance line',GUN,[(s*1.075,y,z) for y,z in [(-.438,.518),(-.111,.518),(-.111,.528),(-.438,.528)]],(s,0,0))
    for j in range(4):
        block('Cooling fin',GREY,0,1.16,.464+j*.063,.606,.053,.023)
    block('Maintenance spine',IRON,0,-.641,.772,.391,.467,.033,.052,.006)
    block('Maintenance seam',RUB,0,-.653,.79,.315,.376,.01,.036)
    block('Access door',DARK,0,-.659,.795,.285,.359,.016,.029,.004)
    for j in range(3):
        block('Door rib',GUN,0,-.705+j*.066,.804,.196,.027,.009)
    for s in (-1,1):
        block('Tow mount',GUN,s*.369,-1.181,.454,.135,.125,.15,.017,.008)
        disc('Tow pin',GOLD,(s*.369,-1.243,.45),[(0,.052),(.019,.046)],'Y',8)
        block('Panel ID',GOLD,s*.282,-.855,.773,.099,.043,.009)
        for i in range(3):
            block('Panel ticks',WHITE,s*.28,-.795+i*.034,.772,.076,.012,.006)
        for y in (-.72,-.518):
            disc('Lock',IRON,(s*.332,y,.768),[(0,.024),(.01,.021)],n=6)
        block('Tail hinge',GOLD,s*.421,1.211,.56,.072,.022,.1)
    # Two halves of the Atlas insignia on the slope.
    def badge(points,paint):
        patch('Foundry mark',paint,[(x,-1.235+.275*t,.538+.234*t) for x,t in points],(0,-1,1))
    badge([(-.157,.2),(-.066,.2),(.057,.80),(-.034,.80)],CHALK)
    badge([(-.011,.2),(.162,.2),(.084,.662)],CHALK)
    badge([(-.261,.2),(-.212,.2),(-.116,.673),(-.163,.673)],GOLD)

def serial(s):
    # Repeated cut type, painted flat on the side of the pod.
    for j in range(3):
        y=.225+s*(j-1)*.093
        patch('111',CHALK,[(s*.605,y+s*u,1.158+v) for u,v in
              [(-.034,.023),(-.009,.064),(.025,.064),(.025,-.061),(-.012,-.061),(-.012,.024)]],(s,0,0))

def turret():
    part('Turret')
    armour('Undercut',GUN,0,[(.865,.994,-.313,.691,.139),(.962,1.194,-.431,.838,.16),
          (1.094,1.193,-.422,.793,.151)],.016)
    armour('Cabin',DARK,0,[(1.025,1.113,-.413,.771,.148),(1.287,.963,-.295,.662,.127)],.013)
    armour('Floating lid',WHITE,0,[(1.226,1.033,-.335,.682,.118),(1.338,.925,-.246,.596,.118)],.015)
    for s in (-1,1):
        block('Cheek',WHITE,s*.426,-.176,1.123,.375,.566,.256,.071,.018)
        block('Flank',GUN,s*.511,.315,1.132,.18,.617,.222,.052,.012)
        block('Livery rail',TEAM,s*.609,.22,1.052,.025,.817,.075)
    block('Ribbon bed',GUN,0,.406,1.34,.905,.179,.006)
    block('Seat ribbon',TEAM,0,.406,1.344,.901,.124,.006)
    if lod == 2:
        return
    block('Bustle',GUN,0,.739,1.129,.923,.301,.293,.069,.015)
    if lod:
        disc('Hatch',GREY,(-.125,.081,1.334),[(0,.216),(.066,.184)],n=10)
        block('Sensor module',GUN,.267,.019,1.385,.212,.335,.116,.043)
        return
    block('Rear console',GREY,0,.82,1.258,.816,.155,.072,.038,.009)
    block('Rear ID',TEAM,0,.89,1.15,.387,.011,.061)
    disc('Hatch surround',GUN,(-.125,.081,1.334),[(0,.237),(.042,.232)],n=12)
    disc('Hatch',GREY,(-.125,.081,1.372),[(0,.206),(.028,.182)],n=12)
    block('Sensor gasket',RUB,.267,.044,1.34,.233,.419,.055,.039,.006)
    block('Sensor module',GUN,.267,.019,1.39,.212,.335,.104,.043,.008)
    block('Optic',ION,.267,-.151,1.385,.129,.026,.041)
    for s in (-1,1):
        block('Eye socket',GUN,s*.428,-.459,1.147,.201,.048,.082,.016,.007)
        block('Running light',ION,s*.428,-.488,1.149,.129,.015,.03)
    if lod:
        return
    for s in (-1,1):
        serial(s)
        block('Service tab',GOLD,s*.604,.512,1.155,.016,.055,.124)
        block('Vent insert',RUB,s*.338,.888,1.108,.191,.018,.18)
        for j in range(3):
            block('Rear louvre',GREY,s*.338,.906,1.046+j*.059,.156,.029,.023)
        for i in range(2):
            block('Clamp',IRON,s*(.201+i*.141),.6,1.307,.082,.177,.071,.017,.007)
        for j in range(3):
            block('Heat sink',DARK,s*.615,-.293+.057*j,1.154,.011,.028,.093)
        for y in (.044,.274):
            disc('Lid bolt',GUN,(s*.414,y,1.337),[(0,.019),(.007,.016)],n=6)
        block('Roof catch',GREY,.032+s*.062,-.204,1.344,.05,.119,.044,.008,.006)
    for j in range(4):
        block('Optic vent',IRON,.268,.041+j*.031,1.444,.113,.016,.011)
    block('Optic eyebrow',ALLOY,.267,-.113,1.438,.184,.104,.037,.013,.005)
    block('Inspection band',GOLD,.267,-.079,1.46,.133,.027,.009)
    disc('Hatch inset',GUN,(-.125,.081,1.396),[(0,.144),(.01,.146)])
    disc('Hatch face',DARK,(-.125,.081,1.404),[(0,.119),(.012,.119)])
    for i in range(8):
        a=2*pi*(i+.5)/8
        disc('Hatch socket',GUN,(-.125+.165*cos(a),.081+.165*sin(a),1.398),[(0,.014),(.006,.014)],n=6)
    for s in (-1,1):
        block('Lift point',IRON,-.125+s*.063,.083,1.424,.035,.041,.044)
    block('Grab rail',ALLOY,-.125,.083,1.451,.16,.031,.018,0,.004)
    # Off-axis IFF whip, left clear of the sensor and the roof stripe.
    disc('Aerial mount',GUN,(-.334,.684,1.235),[(0,.067),(.094,.067),(.145,.034)],n=8)
    disc('Aerial ferrule',GOLD,(-.334,.684,1.369),[(0,.026),(.038,.026)],n=8)
    disc('Aerial',IRON,(-.334,.684,1.405),[(0,.014),(.257,.008)],n=6)

def slide():
    part('Slide')
    axis = (0,0,1.115)
    block('Bridge',GUN,0,-.438,1.103,.478,.433,.305,.073,.022)
    disc('Spine',ALLOY,axis,[(.521,.099),(1.712,.099)],'Y',12 if not lod else 8)
    disc('Sleeve',DARK,axis,[(.604,.154),(.893,.154),(.968,.119)],'Y',8)
    disc('End housing',GUN,axis,[(1.473,.118),(1.551,.154),(1.789,.154),(1.84,.131)],'Y',8)
    disc('Band',TEAM,axis,[(1.62,.157),(1.69,.157)],'Y',8)
    if lod==2:
        return
    disc('Inset',RUB,axis,[(1.84,.103),(1.841,.102)],'Y',8)
    disc('Glow',ION,axis,[(1.841,.065),(1.842,.06)],'Y',8)
    if lod:
        return
    disc('Rim',GUN,axis,[(.955,.124),(1.031,.124)],'Y',8)
    block('Spine rail',GUN,0,-1.194,1.207,.111,.494,.048,.015,.005)
    block('Sight stripe',TEAM,0,-.627,1.261,.087,.461,.021)
    if not lod:
        for j in range(3):
            disc('Cooling ring',IRON,axis,[(1.049+j*.05,.104),(1.073+j*.05,.104)],'Y',12)
        for s in (-1,1):
            disc('Side cover',GREY,(s* .216,-.462,1.11),[(0,.099),(.044*s,.099)],'X',8)
            disc('Cap',GOLD,(s*.25,-.462,1.11),[(0,.058),(.013*s,.058)],'X',8)
            for i in range(3):
                block('Cast slot',RUB,s*.143,-.72-i*.052,1.115,.006,.026,.067)
            block('Tip flag',GOLD,s*.144,-1.735,1.115,.005,.025,.073)
        disc('Neck',IRON,axis,[(1.423,.113),(1.486,.113)],'Y',12)
        disc('Shoulder ring',ALLOY,axis,[(.644,.161),(.685,.161)],'Y',8)
        disc('Lens',RUB,axis,[(1.842,.046),(1.843,.046)],'Y',8)

def tactical():
    part('Tracks')
    for s in (-1,1):
        across('Tread',RUB,s*.785,.467,[(-.9,0),(.881,0),(1.145,.205),(1.145,.492),(-1.15,.492),(-1.15,.22)])
    part('Hull')
    armour('Body',DARK,0,[(.287,2.05,-1.192,1.125,.14),(.75,2.10,-.998,1.148,.125)])
    for s in (-1,1):
        x=s*.795
        armour('Shoulder',WHITE,x,[(.413,.554,-1.217,-.04,.069),(.831,.487,-1.031,-.042,.062)])
        for y,w in [(-.72,.217),(-.491,.131)]:
            patch('Stripe',TEAM,[(x+u,y+v,.837) for u,v in octagon(.487,w,0)],(0,0,1))
            patch('Wrap',TEAM,[(s*(1.076-.033*t),y+v,.413+.424*t) for t,v in octagon(1,w,0)
                  for t in [t+.5]],(s,0,0))
        block('Intake',GUN,x,.643,.766,.339,.683,.039)
    part('Turret')
    block('Cab',GUN,0,.209,.989,1.173,1.351,.467,.139)
    block('Hatch',WHITE,0,.17,1.269,1.047,1.035,.151,.117)
    block('ID',TEAM,0,.408,1.351,1,.177,.02)
    for s in (-1,1):
        block('Rail',TEAM,s*.594,.178,1.078,.024,.916,.098)
    part('Slide')
    block('Arm',GREY,0,-1.051,1.115,.201,1.55,.206)
    block('Bridge',GUN,0,-.536,1.115,.38,.625,.309)
    block('Tip',GUN,0,-1.651,1.115,.291,.378,.292)
    block('Band',TEAM,0,-1.67,1.115,.30,.114,.3)

for level in range(3):
    new_lod(level)
    if lod==2:
        tactical()
    else:
        running_gear()
        chassis()
        turret()
        slide()
    shell.hide_render = shell.hide_viewport = level != 0
    bpy.context.view_layer.update()


def focus(obj, target):
    obj.rotation_euler=(Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()

def studio():
    scene.world = bpy.data.worlds.new('Stage')
    scene.world.color = (.18,.226,.301)
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 48 if 'full' in args else 8
    scene.cycles.use_denoising=True
    scene.cycles.max_bounces=5
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX'
    prefs.refresh_devices()
    for dev in prefs.devices:
        dev.use = dev.type == 'OPTIX'
        if dev.use:
            print('DEVICE',dev.name)
            scene.cycles.device='GPU'
    scene.view_settings.view_transform='AgX'
    scene.view_settings.look='AgX - Medium High Contrast'
    scene.view_settings.exposure=-.41
    scene.render.image_settings.file_format = 'PNG'
    scene.render.resolution_percentage = 100
    rig = bpy.data.collections.new('04 • Studio / excluded from export')
    scene.collection.children.link(rig)
    def add(name, data, pos):
        o = bpy.data.objects.new(name,data)
        o.location=pos
        rig.objects.link(o)
        return o
    plane = bpy.data.meshes.new('Sweep')
    plane.from_pydata([(-160,-160,-.002),(160,-160,-.002),(160,160,-.002),(-160,160,-.002)],[],[(0,1,2,3)])
    plane.materials.append(make_paint('Stage',base.lerp(steel,.27),.05,.65))
    add('Stage',plane,(0,0,0))
    for label,pos,power,size,tint in [
            ('Key',(-3.5,-4,6.4),670,4.2,(1,.92,.8)),
            ('Soft',(4,-2.4,3),350,3.8,(.7,.84,1)),
            ('Edge',(-1,4,4),800,3,(.59,.8,1)),
            ('Strip',(-4,.5,1.8),140,2,(.85,.95,1))]:
        l=bpy.data.lights.new(label,'AREA')
        l.energy,l.shape,l.size,l.color=power,'DISK',size,tint
        focus(add(label,l,pos),(0,0,.5))
    scene.camera=add('Presentation',bpy.data.cameras.new('Studio lens'),(0,0,0))
    rig.hide_select=True
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            view=area.spaces.active
            view.overlay.show_overlays=False
            view.shading.color_type='MATERIAL'
            view.shading.show_cavity=True
            view.region_3d.view_location=(0,0,.75)
            view.region_3d.view_distance=5
            view.region_3d.view_rotation=Vector((-4,5,-3)).to_track_quat('-Z','Y')

def render_angle(label, pos, scale, target=(0,-.12,.71), perspective=False):
    cam=scene.camera
    cam.location=pos
    focus(cam,target)
    cam.data.type='PERSP' if perspective else 'ORTHO'
    cam.data.lens=scale
    cam.data.ortho_scale=scale
    scene.render.resolution_x,scene.render.resolution_y=(2160,1620) if 'full' in args else (960,720)
    scene.render.filepath=str(WORK/(label+'.png'))
    if label=='hero' and 'source' in args:
        bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'Linebacker.blend'),compress=True)
    if 'render' in args:
        bpy.ops.render.render(write_still=True)

studio()
render_angle('hero',(4.08,-5.35,3.76),64,(0,-.07,.69),True)
if 'views' in args:
    render_angle('side',(6,0,.82),3.86,(0,-.31,.82))
    render_angle('front',(0,-6,.82),3.06,(0,0,.82))
    render_angle('plan',(0,-.31,7),4.48,(0,-.31,0))
    render_angle('rear',(-4.28,5.26,3.24),65,(0,-.08,.73),True)
    head = parts[0,'Turret'][0].parent
    head.rotation_euler.z = radians(-66)
    for index in [TEAM,ION]:
        paints[index].node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (1,.155,.002,1)
        paints[index].node_tree.nodes['Principled BSDF'].inputs['Emission Color'].default_value = (1,.155,.002,1)
    render_angle('turn',(-4.9,-3.8,2.83),59,(0,-.15,.71),True)
    head.rotation_euler.z = 0


def measure():
    from collections import Counter
    for level,g in groups.items():
        g.hide_viewport = False
        bpy.context.view_layer.update()
        dg = bpy.context.evaluated_depsgraph_get()
        summary = {}
        for key in origins:
            counts = Counter()
            for ob in parts[level,key]:
                counts[ob.name.split('.')[0]] += len(ob.evaluated_get(dg).data.loop_triangles)
            summary[key]=sum(counts.values())
            if level==0:
                print(key, counts.most_common(15))
        print('TRIANGLES',level,summary,sum(summary.values()))
        g.hide_viewport = level!=0

if 'measure' in args:
    measure()

if 'export' in args or 'pack' in args:
    exec(compile((HERE/'export.py').read_text(encoding='utf8'),str(HERE/'export.py'),'exec'))
