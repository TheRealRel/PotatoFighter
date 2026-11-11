# Eye shapes as geometry, like the game's own (the Greydwarf's eyes are two small glowing planes, eye_blue): an almond
# per eye, laid over the model's own painted eye (its centre, long axis and size measured from the eye texels in 3D),
# 5 mm off the surface, rigid with the face (the nearest body vertex's weights). Fit frame, 1x size.
import numpy as np
def almond(c,a,b,n,w,hgt,steps=8,lift=0.005):
    pts=[]
    xs=np.linspace(-1,1,steps*2+1)
    top=[(x,(1-x*x)**0.75) for x in xs]; bot=[(x,-(1-x*x)**0.75) for x in xs[1:-1][::-1]]
    ring=np.array(top+bot)                                   # pointed at both corners
    V=[c+n*lift]+[c+n*lift+a*(x*w/2)+b*(y*hgt/2) for x,y in ring]
    F=[[0,1+i,1+(i+1)%len(ring)] for i in range(len(ring))]
    return np.array(V),np.array(F)
W_EYE,H_EYE=0.060,0.029                                     # both eyes the same size (the game's eye planes: 6.4 x 3.5 cm)
def make(R,tm):
    t=R["tex"].astype(float)/255; r_,g_,b_=t[...,0],t[...,1],t[...,2]; eye=(b_>0.55)&(b_>r_+0.25)&(b_>g_-0.05)
    P=tm["P"]; N=tm["N"]; ok=~np.isnan(P[...,0]); X=P[eye&ok]; Nn=N[eye&ok]
    allV=[];allF=[];nrm=[];centres=[]
    for s in [1,-1]:
        sel=X[:,0]*s>0; p=X[sel]; c=p.mean(0); _,_,vt=np.linalg.svd(p-c)
        n=Nn[sel].mean(0); n/=np.linalg.norm(n)
        a=vt[0]-n*(vt[0]@n); a/=np.linalg.norm(a); b=np.cross(n,a)
        if b[1]<0: b=-b
        v,f=almond(c,a,b,n,W_EYE,H_EYE); allF.append(f+sum(len(x) for x in allV)); allV.append(v); nrm.append(np.tile(n,(len(v),1))); centres.append((c,a,b,n))
        print(f"eye x{'+' if s>0 else '-'}: centre {np.round(c,3)}, {W_EYE*100:.1f} x {H_EYE*100:.1f} cm, normal {np.round(n,2)}")
    return np.concatenate(allV),np.concatenate(allF),np.concatenate(nrm),centres
