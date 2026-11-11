# Carved glow (the user, 2026-11-10 22:04: the glow "needs to be carved into the texture"; the eyes looked "filled",
# "painted on" and "lost their shape"). From the 1,024 px bake with the painted cracks:
#  - crack core: the cracks thinned to their centre line (skeleton) and brought down to 256 px, one texel wide;
#  - crack walls: texels within 1.6 texel-widths of the core in 3D (so they never jump across a UV seam), darkened;
#  - a tangent-space normal map: a groove (core deepest, walls sloping) cut into a flat surface; heights from 3D distance
#    to the core, slopes taken only between texels of the same UV chart;
#  - emission map: core 255, walls 64 (a faint spill on the groove walls);
#  - the painted eyes are taken out of the glow and darkened into sockets; real eye shapes are added as geometry (eyes.py).
import sys; sys.path.insert(0,"/home/claude/champ")
import numpy as np, rbody
from scipy.ndimage import binary_dilation
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from skimage.morphology import skeletonize
from texmap import texel_map
R=np.load("rig_3k_s16_cracks.npz"); V,F,U=R["V"],R["F"],R["U"]; t=R["tex"].astype(float)/255
mx=t.max(2); mn=t.min(2); sat=(mx-mn)/np.maximum(mx,1e-6); r_,g_,b_=t[...,0],t[...,1],t[...,2]
eye1024=(b_>0.55)&(b_>r_+0.25)&(b_>g_-0.05)
crack1024=(mx>0.78)&(sat<0.30)&(b_>=r_-0.04)&~eye1024
skel=skeletonize(crack1024)
core=skeletonize(skel.reshape(256,4,256,4).any((1,3)))   # one texel wide at 256 px too
# corner-only steps read as a dotted line at 256 px: join each with one texel (the one the full crack covers more)
cov=crack1024.reshape(256,4,256,4).mean((1,3))
for dy,dx in [(1,1),(1,-1)]:
    ys,xs=np.nonzero(core)
    for y,x in zip(ys,xs):
        y2,x2=y+dy,x+dx
        if not(0<=y2<256 and 0<=x2<256) or not core[y2,x2]: continue
        if core[y,x2] or core[y2,x]: continue
        if cov[y,x2]>=cov[y2,x]: core[y,x2]=True
        else: core[y2,x]=True
import eyes
_,_,_,EYES=eyes.make(R,np.load("texmap1024.npz"))
# texel centres in 3D (fit frame) and their UV chart
import trimesh
mesh=trimesh.Trimesh(V,F,process=False); N=np.asarray(mesh.vertex_normals)
P,TI,NN=texel_map(V,F,U,N,256); ok=TI>=0
nt=len(F); ia=np.repeat(np.arange(nt),3); A=coo_matrix((np.ones(nt*3),(ia,F.ravel())),shape=(nt,len(V)))
adj=(A@A.T)>0; nch,tchart=connected_components(adj,directed=False); chart=np.where(ok,tchart[np.maximum(TI,0)],-1)
core&=ok
# eye sockets: texels under each almond, grown by 6 mm, measured in the eye's own plane (the painted eye is darkened
# there so the shaped eye sits in a dark socket instead of the painted blob)
eye=np.zeros(core.shape,bool)
for c,a,b,n in EYES:
    q=P-c; x=(q@a)/(eyes.W_EYE/2+0.006); y=(q@b)/(eyes.H_EYE/2+0.006); z=np.abs(q@n)
    eye|=ok&(x**2+y**2<=1)&(z<0.02)
    near_eye=ok&(((q@a)/(eyes.W_EYE/2+0.02))**2+((q@b)/(eyes.H_EYE/2+0.02))**2<=1)&(z<0.03)
    core&=~near_eye                                  # the painted eye's white highlights read as crack: not a crack
ts=0.0121                                           # one texel at 256 px is about 1.2 cm of surface (82 px/m at 1x)
tree=cKDTree(P[core]); d=np.full(core.shape,np.inf); d[ok]=tree.query(P[ok])[0]
walls=ok&~core&(d<1.25*ts); rim=ok&~core&~walls&(d<2.1*ts)     # groove side, then its outer lip
# heights: groove depth 1 at the core, sloping to 0 at 1.6 texels; eye sockets a shallow dish
h=np.zeros(core.shape); h[ok]=-np.clip(1-d[ok]/(2.1*ts),0,1)
h[eye]=np.minimum(h[eye],-0.6)
# slopes in texel steps, only between texels of the same chart (one-sided at chart edges)
def grad(h,axis):
    g=np.zeros_like(h); n=h.shape[axis]
    fwd=np.roll(h,-1,axis); bwd=np.roll(h,1,axis); cf=np.roll(chart,-1,axis); cb=np.roll(chart,1,axis)
    idx=np.arange(n); last=(idx==n-1); first=(idx==0)
    shape=[1,1]; shape[axis]=n; last=last.reshape(shape); first=first.reshape(shape)
    okf=(cf==chart)&ok&~last; okb=(cb==chart)&ok&~first
    g=np.where(okf&okb,(fwd-bwd)/2,np.where(okf,fwd-h,np.where(okb,h-bwd,0)))
    return g
du=grad(h,1); dv=grad(h,0)                           # +u = columns, +v = rows (Unity reads row 0 as v = 0)
k=0.9                                                 # wall slope: about 40 degrees where the groove falls a full step
n=np.dstack([-k*du,-k*dv,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True)
nrm=np.dstack([np.full(h.shape,255),(n[...,1]*0.5+0.5)*255,np.full(h.shape,255),(n[...,0]*0.5+0.5)*255]).round().astype(np.uint8)
# colour: walls darkened (charred groove sides), eye sockets dark; the core is painted per element in game
# the painted crack is wider than the carved core: its white pixels are filled with the nearest bark pixel first, so no
# white is left beside the groove (the groove walls and core are painted over it afterwards)
from scipy.ndimage import distance_transform_edt
src=R["tex"].copy(); fill=binary_dilation(crack1024|eye1024,iterations=2)
_,(iy,ix)=distance_transform_edt(fill,return_indices=True); src[fill]=src[iy[fill],ix[fill]]
base=rbody.tex_small(src,256)[...,:3].astype(float)
base[walls]*=0.42; base[rim]*=0.72; base[eye]*=0.35
glow=np.zeros(core.shape,np.uint8); glow[walls]=64; glow[core]=255
print("core texels",core.sum(),"walls",walls.sum(),"rim",rim.sum(),"eye socket texels",eye.sum(),"charts",nch,
      "tilt max deg %.1f"%np.degrees(np.arccos(n[...,2].min())))
np.savez("carve.npz",base=base.round().clip(0,255).astype(np.uint8),glow=glow,normal=nrm,core=core,walls=walls,eye=eye,h=h,P=P,ok=ok)
