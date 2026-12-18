"""Plan positions in game cells. Blender and the web review share the same arrangement."""
from catalog import *
REFERENCE = {106:('Engineer',0),111:('Linebacker',0),108:('UniversalFactory',3),147:('PointDefenseT3',3),
             156:('RadarStationT3',2),171:('GeneratorT3',3),175:('CoreBase',5)}
ALL = {**REFERENCE, **{u:(MODEL[u],SIZES[u]) for u in IDS}}
FILES = {'site':'AtlasM1d.blend','base':'AtlasM1dBase.blend'}
def item(id,x,y,yaw=0):
    return dict(id=id,x=x,y=y,yaw=yaw)

def layout(label,items,az,el,width,aspect,grid=True):
    return dict(label=label,items=items,az=az,el=el,width=width,aspect=aspect,
                edge=None,grid=grid)
PLANS={
    'site':layout('四系总装',[item(160,-7,-3),item(162,-1,-3),item(164,3.5,-2.5),item(166,7.5,-2.5),
                        item(161,-7,2),item(163,-1,2),item(165,4,2),item(167,8,2)],12,44,32,1.73),
    'base':layout('与基地同屏',[item(175,-7,3),item(108,-7,-2),item(171,-2,3),item(167,2,3),
                        item(161,7,3),item(147,-3,-2),item(160,1,-2),item(162,5,-2),item(164,8.5,-1.5),
                        item(106,-7.37,-4.42,24),item(111,-4.61,-4.47,30)],14,43,33,1.75),
    'scale':layout('地面塔与长程火炮',[item(147,-5,-2),item(160,-1,0),item(161,4,2)],41,27,22,2.03),
    'arc':layout('长程火炮',[item(160,-3,-1),item(161,2,1)],44,24,16,1.57),
    'vault':layout('双井',[item(162,-3,0),item(163,2,0)],15,50,15,1.76),
    'sentinel':layout('导弹防御',[item(164,-2.5,-.5),item(165,1,0)],23,36,10.8,1.75),
    'halo':layout('护盾发生器',[item(166,-2.5,-.5),item(167,1,0)],20,34,10.8,1.61),
    'power':layout('探测与能源参照',[item(156,-3.5,.5),item(167,0,0),item(171,4,0)],16,37,16,2.02)
}
def validate():
    assert {s['id'] for s in PLANS['site']['items']}==set(IDS)
    for key,plan in PLANS.items():
        used=set()
        for obj in plan['items']:
            u=obj['id']
            cells=ALL[u][1]
            if not cells or not plan['grid']: continue
            x,y=obj['x'],obj['y']
            first=x-(cells-1)/2,y-(cells-1)/2
            assert all(round(n)==n for n in first),(key,obj)
            tiles={(first[0]+i,first[1]+j) for i in range(cells) for j in range(cells)}
            assert not (used & tiles),(key,obj)
            used.update(tiles)
        if key=='base':
            assert not any((x,y) in used for x in range(-8,-5) for y in (-4,-5))
        print('PASS',key,len(plan['items']),'models',len(used),'occupied building cells')
if __name__=='__main__':validate()
