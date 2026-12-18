"""Mesh-on-mesh tests on Arachne registrations. Ignore shared edges, contact and coplanar triangles."""
from flight import *
from review import model
import numpy as np
from itertools import combinations
def touch(A,B):
    # Triangles penetrate when each triangle crosses the other's plane and every edge-pair
    # separating axis has positive interval overlap. Merely coincident faces are not flagged.
    if len(A)>len(B):return touch(B,A)
    a,b=A.min(axis=1),A.max(axis=1)
    c,d=B.min(axis=1),B.max(axis=1)
    if (a.min(0)>d.max(0)).any() or (c.min(0)>b.max(0)).any():return False
    for i in range(0,len(A),min(96,max(1,250000//len(B)))):
        e=i+min(96,max(1,250000//len(B)))
        mask=(a[i:e,0:1]<d[:,0])&(c[:,0]<b[i:e,0:1])
        mask&=(a[i:e,1:2]<d[:,1])&(c[:,1]<b[i:e,1:2])
        mask&=(a[i:e,2:3]<d[:,2])&(c[:,2]<b[i:e,2:3])
        r,s=np.nonzero(mask)
        if not len(r):continue
        f,g=A[r+i],B[s]
        u,v=np.roll(f,-1,axis=1)-f,np.roll(g,-1,axis=1)-g
        for verts,refs,edges in ((g,f,u),(f,g,v)):
            axis=np.cross(edges[:,0],edges[:,1])
            margin=np.linalg.norm(axis,axis=1)*1e-5
            t=np.einsum('ijk,ik->ij',verts-refs[:,0:1,:],axis)
            live=(t.max(axis=1)>margin)&(t.min(axis=1)<-margin)
            if verts is g:both=live
            else:both&=live
        if not both.any():continue
        u,v=u[both],v[both];f,g=f[both],g[both]
        axes=np.cross(u[:,:,None,:],v[:,None,:,:]).reshape(-1,9,3)
        tol=np.linalg.norm(axes,axis=2)
        P,Q=(np.einsum('ijk,ilk->ijl',t,axes) for t in (f,g))
        pen=np.minimum(P.max(axis=1),Q.max(axis=1))-np.maximum(P.min(axis=1),Q.min(axis=1))
        if ((pen>tol*1e-5)|(tol<1.e-10)).all(axis=1).any():return True
    return False
def test_carrier(m,ref,n=21,center=False,scale=1.,lane=False):
    aircraft=airframe(ref)
    pos=reference_point(m,aircraft,scale,lane)
    if center:pos[0]=0.
    tris=np.concatenate([t for name,t in scenery(aircraft)])*scale+np.array(pos)
    hits={}
    for i in range(n):
        for name,t in scenery(m,i/(n-1)):
            if i and name.startswith('Hull.'):continue
            if touch(t,tris):hits.setdefault(name,[]).append(i)
    return hits
def intersect(m,n=11,individual=False):
    results={}
    for i in range(n):
        data=dict(scenery(m,i/(n-1)))
        for name in list(data):
            g=role(m['spec'],name)
            if g=='Hull':continue
            for other,t in data.items():
                h=role(m['spec'],other)
                if g==h:continue
                if h!='Hull' and name>other:continue
                if individual and h in (m['groups'][g]['parent'],) or individual and m['groups'][h]['parent']==g:continue
                if not touch(t,data[name]):continue
                results.setdefault(name+' x '+other,[]).append(i)
    return results
def record(key,n):
    uid,ver=key.split('-')
    m=model(HERE/'Design'/uid/ver)
    out={'id':uid,'version':ver,'frames':n}
    if uid in ('143','144'):
        for i,center in [(131,False),(138,True),(138,False)]:
            desc=str(i)+('Center' if center else '')
            out[desc]=test_carrier(m,i,n,center)
            print(key,desc,','.join(f'{k} {min(t)}-{max(t)}' for k,t in out[desc].items()) or 'clear',flush=True)
    out['hits']=intersect(m,n)
    print(key,'group contacts',len(out['hits']),flush=True)
    dump(WORK/'Checks'/(key+'.json'),out)
if __name__=='__main__':
    for key in sys.argv[2:]:record(key,int(sys.argv[1]))
