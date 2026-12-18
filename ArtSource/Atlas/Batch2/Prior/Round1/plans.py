"""One list of relative placements for the .blend assemblies and WebGL review."""
from fleet import *
CELL=4/3
FILES={'site':'AtlasBatch2.blend','apron':'AtlasBatch2Apron.blend'}
NAMES={'fighters':'战斗机','bombers':'轰炸机','scouts':'侦察机','lifters':'运输机','gunships':'对地炮艇','maritime':'鱼雷轰炸机'}
FAMILIES={k:ids(k) for k in NAMES}
def item(code,x,y=0,yaw=-32,h=None):
    if h is None:h=(.43*radius(code) if family(code) in ('lifters','bombers','maritime','gunships') else .2) if code in IDS else 0
    return dict(id=code,x=x/CELL,y=y/CELL,yaw=yaw,h=h)
def plan(label,items,el=36,aspect=1.97,width=6,az=0,grid=False):
    return dict(label=label,items=items,az=az,el=el,width=width,aspect=aspect,edge=None,grid=grid)
def row(ids,x,angle=-32):return [item(code,u,0,angle) for code,u in zip(ids,x,strict=True)]

# One family per column. Keep clear space at the front of the two T2-start lines.
COLUMNS={'gunships':-11.38,'fighters':-7.77,'scouts':-3.98,'lifters':.84,'bombers':6.36,'maritime':11.53}
DECK=[item(i,COLUMNS[family(i)],(-4.68,-1.07,4.26)[tier(i)-1],-19) for i in IDS]
RAMP=[item(108,-5.94,1.95,0),item(111,-7.03,-2.92,-17),item(106,-4.88,-2.92,-17),
      item(118,-1.07,2.29,-15),item(129,-1.07,-2.92,-19),item(133,4.41,-3.52,-19),item(139,4.41,2.38,-19)]
PLANS={
 'site':plan('全编队',DECK,53,1.92,28.48,grid=True),
 'apron':plan('机坪对照',RAMP,46,1.61,16.4,grid=True),
 'pair':plan('首件与轻坦',row([111,105],[-.88,.83]),39,1.84,3.41),
 'bombers':plan('轰炸机',row(FAMILIES['bombers'],[-4.206,-1.151,3.114],-26),39,2.29,11.48),
 'scouts':plan('侦察机',row(FAMILIES['scouts'],[-3.615,-1.108,2.551],-24),43,2.4,9.31),
 'lifters':plan('运输机',row(FAMILIES['lifters'],[-4.904,-1.443,3.506],-25),36,2.19,12.94),
 'gunships':plan('对地炮艇',row(FAMILIES['gunships'],[-2.01,1.953],-28),39,2.01,7.96),
 'maritime':plan('鱼雷轰炸机',row(FAMILIES['maritime'],[-2.21,1.822],-26),38,1.954,8.29),
 'fighters':plan('战斗机',row(FAMILIES['fighters'],[-2.84,-.57,2.47]),42,2.26,8.32)
}

def aligned(plans):
    def adjust(items,side):
        return [dict(item,yaw=90 if side else 0) for item in items]
    rows={k:dict(front=adjust(p['items'],False),side=adjust(p['items'],True)) for k,p in plans.items()
          if all(r['y']==0 for r in p['items'])}
    # Allow for the gun overhang on 111 and 118 and the unforeshortened wingspans on the front view.
    if 'pair' in plans:rows['pair']['side']=row([111,105],[-1.128,1.128],90)
    if 'bombers' in plans:rows['bombers']['front']=row(FAMILIES['bombers'],[-4.70,-1.20,3.64],0)
    if 'apron' in plans:
        ramp=[108,111,106,118,129,133,139]
        rows['apron']=dict(front=row(ramp,[-10.42,-7.20,-5.34,-2.18,1.492,4.709,9.037],0),
                           side=row(ramp,[-11.04,-7.81,-5.51,-2.90,1.94,5.00,9.76],90),plan=adjust(RAMP,False))
    if 'site' in plans:
        side=[]
        for code in IDS:
            x,y=COLUMNS[family(code)],(-4.68,-1.07,4.26)[tier(code)-1]
            side.append(item(code,x,y,90))
        rows['site']=dict(front=adjust(DECK,False),side=side)
    return rows
