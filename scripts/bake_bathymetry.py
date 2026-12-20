"""Project Natural Earth 1:10m marine contours onto Meridian's Miller grid.
Run after building map_geometry.bin.gz. See docs/ASSET_REGISTER.md for rights.
Input is the original NE release ZIP. No download or GIS dependency at runtime.
"""
import gzip
import hashlib
import re
import struct
import sys
from pathlib import Path
from zipfile import ZipFile

import numpy as np
import shapefile
from rasterio.features import rasterize
from scipy.ndimage import gaussian_filter

source = Path(sys.argv[1])
digest=hashlib.sha256(source.read_bytes()).hexdigest()
if digest != "9c5ea31402e5eb322a49f56136bfdc2732ab4e60c85720a4f83606f08088e5c2":
    raise ValueError("Natural Earth source changed. Inspect the upstream version and contours before rebuilding.")
print("Natural Earth source SHA256",digest)
with gzip.open("content/map_geometry.bin.gz") as data:
    magic, version, w, h, north, south = struct.unpack("<4si4f", data.read(24))
    assert magic==b"MGEO" and version==1
width = 4096
height = round(width*h/w)

def miller(degrees):
    return 1.25*np.log(np.tan(np.pi/4+0.4*np.deg2rad(np.clip(degrees,-89,89))))

def project(lon,lat):
    return ((lon+180)*width/360, (miller(north)-miller(lat))*width/(2*np.pi))

grid = np.zeros((height,width),dtype="uint8")
with ZipFile(source) as archive:
    layers = {}
    for name in archive.namelist():
        match = re.search(r'bathymetry_[A-Za-z]_(\d+)\.shp$',name,re.I)
        if match and '__MACOSX' not in name:
            layers[int(match[1])] = name
    print("Contours",sorted(layers), "grid",width,height)
    assert {200,1000,2000,3000,4000,5000,6000,7000,8000}.issubset(layers)
    for depth,name in sorted(layers.items()):
        if depth==0:
            continue
        polygons=[]
        with archive.open(name) as member:
            reader = shapefile.Reader(shp=member)
            for shape in reader.iterShapes():
                coordinates = np.asarray(shape.points)
                if len(coordinates)<3:
                    continue
                xy = np.column_stack(project(*coordinates.T))
                stops=list(shape.parts)+[len(xy)]
                # Shapefile rings within one feature use the even/odd rule.
                rings=[xy[a:b].tolist() for a,b in zip(stops,stops[1:]) if b-a>=3]
                polygons.append(dict(type='Polygon',coordinates=rings))
        level = round(255*np.sqrt(min(1,depth/10000)))
        rasterize(polygons,out=grid,default_value=level)
        print(depth,level,len(polygons))

# Smooth cartographic steps in map space. Longitude is periodic, latitude is clamped.
def value(lon,lat):
    x,y=project(lon,lat)
    return int(grid[int(y),int(x)])

print("North Sea, Pacific, Atlantic, Sahara", value(3,55),value(-150,20),value(-40,30),value(14,23))
assert value(3,55)<value(-150,20) and value(-40,30)>100 and value(14,23)==0
for sigma in [1.65,5.5]:
    grid_f = gaussian_filter(grid.astype('float32'),sigma,mode=('nearest','wrap'))
    grid = grid*0.33+grid_f*0.67
grid=np.rint(grid/4).clip(0,63).astype('uint8')*4
payload=struct.pack('<II',width,height)+grid.tobytes()
packed=gzip.compress(payload,compresslevel=9,mtime=0)
Path("client/terrain/depth.grid.gz").write_bytes(packed)
print("Depth grid",len(packed),hashlib.sha256(packed).hexdigest())
