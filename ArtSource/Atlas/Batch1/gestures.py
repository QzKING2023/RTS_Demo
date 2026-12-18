"""The offline viewer and Unity study both use this absolute, reversible preview cycle."""
import json
from roster import *

def cycle(code):
    # Local Blender axes. Slide is a translation along +Y, away from the front.
    def move(part,axis,amount,curve='Stroke'):
        return dict(part=part,axis=axis,amount=amount,curve=curve)
    if code in (111,102,125):
        yield move('Turret' if code==111 else 'Crown','Z',42,'Swing')
        if code==125:
            yield move('West','Slide',.084,'First')
            yield move('East','Slide',.084,'Second')
        else:
            yield move('Slide' if code==111 else 'Spine','Slide',.084)
    elif code in (115,126):
        for name,s,_,_,span in legs(code):
            yield move('Jack'+name,'Across',s*span,'Spread')
            yield move('Pad'+name,'Down',.239,'Plant')
        yield move('Crown','Z',-17,'Aim')
        yield move('Cradle','X',-28 if code==115 else -34,'Aim')
        yield dict(move('Spine','Recoil',.067 if code==115 else .083,'Kick'),angle=10 if code==115 else 9)
    elif code in (116,127):
        yield move('Crown','Z',30,'Swing')
        if code==116:
            yield move('Flak','X',-26)
            for k,curve in [('L','First'),('R','Second')]:
                yield dict(move('Tube'+k,'Recoil',.069,curve),angle=25)
        else:
            for suffix in 'LR':
                yield move('Pair'+suffix,'X',-26)
                yield move('Pod'+suffix,'X',-15)
    elif code==118:
        yield move('Crown','Z',-25,'Swing')
        yield move('Body','X',7)
        yield move('BraceL','X',-9)
        yield move('BraceR','X',-8)
        yield move('ForeL','X',-5)
        yield move('ForeR','X',-13)
        yield move('Hand','X',17)
        yield move('Beam','Slide',.096,'Kick')
    elif code in (168,169):
        for tail in ('LR' if code==169 else ['']):
            yield move('Lift'+tail,'X',8)
            yield move('Reach'+tail,'X',-33)
            yield move('Grab'+tail,'X',25)
            yield move('Left'+tail,'Y',23)
            yield move('Right'+tail,'Y',-23)

def annotate(code):
    path=folder(code)/(MODEL[code]+'Rig.json')
    info=json.loads(path.read_text(encoding='utf-8'))
    assert info['id']==code and info['cells']==0 and code in IDS
    moves=list(cycle(code))
    keys={m['part'] for m in moves}
    assert keys<={p['name'] for p in info['parts']} and len(keys)==len(moves)>0
    info.update(radius=radius(code),tier=tier(code),gestures=moves)
    path.write_text(json.dumps(info,indent=2)+'\n',encoding='utf-8')

def chains(code):
    if code==111:
        parents={'Turret':None,'Slide':'Turret'}
        moves=list(cycle(code))
    elif code in IDS:
        info=json.loads((folder(code)/(MODEL[code]+'Rig.json')).read_text(encoding='utf-8'))
        parents={p['name']:p['parent'] for p in info['parts']}
        moves=info['gestures']
        assert moves==list(cycle(code)) and info['radius']==radius(code)
    else:return {}
    commands={m['part']:m for m in moves}
    out={}
    for key in parents:
        queue=[]
        part=key
        while part:
            if part in commands:queue.append(commands[part])
            part=parents[part]
        if queue:out[key]=queue
    return out

if __name__=='__main__':
    for code in IDS:
        annotate(code)
        print(code,len(chains(code)),'animated parts')
