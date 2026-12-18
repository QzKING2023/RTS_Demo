"""Check the designer-selected deck proportions. Uses world dimensions of the accepted Batch 2 FBX buffers."""
from clearance import *
sys.path.insert(0,str(OUT/'lib'))
def review_deck():
    approval=next(g for g in read(HERE/'decisions.json')['scale'] if g['round']=='surface-02')
    assert approval['ships']==1 and approval['position']=='lane'
    scale=approval['deckAircraft'];rows=[]
    for code,plane in approval['aircraft'].items():
        version=next(x for x in approval['approved'] if x.startswith(code)).split('-')[1]
        m=model(HERE/'Design'/code/version)
        q=aircraft_check(m,plane,scale,True)
        travel=aircraft_check(m,plane,scale,True,.018)
        q['approach']=dict(gap=.040,minDistance=travel['minSweptSeparation'],nearest=travel['nearest'],overlap=travel['overlap'])
        pos=reference_point(m,airframe(plane),scale,True)
        tris=np.concatenate([t for name,t in scenery(airframe(plane))])*scale+np.array(pos)
        q['verticalSetdown']=[]
        for name,t in scenery(m,0):
            if t[:,:,1].max()<pos[1]-.002:continue
            for h in np.linspace(0.,.018,13):
                if touch(t,tris+np.array([0,h,0])):q['verticalSetdown'].append([name,float(h)])
        q.update(carrier=int(code),version=version,t=61)
        q['poseIntersections']=test_carrier(m,plane,q['t'],False,scale,True)
        w=[x for x,z in m['spec']['flightOutline']]
        q['spanFraction']=round(q['size'][0]/(max(w)-min(w)),6)
        print(code,'span',q['spanFraction'],'clear of island',q['islandClearance'],'sweep',q['overlap'],'pose',q['poseIntersections'],flush=True)
        rows.append(q)
    dump(DOC/'flight-55.json',dict(selected=approval,sourceSHA256=hashlib.sha256(SOURCE.read_bytes()).hexdigest(),checks=rows))
    assert all(not r['poseIntersections'] and not r['approach']['overlap'] and not r['verticalSetdown'] and r['lowFootprintInsideAtStop'] for r in rows)
if __name__=='__main__':review_deck()
