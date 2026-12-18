"""Placements for the orthographic plates, Blender assembly and local three.js-free viewer."""
from roster import *
CELL=4/3
FILES={'site':'AtlasBatch1.blend','parade':'AtlasBatch1Parade.blend','base':'AtlasBatch1Base.blend'}
FAMILIES={'tanks':[111,102,125],'support':[123,115,126],'air':[124,116,127],
          'engineers':[106,168,169],'walker':[125,118]}
def item(code,x,y=0,yaw=-31):return dict(id=code,x=x/CELL,y=y/CELL,yaw=yaw)
def plan(title,items,el=36,aspect=1.92,width=6,az=0,grid=False):
    return dict(label=title,items=items,az=az,el=el,width=width,aspect=aspect,edge=None,grid=grid)
def row(ids,x,angle=-31):return [item(code,u,0,angle) for code,u in zip(ids,x,strict=True)]

# Clearances of a rotating model, in world units. Measured across both submissions
# with check_groups. These are display margins, independent of the simulation footprint.
# Unit: half-width, reach behind the origin, reach in front of the origin.
REACH={
    102:(1.27,1.04,1.78),106:(.60,.71,.72),111:(.87,.75,1.12),115:(1.39,1.23,2.00),
    116:(1.05,.91,1.27),118:(2.99,2.03,3.88),123:(.61,.68,.89),124:(.55,.75,.93),
    125:(1.94,1.32,2.47),126:(2.11,1.93,3.08),127:(1.54,1.22,1.73),
    168:(.85,1.00,1.20),169:(1.06,1.28,1.39)
}
def lineup(placement,side):
    # Turn each unit about its own centre, so the end of the row cannot hide its neighbours.
    points=[]
    end=0
    for entry in placement['items']:
        code=entry['id']
        w,rear,fore=REACH[code]
        x=end+(rear if side else w)
        points.append((code,x))
        end=x+(fore if side else w)+.39
    return [item(code,x-(end-.39)*.5,0,90 if side else 0) for code,x in points]

def aligned(plans):
    return {k:dict(front=lineup(p,False),side=lineup(p,True)) for k,p in plans.items()
            if all(row['y']==0 for row in p['items'])}

PLANS={
 'site':plan('第 1 批',[item(102,-4.92,-2.55),item(115,-1.95,-2.55),item(116,.97,-2.55),item(168,3.44,-2.55),
                     item(125,-5.28,1.95),item(126,-1.18,1.95),item(127,2.84,1.95),item(169,5.78,1.95),
                     item(118,9.34,-1.39,-26)],44,1.95,18.9,0,True),
 'pair':plan('111 与 102',row([111,102],[-1.27,.968],-36),32,1.86,4.63),
 'changes':plan('两款定稿对照',[item(116,-2.51),item(118,1.38,yaw=32)],26,1.65,7.84),
 'tanks':plan('坦克三阶',row(FAMILIES['tanks'],[-2.81,-.57,2.53]),34,2.23,8.21),
 'support':plan('机动火炮三阶',row(FAMILIES['support'],[-3.71,-1.02,3.47]),32,2.18,10.5),
 'air':plan('移动防空三阶',row(FAMILIES['air'],[-2.57,-.51,2.23]),35,2.13,7.82),
 'engineers':plan('工程兵三阶',row(FAMILIES['engineers'],[-2.57,-.51,2.23]),32,2.06,7.51),
 'walker':plan('重坦与机甲',row(FAMILIES['walker'],[-2.41,2.09],32),25,1.82,8.17),
 't2':plan('T2 横排',row([102,115,116,168],[-4.03,-1.08,1.87,4.22]),34,2.5,10.92),
 't3':plan('T3 横排',row([125,126,127,169,118],[-6.92,-2.78,1.24,4.23,8.75]),31,3,19.11),
 'parade':plan('陆军与工程兵',[
      *[item(i,x,-3.94) for i,x in zip((111,123,124,106,113),(-5.48,-2.42,.6,3.35,5.69))],
      *[item(i,x,-1.22) for i,x in zip((102,115,116,168),(-5.48,-2.42,.6,3.35))],
      *[item(i,x,2.93,-23 if i==118 else -31) for i,x in zip((125,126,127,169,118),(-6.46,-2.32,1.69,4.75,9.21))]],
      49,1.66,20.3,0,True),
 'base':plan('基地同屏',[
      *[item(code,x*CELL,y*CELL,0) for code,x,y in
        [(175,-6,4),(108,-6,-2),(171,-1,4),(167,3,4),(147,7,4)]],
      item(106,-9.37,-6.48,-22),item(111,-6.81,-6.48,-22),
      *[item(i,x,-5.16,-21) for i,x in zip((102,115,116,168),(-2.72,.88,4.32,7.4))],
      *[item(i,x,-.74,-21) for i,x in zip((125,126,127,169),(-2.72,.88,4.32,7.4))],
      item(118,11.67,-3.78,-21)],46,1.66,27,7,True)
}
