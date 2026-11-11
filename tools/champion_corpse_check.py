# Our corpse body skinned on the ragdoll's bones in the ragdoll prefab's own pose, beside the game's ragdoll mesh in that pose.
import sys; sys.path.insert(0,"/home/claude/champ"); sys.path.insert(0,"/home/claude/pieces")
import numpy as np, glow, fit2
from PIL import Image, ImageDraw
rd=np.load("raw_Greydwarf_ragdoll.npz"); z=np.load("export_check.npz")
names=list(rd["names"]); bw=lambda b: rd["world"][names.index(str(b))]
def skin(V,BI,BW):
    S=[bw(b)@bp for b,bp in zip(rd["bones"],rd["bindposes"])]; Vh=np.c_[V,np.ones(len(V))]; out=np.zeros((len(V),3))
    for k in range(BI.shape[1]):
        Mk=np.stack([S[i] for i in BI[:,k]]); out+=BW[:,k:k+1]*np.einsum("nij,nj->ni",Mk,Vh)[:,:3]
    return out
game=skin(rd["V"],rd["BI"],rd["BW"]); ours=skin(z["Vrd"],z["RBI"],z["RBW"])
# also the same surface at bind for scale: the ragdoll mesh in its bind (Cube world @ V)
print("game ragdoll posed extent",np.ptp(game,0).round(2),"ours",np.ptp(ours,0).round(2))
def draw(P,F,col,yaw,pitch,size,c,ext):
    R=fit2.view(yaw,pitch); A=P@R.T
    sc=lambda Q: np.c_[((Q[:,0]-c[0])/ext*0.5+0.5)*size,(-(Q[:,1]-c[1])/ext*0.5+0.5)*size,Q[:,2]]
    im=np.full((size,size,3),128.); em=np.zeros((size,size,3)); zb=np.full((size,size),-1e9)
    n=np.cross(A[F[:,1]]-A[F[:,0]],A[F[:,2]]-A[F[:,0]]); n/=np.linalg.norm(n,axis=1)[:,None]+1e-12
    sh=(np.abs(n@np.array([-0.35,0.6,0.72])/np.linalg.norm([-0.35,0.6,0.72]))*0.7+0.35)[:,None]*np.ones((1,3))
    glow.raster2(im,em,zb,A,F,sh,lambda i,a,b,cc,w0,w1,w2: (np.tile(np.array(col,float),(len(w0),1)),np.zeros((len(w0),3))),size,sc)
    return Image.fromarray(np.clip(im,0,255).astype(np.uint8))
S=360; W=Image.new('RGB',(S*3,S*2))
allp=np.r_[game,ours]
for j,(y,p) in enumerate([(0,10),(90,10),(30,60)]):
    R=fit2.view(y,p); A=allp@R.T; c=(A.max(0)+A.min(0))/2; ext=np.abs(A[:,:2]-c[:2]).max()*1.05
    for i,(P,F,col,lab) in enumerate([(game,rd["F"],(200,200,200),"game ragdoll (prefab pose)"),(ours,z["F"],(200,170,120),"our corpse body, same bones")]):
        im=draw(P,F,col,y,p,S,c,ext); ImageDraw.Draw(im).text((4,4),f"{lab} yaw {y}",fill=(255,255,255)); W.paste(im,(j*S,i*S))
W.save("corpse_check.png")
