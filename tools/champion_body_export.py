# Export the Greydwarf champion body for the game: PotatoFighter's assets/champion_greydwarf.body (format PFB2: PFB1 plus
# the eye shapes as a second set of triangles, the carved-glow textures (graded glow map, normal map); see carve.py, eyes.py).
# Positions in the game's own body mesh space ('Cube' of Greydwarf), weights on its 33 bones with the asset's bindposes,
# a second set of positions and weights for the corpse (Greydwarf_ragdoll's 'Cube': the same surface moved by t in mesh
# space, 40 mixamorig bones), smooth normals, UVs, the 256 px colour texture and the glow mask (cracks and eyes).
import sys; sys.path.insert(0,"/home/claude/champ"); sys.path.insert(0,"/home/claude/pieces")
import numpy as np, struct, trimesh, pose, rbody
R=np.load("/home/claude/champ/rig_3k_s16_cracks.npz"); g=np.load("raw_Greydwarf.npz"); rd=np.load("raw_Greydwarf_ragdoll.npz")
names=list(pose.W["names"]); Wc=pose.W["world"][names.index("Cube")]
Wc_raw=g["world"][list(g["names"]).index("Cube")]; assert np.abs(Wc-Wc_raw).max()<1e-6
skin=[str(s) for s in R["skin"]]; gdb=[str(s) for s in g["bones"]]; assert skin==gdb, "bone order differs"
# fit frame -> world -> Greydwarf body mesh space
Vf=np.c_[R["V"],np.ones(len(R["V"]))]; Vm=(np.linalg.inv(Wc)@np.linalg.inv(pose.TOFIT)@Vf.T).T[:,:3]
F=R["F"].astype(np.int64).copy()
def svol(V,F): return np.einsum("ij,ij->i",V[F[:,0]],np.cross(V[F[:,1]],V[F[:,2]])).sum()/6
print("signed volume in mesh space: ours %.3g, game %.3g"%(svol(Vm,F),svol(g["V"],g["F"])))
if np.sign(svol(Vm,F))!=np.sign(svol(g["V"],g["F"])): F=F[:,[0,2,1]]; print("  winding reversed to match the game")
# smooth normals, welded by position (UV seams split vertices)
key=np.round(Vm/1e-7).astype(np.int64); _,weld=np.unique(key,axis=0,return_inverse=True); weld=weld.ravel()
fn=np.cross(Vm[F[:,1]]-Vm[F[:,0]],Vm[F[:,2]]-Vm[F[:,0]]); acc=np.zeros((weld.max()+1,3))
for k in range(3): np.add.at(acc,weld[F[:,k]],fn)
N=acc[weld]; ln=np.linalg.norm(N,axis=1)
bad=ln<1e-20; print("vertices with no area around them:",int(bad.sum()))
if bad.any():                                                    # unused or degenerate-only vertices: any face's normal that uses them, else up
    for v in np.nonzero(bad)[0]:
        f=np.nonzero((F==v).any(1))[0]; nrm=fn[f].sum(0) if len(f) else np.array([0,0,1.]); N[v]=nrm if np.linalg.norm(nrm)>0 else np.array([0,0,1.])
    ln=np.linalg.norm(N,axis=1)
N/=ln[:,None]
print("faces whose cross agrees with the vertex normals: %.4f"%(np.einsum("ij,ij->i",fn,N[F].mean(1))>0).mean())
# weights (top 4 already)
BI=R["BI"].astype(np.int32); BW=R["BW"].astype(np.float32); BW/=BW.sum(1,keepdims=True)
# eyes: almonds over the painted eyes (eyes.py), rigid with the face (the nearest body vertex's weights)
import eyes
from scipy.spatial import cKDTree
EV,EF,EN,_=eyes.make(R,np.load("/home/claude/champ/texmap1024.npz"))
near=cKDTree(R["V"]).query(EV.mean(0))[1]
EVm=(np.linalg.inv(Wc)@np.linalg.inv(pose.TOFIT)@np.c_[EV,np.ones(len(EV))].T).T[:,:3]
Lm=(np.linalg.inv(Wc)@np.linalg.inv(pose.TOFIT))[:3,:3]; ENm=(np.linalg.inv(Lm).T@EN.T).T; ENm/=np.linalg.norm(ENm,axis=1,keepdims=True)
EF=EF.copy()
for i,f in enumerate(EF):                                       # front face along the eye's normal (Unity: cross = outward)
    if np.cross(EVm[f[1]]-EVm[f[0]],EVm[f[2]]-EVm[f[0]])@ENm[f[0]]<0: EF[i]=f[[0,2,1]]
nb=len(Vm); Vm=np.r_[Vm,EVm]; N=np.r_[N,ENm]
# eye UVs: a small planar layout (the eye material has no texture; real UV area only keeps Unity's tangents sane)
EU=np.zeros((len(EV),2)); half=len(EV)//2
for k,(c,a,b,n) in enumerate(_):
    q=EV[k*half:(k+1)*half]-c; EU[k*half:(k+1)*half]=np.c_[0.01+(q@a)*0.1+k*0.01,0.01+(q@b)*0.1]
