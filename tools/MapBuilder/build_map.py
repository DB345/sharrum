#!/usr/bin/env python3
"""Project Meridian map builder.

Builds the world map from Natural Earth (public domain):
  * ~4,000 land provinces from admin-1 units (tiny units merged, huge units split),
  * 1999 owners, capitals, terrain, climate, elevation band and coastal flags,
  * the land adjacency graph plus short sea crossings ("straits"),
  * ~300 sea zones with adjacency and flagged chokepoints,
  * areas -> regions -> continents,
  * render geometry (triangles, outlines and border segments) for the Godot client.

Outputs (in content/):
  provinces.json, seazones.json, geography.json, countries.json (names/flags are added
  afterwards by tools/ContentForge), map_geometry.bin.gz

Usage: python3 tools/MapBuilder/build_map.py [--cache DIR] [--out content]
"""
from __future__ import annotations

import argparse
import gzip
import hashlib
import heapq
import json
import math
import os
import struct
import sys
import time
import urllib.request
from collections import Counter, defaultdict, deque

import numpy as np
import shapely
from shapely.geometry import MultiPoint, MultiPolygon, Point, Polygon, box, mapping
from shapely.ops import unary_union

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
DEG = math.pi / 180.0
KM_PER_DEG = 111.195
T0 = time.time()


def log(msg: str) -> None:
    print(f"[{time.time() - T0:7.1f}s] {msg}", flush=True)


# ----------------------------------------------------------------------------- data loading

def fetch(cfg, cache):
    os.makedirs(cache, exist_ok=True)
    for name in cfg["source"]["files"]:
        path = os.path.join(cache, name + ".geojson")
        if os.path.exists(path) and os.path.getsize(path) > 0:
            continue
        url = cfg["source"]["base_url"] + name + ".geojson"
        log(f"downloading {url}")
        tmp = path + ".part"
        with urllib.request.urlopen(url, timeout=600) as r, open(tmp, "wb") as f:
            while chunk := r.read(1 << 20):
                f.write(chunk)
        os.replace(tmp, path)


def load(cache, name):
    with open(os.path.join(cache, name + ".geojson"), encoding="utf-8") as f:
        feats = json.load(f)["features"]
    out = []
    for ft in feats:
        if ft.get("geometry") is None:
            continue
        g = shapely.geometry.shape(ft["geometry"])
        if not g.is_valid:
            g = shapely.make_valid(g)
        out.append((ft["properties"], g))
    return out


def clean_name(p):
    for key in ("name", "name_en", "gn_name", "woe_name"):
        n = p.get(key)
        if n and all(ch.isalpha() or ch in " -'.()" for ch in n):
            return n
    return (p.get("name") or "Unnamed").replace("?", "").replace("+", " ").strip()


def polys_only(g):
    """Keep only polygonal parts of a geometry."""
    if g.is_empty:
        return g
    if isinstance(g, (Polygon, MultiPolygon)):
        return g
    parts = [p for p in shapely.get_parts(g) if isinstance(p, (Polygon, MultiPolygon))]
    flat = []
    for p in parts:
        flat.extend(shapely.get_parts(p))
    return MultiPolygon(flat) if flat else Polygon()


def ea(g):
    """Lon/lat -> Lambert cylindrical equal-area (units: degrees of longitude)."""
    return shapely.transform(g, lambda c: np.column_stack([c[:, 0], np.sin(c[:, 1] * DEG) / DEG]))


def area_km2(g):
    return ea(g).area * KM_PER_DEG * KM_PER_DEG


def largest_part(g):
    parts = list(shapely.get_parts(g))
    return max(parts, key=lambda p: p.area) if parts else g


def label_point(g):
    """A point inside the largest part (avoids antimeridian and concavity problems)."""
    return largest_part(g).representative_point()


