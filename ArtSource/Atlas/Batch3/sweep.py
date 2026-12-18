"""Repeat pose and route checks using the finished, modifier-evaluated triangle surfaces."""
from clearance import *
from passage import routes
def study(uid):
    source=read(HERE/'decisions.json')['design'][str(uid)]
    m=model(HERE/'Design'/str(uid)/source['version'])
    folder=WORK/'Production'/str(uid)
    m['meshes']=[]
    with np.load(folder/'evaluated.npz') as data:
        for key,t in data.items():
            coords=t.reshape(-1,3)
            m['meshes'].append([key,'',coords,np.arange(len(coords))])
    return m,folder
def check(uid,frames):
    m,folder=study(uid);spec=m['spec']
    exported=folder/'delivered.json'
    version=read(exported)['version'] if exported.is_file() else spec['version']+'-trial'
    assert version.startswith(spec['version']+'-')
    record=dict(id=uid,version=version,frames=frames)
    if uid in (114,117,142):
        report=routes(uid,record['version'],m,dict(scenery(m)))
        print(uid,report['eye'],report['top'],report['horizontal'],report['seaOneLengthAhead'],
              [a.get('width') for a in report['walking'].values()],flush=True)
        record['passage']=report
    if uid in (143,144):
        aircraft={143:131,144:138}[uid]
        record['parked']=test_carrier(m,aircraft,frames,False,.55,True)
        print(uid,'parked',record['parked'],flush=True)
    if uid in (104,120):
        inspections={}
        for name,roles,fixed,stop in [('bow',['ShutterL','ShutterR'],('Hull.Tube.','Hull.Pressure.','Hull.Added.'),105),
                                      ('dorsal',['Hatch'],('Hull.Recovery.','Hull.Added.','Hull.Access.','Hull.Sail.','Hull.Fairwater.','Hull.Casing.'),96)]:
            if roles[0] not in m['groups']:continue
            import copy
            cut=copy.deepcopy(m)
            cut['meshes']=[item for item in m['meshes'] if role(spec,item[0]) in roles or item[0].startswith(fixed)]
            for r in roles:
                cut['groups'][r]['pose']=(-1 if cut['groups'][r]['pose']<0 else 1)*stop
            # Prune by permanent reach only. Keep all surfaces inside the union of the pivot sweeps.
            region=[]
            for item in cut['meshes']:
                n,slot,vs,tris=item
                if role(spec,n) in roles:region.append(item);continue
                t=vs.reshape(-1,3,3)
                mask=(t[:,:,2].max(axis=1)>m['bounds'][2][1]-.31) if name=='bow' else (
                     (t[:,:,2].min(axis=1)<-.68)&(t[:,:,2].max(axis=1)>-.96)&(t[:,:,1].max(axis=1)>.23))
                if mask.any():
                    v=t[mask].reshape(-1,3)
                    region.append([n,slot,v,np.arange(len(v))])
            cut['meshes']=region
            hits=intersect(cut,stop*2+1)
            inspections[name]=dict(rangeDegrees=stop,increment=.5,poses=stop*2+1,contacts=hits)
        print(uid,inspections,flush=True)
        record['hinges']=inspections
        assert all(not d['contacts'] for d in inspections.values())
    record['contacts']=intersect(m,frames)
    print(uid,'contacts',', '.join(record['contacts']),flush=True)
    dump(folder/'sweep.json',record)
if __name__=='__main__':
    for uid in sys.argv[2:]:check(int(uid),int(sys.argv[1]))
