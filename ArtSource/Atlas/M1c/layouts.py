"""Review placements in 02B cells for Cycles and the offline viewer. URP uses the actual map."""
from catalog import *

REFERENCE = {106:('Engineer',0),111:('Linebacker',0),107:('MassExtractor',1),
             108:('UniversalFactory',3),109:('Generator',1),170:('GeneratorT2',2),
             172:('MassStorage',1),175:('CoreBase',5)}
ALL = {**REFERENCE, **{u:(MODEL[u],SIZES[u]) for u in IDS}}
FILES = {'site':'AtlasM1c.blend','coast':'AtlasM1cCoast.blend'}


def item(id,x,y,water=False,yaw=0,form='',off=False):
    assert id in ALL and (id not in WATER or water)
    return dict(id=id,x=x,y=y,water=water,yaw=yaw,form=form,off=off)


def layout(label,items,az,el,width,aspect,edge=None,grid=False,focus=None):
    return dict(label=label,items=items,az=az,el=el,width=width,aspect=aspect,
                edge=edge,grid=grid,focus=focus)


def site():
    group=[]
    for ix,base in enumerate((145,148,154,157,151)):
        for t in range(3):
            code=base+t
            x,y=[-6.5,-3.5,-.5,2.5,6.5][ix],[-4.5,-.5,3.5][t]
            if SIZES[code]==3:x,y=round(x+(.5 if x>0 else -.5)),3
            if SIZES[code]==1:x,y=round(x+.5),-4
            group.append(item(code,x,y,ix>=3))
    return layout('五系总装',group,9,46,26.1,1.59,1.5,True)


def coast():
    # One 5×5 core, a 3×3 factory with two open rows, and reference miniatures in the foreground.
    return layout('沿岸同屏',[
        item(175,-5,3,form='core'),item(108,-5,-2),item(170,-1.5,4.5),
        item(109,-2,1),item(107,-2,-2),item(172,-2,-3),
        item(156,1.5,4.5),item(149,1.5,.5),item(145,1.5,-3.5),
        item(159,4.5,4.5,True),item(152,4.5,.5,True),item(154,4,-3,True),
        item(151,7.5,-3.5,True),item(158,7.5,.5,True),item(146,7.5,4.5,True),
        item(106,-5.39,-4.85,yaw=22), item(111,-2.37,-4.85,yaw=24)
    ],13,46,27.6,1.57,3.5,True)


def line(base):
    wide=SIZES[base+2]==3
    marine=base in WATER
    xs=[-3.5,-.5,3] if wide else [-3,-.5,2.5]
    samples=[item(base+k,x,0,marine) for k,x in enumerate(xs)]
    return layout(LABELS[family(base)],samples,14,34,13.8 if wide else 11.36,
                  2.1 if wide else 1.86,50 if marine else None)


def water():
    return layout('浮台对照',[item(u,x,y,True) for u,x,y in [
        (145,-3.5,-3.5),(146,-.5,-3.5),(147,3,-3),
        (148,-3,0),(149,-.5,.5),(150,2.5,.5),
        (154,-3,4),(155,-.5,4.5),(156,2.5,4.5)]],12,45,18.,1.23,50,True)


def pair():
    return layout('独立站与核心雷达',[item(175,-2,0,form='core'),item(154,2,-2),
                  item(155,2.5,.5),item(156,5.5,.5)],18,32,18.3,1.85)


def power():
    return layout('运行与停机',[item(id,x,y,True,off=off) for id,x in [(156,-1.5),(159,1.5)]
        for y,off in [(-1.5,True),(1.5,False)]],16,37,11.36,1.28,50)


PLANS = {'site':site(),'coast':coast(),**{k:line(145+3*i) for i,k in enumerate(GROUPS)},
         'water':water(),'pair':pair(),'power':power()}


def validate():
    assert {s['id'] for s in PLANS['site']['items']}==set(IDS)
    for key,plan in PLANS.items():
        used=set()
        for obj in plan['items']:
            id=obj['id']
            cells=ALL[id][1]
            edge=plan['edge']
            wet=edge==50 or edge is not None and obj['x']>=edge
            assert obj['water']==wet,(key,obj)
            if not cells or not plan['grid']:continue
            x,y=obj['x'],obj['y']
            first=x-(cells-1)/2,y-(cells-1)/2
            assert all(round(n)==n for n in first),(key,obj)
            tiles={(first[0]+i,first[1]+j) for i in range(cells) for j in range(cells)}
            assert not used.intersection(tiles),(key,obj)
            if edge not in (None,50):
                assert all((t[0]>=edge)==obj['water'] for t in tiles)
            used.update(tiles)
        if key=='coast':
            assert not any((x,y) in used for x in range(-6,-3) for y in (-4,-5))
        grid=f'{len(used)} occupied building cells' if plan['grid'] else 'comparison'
        print('PASS',key,len(plan['items']),'models',grid)


if __name__=='__main__':validate()
