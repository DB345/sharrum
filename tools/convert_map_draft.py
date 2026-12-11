# Converts the Cartographer's map draft 2 (provinces.json + ids.png) into Sharrum's game data files.
# Realm ownership is a first pass for c. 1350 BCE; every number here is a placeholder for balancing.
import json, math, csv, sys, os

src = json.load(open('provinces.json'))
out = sys.argv[1]
os.makedirs(os.path.join(out, 'map'), exist_ok=True)
proj = src['projection']
COS = math.cos(math.radians(38))

# (key, display name, tin source, anchors [(lon, lat, reach in degrees)])
REALMS = [
    ('ahhiyawa', 'Ahhiyawa', 0, [(22.76, 37.73, 1.5), (23.3, 38.4, 1.1), (21.7, 37.0, 0.9), (25.1, 35.25, 1.4), (24.0, 37.9, 0.6)]),
    ('wilusa', 'Wilusa', 0, [(26.35, 39.9, 0.9)]),
    ('seha', 'Seha River Land', 0, [(27.9, 38.95, 0.75)]),
    ('arzawa', 'Arzawa', 0, [(27.5, 37.9, 1.1), (29.3, 38.3, 1.3), (28.3, 37.4, 0.8)]),
    ('hatti', 'Hatti', 0, [(34.6, 40.0, 1.9), (33.6, 39.0, 1.6), (35.6, 38.8, 1.5), (33.2, 37.4, 1.2),
                           (35.6, 37.3, 1.0), (31.8, 39.3, 1.2), (36.9, 39.6, 1.0), (31.2, 38.1, 0.9)]),
    ('isuwa', 'Isuwa', 0, [(39.0, 38.7, 1.1)]),
    ('mitanni', 'Mitanni', 1, [(40.0, 36.8, 1.6), (38.0, 36.8, 1.0), (37.2, 36.2, 0.9), (36.5, 36.25, 0.6), (39.0, 36.1, 0.9)]),
    ('alashiya', 'Alashiya', 0, [(33.4, 35.1, 1.1)]),
]
CAPITALS = {'ahhiyawa': 'Mycenae', 'wilusa': 'Wilusa (Troy)', 'seha': None, 'arzawa': 'Apasa (Ephesus)',
            'hatti': 'Hattusa', 'isuwa': None, 'mitanni': 'Washukanni', 'alashiya': 'Enkomi'}
CAPITAL_COORDS = {'seha': (27.9, 38.95), 'isuwa': (39.0, 38.7)}

land = [p for p in src['provinces'] if p['type'] == 'land']
by_name = {p['name']: p for p in land}

def dist(a, b, c, d):
    return math.hypot((a - c) * COS, b - d)

def owner_of(p):
    if p['lat'] > 40.95 and 32.0 < p['lon'] < 38.5:
        return 'none'  # the Kaska hills: independent tribes on Hatti's northern frontier
    best, bd = 'none', 1e9
    for key, _, _, anchors in REALMS:
        for lon, lat, reach in anchors:
            d = dist(p['lon'], p['lat'], lon, lat) / reach
            if d < 1.0 and d < bd:
                best, bd = key, d
    return best

owners = {p['id']: owner_of(p) for p in land}
capital_id = {}
for key, *_ in REALMS:
    name = CAPITALS[key]
    if name:
        capital_id[key] = by_name[name]['id']
    else:
        lon, lat = CAPITAL_COORDS[key]
        capital_id[key] = min(land, key=lambda p: dist(p['lon'], p['lat'], lon, lat))['id']
    owners[capital_id[key]] = key  # a capital always belongs to its realm

DENSITY = {'plains': 0.95, 'hills': 0.6, 'mountains': 0.25}      # farmers per km2
YIELD = {'plains': 28.0, 'hills': 37.0, 'mountains': 80.0}       # offsets the core's terrain multiplier
named = {p['id'] for p in land if not p['name'].startswith('Province ')}
capitals = set(capital_id.values())

