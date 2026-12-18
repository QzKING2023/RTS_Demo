"""Atlas architectural kit. Two authoring units per building cell, facing -Y.
The workshop normalizes completed parts to one half-footprint before saving.
"""
from foundry import *

NAMES = {175: "CoreBase", 108: "UniversalFactory", 107: "MassExtractor", 109: "Generator"}
CELLS = {175: 5, 108: 3, 107: 1, 109: 1}
ART = HERE.parent
LOG = ROOT / "Logs/AtlasM1a"
SIGNS = (-1, 1)


def normalize(layer, cells):
    for ob in layer.all_objects:
        ob.location /= cells
        if ob.type == "MESH":
            ob.data.transform(Matrix.Scale(1 / cells, 4))
            for mod in ob.modifiers:
                if mod.type == 'BEVEL':
                    mod.width /= cells
        elif ob.type == 'EMPTY':
            ob.empty_display_size /= cells


def ring(label, paints, xyz, profile, n=16, phase=.5):
    """An annular closed profile. Finish order starts at the first radial edge."""
    verts = []
    faces = []
    for r, z in profile:
        for i in range(n):
            a = 2 * pi * (i+phase) / n
            verts.append(Vector(xyz) + Vector((r*cos(a), r*sin(a), z)))
    for j in range(len(profile)):
        a = j*n
        b = ((j+1) % len(profile))*n
        for i in range(n):
            k = (i+1) % n
            faces.append((a+i, a+k, b+k, b+i))
    if isinstance(paints, list):
        assert len(paints) == len(profile)
        paints = [p for p in paints for _ in range(n)]
    return geo(label, paints, verts, faces)


def impeller(x, y, z, r, blades=8, reverse=False):
    # Broad swept blades over a separate dark well, viewed through the raised collar.
    l = rig.level
    n = [24, 12, 8][l]
    c = (x, y, z)
    if l == 2:
        dot("Well", GUN, c, r, n=10)
        for j in range(5):
            a = (j + .25) * 2 * pi / 5
            vane = [(x + radius*r*cos(a+offset), y + radius*r*sin(a+offset), z+.01*r)
                    for radius,offset in [(.18,-.26),(.82,.03),(.82,.75),(.23,.53)]]
            mark("Vane", ALLOY, vane, (0,0,1))
        dot("Hub", SILVER, (x, y, z+.02*r), .31*r, n=6)
        return
    disc("Well", RUB, c, [(-.09*r, r), (0, r)], n=n)
    if not l:
        ring("Rotor lip", [DARK, ALLOY, SILVER, IRON, GUN], c,
             [(r*.88, 0), (r, 0), (r, .082*r), (.94*r, .128*r), (.865*r, .128*r)], n)
    count = blades if not l else 5
    for j in range(count):
        def sample(radius, offset, height):
            a = (j+offset)*2*pi/count * (-1 if reverse else 1)
            return (x+radius*r*cos(a), y+radius*r*sin(a), z+height*r)
        blade = [sample(.21, -.13, .02), sample(.79, .02, .02), sample(.84, .57, .072),
                 sample(.53, .56, .076), sample(.21, .37, .055)]
        mark("Compressor vane", GREY if j % 2 else ALLOY, blade, (0, 0, 1))
    disc("Motor", [IRON, SILVER, GUN, DARK], c, [(0, .31*r), (.12*r, .3*r), (.17*r, .24*r)], n=8)
    if not l:
        dot("Lock", GOLD, (x, y, z+.173*r), .124*r, n=6)


def rivets(x, y, z, w, d, r=.032):
    if rig.level: return
    for s in SIGNS:
        for t in SIGNS:
            dot("Recess", IRON, (x+s*w/2, y+t*d/2, z+.003), r, n=6)
            dot("Fastener", SILVER, (x+s*w/2, y+t*d/2, z+.005), r*.56, n=6)


