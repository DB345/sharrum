#!/usr/bin/env python3
"""
Builds content/deposits.json: where each extracted good (content/resources.json, source "deposits") is found,
how much each deposit produced in 1999 and how far it can be expanded.

Input: tools/MapBuilder/resources_config.json (1999 output and reserve shares by 1999 country, with optional
[lon, lat] hints), content/provinces.json and content/countries.json. No downloads.

For every good, production shares are normalised so 1999 world output is 1,000 units. A country's output goes to
the provinces nearest its hints (provinces_per_hint each), or, without hints, to its provinces best suited by terrain
(with a stable per-province jitter). Potential = max(output x min_headroom, reserve share x 1,000 x the good's
potentialMultiplier) and is spread like the output (or, for countries with reserves but no 1999 output, placed the
same way from the reserve hints).

Usage: python3 tools/MapBuilder/build_resources.py [--content DIR]
Output contains no real names: provinces by id, goods by id.
"""
import argparse
import hashlib
import json
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))


def haversine(lon1, lat1, lon2, lat2):
    r = math.radians
    dlon, dlat = r(lon2 - lon1), r(lat2 - lat1)
    a = math.sin(dlat / 2) ** 2 + math.cos(r(lat1)) * math.cos(r(lat2)) * math.sin(dlon / 2) ** 2
    return 6371 * 2 * math.asin(min(1, math.sqrt(a)))


def jitter(good, pid):
    h = hashlib.md5(f"{good}:{pid}".encode()).digest()
    return 0.5 + int.from_bytes(h[:4], "little") / 2 ** 32


def parse(entry):
    if isinstance(entry, list):
        return float(entry[0]), entry[1]
    return float(entry), None


MAX_HINT_KM = 900


def placement(good, provs, hints, suit, per_hint):
    """-> {province id: weight} summing to 1."""
    if not provs:
        return {}
    w = {}
    if hints:
        for lon, lat in hints:
            ranked = sorted(provs, key=lambda p: (haversine(lon, lat, p["lon"], p["lat"]), p["id"]))
            near = [p for p in ranked[:per_hint] if haversine(lon, lat, p["lon"], p["lat"]) <= MAX_HINT_KM] or ranked[:1]
            for rank, p in enumerate(near):
                w[p["id"]] = w.get(p["id"], 0) + 1.0 / len(hints) / (1 + rank) / sum(1 / (1 + k) for k in range(len(near)))
    else:
        k = min(per_hint, len(provs))
        scored = []
        for p in provs:
            s = suit.get(p["terrain"], 1.0) * jitter(good, p["id"]) * math.sqrt(max(1, p["areaKm2"]))
            if good in ("oil", "gas") and p["coastal"]:
                s *= 1.3
            scored.append((s, p["id"]))
        scored.sort(key=lambda x: (-x[0], x[1]))
        top = scored[:k]
        total = sum(s for s, _ in top) or 1
        for s, pid in top:
            w[pid] = s / total
    total = sum(w.values())
    return {pid: v / total for pid, v in w.items()}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--content", default=os.path.join(HERE, "..", "..", "content"))
    args = ap.parse_args()
    content = os.path.abspath(args.content)

    cfg = json.load(open(os.path.join(HERE, "resources_config.json"), encoding="utf-8"))
    provinces = json.load(open(os.path.join(content, "provinces.json"), encoding="utf-8"))["provinces"]
    goods = {g["id"]: g for g in json.load(open(os.path.join(content, "resources.json"), encoding="utf-8"))["goods"]}

    by_owner = {}
    for p in provinces:
        by_owner.setdefault(p["owner"], []).append(p)

    per_hint = cfg["provinces_per_hint"]
    headroom = cfg["min_headroom"]
    deposits = {}  # (province, good) -> [output, potential]
    for gid, gcfg in cfg["goods"].items():
        g = goods.get(gid)
        if g is None or g["source"] != "deposits":
            raise SystemExit(f"{gid}: not an extracted good in resources.json")
        mult = g.get("potentialMultiplier", 1.0)
        prod = {c: parse(v) for c, v in gcfg["production"].items()}
        res = {c: parse(v) for c, v in gcfg["reserves"].items()}
        for c in list(prod) + list(res):
            if c not in by_owner:
                raise SystemExit(f"{gid}: unknown country {c}")
        ptotal = sum(s for s, _ in prod.values())
        rtotal = sum(s for s, _ in res.values())
        suit = cfg["terrain_suitability"][gid]
        world_out = world_pot = 0.0
        for c in sorted(set(prod) | set(res)):
            out = prod.get(c, (0.0, None))[0] / ptotal * 1000
            rshare = res.get(c, (0.0, None))[0] / rtotal
            pot = max(out * headroom, rshare * 1000 * mult)
            if pot <= 0:
                continue
            hints = prod[c][1] if out > 0 else res[c][1]
            where = placement(gid, by_owner[c], hints, suit, per_hint)
            for pid, w in where.items():
                d = deposits.setdefault((pid, gid), [0.0, 0.0])
                d[0] += out * w
                d[1] += pot * w
            world_out += out
            world_pot += pot
        print(f"{gid:12s} countries {len(set(prod) | set(res)):3d}  output {world_out:7.1f}  potential {world_pot:8.1f}")

    rows = [{"province": pid, "good": gid, "output": round(v[0], 4), "potential": round(v[1], 4)}
            for (pid, gid), v in sorted(deposits.items(), key=lambda kv: (kv[0][1], kv[0][0]))]
    out = {"$comment": "Generated by tools/MapBuilder/build_resources.py from resources_config.json. Do not edit by hand. "
                       "output: 1999 units per year (world 1999 = 1,000 per good); potential: the most the deposit can produce.",
           "deposits": rows}
    path = os.path.join(content, "deposits.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(out, f, separators=(",", ":"))
        f.write("\n")
    print(f"wrote {path}: {len(rows)} deposits in {len({r['province'] for r in rows})} provinces")


if __name__ == "__main__":
    main()
