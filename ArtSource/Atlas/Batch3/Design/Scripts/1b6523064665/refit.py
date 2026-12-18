"""Targeted Arachne revisions after interference tests. Preserve all material identities and pivots."""
from flattop import light,heavy
from revision import *
def refit(uid):
    old={143:light,144:heavy}[uid]()
    v=copy.deepcopy(old);v.ver=v.spec['version']='v02'
    # Repaint only the deck numerals, clear of the edge stripes.
    dx,dz=(-.132,-.201) if uid==143 else (-.226,-.224)
    reshape(v,'Hull.Number.',lambda x,y,z:(x+dx,y,z+dz))
    # Leave the inboard attachment unchanged and extend the outboard support.
    def fore(x,y,z):return x+.123,y,z
    rigmove(v,['PointFore','PointForePitch'],fore)
    reshape(v,'Hull.PointDefense.',lambda x,y,z:fore(x,y,z) if z>0 else (x,y,z))
    h=v.spec['deckY']
    reshape(v,'Hull.Battery.',lambda x,y,z:(x+.107*min(1.,max(0.,(y-h+.359)/.135)),y,z) if z>0 else (x,y,z))
    if uid==144:
        reshape(v,'Hull.Support.Warning',lambda x,y,z:(x,y-.007,z))
        for side in ('L','R'):
            base='Service'+side
            # Crown trunnion clears turntable. Chamfer the near end of each boom.
            rigmove(v,[base+n for n in ('Slew','Lift','Elbow','Wrist')],lambda x,y,z:(x,y+.025,z))
            reshape(v,base+'Lift.Armor',lambda x,y,z:(x,y,z+.054 if z<-1.805 else z-.033 if z>-1.29 else z))
            reshape(v,base+'.Seat',lambda x,y,z:(x,y-.012,z))
            reshape(v,base+'Elbow.Ceramic',lambda x,y,z:(x,y,z+.067 if z<-1.014 else z))
            v.rig[base+'Wrist'].update(pose=.331,range=[0,.331])
        v.spec.update(serviceNotes='Use aft centred parking or the 131 guide to deploy service arms. Stow for offset wide traffic.',
            service138=[0,h,v.tags['Stop']['position'][2]])
        v.marker('Service138','Hull',v.spec['service138'])
    return old,v
def simulated(v):
    # Temporary, in-memory numerical validation. All review geometry must come from registered snapshots.
    return dict(spec=v.spec,markers=v.tags,groups=v.rig,
        meshes=[(p['name'],p['material']['name'],a['positions'],a['triangles']) for p,a in v.ops()])
if __name__=='__main__':
    for uid in [143,144]:
        if str(uid) in sys.argv:
            old,v=refit(uid);patch(v,old)