def stencil(number, x, y, z, h, axis='X', paint=CHALK):
    if rig.level: return
    # Upright from either side, or from the front.
    shapes = {"0": "abcdef", "1": "bc", "5": "afgcd", "7": "abc", "8": "abcdefg", "9": "abfgcd"}
    strokes = {"a": (0, .425, .556, .15), "b": (.21, .214, .158, .256),
               "c": (.21, -.214, .158, .256), "d": (0, -.425, .556, .15),
               "e": (-.21, -.214, .158, .256), "f": (-.21, .214, .158, .256),
               "g": (0, 0, .55, .145)}
    for i, c in enumerate(str(number)):
        offset = (i-1)*.74
        if c == "1":
            points = [(offset+u,v) for u,v in [(-.19,.196),(.044,.5),(.227,.5),
                      (.227,-.5),(.003,-.5),(.003,.209),(-.19,.018)]]
            if axis=='X':
                mark("Yard number",paint,[(x,y+(1 if x>0 else -1)*u*h,z+v*h) for u,v in points],(x,0,0))
            elif axis=='Y':
                mark("Yard number",paint,[(x+u*h,y,z+v*h) for u,v in points],(0,-1,0))
            else:
                mark("Yard number",paint,[(x+u*h,y+v*h,z) for u,v in points],(0,0,1))
            continue
        for k in shapes[c]:
            u, v, w, a = strokes[k]
            u += offset
            if axis == 'X':
                label_side("Yard number", paint, x, y+(1 if x>0 else -1)*u*h, z+v*h, w*h, a*h)
            elif axis == 'Y':
                face("Yard number", paint, x+u*h, y, z+v*h, w*h, a*h)
            else:
                label_top("Yard number", paint, x+u*h, y+v*h, z, w*h, a*h)


def hazard(x, y, z, w, h, n, top=False):
    if rig.level: return
    for j in range(n):
        pts = [(x+(j-(n-1)/2+u)*w/n, v*h) for u, v in
               [(-.48, -.5), (.025, -.5), (.48, .5), (-.025, .5)]]
        if top: mark("Safety", GOLD, [(a, y+b, z) for a, b in pts], (0, 0, 1))
        else: mark("Safety", GOLD, [(a, y, z+b) for a, b in pts], (0, -1, 0))


def stripes(x, y, z, w, d, across=False):
    for a, size, color, gap in [(0, 1, IRON, .002), (-.193, .485, TEAM, .004), (.28, .295, TEAM, .004)]:
        if across:
            label_top("Identity", color, x, y+d*a, z+gap, w, d*size)
        else:
            label_top("Identity", color, x+w*a, y, z+gap, w*size, d)


def slits(x, y, z, w, d, count=3, paint=GUN):
    if rig.level: return
    for j in range(count):
        label_top("Slot", paint, x, y+((j+.5)/count-.5)*d, z+.003, w, .52*d/count)


def coolant(x, y, z, w, d, height, count=5):
    """A boxed inset with transverse fluted cooling vanes."""
    if rig.level == 2: return
    box("Cooler", IRON, x,y,z+height*.34, w,d,height*.78, min(w,d)*.12,.014)
    label_top("Cooler bed", RUB, x,y,z+height*.74,w*.93,d*.945,min(w,d)*.088)
    if rig.level:
        for j in range(3):
            label_top("Slats", ALLOY, x, y+d*(j-1)*.273, z+height*.76,w*.79,d*.14)
        return
    delta = d*.84/count
    for j in range(count):
        t = y+delta*(j-(count-1)/2)
        side("Vane", ALLOY, x,w*.81,[(t-delta*.41,z+height*.735),(t+delta*.43,z+height*.735),
             (t+delta*.43,z+height*1.16),(t-delta*.15,z+height*1.08)])


def beacon(x, y, z, r, height):
    disc("Light guard", IRON, (x,y,z), [(-r*.2, r*1.15), (.26*height,r)], n=8)
    disc("Warning light", TAIL, (x,y,z), [(.25*height,r*.85), (.9*height,r*.85)], n=8)
    disc("Guard cap", ALLOY, (x,y,z), [(.88*height,r), (height,r*.91)], n=8)


def pipe(points, r, paint=ALLOY, joint=GUN):
    if rig.level: return
    for a, b in zip(points, points[1:]):
        axis = (Vector(b)-Vector(a)).normalized()
        rod("Conduit", paint, Vector(a)-axis*.43*r, Vector(b)+axis*.43*r, r, 8)
    for p in (0, -1):
        v = (Vector(points[1 if p==0 else -2])-Vector(points[p])).normalized()
        rod("Collar", joint, Vector(points[p])-v*r*.3, Vector(points[p])+v*r*1.4, r*1.36, 8)
