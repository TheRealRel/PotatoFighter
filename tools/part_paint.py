# Repaints parts of a PotatoFighter weapon's small textures by where they sit along the weapon (PTM1 mesh in the hand
# frame, long axis Z), e.g. Rage of Hanaq's haft as dark reddish wood (the user, 2026-11-20: "make the haft a dark reddish
# wood color"), and swaps in a new glow map for one part only.
#   python3 -I part_paint.py mesh d.png m.png e.png out_dir name wood=zlo,zhi [glow=new_e.png glowz=zlo,zhi]
#       [dark=r,g,b] [light=r,g,b] [seed=1]
# Wood: grain streaks run along the haft (they follow the angle round the axis, wandering slowly along it), between
# `dark` and `light`; matte and not metal in the _m map (RGB metallic 0, alpha smoothness 40). Texels left empty
# between UV islands take the part of the nearest island, so mip-maps don't bleed stone into wood.
# Glow: inside glowz, the new map's texels replace the old ones (a looser crack mask, more cracks lit); elsewhere the
# old map is kept.
import struct, sys, os
import numpy as np
from PIL import Image
from scipy import ndimage

mesh, dpath, mpath, epath, out, name = sys.argv[1:7]
opt = dict(a.split("=", 1) for a in sys.argv[7:])
rgb = lambda s: np.array([float(v) for v in s.split(",")])
wz = [float(v) for v in opt["wood"].split(",")]
dark = rgb(opt.get("dark", "52,22,16")); light = rgb(opt.get("light", "98,44,30"))
rng = np.random.default_rng(int(opt.get("seed", 1)))

b = open(mesh, "rb").read(); assert b[:4] == b"PTM1"
nv, ni = struct.unpack_from("<ii", b, 4); o = 12
P = np.frombuffer(b, "<f4", nv * 3, o).reshape(nv, 3).astype(np.float64); o += nv * 12
o += nv * 12
U = np.frombuffer(b, "<f4", nv * 2, o).reshape(nv, 2).astype(np.float64); o += nv * 8
I = np.frombuffer(b, "<i4", ni, o).reshape(-1, 3)
cz = P[I].mean(1)[:, 2]


def raster(S, label_of_tri):
    """Per texel: the label of the triangle covering it (0 none), and its 3D position."""
    lab = np.zeros((S, S), np.int32); pos = np.zeros((S, S, 3))
    for t, tri in enumerate(I):
        L = label_of_tri[t]
        q = np.stack([U[tri, 0] * S, (1 - U[tri, 1]) * S], 1)
        x0, y0 = np.floor(q.min(0)).astype(int); x1, y1 = np.ceil(q.max(0)).astype(int)
        x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, S - 1), min(y1, S - 1)
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = q
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12: continue
        w0 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
        w1 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
        w2 = 1 - w0 - w1
        inside = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
        if not inside.any(): continue
        rr, cc = (ys[inside] - 0.5).astype(int), (xs[inside] - 0.5).astype(int)
        lab[rr, cc] = L
        pos[rr, cc] = w0[inside, None] * P[tri[0]] + w1[inside, None] * P[tri[1]] + w2[inside, None] * P[tri[2]]
    return lab, pos


def fill_empty(lab, pos):
    """Empty texels take the label and position of the nearest covered texel."""
    empty = lab == 0
    if not empty.any(): return lab, pos
    _, (ri, ci) = ndimage.distance_transform_edt(empty, return_indices=True)
    return lab[ri, ci], pos[ri, ci]


# --- wood on the haft: labels 1 = wood, 2 = everything else
part = np.where((cz >= wz[0]) & (cz <= wz[1]), 1, 2)
d = np.asarray(Image.open(dpath).convert("RGB"), np.float64)
m = np.asarray(Image.open(mpath).convert("RGBA"), np.float64)
S = d.shape[0]
lab, pos = fill_empty(*raster(S, part))
# Per texel, by its own place on the model: within the z range and on the thin shaft (closer to the axis than rmax), so
# the cut is straight and the stone collars keep their shape (a cut by whole triangles left a stepped edge).
rmax = float(opt.get("rmax", 0.034))
wood = (pos[..., 2] >= wz[0]) & (pos[..., 2] <= wz[1]) & (np.hypot(pos[..., 0], pos[..., 1]) < rmax)
theta = np.arctan2(pos[..., 1], pos[..., 0])          # round the haft
z = pos[..., 2]
# grain: a sum of streaks round the axis, each wandering slowly along the haft, plus a little fine noise
g = np.zeros_like(theta)
for k, amp in [(3, 0.45), (7, 0.3), (13, 0.18), (23, 0.1)]:
    ph = rng.uniform(0, 2 * np.pi); wob = rng.uniform(0.6, 1.6); wph = rng.uniform(0, 2 * np.pi)
    g += amp * np.sin(k * theta + ph + 0.8 * np.sin(z * wob * 6.0 + wph))
g = (g - g.min()) / max(g.max() - g.min(), 1e-6)
g = np.clip(g + rng.normal(0, 0.05, g.shape), 0, 1)
col = dark[None, None] * (1 - g[..., None]) + light[None, None] * g[..., None]
d2 = d.copy(); d2[wood] = col[wood]
m2 = m.copy(); m2[wood, 0:3] = 0; m2[wood, 3] = 40
os.makedirs(out, exist_ok=True)
Image.fromarray(d2.round().clip(0, 255).astype(np.uint8), "RGB").save(f"{out}/{name}_d.png")
Image.fromarray(m2.round().clip(0, 255).astype(np.uint8), "RGBA").save(f"{out}/{name}_m.png")
print(f"wood: {wood.mean():.1%} of the {S} px colour map ({int((part == 1).sum())} triangles, z {wz[0]}..{wz[1]})")

# --- glow: the new map inside glowz only
e = Image.open(epath).convert("RGB")
if "glow" in opt:
    gz = [float(v) for v in opt["glowz"].split(",")]
    e_old = np.asarray(e, np.float64); e_new = np.asarray(Image.open(opt["glow"]).convert("RGB"), np.float64)
    GS = e_old.shape[0]
    glab, _ = fill_empty(*raster(GS, np.where((cz >= gz[0]) & (cz <= gz[1]), 1, 2)))
    e2 = np.where((glab == 1)[..., None], e_new, e_old)
    e = Image.fromarray(e2.round().clip(0, 255).astype(np.uint8), "RGB")
    print(f"glow: old {np.mean(e_old[..., 0] > 25):.2%} of the map lit, now {np.mean(e2[..., 0] > 25):.2%} (z {gz[0]}..{gz[1]} from {opt['glow']})")
e.save(f"{out}/{name}_e.png")