Uall=np.r_[R["U"],EU]
BI=np.r_[BI,np.tile(BI[near],(len(EV),1))]; BW=np.r_[BW,np.tile(BW[near],(len(EV),1))]; EF=EF+nb
print("eyes:",len(EV),"vertices,",len(EF),"triangles, weights of body vertex",near)
# check: Unity-side skinning with the asset's bindposes reproduces pose.py's skinning in the fit frame
G=np.diag([1.,1.,-1.,1.]); worst=0
for pn,rots in pose.POSES.items():
    M=pose.posed(rots); out=np.zeros((len(Vm),3)); Vh=np.c_[Vm,np.ones(len(Vm))]
    S=[np.linalg.inv(pose.TOFIT)@M[b]@G@g["bindposes"][i] for i,b in enumerate(gdb)]
    for k in range(4):
        Mk=np.stack([S[i] for i in BI[:,k]]); out+=BW[:,k:k+1]*np.einsum("nij,nj->ni",Mk,Vh)[:,:3]
    ref=pose.skin(R["V"],R["BI"],R["BW"]/R["BW"].sum(1,keepdims=True),skin,M)
    fit=(pose.TOFIT@np.c_[out,np.ones(len(out))].T).T[:,:3][:nb]; err=np.abs(fit-ref).max(); worst=max(worst,err)
    print(f"  {pn}: Unity-side skin vs preview skin, max {err*1000:.2f} mm")
# corpse: the ragdoll mesh is the same surface moved by t (mesh units); its weights by closest point, mapped bone to bone
t=np.load("gd_to_rd.npz")["t"]; rmesh=trimesh.Trimesh(rd["V"],rd["F"],process=False)
def dense(BIx,BWx,n): D=np.zeros((len(BIx),n)); np.add.at(D,(np.repeat(np.arange(len(BIx)),BIx.shape[1]),BIx.ravel()),BWx.ravel()); return D
Wrd_v=dense(rd["BI"],rd["BW"],len(rd["bones"]))
cp,dist,tri=trimesh.proximity.closest_point(rmesh,g["V"]+t); bc=trimesh.triangles.points_to_barycentric(rmesh.triangles[tri],cp)
Wrd_at_gd=np.einsum("nk,nkb->nb",bc,Wrd_v[rd["F"][tri]]); print("game vertices on the ragdoll surface: max %.4f mm"%(dist.max()*50*1000))
C=dense(g["BI"],g["BW"],len(gdb)).T@Wrd_at_gd
ours=dense(BI,BW,len(gdb)); used=ours.sum(0)>0
empty=[gdb[i] for i in range(len(gdb)) if C[i].sum()<=1e-9]; print("Greydwarf bones with no game vertices:",empty,"used by ours:",[b for b in empty if used[gdb.index(b)]])
Cn=C/np.maximum(C.sum(1,keepdims=True),1e-12)
for i in range(len(gdb)):
    j=np.argsort(-Cn[i])[:2]; print(f"    {gdb[i]:12s} -> "+", ".join(f"{rd['bones'][k]} {Cn[i,k]:.2f}" for k in j))
Wr=ours@Cn; o=np.argsort(-Wr,axis=1)[:,:4]; RBI=o.astype(np.int32); RBW=np.take_along_axis(Wr,o,1); RBW/=RBW.sum(1,keepdims=True); RBW=RBW.astype(np.float32)
Vrd=Vm+t
# texture and mask (256 px, image rows top to bottom = Unity rows bottom to top with UVs unchanged; see rbody's lookup)
C=np.load("/home/claude/champ/carve.npz"); mask=C["glow"].astype(np.uint8); nrm=C["normal"].astype(np.uint8)
rgba=np.dstack([C["base"],np.full(mask.shape,255,np.uint8)]).astype(np.uint8)
# bounds: how much bigger our body is than the game's in mesh space (for the renderer's local bounds)
grow=float((np.ptp(Vm[:nb],0)/np.ptp(g["V"],0)).max()*1.1); print("bounds factor",round(grow,3))
def s(b,x): b.write(bytes([len(x)])+x.encode())
with open("champion_greydwarf.body","wb") as b:
    b.write(b"PFB2"); b.write(struct.pack("<iiiif",len(Vm),F.size,EF.size,len(gdb),grow))
    for nm in gdb: s(b,nm)
    b.write(g["bindposes"].astype("<f4").tobytes())                 # row-major m00 m01 ... m33
    b.write(Vm.astype("<f4").tobytes()); b.write(N.astype("<f4").tobytes()); b.write(Uall.astype("<f4").tobytes())
    b.write(F.astype("<i4").tobytes()); b.write(EF.astype("<i4").tobytes()); b.write(BI.astype("<i4").tobytes()); b.write(BW.astype("<f4").tobytes())
    b.write(struct.pack("<i",len(rd["bones"])))
    for nm in rd["bones"]: s(b,str(nm))
    b.write(rd["bindposes"].astype("<f4").tobytes()); b.write(Vrd.astype("<f4").tobytes()); b.write(RBI.astype("<i4").tobytes()); b.write(RBW.astype("<f4").tobytes())
    b.write(struct.pack("<ii",256,256)); b.write(rgba.tobytes()); b.write(mask.tobytes()); b.write(nrm.tobytes())
np.savez("export_check.npz",Vm=Vm,F=F,EF=EF,N=N,BI=BI,BW=BW,Vrd=Vrd,RBI=RBI,RBW=RBW,rgba=rgba,mask=mask,nrm=nrm)
import os,hashlib; print("wrote",os.path.getsize("champion_greydwarf.body"),"bytes sha256",hashlib.sha256(open("champion_greydwarf.body","rb").read()).hexdigest())
