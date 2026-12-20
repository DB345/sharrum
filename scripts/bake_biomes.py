"""Generate four smoothly weighted land cover fields from the world mesh.
Run at the repo root after rebuilding content. Requires NumPy and SciPy.
"""
import gzip
import json
import struct
import sys
from pathlib import Path
import numpy as np
from scipy.ndimage import gaussian_filter

content = Path(sys.argv[1]) if len(sys.argv)>1 else Path("content")
provinces = json.loads((content/"provinces.json").read_text())["provinces"]
# Scan convert the real province triangles at half scale. A sparse class index
# keeps inland interpolation from borrowing the empty ocean's cover values.
with gzip.open(content/"map_geometry.bin.gz") as geo:
    magic, version, width, height, north, south = struct.unpack("<4si4f",geo.read(24))
    assert magic==b"MGEO" and version==1
    w, h = round(width/2), round(height/2)
    classes = np.zeros((h,w),dtype=np.uint8)
    def integer():
        return struct.unpack("<I",geo.read(4))[0]
    for _ in range(integer()):
        province = provinces[integer()-1]
        label = {"forest":2, "jungle":3, "desert":4, "tundra":5}.get(province["terrain"],1)
        vertices = np.frombuffer(geo.read(integer()*8),"<f4").reshape((-1,2)) * [w/width,h/height]
        indices = np.frombuffer(geo.read(integer()*4),"<u4").reshape((-1,3))
        triangles = vertices[indices]
        lo = np.maximum(0,np.ceil(triangles.min(axis=1)-0.5)).astype(int)
        hi = np.minimum([w,h],np.floor(triangles.max(axis=1)-0.5)+1).astype(int)
        for k in np.flatnonzero((hi>lo).all(axis=1)):
            x,y = lo[k]
            r,b = hi[k]
            v0,v1,v2=triangles[k]
            xx=np.arange(x,r)+0.5
            yy=np.arange(y,b)[:,None]+0.5
            def side(p,q):
                return (xx-p[0])*(q[1]-p[1])-(yy-p[1])*(q[0]-p[0])
            a=side(v0,v1)
            c=side(v1,v2)
            d=side(v2,v0)
            inside=((a>=0)&(c>=0)&(d>=0)) | ((a<=0)&(c<=0)&(d<=0))
            classes[y:b,x:r][inside]=label

def smooth(mask):
    return gaussian_filter(mask.astype(np.float32),4.4,mode=("nearest","wrap"))

weight = np.maximum(smooth(classes>0),0.0001)
channels=[smooth(classes==i)/weight for i in range(2,6)]
data=np.rint(np.stack(channels,axis=2)*63).clip(0,63).astype(np.uint8)*4
assert all(np.count_nonzero(c>0.5)>5000 for c in channels)
payload=struct.pack("<II",w,h)+data.tobytes()
packed=gzip.compress(payload,compresslevel=9,mtime=0)
Path("client/terrain/biomes.grid.gz").write_bytes(packed)
print(w,h,len(packed),np.bincount(classes.ravel()))
