#!/usr/bin/env python3
"""Summarise many Meridian observer runs into a balance report (ROADMAP Phase 18 groundwork).

Usage:
    python3 tools/Reports/balance_report.py reports/balance/observe_seed*.json \
        [--seed-sanity reports/balance/sanity_seed*.json] [--sanity reports/balance/sanity.json] \
        [--years 2050 2100 2150 2200] -o reports/balance.md [--json reports/balance.json]

Normally run through scripts/balance.sh, which runs the seeds first.

The report answers three questions:
1. Which sanity checks fail, and in what share of seeds? (each report's own sanity blocks, plus the
   headless --sanity result for each single seed when --seed-sanity files are given)
2. How spread out are the outcomes? Distributions across seeds of every yearly figure at the
   checkpoint years, and of every end-of-run number each system reports.
3. Does the world change? Largest economy's share of world GDP, and how often the top 3
   economies of 1999 are still the top 3 at the end.
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from collections import defaultdict
from typing import Any, Dict, List, Optional, Tuple

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from meridian_reports import (  # noqa: E402
    Report, collect_metrics, describe, find_booleans, flatten_numbers, fmt, humanize, load_reports, report_sanity,
    section_sort_key,
)

SKIP_SECTION_KEYS = {"series", "sanity", "nations"}


def pass_rates(reports: List[Report], seed_sanity: List[Dict[str, Any]]) -> Dict[str, List[bool]]:
    rates: Dict[str, List[bool]] = defaultdict(list)
    for r in reports:
        for path, ok in report_sanity(r).items():
            rates[path].append(ok)
    for s in seed_sanity:
        for path, ok in find_booleans(s):
            if path == "pass" or "[" in path:
                continue  # 'perSeed[...]' entries repeat the per-report checks above.
            rates["headless --sanity: " + path].append(ok)
        if "pass" in s:
            rates["headless --sanity: overall"].append(bool(s["pass"]))
    return rates


def value_at(points, year: float) -> Optional[float]:
    best = None
    for x, v in points:
        if x <= year + 0.5:
            best = v
    if not points or points[-1][0] < year - 1.5:
        return None  # The run did not reach that year.
    return best


def gdp_world_change(reports: List[Report]) -> Dict[str, Any]:
    shares, top3_same, leaders = [], 0, defaultdict(int)
    counted = 0
    for r in reports:
        econ = r.data.get("economy")
        nations = econ.get("nations") if isinstance(econ, dict) else None
        if not isinstance(nations, list):
            continue
        rows = [n for n in nations if isinstance(n.get("gdp"), list) and len(n["gdp"]) >= 2]
        if not rows:
            continue
        counted += 1
        total = sum(max(0.0, float(n["gdp"][-1])) for n in rows) or 1.0
        end_sorted = sorted(rows, key=lambda n: float(n["gdp"][-1]), reverse=True)
        start_sorted = sorted(rows, key=lambda n: float(n["gdp"][0]), reverse=True)
        shares.append(float(end_sorted[0]["gdp"][-1]) / total)
        leaders[str(end_sorted[0].get("name"))] += 1
        if {n.get("id") for n in end_sorted[:3]} == {n.get("id") for n in start_sorted[:3]}:
            top3_same += 1
    return {"seeds": counted, "largestShare": describe(shares), "top3Unchanged": top3_same, "leaders": dict(leaders)}


def build(reports: List[Report], seed_sanity: List[Dict[str, Any]], cross: Optional[Dict[str, Any]],
          years: List[int]) -> Tuple[str, Dict[str, Any]]:
    n = len(reports)
    out: Dict[str, Any] = {"seeds": [r.seed for r in reports], "checks": {}, "checkpoints": {}, "endOfRun": {}}
    md = [f"# Meridian balance report", "",
          f"{n} seeds ({', '.join(str(r.seed) for r in reports)}), runs ending "
          f"{', '.join(sorted({r.end[:10] for r in reports}))}.", ""]
    if cross is not None:
        md += [f"Cross-seed sanity (headless `--sanity` over all seeds): **{'PASS' if cross.get('pass') else 'FAIL'}**", ""]

    # 1. Sanity pass rates, worst first.
    rates = pass_rates(reports, seed_sanity)
    md += ["## Sanity checks by seed", "",
           "The roadmap target for Phase 18 is every check passing in at least 80% of seeds.", "",
           "| Check | Seeds passing | Share | Meets 80% |", "|---|---:|---:|:---:|"]
    for path, oks in sorted(rates.items(), key=lambda kv: (sum(kv[1]) / len(kv[1]), kv[0])):
        share = sum(oks) / len(oks)
        out["checks"][path] = {"passing": sum(oks), "seeds": len(oks), "share": round(share, 3)}
        md.append(f"| {path} | {sum(oks)}/{len(oks)} | {share:.0%} | {'yes' if share >= 0.8 else '**no**'} |")
    if not rates:
        md.append("| (no sanity blocks found) | | | |")
    md.append("")

    # 2. The world's shape.
    world = gdp_world_change(reports)
    out["world"] = world
    if world["seeds"]:
        d = world["largestShare"]
        md += ["## Does the world change?", "",
               f"- Largest economy's share of world GDP at the end: median {d['median']:.1%}, range {d['min']:.1%} to {d['max']:.1%}.",
               f"- The 1999 top 3 economies are still the top 3 at the end in {world['top3Unchanged']}/{world['seeds']} seeds.",
               "- Largest economy at the end: " + ", ".join(f"{k} ({v})" for k, v in sorted(world['leaders'].items(), key=lambda kv: -kv[1])) + ".",
               ""]

    # 3. Checkpoint distributions of every yearly figure.
    metrics = collect_metrics(reports)
    md += ["## Yearly figures at checkpoint years", "",
           "Median across seeds, with the 10th to 90th percentile range in brackets. A blank cell means no seed reached that year.", ""]
    for section, ms in metrics.items():
        md += [f"### {humanize(section)}", "", "| Figure | " + " | ".join(str(y) for y in years) + " |",
               "|---|" + "---:|" * len(years)]
        for m in sorted(ms, key=lambda m: (m.key.count("."), m.key.lower())):
            cells = []
            for y in years:
                vals = [v for v in (value_at(pts, y) for pts in m.lines.values()) if v is not None]
                d = describe(vals)
                out["checkpoints"].setdefault(section, {}).setdefault(m.key, {})[str(y)] = d
                cells.append(f"{fmt(d['median'])} [{fmt(d['p10'])}–{fmt(d['p90'])}]" if d else "")
            md.append(f"| {m.label} | " + " | ".join(cells) + " |")
        md.append("")

    # 4. End-of-run numbers outside the series (e.g. politics changes by decade, counts per run).
    sections = sorted({s for r in reports for s in r.sections()}, key=section_sort_key)
    end_rows = []
    for section in sections:
        vals: Dict[str, List[float]] = defaultdict(list)
        for r in reports:
            sec = r.data.get(section)
            if not isinstance(sec, dict):
                continue
            trimmed = {k: v for k, v in sec.items() if k not in SKIP_SECTION_KEYS}
            for key, v in flatten_numbers(trimmed, max_depth=1):
                vals[key].append(v)
        for key, vs in sorted(vals.items()):
            d = describe(vs)
            if d and d["max"] != d["min"]:
                out["endOfRun"].setdefault(section, {})[key] = d
                end_rows.append(f"| {humanize(section)} | {humanize(key)} | {fmt(d['min'])} | {fmt(d['median'])} | {fmt(d['max'])} |")
    run_secs = [float(r.data.get("wallSeconds", 0)) for r in reports if r.data.get("wallSeconds") is not None]
    if run_secs:
        d = describe(run_secs)
        end_rows.append(f"| Run | Wall time (s) | {fmt(d['min'])} | {fmt(d['median'])} | {fmt(d['max'])} |")
    if end_rows:
        md += ["## End-of-run numbers", "", "| System | Figure | Min | Median | Max |", "|---|---|---:|---:|---:|", *end_rows, ""]
    return "\n".join(md), out


def load_json_files(paths: List[str]) -> List[Dict[str, Any]]:
    out = []
    for p in paths:
        if os.path.exists(p):
            with open(p, encoding="utf-8") as f:
                out.append(json.load(f))
    return out


def main(argv: Optional[List[str]] = None) -> int:
    ap = argparse.ArgumentParser(description="Summarise many Meridian observer runs into a balance report.")
    ap.add_argument("reports", nargs="+", help="observer report JSON files")
    ap.add_argument("--seed-sanity", nargs="*", default=[], help="headless --sanity results, one per seed")
    ap.add_argument("--sanity", help="headless --sanity result over all seeds")
    ap.add_argument("--years", nargs="*", type=int, default=[2025, 2050, 2100, 2150, 2200])
    ap.add_argument("-o", "--out", default="reports/balance.md")
    ap.add_argument("--json", help="also write the numbers as JSON")
    ap.add_argument("--min-share", type=float, default=None,
                    help="exit 4 if any check passes in fewer than this share of seeds (e.g. 0.8)")
    a = ap.parse_args(argv)
    reports = load_reports(p for p in a.reports if os.path.exists(p))
    if not reports:
        print("No observer reports found.", file=sys.stderr)
        return 2
    cross = load_json_files([a.sanity])[0] if a.sanity and os.path.exists(a.sanity) else None
    md, data = build(reports, load_json_files(a.seed_sanity), cross, a.years)
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with open(a.out, "w", encoding="utf-8") as f:
        f.write(md + "\n")
    if a.json:
        with open(a.json, "w", encoding="utf-8") as f:
            json.dump(data, f, indent=1)
    weak = [k for k, v in data["checks"].items() if v["share"] < (a.min_share or 0)]
    print(f"Wrote {a.out}: {len(reports)} seeds, {len(data['checks'])} checks"
          + (f", {len(weak)} below {a.min_share:.0%}" if a.min_share else ""))
    for k in weak:
        print(f"  below target: {k} ({data['checks'][k]['passing']}/{data['checks'][k]['seeds']})")
    return 4 if weak else 0


if __name__ == "__main__":
    sys.exit(main())
