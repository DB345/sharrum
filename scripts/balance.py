#!/usr/bin/env python3
"""Summarize full observer campaigns. Usage: python3 scripts/balance.py reports/observe_seed*.json"""
import argparse
import json
import math
import statistics
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
AREAS = ("economy", "trade", "tech", "energy", "politics", "diplomacy", "war", "corporations")


def measure(r, d):
    """Return campaign-level metrics, decade series and checks. Never pool annual data as seeds."""
    if (r["start"], r["end"]) != ("1999-01-01", "2200-01-01") or r["climate"]["noSolutions"]:
        raise ValueError("expected a default full campaign from 1999 through 2200")
    world = r["strategy"]
    turnover = len(set(world["initial"]) - set(world["final"]))
    temp = r["climate"]["targetYearTemperature"]
    war = r["war"]
    pol = r["politics"]
    metrics = {
        "Wars started": war["series"][-1]["warsStarted"],
        "Government changes": pol["series"][-1]["governmentChanges"],
        "New nations by 2100": pol["sanity"]["newNations2100"]["count"],
        "Oil demand peak year": r["trade"]["sanity"]["oilPeak"]["peakYear"],
        "Largest GDP share in 2200 (%)": 100 * world["largestShare"],
        "Warming in 2100 (°C)": temp,
        "Warming in 2200 (°C)": r["climate"]["temperature"],
        "Corporations in 2200": r["corporations"]["series"][-1]["corporations"],
        "Nations in 2200": pol["series"][-1]["nations"],
        "New entrants to the top three in 2200": turnover,
    }
    periods = {"Wars per decade": war["warsByDecade"], "Government changes per decade": pol["changesByDecade"]}
    if any(set(values) != {str(y) for y in range(2000, 2200, 10)} for values in periods.values()):
        raise ValueError("expected twenty complete decades")
    checks = {}
    for area in AREAS:
        for name, result in r[area]["sanity"].items():
            if isinstance(result, dict) and "pass" in result:
                if not result.get("checked", True):
                    raise ValueError(f"missing assessment for {area}.{name}")
                checks[f"{area}.{name}"] = result["pass"]
    checks["war.duration"] = not war["sanity"]["longWar"]["long"]
    checks["intelligence.activity"] = r["intelligence"]["pass"]
    checks["deterrence.validity"] = r["deterrence"]["pass"]
    checks["workforce.offshoring"] = r["workforce"]["opened"] > 0
    checks["workforce.automation"] = r["workforce"]["firstAutomation"] > 2060
    checks["climate.warming"] = d["climate"]["target_min"] <= temp <= d["climate"]["target_max"]
    target = d["strategy"]
    checks["strategy.turnover"] = turnover > 0
    checks["strategy.concentration"] = world["largestShare"] <= target["gdp_limit"]
    checks["strategy.nations"] = target["min_nations"] <= world["minimum"] <= world["maximum"] <= target["max_nations"]
    return metrics, periods, checks


def distribution(label, values):
    quartiles = statistics.quantiles(values, n=4, method="inclusive") if len(values) > 1 else values * 3
    cells = [min(values), *quartiles, max(values)]
    return "| " + label + " | " + " | ".join(f"{v:.3f}".rstrip("0").rstrip(".") for v in cells) + " |"


def summarize(paths, defines):
    metrics, decades = defaultdict(list), defaultdict(list)
    passes, bankruptcies = Counter(), Counter()
    seeds = set()
    content = keys = None
    joint = 0
    for path in paths:
        r = json.loads(Path(path).read_text())
        if r["seed"] in seeds:
            raise ValueError(f"duplicate seed in {path}")
        seeds.add(r["seed"])
        if content is not None and content != r["contentHash"]:
            raise ValueError("reports use different content")
        content = r["contentHash"]
        values, periods, checks = measure(r, defines)
        if keys is not None and keys != checks.keys():
            raise ValueError("reports cover different checks")
        keys = set(checks)
        for name, value in values.items():
            metrics[name].append(value)
        for name, data in periods.items():
            decades[name].extend(data.values())
        passes.update(checks)
        joint += all(checks.values())
        bankruptcies.update(set(r["economy"]["sanity"]["bankruptNations"]))
    count = len(seeds)
    if not count:
        raise ValueError("no campaigns")
    required = math.ceil(count * .8)
    frequent = sum(v > count * defines["sanity"]["bankrupt_seed_share"] for v in bankruptcies.values())
    lines = ["# Meridian balance report", "", f"{count} distinct observer campaigns, 1999–2200. Content `{content[:12]}`.",
             "", "## Distributions", "", "Each campaign contributes one observation per row. Decade rows pool the twenty complete decades per campaign. Quartiles use inclusive linear interpolation.",
             "", "| Measure | Minimum | P25 | Median | P75 | Maximum |", "|---|---:|---:|---:|---:|---:|"]
    lines.extend(distribution(k, v) for k, v in {**metrics, **decades}.items())
    lines += ["", "Top-three churn counts changes in membership since 1999. Reordering alone does not count.",
              "", "## Sanity checks", "",
              f"The 80% target requires {required} of {count} campaigns. **{joint} of {count} ({joint/count:.0%}) passed every campaign check together.**",
              f"Across all campaigns, {frequent} nations exceeded the repeated-bankruptcy limit.",
              "", "Decade checks require every decade of a campaign to pass. The original cross-seed checks run separately and retain their own thresholds.",
              "", "| Check | Passed | Rate |", "|---|---:|---:|"]
    for name, passed in sorted(passes.items(), key=lambda pair: (pair[1], pair[0])):
        lines.append(f"| {name} | {passed}/{count} | {passed/count:.1%} |")
    return "\n".join(lines) + "\n", joint >= required and frequent == 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports", nargs="+", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "reports/balance.md")
    parser.add_argument("--defines", type=Path, default=ROOT / "content/defines.json")
    args = parser.parse_args()
    try:
        report, passed = summarize(args.reports, json.loads(args.defines.read_text()))
    except (ValueError, KeyError, TypeError) as exc:
        parser.error(str(exc))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(report)
    print(report)
    raise SystemExit(0 if passed else 4)
