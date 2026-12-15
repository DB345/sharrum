#!/usr/bin/env python3
"""Prints only what failed in a sanity report, so Claude reads a few lines instead of the whole JSON.

Usage: python3 scripts/sanity_summary.py [reports/sanity.json]
Lists every false check as a dotted path (e.g. war.navalWar). Exit 0 if all pass, 4 if any fail.
"""
import json
import sys


def failures(node, path=""):
    if isinstance(node, bool):
        if not node:
            yield path
    elif isinstance(node, dict):
        for k, v in node.items():
            if k == "pass" and path:  # a group's own pass flag: report the group once
                if v is False:
                    yield path
                continue
            if k in ("perSeed",):
                continue
            yield from failures(v, f"{path}.{k}" if path else k)
    elif isinstance(node, list):
        for i, v in enumerate(node):
            yield from failures(v, f"{path}[{i}]")


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else "reports/sanity.json"
    with open(path, encoding="utf-8") as fh:
        report = json.load(fh)
    failed = list(dict.fromkeys(f for f in failures(report) if f != "pass"))
    for row in report.get("perSeed", []):
        for k, v in row.items():
            if v is False:
                failed.append(f"{row.get('report')}: {k}")
    for b in report.get("bankruptTooOften", []):
        failed.append(f"bankrupt too often: {b.get('name')} ({b.get('seeds')} seeds)")
    seeds = report.get("seeds", "?")
    world = report.get("strategy", {})
    if world.get("checked"):
        print("World in 2200: {checked} campaigns, {changed} top-three changes, {dominant} dominant economies, {min}–{max} nations".format(**world))
    if not failed and report.get("pass", True):
        print(f"Sanity PASS ({seeds} seeds)")
        return 0
    print(f"Sanity FAIL ({seeds} seeds): {len(failed)} check(s)")
    for f in failed:
        print(f"  - {f}")
    return 4


if __name__ == "__main__":
    sys.exit(main())
