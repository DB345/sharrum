"""Build client artwork from Natural Earth II and Natural Earth 1:50m GeoJSON.
Pass a directory containing the extracted NE2_50M_SR_W folder, lakes.json
and rivers_lake_centerlines.json. Requires Pillow and NumPy.
"""
import gzip
import json
import math
from pathlib import Path
import struct
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

root = Path(__file__).resolve().parents[1]
source = Path(sys.argv[1])
out = root / "client/terrain"
out.mkdir(exist_ok=True)
with gzip.open(root / "content/map_geometry.bin.gz") as f:
    magic, version, w, h, top, bottom = struct.unpack("<4si4f", f.read(24))
assert magic == b"MGEO" and version == 1


def miller(lat):
    return 1.25 * math.log(math.tan(math.pi / 4 + 0.4 * math.radians(lat)))


# Sample the inverse projection in rows so mesh boundaries and textures align.
width = 6144
height = round(width * h / w)
raster = Image.open(source / "NE2_50M_SR_W/NE2_50M_SR_W.tif").convert("RGB")
raster = np.asarray(raster.resize((width, raster.height), Image.Resampling.LANCZOS))
relief = np.empty((height, width, 3), dtype=np.uint8)
for y in range(height):
    v = miller(top) - (y + 0.5) * 2 * math.pi / width
    lat = math.degrees((math.atan(math.exp(v / 1.25)) - math.pi / 4) / 0.4)
    row = (90 - lat) / 180 * len(raster) - 0.5
    i = int(row)
    relief[y] = raster[i] * (i + 1 - row) + raster[i + 1] * (row - i)
Image.fromarray(relief).filter(ImageFilter.UnsharpMask(2, 125, 2)).save(
    out / "relief.jpg", quality=90, optimize=True)

width = 8192
water = Image.new("L", (width, round(width * h / w)))
draw = ImageDraw.Draw(water)


def project(coords):
    return [((lon + 180) / 360 * width, (miller(top) - miller(lat)) * width / (2 * math.pi))
            for lon, lat in coords]


for layer in ("rivers_lake_centerlines", "lakes"):
    for feature in json.loads((source / (layer + ".json")).read_text())["features"]:
        geom = feature["geometry"]
        if geom["type"] == "Polygon":
            for i, ring in enumerate(geom["coordinates"]):
                draw.polygon(project(ring), 255 if i == 0 else 0)
        else:
            rank = feature["properties"]["scalerank"]
            for segment in geom["coordinates"]:
                points = project(segment)
                for a, b in zip(points, points[1:]):
                    if abs(a[0] - b[0]) < width / 2:
                        draw.line((a, b), 200 if rank <= 4 else 146, 2 if rank <= 3 else 1)
water.save(out / "water.png", optimize=True)
