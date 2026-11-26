# Puts a converted weapon .mesh (convert.py / relayout.py: standing on y = 0, longest side up) into the game's weapon
# frame, as on the iron axe's "attach": haft along +Z, head at +Z, blades along X, the hand at the origin.
#   python3 -I orient.py in.mesh out.mesh [grip_m=0.15] [flip]
# flip: head at -Z instead, as the game's spears hold it (the Ancient Bark Spear runs from its head at z -1.06 to its butt
# at +1.25; Rage of Hanaq, the user 2026-11-20: "It needs to be rotated 180 degrees (spears stab with a downward strike)").
# Turned 180 deg about Y, so its flat side stays as it was.
# grip_m: how far above the pommel the hand holds it (the iron axe: 0.16 of 0.88 m). The haft is centred on the hand
# at that height, so a curved haft still sits in the palm.
import struct, sys
import numpy as np
src, dst = sys.argv[1:3]; grip = float(sys.argv[3]) if len(sys.argv) > 3 else 0.15
flip = "flip" in sys.argv[4:]
# xlong: the model lies along X (convert.py's default: Thrym's Axe and Hammer, 2026-11-23), its head at +X and its
# blade or face toward -Y. Stood up first by +90 deg about Z (X becomes Y, -Y becomes X), pommel on y = 0, so the
# rest runs as for upright models and the blade ends up along +X, where the game's axes have theirs.
xlong = "xlong" in sys.argv[4:]
b = open(src, "rb").read(); assert b[:4] == b"PTM1"
nv, ni = struct.unpack_from("<ii", b, 4); o = 12
P = np.frombuffer(b, "<f4", nv * 3, o).reshape(nv, 3).astype(np.float64); o += nv * 12
N = np.frombuffer(b, "<f4", nv * 3, o).reshape(nv, 3).astype(np.float64); o += nv * 12
rest = b[o:]
if xlong:
    P = np.stack([-P[:, 1], P[:, 0], P[:, 2]], 1); N = np.stack([-N[:, 1], N[:, 0], N[:, 2]], 1)   # a rotation: winding kept
    P[:, 1] -= P[:, 1].min()
band = np.abs(P[:, 1] - grip) < 0.02
cx, cz = P[band, 0].mean(), P[band, 2].mean()
def turn(v): return np.stack([v[:, 0], -v[:, 2], v[:, 1]], 1)   # rotate +90 deg about X: up (Y) becomes forward (Z)
P2 = turn(P - [cx, grip, cz]); N2 = turn(N)
if flip:
    P2 = P2 * [-1, 1, -1]; N2 = N2 * [-1, 1, -1]   # a rotation, so the triangles keep their winding
open(dst, "wb").write(b[:12] + P2.astype("<f4").tobytes() + N2.astype("<f4").tobytes() + rest)
print(f"grip at {grip} m (haft centre x {cx:.3f}, z {cz:.3f}); bounds {np.round(P2.min(0), 3)} to {np.round(P2.max(0), 3)}")
