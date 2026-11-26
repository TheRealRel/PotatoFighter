# PotatoFighter 1.2.0 page icons for the new weapons, three angles each, made exactly as the Kraken Axe's (page_icons.py):
# the game model from assets/<name>.mesh with its colour and glow maps, rendered by render_icons.py and finished by
# pixel_finish.py at 40 px shown at 80. The page spec (docs/claude/potatofighter-page-spec.md, step 2): Rage of Hanaq and
# Thrym's Pair (Skadi's Reaper is left out of 1.2.0). page_icons.py is left as it is, so the approved Kraken icons stay.
#   python3 -I tools/page_icons_weapons.py <out dir>
# Writes icon-hanaq-*.png, icon-thrym-*.png and _sheet-weapons.png (the Kraken Axe's three first, for comparison).
import os, sys, struct
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(__file__))
import trimesh
import render_icons as ri
ri.COVER = 0.3   # as the Kraken Axe's: thin hafts on a diagonal stay unbroken
from pixel_finish import finish

out = sys.argv[1]; os.makedirs(out, exist_ok=True)
HERE = os.path.dirname(os.path.abspath(__file__))
A = os.path.join(HERE, "..", "assets")
IMAGES = os.path.join(HERE, "..", "docs", "images")


def load(name, glow_color, glow_gain=0.9, front_of=None):
    raw = open(os.path.join(A, name + ".mesh"), "rb").read()
    nv, ni = struct.unpack("<ii", raw[4:12]); o = 12
    pos = np.frombuffer(raw, "<f4", nv * 3, o).reshape(-1, 3).astype(float); o += nv * 24
    uv = np.frombuffer(raw, "<f4", nv * 2, o).reshape(-1, 2).astype(float); o += nv * 8
    idx = np.frombuffer(raw, "<i4", ni, o).reshape(-1, 3)
    if front_of is not None:
        # Framing only, as its inventory icon (test-c39, the user's pick "C: biggest head", made with icon.py frame=-0.1):
        # the head and the front of the shaft, the part in front of front_of (weapon frame Z, the head toward -Z). The
        # picture is fitted to what's kept, so the cut end of the shaft runs to the frame's corner. The model isn't changed.
        idx = idx[(pos[idx][:, :, 2] < front_of).all(1)]
    pos = pos[:, [0, 2, 1]] * np.array([1, 1, -1])          # weapon frame (haft +Z) to upright (haft +Y)
    mesh = trimesh.Trimesh(pos, idx, process=False)
    col = np.clip(np.asarray(Image.open(os.path.join(A, name + "_d.png")).convert("RGB"), float) / 255 * 1.3, 0, 1)
    glow = np.asarray(Image.open(os.path.join(A, name + "_e.png")).convert("L"), float) / 255
    fuv = uv[idx]
    tint = np.array(glow_color)

    def sample(img, st):
        h, w = img.shape[:2]
        return img[np.clip(((1 - st[:, 1] % 1) * (h - 1)).astype(int), 0, h - 1), np.clip(((st[:, 0] % 1) * (w - 1)).astype(int), 0, w - 1)]

    def mat(p, n, t, b):                                   # colour plus the glow in its cracks or grooves
        st = (fuv[t] * b[..., None]).sum(1)
        return np.clip(sample(col, st) + tint[None] * sample(glow, st)[:, None] * glow_gain, 0, 1)
    mat.textured = True
    return mesh, mat


def rot(axis, deg):
    return trimesh.transformations.rotation_matrix(np.radians(deg), axis)


def despike(img):
    # As page_icons.py: drop one-pixel spikes on the points, and their outline.
    a = np.asarray(img.resize((40, 40), Image.NEAREST)).copy()
    outline_px = a[..., 3] > 0
    for _ in range(2):
        inner = outline_px.copy()
        pad = np.pad(inner, 1)
        n = pad[:-2, 1:-1].astype(int) + pad[2:, 1:-1] + pad[1:-1, :-2] + pad[1:-1, 2:]
        lone = inner & (n <= 1)
        a[lone] = 0; outline_px &= ~lone
    return Image.fromarray(a, "RGBA").resize((80, 80), Image.NEAREST)


def shot(parts, yaw, pitch, lean, fov=26):
    # Each part turned to the angle, then leaned so the haft runs corner to corner like the game's weapon icons.
    placed = []
    for mesh, mat, extra in parts:
        m = mesh.copy()
        m.apply_transform(rot([0, 0, 1], lean) @ rot([1, 0, 0], pitch) @ rot([0, 1, 0], yaw) @ extra)
        placed.append((m, mat))
    return despike(finish(ri.render(placed, yaw=0, pitch=0, fov=fov)))


FIRE = (1.0, 0.42, 0.1)            # RageOfHanaq.FireColor
FROST = (0.35, 0.75, 1.0)          # ThrymsPair.FrostColor (the Kraken Axe's)
I = np.eye(4)

spear, spear_mat = load("rage_of_hanaq", FIRE, 1.2)   # the whole spear (the user, 2026-11-26: "Whole Spear image for Page"); front_of=0.45 framed it like its inventory icon
axe, axe_mat = load("thryms_axe", FROST)
hammer, hammer_mat = load("thryms_hammer", FROST)

# The spear's head is at -Z in the weapon frame (the game's spears), so after the turn to upright it points down: a half
# turn puts the head at the top, like the axes' heads.
head_up = rot([1, 0, 0], 180)
# The pair as its inventory icon has them (assets/thryms_pair_icon.png): side by side and parallel, the hammer behind
# and up to the left, the axe in front and down to the right (a V of the two was tried first and read as one odd tool).
cross_axe = trimesh.transformations.translation_matrix([0.15, -0.12, 0.06])
cross_hammer = trimesh.transformations.translation_matrix([-0.15, 0.12, -0.06])

shots = {
    "hanaq-front": ([(spear, spear_mat, head_up)], -12, 8, -42, 30),
    "hanaq-turned": ([(spear, spear_mat, head_up)], 38, 10, -42, 30),
    "hanaq-back": ([(spear, spear_mat, head_up)], 165, 14, -42, 30),
    "thrym-front": ([(axe, axe_mat, cross_axe), (hammer, hammer_mat, cross_hammer)], -12, 8, -42, 30),
    "thrym-turned": ([(axe, axe_mat, cross_axe), (hammer, hammer_mat, cross_hammer)], 38, 10, -42, 30),
    "thrym-back": ([(axe, axe_mat, cross_axe), (hammer, hammer_mat, cross_hammer)], 165, 14, -42, 30),
}
done = [Image.open(os.path.join(IMAGES, f"icon-axe-{n}.png")).convert("RGBA") for n in ("front", "turned", "back")]
for name, (parts, yaw, pitch, lean, fov) in shots.items():
    im = shot(parts, yaw, pitch, lean, fov)
    im.save(os.path.join(out, f"icon-{name}.png")); done.append(im)
    print("made", name, flush=True)
cols = 3
sheet = Image.new("RGBA", (cols * 88, (len(done) // cols) * 88), (58, 50, 44, 255))
for i, im in enumerate(done): sheet.paste(im, ((i % cols) * 88 + 4, (i // cols) * 88 + 4), im)
sheet.resize((sheet.width * 2, sheet.height * 2), Image.NEAREST).save(os.path.join(out, "_sheet-weapons.png"))
print("sheet", len(done), flush=True)
