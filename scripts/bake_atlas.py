"""Bake the optical coastal shelf and tileable noise used by the strategic map.
Run with NumPy, SciPy and Pillow from any working directory after rebuilding MGEO.
"""
from pathlib import Path
import gzip
import struct
import numpy as np
from scipy import ndimage
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[1]
out = root / "client/terrain"
with gzip.open(root / "content/map_geometry.bin.gz") as data:
    magic, version, w, h, _, _ = struct.unpack("<4si4f", data.read(24))
    assert magic == b"MGEO" and version == 1
    mask = Image.new("L", (round(w), round(h)), 255)
    draw = ImageDraw.Draw(mask)

    def integer():
        return struct.unpack("<I", data.read(4))[0]

    for _ in range(2):
        for _ in range(integer()):
            integer()
            data.read(8 * integer())
            data.read(4 * integer())
    for _ in range(integer()):
        a, b, count = struct.unpack("<iii", data.read(12))
        points = np.frombuffer(data.read(count * 8), dtype="<f4")
        if b == 0 and count >= 2:
            draw.line(points.tolist(), fill=0, width=1)

distance = ndimage.distance_transform_edt(mask)
shelf = 0.62*np.exp(-distance/4.2) + 0.38*np.exp(-distance/21)
Image.fromarray((np.rint(shelf*63)*4).astype('uint8')).save(out/"shelf.png", optimize=True)

rng = np.random.default_rng(1999)
def fractal(start, persistence):
    tile = np.zeros((512,512))
    for power in range(start,10):
        n = 2**power
        grid = rng.normal(size=(n,n))
        tile += ndimage.zoom(grid,512/n,order=3,mode='grid-wrap',grid_mode=True)*persistence**(power-start)
    return np.clip(128+tile/tile.std()*44,0,255)
a = fractal(2,.68)
b = fractal(4,.78)
c = fractal(6,.85)
Image.fromarray(np.stack([a,b,c],axis=-1).astype('uint8')).save(out/"grain.png")

# Derive broad directional shading, ruggedness and local ridge prominence
# from the real relief layer. These are visual masks, not simulation heights.
terrain = np.asarray(Image.open(out/"relief.jpg").convert("L"), dtype=np.float32)/255
def smooth(x, sigma):
    return ndimage.gaussian_filter(x,sigma,mode="nearest")
small = smooth(terrain,1.2)
wide = smooth(terrain,6)
rough = np.sqrt(smooth((terrain-wide)**2,4))
# Fit the light direction of the existing hillshade. Integrate at multiple scales.
ridge = np.zeros_like(terrain)
for radius in [1,3,8,16]:
    band = smooth(terrain,radius)
    slope = np.gradient(band,axis=0)+np.gradient(band,axis=1)
    ridge -= slope * radius
def half(x):
    return np.asarray(Image.fromarray(np.clip(x,0,255).astype('uint8')).resize((3072,1590),Image.Resampling.LANCZOS))
lighting = half(128+660*(small-wide))
rugged = half(rough*1520)
peaks = half(128+480*ridge)
Image.fromarray(np.stack([lighting,rugged,peaks],axis=-1)).save(out/"landform.jpg",quality=87,subsampling=0)