def hav_km(lon1, lat1, lon2, lat2):
    p1, p2 = lat1 * DEG, lat2 * DEG
    dl = (lon2 - lon1) * DEG
    a = math.sin((p2 - p1) / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(dl / 2) ** 2
    return 2 * 6371.0 * math.asin(min(1.0, math.sqrt(a)))


# ----------------------------------------------------------------------------- union-find

class DSU:
    def __init__(self, n):
        self.p = list(range(n))

    def find(self, x):
        while self.p[x] != x:
            self.p[x] = self.p[self.p[x]]
            x = self.p[x]
        return x

    def union(self, a, b):
        a, b = self.find(a), self.find(b)
        if a != b:
            self.p[max(a, b)] = min(a, b)


# ----------------------------------------------------------------------------- owners

def build_owner_map(cfg, admin0):
    """admin-0 code -> 1999 owner code (the sovereign's admin-0 code unless overridden)."""
    sov_main = {}
    for p, _ in admin0:
        if p["ADMIN"] == p["SOVEREIGNT"] or p["TYPE"] in ("Sovereign country",):
            sov_main.setdefault(p["SOV_A3"], p["ADM0_A3"])
    # Prefer the unit whose ADMIN equals SOVEREIGNT (e.g. US1 -> USA, not PRI).
    for p, _ in admin0:
        if p["ADMIN"] == p["SOVEREIGNT"]:
            sov_main[p["SOV_A3"]] = p["ADM0_A3"]
    owner = {}
    info = {}
    for p, _ in admin0:
        a3 = p["ADM0_A3"]
        owner[a3] = sov_main.get(p["SOV_A3"], a3)
        info[a3] = p
    for k, v in cfg["owners_1999"].items():
        if k.startswith("$"):
            continue
        owner[k] = None if v == "drop" else v
    return owner, info


# ----------------------------------------------------------------------------- provinces: merge & split

def kmeans(points, k, rng, iters=25):
    idx = rng.choice(len(points), size=k, replace=False)
    c = points[idx].copy()
    for _ in range(iters):
        d = ((points[:, None, :] - c[None, :, :]) ** 2).sum(-1)
        lab = d.argmin(1)
        for j in range(k):
            m = lab == j
            if m.any():
                c[j] = points[m].mean(0)
    return c


def sample_points(geom, n, rng):
    minx, miny, maxx, maxy = geom.bounds
    prep = shapely.prepared.prep(geom) if hasattr(shapely, "prepared") else None
    pts = []
    tries = 0
    shapely.prepare(geom)
    while len(pts) < n and tries < 200:
        xs = rng.uniform(minx, maxx, n * 4)
        ys = rng.uniform(miny, maxy, n * 4)
        ok = shapely.contains_xy(geom, xs, ys)
        pts.extend(zip(xs[ok], ys[ok]))
        tries += 1
    return np.array(pts[: max(n, 1)]) if pts else np.array([[geom.centroid.x, geom.centroid.y]])


def split_unit(geom, k, rng, samples_per_part):
    """Split a (lon/lat) polygon into k parts with Voronoi cells of k-means centres (equal-area local frame)."""
    lp = label_point(geom)
    lat0 = max(-80.0, min(80.0, lp.y))
    cx = math.cos(lat0 * DEG)
    fwd = lambda c: np.column_stack([c[:, 0] * cx, c[:, 1]])
    inv = lambda c: np.column_stack([c[:, 0] / cx, c[:, 1]])
    local = shapely.transform(geom, fwd)
    pts = sample_points(local, k * samples_per_part, rng)
    if len(pts) < k:
        return [geom]
    centres = kmeans(pts, k, rng)
    minx, miny, maxx, maxy = local.bounds
    env = box(minx - 1, miny - 1, maxx + 1, maxy + 1)
    cells = shapely.voronoi_polygons(MultiPoint([tuple(c) for c in centres]), extend_to=env)
    parts = []
    for cell in shapely.get_parts(cells):
        piece = polys_only(shapely.intersection(local, cell))
        if not piece.is_empty and piece.area > 0:
            parts.append(piece)
    parts = reattach_fragments(parts)
    return [shapely.transform(p, inv) for p in parts]


def reattach_fragments(parts):
    """Move small disconnected pieces of a part onto the neighbouring part they share most border with."""
    changed = True
    rounds = 0
    while changed and rounds < 3:
        changed = False
        rounds += 1
        for i in range(len(parts)):
            pieces = list(shapely.get_parts(parts[i]))
            if len(pieces) < 2:
                continue
            main = max(pieces, key=lambda p: p.area)
            keep = [main]
            for pc in pieces:
                if pc is main:
                    continue
                best, best_len = None, 0.0
                for j in range(len(parts)):
                    if j == i:
                        continue
                    shared = shapely.intersection(pc.boundary, parts[j].boundary).length
                    if shared > best_len:
                        best, best_len = j, shared
                if best is not None and best_len > 1e-9 and pc.area < 0.5 * main.area:
                    parts[best] = unary_union([parts[best], pc])
                    changed = True
                else:
                    keep.append(pc)
            parts[i] = MultiPolygon(keep) if len(keep) > 1 else keep[0]
    return parts


# ----------------------------------------------------------------------------- main build

def build(cfg, cache, out_dir):
    pc = cfg["provinces"]
    rng = np.random.default_rng(pc["seed"])
    admin1 = load(cache, "ne_10m_admin_1_states_provinces")
    admin0 = load(cache, "ne_10m_admin_0_countries")
    places = load(cache, "ne_10m_populated_places_simple")
    georeg = load(cache, "ne_10m_geography_regions_polys")
    marine = load(cache, "ne_10m_geography_marine_polys")
    land50 = load(cache, "ne_50m_land")
    log(f"loaded {len(admin1)} admin-1 units")

    owner_of, a0info = build_owner_map(cfg, admin0)
    overrides = {k: v for k, v in cfg["province_owner_overrides"].items() if not k.startswith("$")}

    # --- units
    units = []
    for p, g in admin1:
        a3 = p["adm0_a3"]
        own = overrides.get(p["name"], owner_of.get(a3, a3))
        if own is None:
            continue
        g = polys_only(g)
        if g.is_empty:
            continue
        g = shapely.set_precision(g, pc["precision_grid_deg"])
        g = polys_only(shapely.make_valid(g)) if not g.is_valid else g
        if g.is_empty:
            continue
        units.append({
            "name": clean_name(p),
            "type": p.get("type_en") or "",
            "region": p.get("region") or "",
            "adm0": a3, "owner": own, "geom": g,
        })
    log(f"{len(units)} units after 1999 owner mapping")

    geoms = [u["geom"] for u in units]
    tree = shapely.STRtree(geoms)
    for u in units:
        u["area"] = area_km2(u["geom"])
        lp = label_point(u["geom"])
        u["lon"], u["lat"] = lp.x, lp.y

    # population from populated places
    pop = np.zeros(len(units))
    pts = [Point(p["longitude"], p["latitude"]) for p, _ in places]
    pidx, uidx = tree.query(pts, predicate="within")
    for a, b in zip(pidx, uidx):
        pop[b] += max(0, places[a][0]["pop_max"] or 0)
    for i, u in enumerate(units):
        u["pop"] = float(pop[i])

    # desert/tundra share (for "empty land" weighting)
    empty_polys = [g for p, g in georeg if p["FEATURECLA"] in ("Desert", "Tundra")]
    empty_union = unary_union(empty_polys)
    shapely.prepare(empty_union)
    for u in units:
        frac = 0.0
        if shapely.intersects(empty_union, u["geom"]):
            frac = area_km2(shapely.intersection(u["geom"], empty_union)) / max(u["area"], 1e-9)
        if abs(u["lat"]) > 60:
            frac = max(frac, min(1.0, (abs(u["lat"]) - 60) / 8))
        f = 1.0 - frac * (1.0 - pc["empty_land_factor"])
        density = u["pop"] / max(u["area"], 1.0)
        fd = pc["density_floor"] + (1.0 - pc["density_floor"]) * min(1.0, density / pc["density_reference_per_km2"])
        u["weight"] = u["area"] * min(f, fd) + u["pop"] * pc["pop_weight_km2_per_person"]

    # unit adjacency (touching, or nearby islands of the same owner)
    a_idx, b_idx = tree.query(geoms, predicate="dwithin", distance=pc["island_merge_distance_deg"])
    near = defaultdict(set)
    touch = defaultdict(set)
    for a, b in zip(a_idx, b_idx):
        if a == b or units[a]["owner"] != units[b]["owner"]:
            continue
        near[a].add(b)
    ta, tb = tree.query(geoms, predicate="dwithin", distance=1e-3)
    for a, b in zip(ta, tb):
        if a != b and units[a]["owner"] == units[b]["owner"]:
            touch[a].add(b)

    def simulate(W):
        dsu = DSU(len(units))
        w = {i: units[i]["weight"] for i in range(len(units))}
        heap = [(w[i], i) for i in range(len(units)) if w[i] < W * pc["merge_fraction"]]
        heapq.heapify(heap)
        while heap:
            wi, i = heapq.heappop(heap)
            r = dsu.find(i)
            if r != i or wi != w.get(i) or w[i] >= W * pc["merge_fraction"]:
                continue
            # neighbours of the group
            members = groups.get(i, [i])
            cand = set()
            for m in members:
                cand |= {dsu.find(x) for x in (touch[m] or near[m])}
            cand.discard(i)
            best = None
            for c in cand:
                if w[c] + w[i] > W * pc["max_merge_fraction"]:
                    continue
                same_region = units[c]["region"] == units[i]["region"]
                key = (0 if same_region else 1, w[c], c)
                if best is None or key < best[0]:
                    best = (key, c)
            if best is None:
                continue
            c = best[1]
            root = min(c, i)
            other = max(c, i)
            dsu.union(root, other)
            w[root] = w[c] + w[i]
            groups[root] = groups.pop(root, [root]) + groups.pop(other, [other])
            w.pop(other, None)
            if w[root] < W * pc["merge_fraction"]:
                heapq.heappush(heap, (w[root], root))
        count = 0
        for r, wr in w.items():
            count += max(1, int(round(wr / W)))
        return dsu, w, count

    # binary search the target weight per province
    lo, hi = 1000.0, 200000.0
    best = None
    for _ in range(30):
        W = math.sqrt(lo * hi)
        groups = {}
        dsu, w, count = simulate(W)
        best = (W, dsu, w, count, groups)
        if abs(count - pc["target_count"]) <= 15:
            break
        if count > pc["target_count"]:
            lo = W
        else:
            hi = W
    W, dsu, w, count, groups = best
    log(f"target weight {W:.0f}: about {count} provinces")

    # materialise merged groups
    members = defaultdict(list)
    for i in range(len(units)):
        members[dsu.find(i)].append(i)
    provinces = []
    for root in sorted(members):
        ms = sorted(members[root], key=lambda i: -units[i]["pop"])
        g = units[ms[0]]["geom"] if len(ms) == 1 else polys_only(unary_union([units[i]["geom"] for i in ms]))
        lead = units[ms[0]]
        regions = Counter(units[i]["region"] for i in ms)
        name = lead["name"]
        if len(ms) >= 4 and regions.most_common(1)[0][0] and regions.most_common(1)[0][1] == len(ms):
            name = regions.most_common(1)[0][0]
        k = max(1, int(round(w[root] / W)))
        base = {"name": name, "type": lead["type"], "owner": lead["owner"], "adm0": lead["adm0"],
                "pop": sum(units[i]["pop"] for i in ms), "members": [units[i]["name"] for i in ms]}
        if k == 1:
            provinces.append({**base, "geom": g})
        else:
            parts = split_unit(g, k, rng, pc["kmeans_samples_per_part"])
            for part in parts:
                provinces.append({**base, "geom": part, "split_of": name, "split_n": len(parts)})
    log(f"{len(provinces)} provinces after merge/split")

    # names for split parts: the largest city inside, else compass direction from the parent's centre
    city_pts = [(p["pop_max"] or 0, p["name"], Point(p["longitude"], p["latitude"])) for p, _ in places
                if p.get("name") and p["featurecla"] in ("Populated place", "Admin-1 capital", "Admin-0 capital", "Admin-1 region capital")]
    city_tree = shapely.STRtree([c[2] for c in city_pts])
    by_parent = defaultdict(list)
    for p in provinces:
        if "split_of" in p:
            by_parent[(p["owner"], p["split_of"])].append(p)
    for (_, nm), ps in by_parent.items():
        cx = np.mean([label_point(p["geom"]).x for p in ps])
        cy = np.mean([label_point(p["geom"]).y for p in ps])
        used = Counter()
        taken = set()
        for p in sorted(ps, key=lambda q: -q["geom"].area):
            hits = city_tree.query(p["geom"], predicate="contains")
            cities = sorted((city_pts[h] for h in hits), key=lambda c: (-c[0], c[1]))
            for popc, cname, _ in cities:
                if cname not in taken and cname != nm and all(ch.isalpha() or ch in " -'." for ch in cname):
                    p["city_name"] = cname
                    taken.add(cname)
                    break
        for p in ps:
            if "city_name" in p:
                p["name"] = p.pop("city_name")
                continue
            lp = label_point(p["geom"])
            dx, dy = (lp.x - cx) * math.cos(cy * DEG), lp.y - cy
            if math.hypot(dx, dy) < 0.15 * math.sqrt(max(1e-9, sum(q["geom"].area for q in ps) / len(ps))):
                d = "Central"
            else:
                ang = math.degrees(math.atan2(dy, dx)) % 360
                d = ["East", "Northeast", "North", "Northwest", "West", "Southwest", "South", "Southeast"][int(((ang + 22.5) % 360) // 45)]
            used[d] += 1
            p["name"] = f"{d} {nm}" if used[d] == 1 else f"{d} {nm} {used[d]}"
        # make numbering unambiguous: first duplicate gets "1"
        dup = Counter(p["name"].rsplit(" ", 1)[0] if p["name"].split()[-1].isdigit() else None for p in ps)
        for p in ps:
            if p["name"] in {k for k, v in dup.items() if k}:
                p["name"] = p["name"] + " 1"

    # unique names within each owner, and never a real country's name
    seen_names = Counter()
    for p in sorted(provinces, key=lambda q: (q["owner"], -q["pop"], q["name"])):
        p["name"] = safe_name(p["name"], p["type"] or "Province")
        seen_names[(p["owner"], p["name"])] += 1
        k = seen_names[(p["owner"], p["name"])]
        if k > 1:
            p["name"] = f"{p['name']} {roman(k)}"

    # fill small lake holes that no other province occupies (they render as specks of sea)
    all_geoms = [p["geom"] for p in provinces]
    htree = shapely.STRtree(all_geoms)
    filled = 0
    for i, p in enumerate(provinces):
        polys = []
        changed = False
        for poly in shapely.get_parts(p["geom"]):
            keep = []
            for ring in poly.interiors:
                hole = Polygon(ring)
                if area_km2(hole) < pc["fill_lake_km2"]:
                    rp = hole.representative_point()
                    others = [j for j in htree.query(rp, predicate="intersects") if j != i]
                    if not others:
                        changed = True
                        filled += 1
                        continue
                keep.append(ring)
            polys.append(Polygon(poly.exterior, keep))
        if changed:
            p["geom"] = MultiPolygon(polys) if len(polys) > 1 else polys[0]
    log(f"filled {filled} small lake holes")

    # coverage simplification (shared borders stay shared)
    gs = [shapely.set_precision(p["geom"], pc["precision_grid_deg"]) for p in provinces]
    gs = [polys_only(g if g.is_valid else shapely.make_valid(g)) for g in gs]
    simp = shapely.coverage_simplify(np.array(gs, dtype=object), pc["simplify_tolerance_deg"], simplify_boundary=True)
    for p, g, s in zip(provinces, gs, simp):
        s = polys_only(s if s.is_valid else shapely.make_valid(s))
        if s.is_empty or s.area < 0.05 * g.area:
            s = g
        p["geom_full"] = g
        p["geom"] = s
    log("simplified coverage")

    # stable IDs: sorted by owner, then north->south, west->east
    for p in provinces:
        lp = label_point(p["geom_full"])
        p["lon"], p["lat"] = round(lp.x, 4), round(lp.y, 4)
        p["area"] = area_km2(p["geom_full"])
    provinces.sort(key=lambda p: (p["owner"], -round(p["lat"], 1), p["lon"], p["name"]))
    for i, p in enumerate(provinces, 1):
        p["id"] = i

    # ----------------------------------------------------------------- adjacency
    full = [p["geom_full"] for p in provinces]
    ptree = shapely.STRtree(full)
    a_idx, b_idx = ptree.query(full, predicate="dwithin", distance=2e-3)
    adj = defaultdict(set)
    for a, b in zip(a_idx, b_idx):
        if a != b:
            adj[a].add(b)
            adj[b].add(a)
    # straits: short water crossings between non-adjacent provinces
    s_a, s_b = ptree.query(full, predicate="dwithin", distance=pc["strait_distance_deg"])
    cand = defaultdict(list)
    for a, b in zip(s_a, s_b):
        if a < b and b not in adj[a]:
            d = shapely.distance(full[a], full[b])
            cand[a].append((d, b))
            cand[b].append((d, a))
    straits = set()
    for a, lst in cand.items():
        for d, b in sorted(lst)[: pc["strait_max_per_province"]]:
            straits.add((min(a, b), max(a, b)))
    log(f"land adjacency: {sum(len(v) for v in adj.values()) // 2} pairs, {len(straits)} straits")

    # ----------------------------------------------------------------- sea zones
    sea = build_sea(cfg, land50, marine, provinces)
    log(f"{len(sea['zones'])} sea zones")

    # a strait must cross water: both ends coastal and the shortest connecting line mostly off land
    land_union = unary_union(full)
    shapely.prepare(land_union)
    kept = set()
    for a, b in straits:
        if not sea["province_sea"].get(provinces[a]["id"]) or not sea["province_sea"].get(provinces[b]["id"]):
            continue
        line = shapely.shortest_line(full[a], full[b])
        if line.length == 0 or shapely.intersection(line, land_union).length < 0.5 * line.length:
            kept.add((a, b))
    log(f"straits over water: {len(kept)} of {len(straits)}")
    straits = kept

    # ----------------------------------------------------------------- terrain/climate/elevation
    capitals = find_capitals(cfg, places, provinces, ptree)
    classify(cfg, provinces, georeg, places, ptree, capitals)

    # ----------------------------------------------------------------- areas, regions, continents
    country_graph = defaultdict(set)
    for a, ns in adj.items():
        for b in ns:
            if provinces[a]["owner"] == provinces[b]["owner"]:
                country_graph[a].add(b)
    for a, b in straits:
        if provinces[a]["owner"] == provinces[b]["owner"]:
            country_graph[a].add(b)
            country_graph[b].add(a)
    geo = build_areas_regions(cfg, provinces, country_graph, a0info, rng)
    log(f"{len(geo['areas'])} areas, {len(geo['regions'])} regions, {len(geo['continents'])} continents")

    # ----------------------------------------------------------------- write
    write_outputs(cfg, out_dir, provinces, adj, straits, sea, geo, capitals, a0info)


# ----------------------------------------------------------------------------- sea zones

def build_sea(cfg, land50, marine, provinces):
    sc = cfg["sea"]
    cell = sc["cell_deg"]
    nx = int(round(360 / cell))
    lat_min, lat_max = sc["lat_min"], sc["lat_max"]
    ny = int(round((lat_max - lat_min) / cell))
    lons = -180 + (np.arange(nx) + 0.5) * cell
    lats = lat_max - (np.arange(ny) + 0.5) * cell
    LON, LAT = np.meshgrid(lons, lats)
    land = unary_union([g for _, g in land50] + [p["geom_full"] for p in provinces])
    shapely.prepare(land)
    is_land = shapely.contains_xy(land, LON.ravel(), LAT.ravel()).reshape(ny, nx)
    ocean = ~is_land
    # carve chokepoint links (canals and straits too narrow for the raster) as water
    for ch in cfg["chokepoints"]:
        for (p1, p2) in ch["links"]:
            steps = int(max(abs(p2[0] - p1[0]), abs(p2[1] - p1[1])) / (cell / 3)) + 1
            for t in np.linspace(0.0, 1.0, steps + 1):
                lon = p1[0] + (p2[0] - p1[0]) * t
                lat = p1[1] + (p2[1] - p1[1]) * t
                cx, cy = int((lon + 180) / cell) % nx, int((lat_max - lat) / cell)
                if 0 <= cy < ny:
                    ocean[cy, cx] = True
    log(f"sea raster {nx}x{ny}, {ocean.sum()} ocean cells")

    def neighbours(y, x):
        if y > 0:
            yield y - 1, x
        if y < ny - 1:
            yield y + 1, x
        yield y, (x - 1) % nx
        yield y, (x + 1) % nx

    # connected components
    comp = -np.ones((ny, nx), dtype=np.int32)
    sizes = []
    for y0 in range(ny):
        for x0 in range(nx):
            if not ocean[y0, x0] or comp[y0, x0] >= 0:
                continue
            cid = len(sizes)
            q = deque([(y0, x0)])
            comp[y0, x0] = cid
            n = 0
            while q:
                y, x = q.popleft()
                n += 1
                for yy, xx in neighbours(y, x):
                    if ocean[yy, xx] and comp[yy, xx] < 0:
                        comp[yy, xx] = cid
                        q.append((yy, xx))
            sizes.append(n)
    valid_comp = {c for c, n in enumerate(sizes) if n >= sc["min_component_cells"]}
    # small water bodies that a chokepoint needs (e.g. the Sea of Marmara) are kept too
    def raw_cell(lon, lat, radius=6):
        x0, y0 = int((lon + 180) / cell), int((lat_max - lat) / cell)
        for r in range(radius + 1):
            for y in range(y0 - r, y0 + r + 1):
                for x in range(x0 - r, x0 + r + 1):
                    if 0 <= y < ny and ocean[y, x % nx]:
                        return y, x % nx
        return None
    for ch in cfg["chokepoints"]:
        for pt in [ch["point"]] + [q for link in ch["links"] for q in link]:
            rc_ = raw_cell(*pt)
            if rc_ is not None:
                valid_comp.add(int(comp[rc_]))
    usable = ocean & np.isin(comp, list(valid_comp))

    # distance to land in km (multi-source BFS approximation)
    dist = np.full((ny, nx), np.inf)
    q = deque()
    for y in range(ny):
        for x in range(nx):
            if usable[y, x] and any(not ocean[yy, xx] for yy, xx in neighbours(y, x)):
                dist[y, x] = 0
                q.append((y, x))
    while q:
        y, x = q.popleft()
        for yy, xx in neighbours(y, x):
            if usable[yy, xx] and dist[yy, xx] == np.inf:
                step = cell * KM_PER_DEG * (1 if yy != y else math.cos(lats[y] * DEG))
                dist[yy, xx] = dist[y, x] + max(step, 1)
                q.append((yy, xx))
    dist[np.isinf(dist) & usable] = 0

    def to_cell(lon, lat, radius=6):
        x0 = int((lon + 180) / cell)
        y0 = int((lat_max - lat) / cell)
        best = None
        for r in range(radius + 1):
            for y in range(y0 - r, y0 + r + 1):
                for x in range(x0 - r, x0 + r + 1):
                    if 0 <= y < ny and usable[y, x % nx]:
                        d = (y - y0) ** 2 + (x - x0) ** 2
                        if best is None or d < best[0]:
                            best = (d, y, x % nx)
            if best:
                return best[1], best[2]
        return None

    chokes = cfg["chokepoints"]
    forced = []
    for c in chokes:
        cellp = to_cell(*c["point"])
        if cellp is None:
            for (p1, p2) in c["links"]:
                for pt in (p1, p2):
                    cc = to_cell(*pt)
                    if cc:
                        forced.append(cc)
        else:
            forced.append(cellp)
    for c in chokes:
        for (p1, p2) in c["links"]:
            for pt in (p1, p2):
                if to_cell(*pt) is None:
                    raise SystemExit(f"chokepoint {c['id']}: link point {pt} is not near any sea cell")

    order = np.argwhere(usable)
    rs = np.random.default_rng(cfg["provinces"]["seed"] + 7)
    order = order[rs.permutation(len(order))]

    def place_seeds(scale):
        seeds = list(dict.fromkeys(forced))
        grid = defaultdict(list)
        bucket = 4.0  # degrees
        def key(lon, lat):
            return int((lon + 180) // bucket), int((lat + 90) // bucket)
        def spacing(y, x):
            t = min(1.0, dist[y, x] / sc["open_distance_km"])
            return scale * (sc["coast_spacing_km"] + t * (sc["open_spacing_km"] - sc["coast_spacing_km"]))
        def ok(y, x, extra=None):
            lon, lat = lons[x], lats[y]
            s = spacing(y, x)
            rdeg = s / KM_PER_DEG / max(0.15, math.cos(lat * DEG)) + bucket
            kx, ky = key(lon, lat)
            span = int(rdeg // bucket) + 1
            for dx in range(-span, span + 1):
                for dy in range(-2 - int(s / KM_PER_DEG // bucket), 3 + int(s / KM_PER_DEG // bucket)):
                    for (yy, xx) in grid.get(((kx + dx) % int(360 / bucket), ky + dy), ()):
                        if hav_km(lon, lat, lons[xx], lats[yy]) < 0.5 * (s + spacing(yy, xx)):
                            return False
            return True
        for (y, x) in seeds:
            grid[key(lons[x], lats[y])].append((y, x))
        for y, x in order:
            if ok(y, x):
                seeds.append((y, x))
                grid[key(lons[x], lats[y])].append((y, x))
        # every usable component needs a seed
        have = {comp[y, x] for y, x in seeds}
        for c in sorted(valid_comp - have):
            ys, xs = np.nonzero(comp == c)
            mid = len(ys) // 2
            seeds.append((ys[mid], xs[mid]))
        return seeds

    lo, hi = 0.4, 2.5
    for _ in range(20):
        s = math.sqrt(lo * hi)
        seeds = place_seeds(s)
        if sc["min_count"] <= len(seeds) <= sc["max_count"] and abs(len(seeds) - sc["target_count"]) <= 12:
            break
        if len(seeds) > sc["target_count"]:
            lo = s
        else:
            hi = s
    log(f"sea seeds: {len(seeds)} (scale {s:.2f})")

    # Dijkstra assignment
    zone = -np.ones((ny, nx), dtype=np.int32)
    best = np.full((ny, nx), np.inf)
    heap = []
    for i, (y, x) in enumerate(seeds):
        best[y, x] = 0
        heapq.heappush(heap, (0.0, i, y, x))
    while heap:
        d, i, y, x = heapq.heappop(heap)
        if zone[y, x] >= 0:
            continue
        zone[y, x] = i
        for yy, xx in neighbours(y, x):
            if usable[yy, xx] and zone[yy, xx] < 0:
                step = cell * KM_PER_DEG * (1 if yy != y else math.cos(lats[y] * DEG))
                nd = d + max(step, 1)
                if nd < best[yy, xx]:
                    best[yy, xx] = nd
                    heapq.heappush(heap, (nd, i, yy, xx))

    # zone adjacency
    zadj = defaultdict(set)
    for y in range(ny):
        for x in range(nx):
            a = zone[y, x]
            if a < 0:
                continue
            for yy, xx in ((y + 1, x), (y, (x + 1) % nx)):
                if yy < ny:
                    b = zone[yy, xx]
                    if b >= 0 and b != a:
                        zadj[a].add(b)
                        zadj[b].add(a)

    # polygons from row runs
    boxes = defaultdict(list)
    for y in range(ny):
        row = zone[y]
        x = 0
        while x < nx:
            z = row[x]
            if z < 0:
                x += 1
                continue
            x1 = x
            while x1 + 1 < nx and row[x1 + 1] == z:
                x1 += 1
            boxes[z].append(box(-180 + x * cell, lat_max - (y + 1) * cell, -180 + (x1 + 1) * cell, lat_max - y * cell))
            x = x1 + 1
    zone_geom = {}
    for z, bl in boxes.items():
        g = unary_union(bl).simplify(sc["simplify_tolerance_deg"] / 4, preserve_topology=True)
        zone_geom[z] = polys_only(g)

    # names from marine polygons
    mar = [(p, g) for p, g in marine if p.get("name")]
    mar_geoms = [g for _, g in mar]
    mtree = shapely.STRtree(mar_geoms)
    names = []
    for i, (y, x) in enumerate(seeds):
        pt = Point(lons[x], lats[y])
        hits = mtree.query(pt, predicate="intersects")
        if len(hits):
            j = min(hits, key=lambda h: mar_geoms[h].area)
            names.append(mar[j][0]["name"])
        else:
            j = mtree.nearest(pt)
            d = shapely.distance(pt, mar_geoms[j]) if j is not None else 99
            names.append(mar[j][0]["name"] if d < 3 else "Open Waters")
    # order zones by (lat desc, lon) for stable ids
    zone_order = sorted(range(len(seeds)), key=lambda i: (-round(lats[seeds[i][0]], 1), lons[seeds[i][1]]))
    zid = {z: k + 1 for k, z in enumerate(zone_order)}
    cnt = Counter(names)
    seen = Counter()
    zone_names = {}
    for z in zone_order:
        nm = names[z]
        if cnt[nm] > 1:
            seen[nm] += 1
            nm = f"{nm} {roman(seen[nm])}"
        zone_names[z] = safe_name(nm, "Waters")

    # chokepoints and canal/strait links
    choke_out = []
    zone_choke = {}
    for c in chokes:
        zs = set()
        links = []
        cp = to_cell(*c["point"], radius=2)
        if cp is not None:
            zs.add(zone[cp])
        for (p1, p2) in c["links"]:
            c1, c2 = to_cell(*p1), to_cell(*p2)
            z1, z2 = zone[c1], zone[c2]
            zs |= {z1, z2}
            if z1 != z2:
                links.append((z1, z2))
                zadj[z1].add(z2)
                zadj[z2].add(z1)
        # Joins between zones the raster does not connect (e.g. a canal whose ends fall in one zone).
        for (p1, p2) in c.get("zone_links", []):
            c1, c2 = to_cell(*p1), to_cell(*p2)
            z1, z2 = zone[c1], zone[c2]
            if z1 != z2:
                links.append((z1, z2))
                zadj[z1].add(z2)
                zadj[z2].add(z1)
        lon, lat = c["point"]
        ctrl = []
        pt = Point(lon, lat)
        dists = sorted((shapely.distance(pt, p["geom_full"]), p["id"]) for p in provinces
                       if abs(p["lat"] - lat) < 6 and abs(((p["lon"] - lon + 180) % 360) - 180) < 8)
        for d, pid in dists[:3]:
            if d < 1.0 and (not ctrl or d < 0.6):
                ctrl.append(pid)
        choke_out.append({
            "id": c["id"], "name": c["name"], "canal": bool(c.get("canal", False)),
            "seaZones": sorted(zid[z] for z in zs), "links": sorted([sorted([zid[a], zid[b]]) for a, b in links]),
            "controllingProvinces": sorted(ctrl[:2]),
        })
        for z in zs:
            zone_choke.setdefault(z, c["id"])

    # province <-> sea adjacency from coast segments
    sc_cells = sc["coast_search_cells"]
    prov_sea = defaultdict(set)
    seg_owner = segment_index(provinces)
    for (k, owners) in seg_owner.items():
        if len(owners) != 1:
            continue
        (x1, y1), (x2, y2) = k
        mx, my = (x1 + x2) / 2, (y1 + y2) / 2
        if not (lat_min < my < lat_max):
            continue
        cx = int((mx + 180) / cell)
        cy = int((lat_max - my) / cell)
        found = None
        for r in range(sc_cells + 1):
            for yy in range(cy - r, cy + r + 1):
                for xx in range(cx - r, cx + r + 1):
                    if 0 <= yy < ny and zone[yy, xx % nx] >= 0:
                        found = zone[yy, xx % nx]
                        break
                if found is not None:
                    break
            if found is not None:
                break
        if found is not None:
            prov_sea[next(iter(owners))].add(found)

    zones = []
    for z in zone_order:
        y, x = seeds[z]
        g = zone_geom.get(z, Polygon())
        lp = label_point(g) if not g.is_empty else Point(lons[x], lats[y])
        zones.append({
            "id": zid[z], "name": zone_names[z],
            "lon": round(float(lp.x), 3), "lat": round(float(lp.y), 3),
            "areaKm2": round(area_km2(g)) if not g.is_empty else 0,
            "neighbors": sorted(zid[b] for b in zadj[z]),
            "chokepoint": zone_choke.get(z),
            "geom": g,
        })
    prov_sea_out = {pid: sorted(zid[z] for z in zs) for pid, zs in prov_sea.items()}
    return {"zones": zones, "chokepoints": choke_out, "province_sea": prov_sea_out}


FORBIDDEN = set()


def norm(n):
    return "".join(ch for ch in n.lower() if ch.isalpha())


def safe_name(name, suffix):
    """Real geographic names are fine for provinces/regions/seas, but none may equal a real country's name."""
    if norm(name) in FORBIDDEN:
        name = f"{name} {suffix}"
        if norm(name) in FORBIDDEN:
            name = f"{name} Province"
    return name


def roman(n):
    vals = [(10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")]
    out = ""
    for v, s in vals:
        while n >= v:
            out += s
            n -= v
    return out


def ring_coords(g):
    for poly in shapely.get_parts(g):
        yield list(poly.exterior.coords)
        for r in poly.interiors:
            yield list(r.coords)


def seg_key(a, b):
    a = (round(a[0], 5), round(a[1], 5))
    b = (round(b[0], 5), round(b[1], 5))
    return (a, b) if a <= b else (b, a)


_SEG_CACHE = {}


def segment_index(provinces):
    """Map each boundary segment to the provinces it borders. Segments that should be shared but whose
    vertices do not match exactly (after splitting/simplification) are matched to the province that lies
    right next to them, so they are not mistaken for coastline."""
    key = id(provinces)
    if key in _SEG_CACHE:
        return _SEG_CACHE[key]
    idx = defaultdict(set)
    for p in provinces:
        for ring in ring_coords(p["geom"]):
            for a, b in zip(ring, ring[1:]):
                if a != b:
                    idx[seg_key(a, b)].add(p["id"])
    geoms = [p["geom"] for p in provinces]
    tree = shapely.STRtree(geoms)
    lonely = [k for k, v in idx.items() if len(v) == 1]
    mids = [Point((k[0][0] + k[1][0]) / 2, (k[0][1] + k[1][1]) / 2) for k in lonely]
    if mids:
        qa, qb = tree.query(mids, predicate="dwithin", distance=2e-3)
        fixed = 0
        for a, b in zip(qa, qb):
            other = provinces[b]["id"]
            owners = idx[lonely[a]]
            if other not in owners and len(owners) == 1:
                owners.add(other)
                fixed += 1
        log(f"matched {fixed} of {len(lonely)} unshared border segments to a neighbour")
    _SEG_CACHE[key] = idx
    return idx


# ----------------------------------------------------------------------------- capitals & terrain

def find_capitals(cfg, places, provinces, ptree):
    owners = sorted({p["owner"] for p in provinces})
    caps = {}
    cap_pts = {}
    for p, g in places:
        if p["featurecla"] == "Admin-0 capital":
            cap_pts.setdefault(p["adm0_a3"], (p["longitude"], p["latitude"]))
    owner_of_adm0 = {}
    for p in provinces:
        owner_of_adm0.setdefault(p["adm0"], p["owner"])
    for k, v in cfg["capital_overrides"].items():
        if not k.startswith("$"):
            cap_pts[k] = tuple(v)
    geoms = [p["geom_full"] for p in provinces]
    for o in owners:
        own = [p for p in provinces if p["owner"] == o]
        pt = cap_pts.get(o)
        pid = None
        if pt:
            P = Point(*pt)
            hits = [i for i in ptree.query(P, predicate="intersects") if provinces[i]["owner"] == o]
            if hits:
                pid = provinces[hits[0]]["id"]
            else:
                d = min(own, key=lambda q: shapely.distance(P, q["geom_full"]))
                if shapely.distance(P, d["geom_full"]) < 1.0:
                    pid = d["id"]
        if pid is None:
            pid = max(own, key=lambda q: (q["pop"], -q["id"]))["id"]
        caps[o] = pid
    return caps


def classify(cfg, provinces, georeg, places, ptree, capitals):
    pc = cfg["provinces"]
    by_cls = defaultdict(list)
    for p, g in georeg:
        by_cls[p["FEATURECLA"]].append(polys_only(g))
    unions = {}
    for cls in ("Range/mtn", "Desert", "Tundra", "Plateau", "Wetlands", "Delta", "Foothills"):
        u = unary_union(by_cls.get(cls, [])) if by_cls.get(cls) else Polygon()
        shapely.prepare(u)
        unions[cls] = u

    def frac(cls, p):
        u = unions[cls]
        if u.is_empty or not shapely.intersects(u, p["geom_full"]):
            return 0.0
        return area_km2(shapely.intersection(p["geom_full"], u)) / max(p["area"], 1e-9)

    big_city = set()
    pts = []
    for p, g in places:
        if (p["pop_max"] or 0) >= pc["urban_city_population"]:
            pts.append(Point(p["longitude"], p["latitude"]))
    if pts:
        a, b = ptree.query(pts, predicate="within")
        for i in b:
            big_city.add(provinces[i]["id"])
    cap_ids = set(capitals.values())

    for p in provinces:
        lat = abs(p["lat"])
        h = int(hashlib.sha1(f"{p['id']}:{p['name']}".encode()).hexdigest()[:8], 16) / 0xFFFFFFFF
        mtn, des, tun = frac("Range/mtn", p), frac("Desert", p), frac("Tundra", p)
        pla, wet = frac("Plateau", p), frac("Wetlands", p) + frac("Delta", p)
        foot = frac("Foothills", p)
        if p["id"] in cap_ids or (p["id"] in big_city and p["area"] <= pc["urban_max_area_km2"]):
            terrain = "urban"
        elif mtn >= 0.45:
            terrain = "mountains"
        elif des >= 0.4:
            terrain = "desert"
        elif tun >= 0.3 or lat >= 66:
            terrain = "tundra"
        elif wet >= 0.3:
            terrain = "marsh"
        elif mtn >= 0.15 or pla >= 0.5 or foot >= 0.3:
            terrain = "hills"
        elif lat < 15:
            terrain = "jungle" if h < 0.75 else "plains"
        elif lat < 23.5:
            terrain = "jungle" if h < 0.35 else "plains"
        elif lat >= 52:
            terrain = "forest" if h < 0.7 else "plains"
        elif lat >= 40:
            terrain = "forest" if h < 0.4 else "plains"
        else:
            terrain = "plains" if h < 0.7 else "forest"
        p["terrain"] = terrain
        if mtn >= 0.45:
            elev = "highland"
        elif mtn >= 0.15 or pla >= 0.4 or terrain == "hills":
            elev = "upland"
        else:
            elev = "lowland"
        p["elevation"] = elev
        if lat >= 66 or terrain == "tundra":
            climate = "polar"
        elif des >= 0.4 or terrain == "desert":
            climate = "arid"
        elif lat < 23.5:
            climate = "tropical"
        elif lat < 35:
            climate = "subtropical"
        elif lat < 55:
            climate = "temperate"
        else:
            climate = "boreal"
        p["climate"] = climate


# ----------------------------------------------------------------------------- areas & regions

def build_areas_regions(cfg, provinces, graph, a0info, rng):
    ac, rc = cfg["areas"], cfg["regions"]
    by_owner = defaultdict(list)
    for i, p in enumerate(provinces):
        by_owner[p["owner"]].append(i)

    areas = []  # list of lists of province indices
    for owner in sorted(by_owner):
        idxs = by_owner[owner]
        if len(idxs) <= ac["max_size"]:
            areas.append(sorted(idxs))
            continue
        # connect components (islands) to their nearest same-owner province
        g = {i: set(j for j in graph[i] if provinces[j]["owner"] == owner) for i in idxs}
        comps = components(idxs, g)
        while len(comps) > 1:
            comps.sort(key=len)
            small = comps[0]
            rest = [j for c in comps[1:] for j in c]
            best = None
            for i in small:
                for j in rest:
                    d = (provinces[i]["lon"] - provinces[j]["lon"]) ** 2 + (provinces[i]["lat"] - provinces[j]["lat"]) ** 2
                    if best is None or d < best[0]:
                        best = (d, i, j)
            _, i, j = best
            g[i].add(j)
            g[j].add(i)
            comps = components(idxs, g)
        unassigned = set(idxs)
        owner_areas = []
        target = ac["target_size"]
        while unassigned:
            # start from the unassigned province with the fewest unassigned neighbours (an edge), lowest id
            start = min(unassigned, key=lambda i: (len(g[i] & unassigned), provinces[i]["lat"] * -1, provinces[i]["lon"]))
            area = [start]
            unassigned.discard(start)
            frontier = set(g[start] & unassigned)
            while len(area) < target and frontier:
                # pick the frontier province closest to the area's centre
                cx = np.mean([provinces[i]["lon"] for i in area])
                cy = np.mean([provinces[i]["lat"] for i in area])
                nxt = min(frontier, key=lambda i: ((provinces[i]["lon"] - cx) * math.cos(cy * DEG)) ** 2 + (provinces[i]["lat"] - cy) ** 2 + i * 1e-9)
                area.append(nxt)
                unassigned.discard(nxt)
                frontier.discard(nxt)
                frontier |= g[nxt] & unassigned
            owner_areas.append(area)
        # merge areas that are too small into a neighbouring area
        changed = True
        while changed:
            changed = False
            owner_areas.sort(key=len)
            for a in owner_areas:
                if len(a) >= ac["min_size"]:
                    continue
                aset = set(a)
                neigh = [b for b in owner_areas if b is not a and any(j in aset for i in b for j in g[i])]
                neigh = [b for b in neigh if len(b) + len(a) <= ac["max_size"]]
                if neigh:
                    b = min(neigh, key=len)
                    b.extend(a)
                    owner_areas.remove(a)
                    changed = True
                    break
                # otherwise steal provinces from a large neighbour
                big = [b for b in owner_areas if b is not a and len(b) > ac["min_size"] and any(j in aset for i in b for j in g[i])]
                if big:
                    b = max(big, key=len)
                    movable = [i for i in b if g[i] & aset]
                    if movable:
                        m = movable[0]
                        b.remove(m)
                        a.append(m)
                        aset.add(m)
                        changed = True
                        break
        areas.extend(sorted(x) for x in owner_areas)

    # area records
    area_recs = []
    for k, ms in enumerate(sorted(areas, key=lambda m: min(m)), 1):
        lead = max(ms, key=lambda i: (provinces[i]["pop"], -i))
        lon = float(np.mean([provinces[i]["lon"] for i in ms]))
        lat = float(np.mean([provinces[i]["lat"] for i in ms]))
        owner = provinces[ms[0]]["owner"]
        info = a0info.get(owner, {})
        cont = info.get("CONTINENT", "Asia")
        sub = info.get("SUBREGION", "")
        if owner == "RUS":
            cont, sub = ("Europe", "Eastern Europe") if lon < 60 else ("Asia", "Northern Asia")
        if cont == "Seven seas (open ocean)":
            cont = "Africa" if -25 < lon < 60 and lat < 0 else ("Oceania" if lon > 60 else "Africa")
        if cont == "Antarctica":
            cont = "Oceania"
        for i in ms:
            provinces[i]["area_id"] = k
        area_recs.append({"id": k, "name": safe_name(base_name(provinces[lead]["name"]), "Area"), "provinces": sorted(provinces[i]["id"] for i in ms),
                          "lon": lon, "lat": lat, "continent": cont, "subregion": sub or cont})

    # regions: per subregion, clustered geographically
    by_sub = defaultdict(list)
    for a in area_recs:
        by_sub[(a["continent"], a["subregion"])].append(a)
    region_recs = []
    for (cont, sub) in sorted(by_sub):
        al = sorted(by_sub[(cont, sub)], key=lambda a: a["id"])
        k = max(1, int(math.ceil(len(al) / rc["target_areas"]))) if len(al) > rc["max_areas"] else 1
        if k == 1:
            groups = [al]
        else:
            pts = np.array([[a["lon"] * math.cos(a["lat"] * DEG), a["lat"]] for a in al])
            c = kmeans(pts, k, np.random.default_rng(len(al)))
            lab = ((pts[:, None, :] - c[None, :, :]) ** 2).sum(-1).argmin(1)
            groups = [[a for a, l in zip(al, lab) if l == j] for j in range(k)]
            groups = [g for g in groups if g]
        cx = np.mean([a["lon"] for a in al])
        cy = np.mean([a["lat"] for a in al])
        names = Counter()
        for g in groups:
            gx = np.mean([a["lon"] for a in g])
            gy = np.mean([a["lat"] for a in g])
            if len(groups) == 1:
                nm = sub
            else:
                dx, dy = (gx - cx) * math.cos(cy * DEG), gy - cy
                if math.hypot(dx, dy) < 2.0:
                    d = "Central"
                else:
                    ang = math.degrees(math.atan2(dy, dx)) % 360
                    d = ["East", "Northeast", "North", "Northwest", "West", "Southwest", "South", "Southeast"][int(((ang + 22.5) % 360) // 45)]
                nm = f"{sub}: {d}"
                names[nm] += 1
                if names[nm] > 1:
                    nm = f"{nm} {names[nm]}"
            region_recs.append({"name": safe_name(nm, "Islands" if cont == "Oceania" else "Region"), "continent": cont, "areas": [a["id"] for a in g],
                                "lat": gy, "lon": gx})
    region_recs.sort(key=lambda r: (r["continent"], -r["lat"], r["lon"]))
    for k, r in enumerate(region_recs, 1):
        r["id"] = k
        for aid in r["areas"]:
            area_recs[aid - 1]["region"] = k
    continents = sorted({r["continent"] for r in region_recs})
    cont_recs = [{"id": i, "name": c, "regions": [r["id"] for r in region_recs if r["continent"] == c]} for i, c in enumerate(continents, 1)]
    cont_id = {c["name"]: c["id"] for c in cont_recs}
    for r in region_recs:
        r["continentId"] = cont_id[r["continent"]]
    # dedupe area names
    cnt = Counter(a["name"] for a in area_recs)
    seen = Counter()
    for a in area_recs:
        if cnt[a["name"]] > 1:
            seen[a["name"]] += 1
            a["name"] = f"{a['name']} {roman(seen[a['name']])}"
    return {"areas": area_recs, "regions": region_recs, "continents": cont_recs}


def base_name(n):
    for d in ("Central ", "Northeast ", "Northwest ", "Southeast ", "Southwest ", "North ", "South ", "East ", "West "):
        if n.startswith(d):
            n = n[len(d):]
            break
    if n.split()[-1].isdigit():
        n = n.rsplit(" ", 1)[0]
    return n


def components(idxs, g):
    seen = set()
    out = []
    for s in sorted(idxs):
        if s in seen:
            continue
        comp = []
        q = [s]
        seen.add(s)
        while q:
            i = q.pop()
            comp.append(i)
            for j in g[i]:
                if j not in seen:
                    seen.add(j)
                    q.append(j)
        out.append(comp)
    return out


# ----------------------------------------------------------------------------- output

class Projection:
    def __init__(self, cfg):
        pj = cfg["projection"]
        self.W = pj["map_width"]
        self.top = self._miller(pj["lat_top"])
        self.bottom = self._miller(pj["lat_bottom"])
        self.scale = self.W / (2 * math.pi)
        self.H = (self.top - self.bottom) * self.scale
        self.lat_top, self.lat_bottom = pj["lat_top"], pj["lat_bottom"]

    @staticmethod
    def _miller(lat):
        lat = max(-89.0, min(89.0, lat))
        return 1.25 * math.log(math.tan(math.pi / 4 + 0.4 * lat * DEG))

    def xy(self, coords):
        c = np.asarray(coords, dtype=np.float64)
        lat = np.clip(c[:, 1], -89.0, 89.0)
        y = 1.25 * np.log(np.tan(np.pi / 4 + 0.4 * lat * DEG))
        return np.column_stack([(c[:, 0] + 180.0) / 360.0 * self.W, (self.top - y) * self.scale]).astype(np.float32)


def triangulate(g):
    tris = []
    for poly in shapely.get_parts(g):
        if poly.area <= 0:
            continue
        try:
            t = shapely.constrained_delaunay_triangles(poly)
        except Exception:
            t = shapely.delaunay_triangles(poly)
        for tri in shapely.get_parts(t):
            cs = list(tri.exterior.coords)[:3]
            if len(cs) == 3:
                tris.append(cs)
    return tris


def mesh(g, proj):
    tris = triangulate(g)
    verts = {}
    vlist = []
    idx = []
    for tri in tris:
        for c in tri:
            k = (round(c[0], 6), round(c[1], 6))
            if k not in verts:
                verts[k] = len(vlist)
                vlist.append(k)
            idx.append(verts[k])
    v = proj.xy(vlist) if vlist else np.zeros((0, 2), np.float32)
    return v, np.asarray(idx, dtype=np.uint32)


def write_outputs(cfg, out_dir, provinces, adj, straits, sea, geo, capitals, a0info):
    os.makedirs(out_dir, exist_ok=True)
    proj = Projection(cfg)
    owners = sorted({p["owner"] for p in provinces})

    prov_out = []
    for i, p in enumerate(provinces):
        prov_out.append({
            "id": p["id"], "name": p["name"], "owner": p["owner"],
            "terrain": p["terrain"], "climate": p["climate"], "elevation": p["elevation"],
            "coastal": bool(sea["province_sea"].get(p["id"])),
            "area": p["area_id"],
            "lon": p["lon"], "lat": p["lat"],
            "areaKm2": int(round(p["area"])),
            "neighbors": sorted(provinces[j]["id"] for j in adj[i]),
            "seaNeighbors": sea["province_sea"].get(p["id"], []),
        })
    strait_out = sorted([[provinces[a]["id"], provinces[b]["id"]] for a, b in straits])

    def dump(name, obj):
        path = os.path.join(out_dir, name)
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            json.dump(obj, f, ensure_ascii=False, separators=(",", ":"))
            f.write("\n")
        log(f"wrote {path} ({os.path.getsize(path) // 1024} KiB)")

    dump("provinces.json", {"$comment": "Generated by tools/MapBuilder. Do not edit by hand.", "provinces": prov_out, "straits": strait_out})
    dump("seazones.json", {"$comment": "Generated by tools/MapBuilder. Do not edit by hand.",
                           "seaZones": [{k: v for k, v in z.items() if k != "geom" and v is not None} for z in sea["zones"]],
                           "chokepoints": sea["chokepoints"]})
    dump("geography.json", {"$comment": "Generated by tools/MapBuilder. Do not edit by hand.",
                            "continents": geo["continents"],
                            "regions": [{"id": r["id"], "name": r["name"], "continent": r["continentId"], "areas": r["areas"]} for r in geo["regions"]],
                            "areas": [{"id": a["id"], "name": a["name"], "region": a["region"], "provinces": a["provinces"]} for a in geo["areas"]]})

    # countries skeleton (names, flags and colours are added by tools/ContentForge)
    existing = {}
    cpath = os.path.join(out_dir, "countries.json")
    if os.path.exists(cpath):
        with open(cpath, encoding="utf-8") as f:
            for c in json.load(f).get("countries", []):
                existing[c["realRef"]] = c
    status = {k: v for k, v in cfg["country_status"].items() if not k.startswith("$")}
    countries = []
    for k, o in enumerate(owners, 1):
        info = a0info.get(o, {})
        rec = {"id": k, "realRef": o, "name": "", "adjective": "", "status": status.get(o, "sovereign"),
               "capital": capitals[o], "continent": info.get("CONTINENT", ""), "subregion": info.get("SUBREGION", ""),
               "color": "", "flag": None}
        old = existing.get(o)
        if old:
            for key in ("name", "adjective", "color", "flag"):
                if old.get(key):
                    rec[key] = old[key]
        countries.append(rec)
    dump("countries.json", {"$comment": "Generated by tools/MapBuilder + tools/ContentForge. realRef is for data import only and is never displayed.",
                            "countries": countries})

    # render geometry
    buf = bytearray()
    buf += b"MGEO" + struct.pack("<I", 1)
    buf += struct.pack("<ffff", proj.W, proj.H, proj.lat_top, proj.lat_bottom)

    def put_mesh(g):
        nonlocal buf
        v, idx = mesh(g, proj)
        buf += struct.pack("<I", len(v)) + v.tobytes()
        buf += struct.pack("<I", len(idx)) + idx.tobytes()

    buf += struct.pack("<I", len(provinces))
    for p in provinces:
        buf += struct.pack("<I", p["id"])
        put_mesh(p["geom"])
    log("triangulated provinces")
    buf += struct.pack("<I", len(sea["zones"]))
    for z in sea["zones"]:
        buf += struct.pack("<I", z["id"])
        put_mesh(z["geom"] if not z["geom"].is_empty else Polygon())

    # border polylines: shared province edges (a, b) and coastlines (a, 0)
    seg = segment_index(provinces)
    pairs = defaultdict(list)
    for (a, b), ids in seg.items():
        ids = sorted(ids)
        key = (ids[0], ids[1]) if len(ids) >= 2 else (ids[0], 0)
        pairs[key].append((a, b))
    lines = []
    for key in sorted(pairs):
        for chain in chain_segments(pairs[key]):
            lines.append((key, chain))
    buf += struct.pack("<I", len(lines))
    for (a, b), chain in lines:
        pts = proj.xy(chain)
        buf += struct.pack("<III", a, b, len(pts)) + pts.tobytes()
    log(f"{len(lines)} border polylines")

    # wasteland (Antarctica) for decoration
    land50 = load(sys_cache, "ne_50m_land")
    ant = unary_union([g for _, g in land50 if g.bounds[3] < -55])
    ant = shapely.clip_by_rect(ant, -180, cfg["projection"]["lat_bottom"] - 30, 180, -55)
    put_mesh(polys_only(ant))

    gz = gzip.compress(bytes(buf), compresslevel=9, mtime=0)
    with open(os.path.join(out_dir, "map_geometry.bin.gz"), "wb") as f:
        f.write(gz)
    log(f"wrote map_geometry.bin.gz ({len(gz) // 1024} KiB)")

    # summary
    terr = Counter(p["terrain"] for p in provinces)
    log(f"SUMMARY provinces={len(provinces)} nations={len(owners)} seaZones={len(sea['zones'])} areas={len(geo['areas'])} regions={len(geo['regions'])}")
    log(f"terrain: {dict(terr)}")


def chain_segments(segs):
    """Join undirected segments into polylines."""
    nbr = defaultdict(list)
    for a, b in segs:
        nbr[a].append(b)
        nbr[b].append(a)
    used = set()
    chains = []
    def take(a, b):
        used.add((a, b) if a <= b else (b, a))
    def is_used(a, b):
        return ((a, b) if a <= b else (b, a)) in used
    starts = sorted([v for v in nbr if len(nbr[v]) != 2]) + sorted(nbr)
    for s in starts:
        for n in sorted(nbr[s]):
            if is_used(s, n):
                continue
            chain = [s, n]
            take(s, n)
            cur, prev = n, s
            while len(nbr[cur]) == 2:
                nxt = nbr[cur][0] if nbr[cur][1] == prev else nbr[cur][1]
                if is_used(cur, nxt):
                    break
                take(cur, nxt)
                chain.append(nxt)
                prev, cur = cur, nxt
            chains.append(chain)
    return chains


sys_cache = None


def main():
    global sys_cache
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--cache", default=os.path.join(HERE, "cache"))
    ap.add_argument("--out", default=os.path.join(ROOT, "content"))
    ap.add_argument("--config", default=os.path.join(HERE, "config.json"))
    a = ap.parse_args()
    with open(a.config, encoding="utf-8") as f:
        cfg = json.load(f)
    sys_cache = a.cache
    with open(os.path.join(a.out if os.path.exists(os.path.join(a.out, "naming.json")) else os.path.join(ROOT, "content"), "naming.json"), encoding="utf-8") as f:
        FORBIDDEN.update(norm(n) for n in json.load(f)["forbiddenNames"])
    fetch(cfg, a.cache)
    build(cfg, a.cache, a.out)


if __name__ == "__main__":
    main()
