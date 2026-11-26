# Glow mask for a fire weapon's ember cracks (PotatoFighter's Rage of Hanaq), in the source textures' layout, for
# relayout.py's glow=. Unlike glow_mask.py (grooves found in the normal map on metal), embers are found by colour:
# saturated orange to red texels bright enough to read as glowing, against the dark stone.
#   python3 -I ember_mask.py model.glb out_mask.png [sat=0.45] [val=0.25] [min_px=6] [grow=1]
import io, json, struct, sys
import numpy as np
from PIL import Image
from scipy import ndimage
Image.MAX_IMAGE_PIXELS = None
src, out = sys.argv[1:3]; opt = dict(a.split("=", 1) for a in sys.argv[3:])
data = open(src, "rb").read(); jlen = struct.unpack("<I", data[12:16])[0]
gltf = json.loads(data[20:20 + jlen]); blob = data[20 + jlen + 8:]
mat = gltf["materials"][0]; pbr = mat["pbrMetallicRoughness"]
v = gltf["bufferViews"][gltf["images"][gltf["textures"][pbr["baseColorTexture"]["index"]]["source"]]["bufferView"]]
img = Image.open(io.BytesIO(blob[v.get("byteOffset", 0):v.get("byteOffset", 0) + v["byteLength"]])).convert("RGB")
hsv = np.asarray(img.convert("HSV"), float) / 255.0
h, s, val = hsv[..., 0], hsv[..., 1], hsv[..., 2]
m = ((h < 0.11) | (h > 0.95)) & (s > float(opt.get("sat", 0.45))) & (val > float(opt.get("val", 0.25)))
lab, k = ndimage.label(m, structure=np.ones((3, 3)))
sizes = ndimage.sum(m, lab, range(1, k + 1))
keep = np.concatenate([[False], sizes >= int(opt.get("min_px", 6))])
m = keep[lab]
if int(opt.get("grow", 1)) > 0: m = ndimage.binary_dilation(m, iterations=int(opt.get("grow", 1)))
Image.fromarray((m * 255).astype(np.uint8)).save(out)
print(f"ember mask: {int(keep.sum())} spots kept of {k}, {m.mean():.2%} of the texture ({img.size[0]} px)")
