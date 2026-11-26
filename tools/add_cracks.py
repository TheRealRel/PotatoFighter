# Paints glowing cracks onto a part of a PotatoFighter weapon that has none, matching the look of its existing cracks
# (Rage of Hanaq's butt spike, the user 2026-11-21: "Yes, add cracks there"). The cracks are made on the model's own
# surface in 3D, so they run unbroken across UV seams: the edges between random cells (a broken vein network), thinner
# and thicker by a slow noise, and broken up by a second noise so they read as fragments and spots like the head's,
# never as a regular net. The same cracks go into the colour map (crack colour taken from the existing cracks) and the
# glow map (soft-edged, white).
#   python3 -I add_cracks.py mesh d.png e.png out_dir name part=zlo,zhi match=zlo,zhi [cell=0.028] [seed=7]
# part: the z range (hand frame, metres) to crack. match: a z range whose glow-map coverage the new cracks copy.
import struct, sys, os
import numpy as np
from PIL import Image
from scipy import ndimage
from scipy.spatial import cKDTree

mesh, dpath, epath, out, name = sys.argv[1:6]
opt = dict(a.split("=", 1) for a in sys.argv[6:])
pz = [float(v) for v in opt["part"].split(",")]; mz = [float(v) for v in opt["match"].split(",")]
CELL = float(opt.get("cell", 0.028)); rng = np.random.default_rng(int(opt.get("seed", 7)))

b = open(mesh, "rb").read(); assert b[:4] == b"PTM1"
nv, ni = struct.unpack_from("<ii", b, 4); o = 12
P = np.frombuffer(b, "<f4", nv * 3, o).reshape(nv, 3).astype(np.float64); o += nv * 12
o += nv * 12
U = np.frombuffer(b, "<f4", nv * 2, o).reshape(nv, 2).astype(np.float64); o += nv * 8
I = np.frombuffer(b, "<i4", ni, o).reshape(-1, 3)
cz = P[I].mean(1)[:, 2]


def raster(S, tris):
    """Texels covered by the given triangles, and their 3D positions (same rule as part_paint.py)."""
    cov = np.zeros((S, S), bool); pos = np.zeros((S, S, 3))
    for tri in I[tris]:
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
        cov[rr, cc] = True
        pos[rr, cc] = w0[inside, None] * P[tri[0]] + w1[inside, None] * P[tri[1]] + w2[inside, None] * P[tri[2]]
    return cov, pos


part_tris = (cz >= pz[0]) & (cz <= pz[1])
lo, hi = P[I[part_tris]].reshape(-1, 3).min(0) - CELL, P[I[part_tris]].reshape(-1, 3).max(0) + CELL
pts = rng.uniform(lo, hi, (max(int(np.prod(hi - lo) / CELL ** 3), 8), 3))
tree = cKDTree(pts)
dirs = rng.normal(size=(6, 3)); dirs /= np.linalg.norm(dirs, axis=1, keepdims=True); phs = rng.uniform(0, 2 * np.pi, 6)
dirs2 = rng.normal(size=(6, 3)); dirs2 /= np.linalg.norm(dirs2, axis=1, keepdims=True); phs2 = rng.uniform(0, 2 * np.pi, 6)


dirs3 = rng.normal(size=(3, 4, 3)); phs3 = rng.uniform(0, 2 * np.pi, (3, 4))
spots = rng.uniform(lo, hi, (max(len(pts) // 2, 4), 3)); spot_tree = cKDTree(spots)
spot_r = rng.uniform(0.15, 0.4, len(spots)) * CELL
frag_cut = 0.45   # set by matching the existing cracks' coverage (below)


def noise(p, d_, ph, scale):
    return np.sin(p @ d_.T * (2 * np.pi / scale) + ph).mean(1)


def crack_field(p):
    """Per 3D point: how deep inside a crack it is (0 none .. 1 core)."""
    # The cell borders are straight; warping the space first makes them wander like real cracks (straight veins looked
    # drawn, test-c33 preview).
    warp = np.stack([noise(p, dirs3[i], phs3[i], CELL * 0.9) for i in range(3)], 1) * CELL * 0.35
    q = p + warp
    dist, _ = tree.query(q, k=2)
    edge = dist[:, 1] - dist[:, 0]                       # 0 on the border between two cells
    width = CELL * (0.04 + 0.06 * (0.5 + noise(p, dirs, phs, CELL * 3)))
    frag = 0.5 + noise(p, dirs2, phs2, CELL * float(opt.get("breaks", 2.2))) * 1.1
    core = np.clip(1 - edge / np.maximum(width, 1e-6), 0, 1) * (frag > frag_cut)
    # patches: small blobs sitting on or near the cracks, like the head's spots
    sd, si = spot_tree.query(q)
    blob = np.clip(1 - sd / spot_r[si], 0, 1) * (edge < CELL * 0.35) * (frag > frag_cut - 0.15)
    return np.maximum(core, np.clip(blob * 1.5, 0, 1))


def apply(S, img, kind, target=None):
    global frag_cut
    cov, pos = raster(S, part_tris)
    v = np.zeros((S, S))
    if target is not None:
        # fewer or more fragments until the lit share of the part matches the existing cracks'
        lo_c, hi_c = -0.5, 1.5
        for _ in range(20):
            frag_cut = (lo_c + hi_c) / 2
            lit = (crack_field(pos[cov]) > 0.5).mean()
            if lit > target: lo_c = frag_cut
            else: hi_c = frag_cut
        print(f"  {kind}: fragment cut {frag_cut:.3f}, lit {lit:.2%} of the part (target {target:.2%})")
    v[cov] = crack_field(pos[cov])
    # let the cracks run 1 texel into the empty padding round the island, so mip-maps don't cut them off
    grow = ndimage.grey_dilation(v, size=3) * (~cov & ~others_cover(S))
    return np.maximum(v, grow), cov


_cover_cache = {}
def others_cover(S):
    if S not in _cover_cache: _cover_cache[S] = raster(S, ~part_tris)[0]
    return _cover_cache[S]


d = np.asarray(Image.open(dpath).convert("RGB"), np.float64)
e = np.asarray(Image.open(epath).convert("RGB"), np.float64)
DS, ES = d.shape[0], e.shape[0]
# the existing cracks: their colour in the colour map, and how much of their part's glow map is lit
mcov, _ = raster(ES, (cz >= mz[0]) & (cz <= mz[1]))
target = (e[..., 0][mcov] > 128).mean()
lit256 = e[..., 0].reshape(DS, ES // DS, DS, ES // DS).max((1, 3)) > 128
crack_rgb = np.percentile(d[lit256], 85, axis=0)
print(f"existing cracks: {target:.2%} of their part's glow map lit; crack colour {crack_rgb.round()}")

ve, _ = apply(ES, e, "glow", target)
glow = np.clip(ve * 1.6, 0, 1) * 255                       # a soft edge, white at the core like the head's
e2 = np.maximum(e, glow[..., None])
vd, _ = apply(DS, d, "colour")
k = np.clip(vd * 1.4, 0, 1)[..., None]
d2 = d * (1 - k) + crack_rgb[None, None] * k
os.makedirs(out, exist_ok=True)
Image.fromarray(d2.round().clip(0, 255).astype(np.uint8), "RGB").save(f"{out}/{name}_d.png")
Image.fromarray(e2.round().clip(0, 255).astype(np.uint8), "RGB").save(f"{out}/{name}_e.png")
pc, _ = raster(ES, part_tris)
print(f"new cracks: {(e2[..., 0][pc] > 128).mean():.2%} of the part's glow map lit (target {target:.2%}); cell {CELL} m, {len(pts)} cells")
