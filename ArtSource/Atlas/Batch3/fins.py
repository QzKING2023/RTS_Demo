"""Arachne in-place clearances on submarine review snapshots."""
from submarine import *
from revision import patch,reshape,copy
def sounder2():
    old=sounder()
    v=copy.deepcopy(old);v.ver=v.spec['version']='v02'
    reshape(v,'Hull.Chine.Armor',lambda x,y,z:(x,y,z-.036*max(0,(z-.635)/.2835)))
    reshape(v,'Hull.Hinge.Beacon',lambda x,y,z:(x+(.235 if x>0 else -.235),y+.096,z+.202))
    return v,old
def undertow2():
    old=undertow()
    v=copy.deepcopy(old);v.ver=v.spec['version']='v02'
    reshape(v,'Hull.Array.Alloy',lambda x,y,z:(x,y,z-.074*max(0,(z-1.414)/.334)))
    reshape(v,'Hull.Array.Lamp',lambda x,y,z:(x,y,z-.063))
    return v,old
if __name__=='__main__':patch(*(undertow2() if '120' in sys.argv else sounder2()))
