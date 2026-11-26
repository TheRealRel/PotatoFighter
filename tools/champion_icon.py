# PotatoFighter page icon for champions (1.2.0): a champion drawn from its own game body (assets/champion_<creature>.body,
# PFB2, the file ChampionBody.cs loads), cracks and eyes glowing in an element's colour, rendered with the Potato renderer
# and its pixel-art finishing pass like the other page icons. The user, 2026-11-26: "The pics of champions isn't needed.
# Can we make a mini pixel icon?"
#   python3 -I tools/champion_icon.py <out dir> [creature] [element] [yaw] [pitch] [bust 0-1]
# bust: keep only the top share of the body's height (1 = the whole body), so the face is big enough to read at 40 px.
import os, sys, struct
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(__file__))
import trimesh
import render_icons as ri
from pixel_finish import finish

HERE = os.path.dirname(os.path.abspath(__file__))
A = os.path.join(HERE, "..", "assets")
out = sys.argv[1]; os.makedirs(out, exist_ok=True)
creature = sys.argv[2] if len(sys.argv) > 2 else "greydwarf"
element = sys.argv[3] if len(sys.argv) > 3 else "fire"
yaw = float(sys.argv[4]) if len(sys.argv) > 4 else -20
pitch = float(sys.argv[5]) if len(sys.argv) > 5 else 6
bust = float(sys.argv[6]) if len(sys.argv) > 6 else 1.0
# Champions.Colors (the name colours), the glow in the cracks follows the element.
COLORS = {"fire": (1, 0.55, 0.15), "frost": (0.55, 0.85, 1), "lightning": (1, 0.95, 0.55), "smoke": (0.7, 0.7, 0.7),
          "spirit": (0.7, 0.5, 1), "poison": (0.45, 0.95, 0.3)}


class Reader:
    def __init__(self, data): self.d, self.o = data, 0
    def take(self, n): b = self.d[self.o:self.o + n]; self.o += n; return b
    def i32(self, n=1): v = np.frombuffer(self.take(4 * n), "<i4"); return int(v[0]) if n == 1 else v
    def f32(self, n=1): v = np.frombuffer(self.take(4 * n), "<f4"); return float(v[0]) if n == 1 else v
    def string(self):                                   # .NET BinaryReader.ReadString: 7-bit length, then UTF-8
        n, shift = 0, 0
        while True:
            b = self.take(1)[0]; n |= (b & 0x7F) << shift; shift += 7
            if b < 0x80: break
        return self.take(n).decode("utf-8")


r = Reader(open(os.path.join(A, f"champion_{creature}.body"), "rb").read())
assert r.take(4) == b"PFB2"
nv, ni, ne, nb = r.i32(), r.i32(), r.i32(), r.i32()
grow = r.f32()
bones = [r.string() for _ in range(nb)]
r.f32(16 * nb)                                          # bind poses
pos = r.f32(3 * nv).reshape(-1, 3).astype(float)
r.f32(3 * nv)                                           # normals
uv = r.f32(2 * nv).reshape(-1, 2).astype(float)
tri = r.i32(ni).reshape(-1, 3)
eye = r.i32(ne).reshape(-1, 3) if ne else np.zeros((0, 3), int)
r.i32(4 * nv); r.f32(4 * nv)                            # weights
ncb = r.i32(); [r.string() for _ in range(ncb)]; r.f32(16 * ncb); r.f32(3 * nv); r.i32(4 * nv); r.f32(4 * nv)   # corpse
w, h = r.i32(), r.i32()
colour = np.frombuffer(r.take(w * h * 4), np.uint8).reshape(h, w, 4)[..., :3].astype(float) / 255
mask = np.frombuffer(r.take(w * h), np.uint8).reshape(h, w).astype(float) / 255
print(f"{creature}: {nv} vertices, {len(tri)} triangles, {len(eye)} second-part triangles, {nb} bones, {w}x{h} texture", flush=True)
print("bounds", pos.min(0).round(3), pos.max(0).round(3), flush=True)

