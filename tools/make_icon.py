"""python -I tools/make_icon.py
Draws thunderstore/icon.png (256x256) with code alone: the mod's purple present with a top hat on its lid."""
import os
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
K = 4
N = 256 * K
s = lambda *v: [x * K for x in v]
im = Image.new("RGB", (N, N), (13, 16, 20))
d = ImageDraw.Draw(im)
for i in range(0, N, 32 * K):
    d.line([(i, 0), (i, N)], fill=(24, 30, 37), width=K)
    d.line([(0, i), (N, i)], fill=(24, 30, 37), width=K)
PURPLE, SHADE, ORANGE, HAT, BAND = (123, 79, 214), (88, 52, 160), (255, 106, 0), (36, 38, 44), (170, 180, 190)
# the present: box and lid (the mod's PresentColor, #7B4FD6)
d.rectangle(s(52, 132, 204, 228), fill=PURPLE)
d.rectangle(s(52, 132, 204, 144), fill=SHADE)
d.rectangle(s(42, 112, 214, 134), fill=PURPLE)
# orange ribbon down the box and across the lid
d.rectangle(s(118, 112, 138, 228), fill=ORANGE)
d.rectangle(s(42, 118, 214, 128), fill=ORANGE)
# a top hat sitting on the lid
d.ellipse(s(76, 98, 180, 116), fill=HAT)
d.rectangle(s(96, 34, 160, 106), fill=HAT)
d.ellipse(s(96, 28, 160, 40), fill=HAT)
d.rectangle(s(96, 84, 160, 96), fill=BAND)
# a small "scrap value" tag on a string
d.line(s(204, 150, 226, 176), fill=BAND, width=3 * K)
d.polygon([(214 * K, 172 * K), (238 * K, 172 * K), (238 * K, 204 * K), (214 * K, 204 * K)], fill=ORANGE)
d.ellipse(s(222, 176, 230, 184), fill=(13, 16, 20))
os.makedirs(os.path.join(ROOT, "thunderstore"), exist_ok=True)
out = os.path.join(ROOT, "thunderstore", "icon.png")
im.resize((256, 256), Image.LANCZOS).save(out)
print("saved", out, os.path.getsize(out), "bytes")
