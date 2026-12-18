"""Arachne in-place clearances on submarine review snapshots."""
from submarine import *
from revision import patch,reshape,copy
def sounder2():
    old=sounder()
    v=copy.deepcopy(old);v.ver=v.spec['version']='v02'
    reshape(v,'Hull.Chine.Armor',lambda x,y,z:(x,y,z-.036*max(0,(z-.635)/.2835)))
    reshape(v,'Hull.Hinge.Beacon',lambda x,y,z:(x+(.235 if x>0 else -.235),y+.096,z+.202))
    return v,old
if __name__=='__main__':patch(*sounder2())
