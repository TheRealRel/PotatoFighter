# PotatoFighter page icons for the quivers: the row above the quivers on the page. Made from the quivers' own inventory
# icons (assets/PotatoQuiver_<biome>_icon.png, 64 px, rendered from the game models), brought to the page icons' form:
# 40 px art shown at 80 px with a 1 px dark outline (38, 24, 14), a few shades per colour. The page shows the first three
# quivers (the other five are the player's to find), so the row is those three: Meadows, Black Forest, Swamp.
#   python3 -I tools/page_icons_quivers.py <out dir>
# Writes icon-quiver-meadows.png, icon-quiver-blackforest.png, icon-quiver-swamp.png and _sheet-quivers.png.
import os, sys
import numpy as np
from PIL import Image

out = sys.argv[1]; os.makedirs(out, exist_ok=True)
A = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "assets")
ART, FIT, OUTLINE = 40, 36, (38, 24, 14, 255)


def icon(biome):
    src = Image.open(os.path.join(A, f"PotatoQuiver_{biome}_icon.png")).convert("RGBA")
    src = src.crop(src.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox())
    s = FIT / max(src.size)
    size = (max(1, round(src.width * s)), max(1, round(src.height * s)))
    a = np.asarray(src, float) / 255
    pre = Image.fromarray((np.dstack([a[..., :3] * a[..., 3:], a[..., 3]]) * 255).astype(np.uint8), "RGBA").resize(size, Image.LANCZOS)
    p = np.asarray(pre, float) / 255
    solid = p[..., 3] > 0.5
    rgb = np.clip(p[..., :3] / np.maximum(p[..., 3:], 1e-3), 0, 1)
    # A few shades per colour, as pixel art has: 24 colours for the whole quiver, no dithering.
    q = Image.fromarray((rgb * 255).astype(np.uint8), "RGB").quantize(24, method=Image.MEDIANCUT, dither=Image.NONE).convert("RGB")
    art = np.zeros((ART, ART, 4), np.uint8)
    y0, x0 = (ART - size[1]) // 2, (ART - size[0]) // 2
    art[y0:y0 + size[1], x0:x0 + size[0], :3] = np.asarray(q)
    art[y0:y0 + size[1], x0:x0 + size[0], 3] = solid * 255
    art[art[..., 3] == 0] = 0
    s_ = art[..., 3] > 0
    pad = np.pad(s_, 1)
    edge = ~s_ & (pad[:-2, 1:-1] | pad[2:, 1:-1] | pad[1:-1, :-2] | pad[1:-1, 2:])
    art[edge] = OUTLINE
    return Image.fromarray(art, "RGBA").resize((ART * 2, ART * 2), Image.NEAREST)


done = []
for biome in ("meadows", "blackforest", "swamp"):
    im = icon(biome)
    im.save(os.path.join(out, f"icon-quiver-{biome}.png")); done.append(im)
sheet = Image.new("RGBA", (len(done) * 88, 88), (22, 24, 48, 255))
for i, im in enumerate(done): sheet.paste(im, (i * 88 + 4, 4), im)
sheet.resize((sheet.width * 4, sheet.height * 4), Image.NEAREST).save(os.path.join(out, "_sheet-quivers.png"))
