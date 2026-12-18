"""Mechanical finish for the inspected receiver. Units below are unscaled review-world units.
Use in Blender space (+X port, -Y bow, +Z up). Taps on sloped plates sample the real receiver.
"""
from foundry import *
from mathutils.bvhtree import BVHTree
from mathutils.geometry import normal
from math import copysign
SIDES=(-1,1)
def placement(role,scale):
    part(role)
    rig.space=scale.copy()
def surface(names,scale):
    # Preserve reviewed shape. Cast against that rigid node's own plate, never an adjacent pivot.
    inv=scale.inverted()
    pts=[];faces=[]
    for ob in rig.mounts[0,rig.key].children:
        if ob.type!='MESH' or not ob.get('source_node','').startswith(names):continue
        at=inv @ ob.matrix_world
        i=len(pts)
        pts.extend(at@v.co for v in ob.data.vertices)
        faces.extend([tuple(i+n for n in t.vertices) for t in ob.data.loop_triangles])
    assert len(faces),names
    return BVHTree.FromPolygons(pts,faces,all_triangles=True)
def frame(scale,p,n,up=(0,0,1)):
    right=Vector(up).cross(n).normalized()
    top=n.cross(right)
    mat=Matrix((right,top,n)).transposed().to_4x4()
    mat.translation=p
    rig.space=scale @ mat
def on_side(tree,scale,s,height,z):
    p,n,_,_=tree.ray_cast((s*6,-z,height),(-s,0,0))
    if p is None or abs(n.x)<.35:return False
    if n.x*s<0:n.negate()
    frame(scale,p,n)
    return True
def hatch(x,y,h,w,d,label='Scuttle',paint=ALLOY,border=GUN):
    u=min(w,d)
    box(label+' gasket',border,x,y,h+.0005,w,d,.004,u*.144)
    box(label+' inset',paint,x,y,h+.0029,w*.84,d*.87,.0037,u*.128)
    for s in SIDES:
        box(label+' strap',IRON,x-w*.39,y+s*d*.24,h+.0055,w*.16,d*.074,.0035)
    label_top(label+' latch',DARK,x+w*.195,y,h+.0057,w*.157,d*.23,u*.034)
    box(label+' handle',SILVER,x+w*.195,y,h+.0062,w*.071,d*.192,.0019)
def hawse(scale,uid):
    placements={114:(.154,1.411,.032),117:(.191,1.968,.041),142:(.232,2.612,.05),
                119:(.231,4.082,.075),143:(.145,3.304,.062),144:(.167,4.22,.068)}
    h,z,k=placements[uid]
    tree=surface(('Hull.Skirt.','Hull.Prow.','Hull.Flare.','Hull.Shell.','Hull.Cuirass.','Hull.Belt.','Hull.Keel.'),scale)
    for s in SIDES:
        assert on_side(tree,scale,s,h,z),(uid,s,z)
        disc('Hawse collar',[GUN,ALLOY,GUN,ALLOY],(0,0,0),[(-.013,k*1.05),(.004,k*1.05),(.009,k*.82)],n=10)
        dot('Hawse throat',RUB,(0,0,.0096),k*.63,n=10)
        # Stockless anchor with folded twin flukes.
        box('Anchor shank',IRON,0,-k*.66,.013,k*.34,k*1.65,.013,k*.09)
        rod('Anchor crown',GUN,(-k,-k*1.33,.012),(k,-k*1.33,.012),k*.188,n=7)
        for u in SIDES:
            geo('Anchor fluke',ALLOY,[(u*k*a,k*b,c) for c in (.006,.021) for a,b in
                ((.52,-1.48),(1.21,-1.38),(1.29,-.46),(.77,-.83))],
                [(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)])
            dot('Hawse stud',SILVER,(u*k*.75,.07*k,.0098),k*.1,n=6)
        disc('Anchor retaining pin',GREY,(0,-k*1.31,.019),[(0,k*.29),(.005,k*.27)],n=8)
    placement('Hull',scale)
def access(scale,uid,h):
    x,z={114:(.19,-.161),117:(.288,-.27),142:(.343,.048)}[uid]
    for s in SIDES:
        frame(scale,Vector((s*(x+.0235),-z,h+.054)),Vector((s,0,0)))
        for a in SIDES:
            box('Door hinge',ALLOY,-.023,a*.028,.0014,.008,.013,.005)
        box('Storm light hood',SILVER,0,.039,.003,.04,.006,.013)
        box('Door luminaire',LED,0,.035,.005,.022,.002,.003)
        box('Door lever',GOLD,.013,-.006,.003,.019,.003,.004)
        label_top('Threshold stripe',GOLD,0,-.044,.0013,.039,.003)
        for j in range(3):
            label_top('Pressure relief',IRON,0,-.021-j*.005,.0014,.027,.0022)
        rod('Port hinge pin',GUN,(-.023,-.034,.004),(-.023,.034,.004),.0018,5)
    placement('Hull',scale)