with open(os.path.join(out, 'realms.csv'), 'w', newline='') as f:
    f.write('# Realms of the first playable slice, c. 1350 BCE (from map draft 2). Numbers are placeholders.\n')
    w = csv.writer(f)
    w.writerow(['key', 'name', 'capital_id', 'tin_source', 'granary', 'tin', 'copper', 'tax_rate', 'ration'])
    for key, name, tin, _ in REALMS:
        n = sum(1 for o in owners.values() if o == key)
        w.writerow([key, name, capital_id[key], tin, 60 * n, 20 if tin else 2 + n // 6, 5 + n, 0.2, 18])

with open(os.path.join(out, 'provinces.csv'), 'w', newline='') as f:
    f.write('# Land provinces from map draft 2. x,y = lon/lat. Unnamed provinces keep placeholder names for now.\n')
    w = csv.writer(f)
    w.writerow(['id', 'name', 'owner', 'terrain', 'x', 'y', 'farmers', 'palace_staff', 'artisans',
                'grain_yield', 'copper', 'palace', 'port'])
    for p in land:
        t = p['terrain']
        farmers = round(p['area_km2'] * DENSITY[t], -1)
        is_cap, is_city = p['id'] in capitals, p['id'] in named
        palace = 1200 if is_cap else (300 if is_city else 0)
        artisans = 500 if is_cap else (250 if is_city else round(farmers * 0.03, -1))
        copper = 14 if owners[p['id']] == 'alashiya' else (2 if t == 'mountains' and 30 < p['lon'] < 40 and p['lat'] < 39 else 0)
        w.writerow([p['id'], p['name'], owners[p['id']], t, p['lon'], p['lat'], int(farmers), palace, int(artisans),
                    YIELD[t], copper, int(is_cap or is_city), int(p.get('coastal', False))])

land_ids = {p['id'] for p in land}
edges = sorted({(min(p['id'], n), max(p['id'], n)) for p in land for n in p['neighbors'] if n in land_ids})
with open(os.path.join(out, 'adjacency.csv'), 'w', newline='') as f:
    w = csv.writer(f); w.writerow(['a', 'b']); w.writerows(edges)

# Sea zones are kept for the naval milestone; the core does not simulate them yet.
with open(os.path.join(out, 'map', 'sea_zones.csv'), 'w', newline='') as f:
    w = csv.writer(f); w.writerow(['id', 'name', 'r', 'g', 'b', 'lon', 'lat', 'neighbors'])
    for p in src['provinces']:
        if p['type'] == 'sea':
            c = p['color']
            w.writerow([p['id'], p['name'], int(c[1:3], 16), int(c[3:5], 16), int(c[5:7], 16), p['lon'], p['lat'],
                        ' '.join(map(str, p['neighbors']))])

LINKS = [('ahhiyawa', 'wilusa', 10), ('ahhiyawa', 'arzawa', 15), ('ahhiyawa', 'alashiya', 12), ('wilusa', 'seha', 6),
         ('seha', 'arzawa', 8), ('wilusa', 'hatti', 6), ('arzawa', 'hatti', 10), ('alashiya', 'hatti', 10),
         ('alashiya', 'mitanni', 8), ('hatti', 'mitanni', 15),
         ('hatti', 'isuwa', 8), ('isuwa', 'mitanni', 8)]
with open(os.path.join(out, 'trade_links.csv'), 'w', newline='') as f:
    f.write('# realm,realm,capacity (tonnes per month at full health)\n')
    w = csv.writer(f); w.writerow(['a', 'b', 'capacity']); w.writerows(LINKS)

lon0 = proj['lon0']; lon1 = lon0 + proj['width'] / proj['px_per_deg_lon']
lat1 = proj['lat1']; lat0 = lat1 - proj['height'] / proj['px_per_deg_lat']
with open(os.path.join(out, 'map', 'definition.csv'), 'w', newline='') as f:
    f.write('# land province id -> colour in provinces.png. Sea zones are listed in sea_zones.csv.\n')
    f.write(f'# bounds,{lon0:.4f},{lon1:.4f},{lat0:.4f},{lat1:.4f}\n')
    w = csv.writer(f); w.writerow(['id', 'r', 'g', 'b'])
    for p in land:
        c = p['color']; w.writerow([p['id'], int(c[1:3], 16), int(c[3:5], 16), int(c[5:7], 16)])

from collections import Counter
print('provinces', len(land), 'edges', len(edges))
print(Counter(owners.values()))
print({k: next(p['name'] for p in land if p['id'] == v) for k, v in capital_id.items()})
