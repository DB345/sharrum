"""Guard the political swatches against confusion across starting land borders.
Distances cover unshaded sRGB swatches only. Inspect the rendered proof too.
"""
import json
import math
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
source = (root / 'client/scripts/MapView.Art.cs').read_text()
colors = dict(re.findall(r'"([A-Z]{3})" => "([0-9a-f]{6})"', source))
countries = json.loads((root / 'content/countries.json').read_text())['countries']
provinces = json.loads((root / 'content/provinces.json').read_text())['provinces']
assert {c['realRef'] for c in countries} == colors.keys(), 'Review missing or obsolete country swatches'
assert tuple(colors[c] for c in ('FRA','ITA','PRT')) == ('366bc3','30995b','205990')

def oklab(swatch):
    def linear(c):
        return c / 12.92 if c <= .04045 else ((c+.055)/1.055)**2.4
    r,g,b = (linear(v/255) for v in bytes.fromhex(swatch))
    l = (.41222147*r + .53633254*g + .05144599*b)**(1/3)
    m = (.21190350*r + .68069955*g + .10739696*b)**(1/3)
    s = (.08830246*r + .28171884*g + .62997870*b)**(1/3)
    return (.21045426*l + .79361779*m - .00407205*s,
            1.97799850*l - 2.42859221*m + .45059371*s,
            .02590404*l + .78277177*m - .80867577*s)

owners = {p['id']:p['owner'] for p in provinces}
pairs = {tuple(sorted((p['owner'],owners[n]))) for p in provinces for n in p['neighbors']
         if p['owner'] != owners[n]}
distances = sorted((math.dist(oklab(colors[a]),oklab(colors[b])),a,b) for a,b in pairs)
print(len(colors),'countries,',len(pairs),'land pairs. Smallest OKLab distance',distances[0])
assert distances[0][0] >= .13, 'Review the closest land neighbors'