def trunnions(scale,uid,role):
    placement(role,scale)
    ob=next(ob for ob in rig.mounts[0,role].children if ob.get('source_node','').endswith('.Warning'))
    pts=[scale.inverted() @ ob.matrix_world @ p.co for p in ob.data.vertices]
    y,z=[sum(q)/len(q) for q in zip(*pts)][1:]
    x=max(p.x for p in pts);r=max(p.z for p in pts)-z
    for s in SIDES:
        frame(scale,Vector((s*x,y,z)),Vector((s,0,0)))
        disc('Trunnion plug',GUN,(0,0,0),[(-.001,r*.62),(.002,r*.62),(.004,r*.46)],n=10)
        disc('Trunnion locknut',ALLOY,(0,0,.003),[(0,r*.36),(.0032,r*.32)],n=6)
        label_top('Safety index',CHALK,0,r*.74,.0012,r*.22,r*.33)
    placement(role,scale)
def gunhouse(scale,uid,a):
    for role in ('Main','Fore','Upper','MountA','MountB','MountY'):
        if role not in a['groups']:continue
        trunnions(scale,uid,role)
        if uid==119:
            z=a['groups'][role]['pivot'][2]
            y={'MountA':.8072,'MountB':1.1272,'MountY':.8296}[role]
            f=-1 if role=='MountY' else 1
            # Two removable breech access plates and the centre rangefinder slit.
            for s in SIDES:
                hatch(.139*s,-z+f*.088,y,.133,.101,'Breech plate',WHITE,IRON)
                for j in range(3):
                    dot('Cover bolt',GREY,(.204*s,-z+f*(.297+j*.018),y+.0016),.005,n=6)
            box('Gun sight bracket',GUN,0,-z+f*.111,y+.006,.098,.048,.02,.009)
            box('Optic',LED,0,-z+f*.088,y+.006,.068,.005,.008)
            box('Glare shield',SILVER,0,-z+f*.105,y+.018,.114,.058,.007,.009)
        else:
            z,h,w,d={(114,'Main'):(.868,.4212,.074,.084),(117,'Main'):(1.286,.5127,.113,.138),
                (142,'Fore'):(1.93,.5744,.134,.155),(142,'Upper'):(1.074,.7463,.138,.15)}[uid,role]
            hatch(0,-z,h,w,d,'Breech cover',ALLOY,IRON)
            for s in SIDES:
                for j in range(3):
                    dot('Cheek fastener',GREY,(s*w*.554,-z+d*(.22-.185*j),h+.0007),.0034,n=6)
    placement('Hull',scale)
def deck_taps(scale,uid,deck):
    # Probe the visible surface, including all obstructions. Do not place any raised object in a path.
    tree=surface(('Hull.',),scale)
    width,length={114:(.326,1.42),117:(.453,2.05),142:(.637,2.689),119:(1.02,4.1)}[uid]
    for s in SIDES:
        for i in range(9 if uid==114 else 16 if uid!=119 else 23):
            n=8 if uid==114 else 15 if uid!=119 else 22
            z=length*(-.95+i*1.9/n)
            x=s*width*(.69 if uid!=119 else .894)
            taps=[tree.ray_cast((x+u,-z+v,3),(0,0,-1)) for u in (-.029,0,.029) for v in (-.048,0,.048)]
            if not all(p and abs(p.z-deck)<.004 and nrm.z>.97 for p,nrm,_,_ in taps):continue
            h=max(p.z for p,_,_,_ in taps)
            if h>deck+.001:continue
            label_top('Deck drain',IRON,x,-z,h+.0009,.043,.068,.008)
            for j in (-1,0,1):
                label_top('Drain slit',RUB,x,-z+.015*j,h+.0017,.031,.006)
        for z in [length*.544,-length*.92]:
            x=s*width*.484
            taps=[tree.ray_cast((x+u,-z+v,3),(0,0,-1)) for u in (-.055,0,.055) for v in (-.072,0,.072)]
            if all(p and abs(p.z-deck)<.0007 and nrm.z>.97 for p,nrm,_,_ in taps):
                hatch(x,-z,deck,.093,.123,'Stores access',ALLOY,IRON)
