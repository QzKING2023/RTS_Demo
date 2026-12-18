"""Interference corrections for the surface gun line, applied only to named parts on native copies."""
from runoff import revision_three
from ironclad import ironclad
from revision import *
def bulwark_four():
    old=revision_three(142)[1];v=copy.deepcopy(old)
    v.ver=v.spec['version']='v04'
    shift=lambda x,y,z:(x,y,z-.075)
    rigmove(v,['GuardL','GuardR','GuardLPitch','GuardRPitch'],shift)
    reshape(v,'Hull.PointDefense.',shift)
    return old,v
def ironclad_two():
    old=ironclad();v=copy.deepcopy(old)
    v.ver=v.spec['version']='v02'
    # Recess the middle inlet under the number plate. Recess the ports under the forward seat bars.
    for key in ['Hull.Ports.Ink','Hull.Ports.Steel']:
        for i,face in enumerate(v.parts[key]):
            z=avg(face)[2]
            if -1.31<z<-1.03 or .52<z<1.15:
                v.parts[key][i]=[(x*.932,y,a) for x,y,a in face]
    # Keep the rig travel unchanged, with the first recoil sleeve inside the shield socket.
    # Shorten only the concealed inner 0.055 of the sleeve, keeping its outer end fixed.
    for name,f,z,k in [('A',1,3.098,.975),('B',1,1.804,.975),('Y',-1,-2.892,1.032)]:
        reshape(v,'Mount'+name+'Slide.Steel',lambda x,y,u:(x,y,u+f*.055*k if f*(u-z)<.48*k else u))
    return old,v
if __name__=='__main__':
    for uid,make in [(119,ironclad_two),(142,bulwark_four)]:
        if str(uid) in sys.argv:
            old,v=make();patch(v,old)
