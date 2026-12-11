#!/usr/bin/env python3
"""
Builds content/startdata.json: 1999 population and GDP for every nation, and population per province.

Sources:
  - World Bank population and GDP (current US$), via github.com/datasets/population and datasets/gdp (CC BY 4.0).
  - Natural Earth admin-0 (unit -> 1999 owner, fallback POP_EST/GDP_MD) and populated places (city sizes).

Each Natural Earth admin-0 unit is mapped to its 1999 owner exactly as build_map.py does, and the World Bank
values of all units an owner holds are summed (e.g. Serbia + Montenegro + Kosovo). Missing values fall back to:
  population: Natural Earth POP_EST x (world 1999 / world POP_YEAR);
  GDP: the nearest World Bank year x (world GDP 1999 / world GDP that year), else Natural Earth GDP_MD the same way.
Province population = national population split by a weight mixing city population (cities go to the nearest
province of their owner) and habitable area (terrain factors in config.json -> startdata).

Usage: python3 tools/MapBuilder/build_startdata.py [--cache DIR] [--content DIR]
Output contains no real names: nations by id, provinces by id.
"""
import argparse
import csv
import json
import math
import os
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
YEAR = 1999


def fetch(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 0:
        return
    print("downloading", url)
    with urllib.request.urlopen(url, timeout=600) as r, open(path + ".part", "wb") as f:
        f.write(r.read())
    os.replace(path + ".part", path)


def read_series(path):
    """code -> {year: value}"""
    out = {}
    with open(path, encoding="utf-8") as f:
        for row in csv.DictReader(f):
            try:
                v = float(row["Value"])
            except ValueError:
                continue
            out.setdefault(row["Country Code"], {})[int(row["Year"])] = v
    return out


def owner_map(cfg, admin0):
    """Same rule as build_map.build_owner_map: admin-0 code -> 1999 owner code (None = dropped)."""
    sov_main = {}
    for p in admin0:
        if p["ADMIN"] == p["SOVEREIGNT"] or p["TYPE"] == "Sovereign country":
            sov_main.setdefault(p["SOV_A3"], p["ADM0_A3"])
    for p in admin0:
        if p["ADMIN"] == p["SOVEREIGNT"]:
            sov_main[p["SOV_A3"]] = p["ADM0_A3"]
    owner = {p["ADM0_A3"]: sov_main.get(p["SOV_A3"], p["ADM0_A3"]) for p in admin0}
    for k, v in cfg["owners_1999"].items():
        if not k.startswith("$"):
            owner[k] = None if v == "drop" else v
    return owner


def wb_code(p, aliases, known):
    """The World Bank code for a Natural Earth unit: the first candidate that has data (NE's WB_A3 uses some legacy codes)."""
    cands = []
    for key in ("ISO_A3_EH", "ISO_A3", "WB_A3", "ADM0_A3"):
        v = p.get(key)
        if v and v != "-99":
            cands.append(aliases.get(v, v))
    for v in cands:
        if v in known:
            return v
    return cands[0] if cands else None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cache", default=os.path.join(HERE, "cache"))
    ap.add_argument("--content", default=os.path.join(HERE, "..", "..", "content"))
    args = ap.parse_args()
    with open(os.path.join(HERE, "config.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    sd = cfg["startdata"]
    for name, url in sd["urls"].items():
        fetch(url, os.path.join(args.cache, name))
    pop = read_series(os.path.join(args.cache, "population.csv"))
    gdp = read_series(os.path.join(args.cache, "gdp.csv"))
    world_pop = pop["WLD"]
    world_gdp = gdp["WLD"]

    with open(os.path.join(args.cache, "ne_10m_admin_0_countries.geojson"), encoding="utf-8") as f:
        admin0 = [ft["properties"] for ft in json.load(f)["features"]]
    with open(os.path.join(args.cache, "ne_10m_populated_places_simple.geojson"), encoding="utf-8") as f:
        places = [ft["properties"] for ft in json.load(f)["features"]]
    with open(os.path.join(args.content, "countries.json"), encoding="utf-8") as f:
        countries = json.load(f)["countries"]
    with open(os.path.join(args.content, "provinces.json"), encoding="utf-8") as f:
        provinces = json.load(f)["provinces"]

    owner = owner_map(cfg, admin0)
    id_of = {c["realRef"]: c["id"] for c in countries}
    aliases = {k: v for k, v in sd["wb_aliases"].items() if not k.startswith("$")}

    overrides = {k: v for k, v in sd.get("overrides", {}).items() if not k.startswith("$")}
    totals = {c["id"]: {"population": 0.0, "gdp": 0.0, "popSrc": set(), "gdpSrc": set()} for c in countries}
    seen_codes = set()
    for p in admin0:
        o = owner.get(p["ADM0_A3"])
        if o is None or o not in id_of:
            continue
        t = totals[id_of[o]]
        ov = overrides.get(p["ADM0_A3"])
        if ov:
            t["population"] += ov["population"]
            t["gdp"] += ov["gdp"] * 1e9
            t["popSrc"].add("override")
            t["gdpSrc"].add("override")
            continue
        code = wb_code(p, aliases, pop)
        if code in seen_codes:
            code = None  # two NE units share a WB code (e.g. a country and its disputed part): count once
        if code:
            seen_codes.add(code)
        # population
        series = pop.get(code, {}) if code else {}
        if YEAR in series:
            t["population"] += series[YEAR]
            t["popSrc"].add("wb")
        elif p.get("POP_EST", 0) > 0:
            y = int(p.get("POP_YEAR") or 2019)
            t["population"] += p["POP_EST"] * world_pop[YEAR] / world_pop.get(y, world_pop[max(world_pop)])
            t["popSrc"].add("ne_scaled")
        # GDP (current US$)
        series = gdp.get(code, {}) if code else {}
        if YEAR in series:
            t["gdp"] += series[YEAR]
            t["gdpSrc"].add("wb")
        elif series:
            y = min(series, key=lambda yr: (abs(yr - YEAR), yr))
            t["gdp"] += series[y] * world_gdp[YEAR] / world_gdp[y]
            t["gdpSrc"].add("wb_scaled")
        elif p.get("GDP_MD", 0) > 0:
            y = int(p.get("GDP_YEAR") or 2019)
            t["gdp"] += p["GDP_MD"] * 1e6 * world_gdp[YEAR] / world_gdp.get(y, world_gdp[max(world_gdp)])
            t["gdpSrc"].add("ne_scaled")

    # Countries with no usable value at all get a per-capita fallback.
    out_countries = []
    for c in countries:
        t = totals[c["id"]]
        if t["population"] <= 0:
            raise SystemExit(f"no population for country id {c['id']}")
        if t["gdp"] <= 0:
            t["gdp"] = t["population"] * sd["fallback_gdp_per_capita"]
            t["gdpSrc"].add("fallback")
        out_countries.append({
            "id": c["id"],
            "population": round(t["population"]),
            "gdp": round(t["gdp"] / 1e9, 6),
            "source": "+".join(sorted(t["popSrc"] | {"gdp:" + s for s in t["gdpSrc"]})),
        })

    # ---- province population
    by_owner = {}
    for p in provinces:
        by_owner.setdefault(p["owner"], []).append(p)
    city_pop = {p["id"]: 0.0 for p in provinces}

    def dist2(a_lon, a_lat, b_lon, b_lat):
        dlon = (a_lon - b_lon + 180) % 360 - 180
        return (dlon * math.cos(math.radians((a_lat + b_lat) / 2))) ** 2 + (a_lat - b_lat) ** 2

    for pl in places:
        o = owner.get(pl["adm0_a3"])
        cands = by_owner.get(o) or provinces
        best = min(cands, key=lambda p: (dist2(pl["longitude"], pl["latitude"], p["lon"], p["lat"]), p["id"]))
        city_pop[best["id"]] += max(pl.get("pop_max") or 0, 0)

    hab = sd["habitability"]
    urban_share = sd["city_weight"]
    out_provinces = []
    for o, ps in sorted(by_owner.items()):
        nat = next(x for x in out_countries if x["id"] == id_of[o])["population"]
        cities = sum(city_pop[p["id"]] for p in ps)
        land = sum(p["areaKm2"] * hab[p["terrain"]] for p in ps)
        weights = []
        for p in ps:
            w_city = city_pop[p["id"]] / cities if cities > 0 else 0.0
            w_land = p["areaKm2"] * hab[p["terrain"]] / land if land > 0 else 1.0 / len(ps)
            w = urban_share * w_city + (1 - urban_share) * w_land if cities > 0 else w_land
            weights.append(max(w, sd["min_province_share"]))
        total_w = sum(weights)
        shares = [nat * w / total_w for w in weights]
        # integer populations that sum exactly to the national figure (largest remainder)
        floors = [int(s) for s in shares]
        rest = nat - sum(floors)
        order = sorted(range(len(ps)), key=lambda i: (-(shares[i] - floors[i]), ps[i]["id"]))
        for i in order[:rest]:
            floors[i] += 1
        for p, v in zip(ps, floors):
            out_provinces.append({"id": p["id"], "population": v})
    out_provinces.sort(key=lambda x: x["id"])

    doc = {
        "$comment": "Generated by tools/MapBuilder/build_startdata.py. 1999 population (people) and GDP (billions of current US$) per nation; population per province. Sources: World Bank via github.com/datasets (CC BY 4.0), Natural Earth (public domain). 'source' says how each value was obtained.",
        "year": YEAR,
        "countries": out_countries,
        "provinces": out_provinces,
    }
    path = os.path.join(args.content, "startdata.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(doc, f, indent=1, ensure_ascii=False)
        f.write("\n")
    wp = sum(c["population"] for c in out_countries)
    wg = sum(c["gdp"] for c in out_countries)
    print(f"wrote {path}: {len(out_countries)} nations, {len(out_provinces)} provinces, world pop {wp/1e9:.3f} bn "
          f"(WB {world_pop[YEAR]/1e9:.3f}), GDP {wg/1e3:.2f} tn (WB {world_gdp[YEAR]/1e12:.2f})")
    fb = [c for c in out_countries if "wb" not in c["source"].split("+") or "gdp:wb" not in c["source"].split("+")]
    print(f"{len(fb)} nations used a fallback for population or GDP")


if __name__ == "__main__":
    main()