glow = np.array(COLORS[element])


def material(faces, all_glow=False):
    fuv = uv[faces]

    def mat(p, n, t, b):
        st = (fuv[t] * b[..., None]).sum(1)
        x = np.clip((st[:, 0] % 1) * (w - 1), 0, w - 1).astype(int)
        y = np.clip((st[:, 1] % 1) * (h - 1), 0, h - 1).astype(int)    # Unity textures: row 0 at the bottom (v = 0)
        g = np.ones((len(x), 1)) if all_glow else mask[y, x][:, None]   # the eye shapes glow whole, as in the game
        return np.clip(colour[y, x] * 1.25 * (1 - g) + glow[None] * g * 1.4, 0, 1)
    mat.textured = True
    return mat


def mesh_of(faces):
    return trimesh.Trimesh(pos, faces, process=False)


# Up in the body's mesh space: given as UP=x|y|z|-x|-y|-z in the environment, else the tallest axis. (The Greydwarf's
# body stands in a T-pose, where the arms make x the widest axis, so it's given: see the page spec.)
UP = os.environ.get("UP", "")
HEAD_W = float(os.environ.get("HEAD_W", "0"))   # share of the T-pose's width kept around the middle (0: all)
up_axis = "xyz".index(UP[-1]) if UP else int(np.argmax(pos.max(0) - pos.min(0)))
up_sign = -1 if UP.startswith("-") else 1
print("tallest axis", "xyz"[up_axis], flush=True)
parts = []
# The second part is the Greydwarf's eye shapes (they glow whole) or the Troll's straw (drawn in its own colours).
for faces, glow_all in ((tri, False), (eye, creature == "greydwarf")):
    if not len(faces): continue
    f = faces
    if bust < 1:
        lo, hi = pos[:, up_axis].min(), pos[:, up_axis].max()
        top = (pos[f][:, :, up_axis] * up_sign)
        f = f[(top > (hi if up_sign > 0 else -lo) - bust * (hi - lo)).all(1)]
    if HEAD_W > 0:
        # Head and shoulders only: the body stands in its T-pose (arms straight out), a stiff, even pose the page shouldn't
        # show (the user's art rules), so the arms are left out by width.
        across = [a for a in range(3) if a != up_axis]
        mid = (pos.max(0) + pos.min(0)) / 2
        width = (pos.max(0) - pos.min(0))
        keep = np.ones(len(f), bool)
        for a in across: keep &= (np.abs(pos[f][:, :, a] - mid[a]) < HEAD_W * width[across[0]] / 2).all(1)
        f = f[keep]
    if not len(f): continue
    m = mesh_of(f)
    parts.append((m, material(f, glow_all)))

# Upright: the tallest axis to +Y.
fix = np.eye(4)
if up_axis == 2: fix = trimesh.transformations.rotation_matrix(np.radians(-90 * up_sign), [1, 0, 0])
elif up_axis == 0: fix = trimesh.transformations.rotation_matrix(np.radians(90 * up_sign), [0, 0, 1])
elif up_sign < 0: fix = trimesh.transformations.rotation_matrix(np.radians(180), [1, 0, 0])
turn = trimesh.transformations.rotation_matrix(np.radians(yaw), [0, 1, 0]) @ trimesh.transformations.rotation_matrix(np.radians(pitch), [1, 0, 0])
placed = []
for m, mat in parts:
    m = m.copy(); m.apply_transform(turn @ fix); placed.append((m, mat))
im = finish(ri.render(placed, yaw=0, pitch=0, fov=26))
name = f"icon-champion-{creature}-{element}"
im.save(os.path.join(out, name + ".png"))
big = Image.new("RGBA", (im.width * 4, im.height * 4), (58, 50, 44, 255))
z = im.resize((im.width * 4, im.height * 4), Image.NEAREST); big.paste(z, (0, 0), z)
big.save(os.path.join(out, name + "_x4.png"))
print("made", name, im.size, flush=True)
