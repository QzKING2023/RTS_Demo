"""Absolute poses shared by the WebGL and Windows studies. No simulation state."""
import json
from fleet import *

def cycle(code):
    def motion(part,axis,amount,curve='Stroke'):
        return dict(part=part,axis=axis,amount=amount,curve=curve)
    group=family(code)
    if group=='fighters':
        yield motion('Hull','Y',13.5 if code==137 else 16,'Swing')
        for s,a in [('L',1),('R',-1)]:
            yield motion('Elevon'+s,'X',a*21,'Swing')
        if code==137:
            yield motion('CannonL','Slide',.065,'First')
            yield motion('CannonR','Slide',.065,'Second')
        else:yield motion('Cannon','Slide',.069)

    elif group=='bombers':
        for k,s in [('L',-1),('R',1)]:
            yield motion('Flap'+k,'X',-15,'Open')
            if code==138:yield motion('Door'+k,'Y',-s*92,'Open')
        # 132 carries a symmetrical pair. Simulate just one release per pass.
        yield motion('BombL' if code==132 else 'Bomb','Down',.48 if code==138 else .377,'Drop')

    elif group=='scouts':
        yield motion('Hull','Y',9,'Swing')
        yield motion('Optic','Z',32,'Swing')
        if code!=130:yield motion('Radar','Z',360 if code==121 else -360,'Spin')
        for k,s in [('L',-1),('R',1)]:yield motion('Tab'+k,'X',-s*14,'Swing')

    elif group=='lifters':
        for k,s,x,y,z,w,d,angle in vectors(code):
            yield motion('Vector'+k,'X',angle-90,'Vector')
        for k,s,y in transfer(code):
            yield motion('Gate'+k,'Down',-.332,'Shutter')
            yield motion('Crane'+k,'Across',s*.393,'Transfer')
            yield motion('Guide'+k,'Down',.161,'Lower')
            yield motion('Hook'+k,'Down',.161,'Lower')
        if code!=129:
            for k,s in [('L',-1),('R',1)]:
                yield motion('Mount'+k,'Z',s*63)
                # The side mount slews outboard while pitching down.
                yield motion('Gimbal'+k,'X',24,'Stroke')
                yield motion('Tube'+k,'Slide',.052,'First' if k=='L' else 'Second')

    elif group=='gunships':
        for k,s,x,y,z,w,d,angle in vectors(code):
            yield motion('Vector'+k,'X',angle-86)
        if code==140:
            for k in 'LR':yield motion('Pod'+k,'X',18,'Stroke')
        yield motion('Crown','Z',67,'Swing')
        yield motion('Pitch','X',33)
        if code==135:yield motion('Tube','Slide',.081,'First')
        else:
            for k in 'LR':yield motion('Tube'+k,'Slide',.084,'First' if k=='L' else 'Second')

    elif group=='maritime':
        for k,s in [('L',-1),('R',1)]:
            yield motion('Latch'+k,'Y',-s*(90 if code==141 else 51),'Open')
            yield motion('Flap'+k,'X',-16,'Open')
        yield motion('Torpedo','Down',.605 if code==141 else .385,'Drop')

def annotate(code):
    path=folder(code)/(MODEL[code]+'Rig.json')
    data=json.loads(path.read_text(encoding='utf-8'))
    assert data['id']==code and data['cells']==0 and code in IDS
    moves=list(cycle(code))
    keys={m['part'] for m in moves}
    assert keys<={p['name'] for p in data['parts']} and len(keys)==len(moves)>0
    data.update(radius=radius(code),tier=tier(code),band=PRODUCTS[code][5],height=PRODUCTS[code][4],
                revision=version(code),family=family(code),gestures=moves)
    path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')

def chains(code):
    if code not in IDS:return {}
    info=json.loads((folder(code)/(MODEL[code]+'Rig.json')).read_text(encoding='utf-8'))
    parents={p['name']:p['parent'] for p in info['parts']}
    moves=info['gestures']
    assert moves==list(cycle(code)) and info['radius']==radius(code)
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