def house_steps(scale,uid,h):
    names={114:'Hull.Bridge.',117:'Hull.Bridge.',142:'Hull.Citadel.',119:'Hull.House.',143:'Hull.Island.',144:'Hull.Island.'}
    z={114:.085,117:.193,142:.254,119:.389,143:.739,144:1.488}[uid]
    tree=surface(names[uid],scale)
    for s in SIDES:
        path=[]
        for i in range({114:7,117:9,142:13,119:14,143:7,144:8}[uid]):
            y=h+.015+.026*i
            p,n,_,_=tree.ray_cast((s*5,-z,y),(-s,0,0))
            if p is None or abs(n.x)<.5:continue
            if path and abs(path[-1].x-p.x)>.042:break
            path.append(p)
        if len(path)<3:continue
        x=(max(p.x for p in path) if s>0 else min(p.x for p in path))+s*.012
        for d in (-.018,.018):
            rod('Access stringer',IRON,(x,-z+d,path[0].z-.003),(x,-z+d,path[-1].z+.004),.0032,6)
            for p in (path[0],path[len(path)//2],path[-1]):
                rod('Step lug',ALLOY,(p.x-s*.008,-z+d,p.z),(x,-z+d,p.z),.0042,5)
        for p in path:rod('Ladder tread',SILVER,(x,-z-.019,p.z),(x,-z+.019,p.z),.0026,5)
    placement('Hull',scale)
def ground_tackle(scale,h):
    # Twin chain runs lead outboard behind the hawse, between the existing forward bollards.
    for s in SIDES:
        x=.118*s
        disc('Windlass seat',GUN,(x,-3.757,h),[(-.009,.077),(.012,.077),(.016,.067)],n=12)
        disc('Windlass spindle',[IRON,ALLOY,GREY,GUN,ALLOY],(x,-3.757,h),[(.014,.053),(.047,.053),(.052,.063),(.067,.054)],n=10)
        for u in range(6):
            dot('Spindle bolt',GUN,(x+.035*cos(pi*u/3),-3.757+.035*sin(pi*u/3),h+.068),.006,n=6)
        disc('Anchor chase',GUN,(s*.144,-4.187,h),[(-.003,.055),(.007,.047)],n=10)
        dot('Anchor well',RUB,(s*.144,-4.187,h+.008),.033,n=10)
        for j in range(12):
            X=s*(.119+j*.002);Y=-3.814-.032*j
            if j%2:
                box('Chain upright',GUN,X,Y,h+.018,.009,.047,.032,.002)
            else:
                box('Chain knuckle',IRON,X,Y,h+.017,.029,.048,.011,.009)
                label_top('Link centre',RUB,X,Y,h+.0234,.013,.03,.004)
        box('Chain stopper',ALLOY,.133*s,-4.024,h+.019,.082,.046,.046,.009)
        label_top('Stopper flag',GOLD,.133*s,-4.024,h+.043,.056,.011)
        # Bridge wing doors have the same handrail scale as the escort flotilla.
        tree=surface('Hull.House.',scale)
        if on_side(tree,scale,s,.508,-.282):
            box('Wing door',GUN,0,0,.002,.083,.145,.013,.009)
            box('Wing hatch',GREY,0,0,.011,.067,.129,.009,.008)
            label_top('Wing glass',RUB,0,.03,.016,.051,.037,.006)
            box('Door awning',SILVER,0,.068,.016,.104,.009,.041,.004)
            box('Latch',GOLD,.019,-.014,.017,.032,.006,.007)
        placement('Hull',scale)
def flight_deck(scale,uid,a,h):
    spec=a['spec'];lane=spec['track'];heavy=uid==144
    fore=max(z for x,z in spec['flightOutline']);aft=-min(z for x,z in spec['flightOutline'])
    width=.837 if heavy else .664
    tree=surface('Hull.',scale)
    def on_deck(x,z,margin=.005,border=.005):
        hits=[tree.ray_cast((x+u,-z+v,4),(0,0,-1)) for u in (-margin,margin) for v in (-border,border)]
        return all(p and normal.z>.99 and abs(p.z-h)<.00031 for p,normal,_,_ in hits)
    for s in SIDES:
        # Flush cruciform sockets along parking shoulders. Approach, centreline and stop remain clear.
        for q in [width+.204,width+.475]:
            x=lane+s*q
            for i in range(22 if heavy else 18):
                z=-aft+.876+i*.356
                if not on_deck(x,z,.034,.034):continue
                dot('Tie-down ring',GREY,(x,-z,h+.0008),.027,n=8)
                dot('Tie-down well',GUN,(x,-z,h+.00155),.019,n=8)
                label_top('Tie-down bar',ALLOY,x,-z,h+.0023,.031,.005)
                label_top('Tie-down bar',ALLOY,x,-z,h+.0025,.005,.03)
        # Drain troughs and exposed grating along the lip, with inlaid panels at the catapult.
        for i in range(25 if heavy else 19):
            z=-aft+.88+i*.333
            x=(1.895 if s>0 else -1.741) if heavy else (1.441 if s>0 else -1.244)
            if not on_deck(x,z,.061,.108):continue
            label_top('Grating border',GUN,x,-z,h+.0013,.064,.204,.009)
            for j in range(4):
                label_top('Drain grating',GREY,x,-z+.039*(j-1.5),h+.002,.047,.018)
        # Orient the maintenance marks perpendicular to the guide path.
        for i in range(7):
            x=lane+s*(width-.113)
            z=fore*.12+.293*i
            if not on_deck(x,z,.061,.013):continue
            label_top('Launch calibration',ALLOY,x,-z,h+.001,.102 if i%3==0 else .058,.012)
    for x in ([lane-.345,lane+.345] if heavy else [lane]):
        for s in SIDES:
            for i in range(12):
                z=-aft+.81+(fore+aft-1.71)*i/11
                label_top('Catapult lock',GREY,x+s*.045,-z,h+.0055,.018,.105,.004)
    # Detailed elevator hardware is confined to the outer tracks of the existing platform.
    w,d=(.738,1.74) if heavy else (.569,1.328)
    x=-(1.936 if heavy else 1.425)+.421;z=-aft*.339
    for s in SIDES:
        for j in range(4):
            y=-z+(j-1.5)*d*.22
            X=x+s*w*.387
            box('Lift rail',IRON,X,y,h+.013,.036,d*.217,.006,.007)
            for m in SIDES:dot('Lift pin',SILVER,(X,y+m*d*.088,h+.017),.008,n=6)
    # A restrained expansion joint rhythm across the side aprons, under the paint.
    for i in range(-5,6):
        z=i*.637
        for s in SIDES:
            for j in range(6):
                x=lane+s*(width+.171+.1*j)
                if not on_deck(x,z,.052,.004):continue
                label_top('Expansion joint',DARK,x,-z,h+.0008,.1,.009)
    # Inspection caps and access risers on the outboard island foundation.
    for s in SIDES:
        core=surface('Hull.Island.',scale)
        z=1.154 if heavy else .465
        if on_side(core,scale,s,h+.081,z):
            box('Side panel',DARK,0,0,.0015,.259,.126,.017,.016)
            box('Access panel',GREY,0,0,.009,.234,.105,.009,.015)
            for j in range(5):
                box('Exhaust slat',IRON,(j-2)*.034,0,.016,.013,.076,.02,.004)
            for u in SIDES:
                dot('Panel bolt',SILVER,(u*.098,0,.016),.007,n=6)
        placement('Hull',scale)
def pressure_body(scale,uid,a):
    deep=uid==120
    # Lay flush fittings onto the actual received surfaces. Keep the inspection equipment retracted.
    k=1.36 if deep else 1.
    sail=surface(('Hull.Sail.Armor','Hull.Sail.Gunmetal'),scale)
    rail=surface(('Hull.Chine.Ceramic','Hull.Chine.Steel','Hull.Chine.Alloy'),scale)
    trunk=surface(('Hull.Pressure.',),scale)
    for s in SIDES:
        for j in range(2):
            h=.308 if deep else .171
            z=(-.308+.298*j) if deep else (.062+.159*j)
            if on_side(sail,scale,s,h,z):
                if j==0:
                    hatch(0,0,0,.052*k,.039*k,'Fairwater hatch',GREY,DARK)
                else:
                    label_top('Sensor surround',GUN,0,0,.0016,.096*k,.024*k,.005)
                    for i in range(5):
                        label_top('Sonar louvre',ALLOY,(i-2)*.015*k,0,.00235,.007*k,.017*k,.002)
        if on_side(sail,scale,s,.31 if deep else .17,-.424 if deep else .306):
            for j in range(4):
                box('Inset boarding step',DARK,0,(j-1.5)*.009*k,.0004,.022*k,.004,.0026)
        # Paired removable cheek plates and flush keys; avoid the ID and seat paint.
        for z in ((.241,.806,1.1,-.61,-1.27) if deep else (.401,.665,.807)):
            if on_side(rail,scale,s,.086 if deep else .045,z):
                label_top('Joint',DARK,0,0,.0012,.004*k,.031*k)
                for u in (-1,1):dot('Cam lock',IRON,(u*.012*k,0,.00164),.0038*k,n=6)
        for z in ((-2.21,-1.91,2.354) if deep else (-.898,-1.083,1.109)):
            if on_side(trunk,scale,s,-.148 if deep else -.096,z):
                label_top('Flood opening',RUB,0,0,.0018,.09*k,.021*k,.008)
                for j in (-1,0,1):label_top('Divider',GREY,j*.021*k,0,.0024,.005*k,.019*k)
    placement('Hull',scale)
    # Optical covers and periscope wells are flush below the height envelope.
    roof=.39 if deep else .241
    mid=.063 if deep else .315
    dot('Optic gasket',GUN,(0,-mid,roof+.0009),.027*k,n=12)
    disc('Retracted optics',IRON,(0,-mid,roof),[(.0003,.020*k),(.005,.018*k)],n=12)
    dot('Optical lens',DARK,(0,-mid,roof+.0053),.014*k,n=12)
    label_top('Glint',LED,0,-mid+.004,roof+.00565,.015*k,.003)
    for s in SIDES:
        for z in ((.464,.544,1.237,1.328) if deep else (.549,.617,-.529,-.59)):
            x=s*(.116 if deep else .064)
            h=.247 if deep else .127
            label_top('Tie pocket',GUN,x,-z,h+.00095,.023*k,.041*k,.008)
            label_top('Mooring latch',ALLOY,x,-z,h+.00155,.01*k,.024*k,.003)
    if deep:
        # Index catches and two service rails; the animated lid carries its own hardware.
        for s in SIDES:
            for j in range(8):
                active=s>0 and not j
                placement('Hatch' if active else 'Hull',scale)
                x=s*.081;y=.817+j*.1575
                top=.271 if active else .269
                for e in SIDES:
                    dot('Latch socket',DARK,(x+s*.023,y+e*.035,top+.00073),.007,n=8)
                    dot('Latch head',IRON,(x+s*.023,y+e*.035,top+.00118),.0039,n=6)
                if active:
                    label_top('Inspection index',GOLD,x,y,top+.00083,.013,.036,.004)
                    mark('Inner lining',DARK,[(x+u,y+v,.2566) for u,v in octagon(.092,.088,.018)],(0,0,-1))
            placement('Hull',scale)
            box('Service strip',GUN,s*.007,.817+.1575*3.5,.253,.006,1.231,.003)
            for j in range(3):
                label_top('Casing tick',GOLD,s*.125,-.682-.041*j,.2485,.037,.012)
    else:
        # Small aft grille without a ballistic casing.
        for s in SIDES:
            for j in range(4):
                label_top('Comms slit',GUN,s*.043,.899+j*.028,.12795,.047,.014,.005)
    placement('Hull',scale)
    # Rivet heads around the fixed collars. Preserve the thin rotor envelope.
    ring=surface(('Hull.Duct.',),scale)
    y0=-.101 if deep else -.063
    r=a['spec']['driveDiameter']*.403
    for j in range(10):
        t=2*pi*j/10
        p,n,_,_=ring.ray_cast((r*cos(t),6,y0+r*sin(t)),(0,-1,0))
        if p is None:continue
        if n.y<0:n.negate()
        if n.y<.27:continue
        frame(scale,p,n)
        dot('Collar bolt',DARK,(0,0,.00043),.00295*k,n=6)
    placement('Hull',scale)
def refine(uid,a,r,offset):
    scale=Matrix.Translation((0,0,offset)) @ Matrix.Scale(1./r,4)
    placement('Hull',scale)
    n0=len(rig.layers[0].all_objects)
    if uid in (104,120):
        pressure_body(scale,uid,a)
    else:
        h={114:.277,117:.323,142:.388,119:.424,143:.527,144:.606}[uid]
        hawse(scale,uid)
        house_steps(scale,uid,h)
        if uid in (114,117,142):access(scale,uid,h)
        if uid in (143,144):
            flight_deck(scale,uid,a,h)
        else:
            deck_taps(scale,uid,h)
            gunhouse(scale,uid,a)
            if uid==119:ground_tackle(scale,h)
    part('Hull')
    print('Fittings',uid,len(rig.layers[0].all_objects)-n0,flush=True)
