#!/usr/bin/env python3
"""Short Markdown summaries for GitHub Actions job pages ($GITHUB_STEP_SUMMARY).

Usage:
    ci_summary.py tests  RESULTS_DIR          (xUnit .trx files from dotnet test --logger trx)
    ci_summary.py bench  reports/bench.json
    ci_summary.py sanity reports/sanity.json [observe_seed*.json ...]
"""
from __future__ import annotations

import glob
import json
import os
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from meridian_reports import find_booleans, fmt, load_reports, report_sanity  # noqa: E402


def tests(results_dir: str) -> str:
    files = glob.glob(os.path.join(results_dir, "**", "*.trx"), recursive=True)
    if not files:
        return "### Tests\nNo test results were written (the build probably failed; see the log).\n"
    total = passed = failed = 0
    failures = []
    for f in files:
        root = ET.parse(f).getroot()
        ns = {"t": root.tag.split("}")[0].strip("{")} if root.tag.startswith("{") else {}
        q = (lambda name: f"t:{name}") if ns else (lambda name: name)
        c = root.find(f".//{q('Counters')}", ns)
        if c is not None:
            total += int(c.get("total", 0))
            passed += int(c.get("passed", 0))
            failed += int(c.get("failed", 0))
        for r in root.iter():
            if r.tag.endswith("UnitTestResult") and r.get("outcome") == "Failed":
                msg = ""
                m = r.find(f".//{q('Message')}", ns)
                if m is not None and m.text:
                    msg = m.text.strip().splitlines()[0][:200]
                failures.append(f"- `{r.get('testName')}`: {msg}")
    head = f"### Tests: {'✅' if failed == 0 else '❌'} {passed}/{total} passed"
    return "\n".join([head, *failures[:30], ""]) + "\n"


def bench(path: str) -> str:
    if not os.path.exists(path):
        return "### Benchmark\nNo benchmark result (see the log).\n"
    with open(path, encoding="utf-8") as f:
        b = json.load(f)
    ok = bool(b.get("withinBudget"))
    lines = [f"### Benchmark: {'✅ within budget' if ok else '⚠️ over budget on this runner'}",
             f"{b.get('years')} game years, seed {b.get('seed')}, {b.get('wallSeconds')} s. "
             "GitHub's machines are slower than the dev machine, so treat overs as a hint.", "",
             "| Measure | Value | Budget | |", "|---|---:|---:|---|"]
    for c in b.get("checks", []):
        lines.append(f"| {c.get('metric')} | {fmt(c.get('value', 0))} | {fmt(c.get('budget', 0))} | {'OK' if c.get('pass') else 'over'} |")
    if not ok:
        print(f"::warning title=Benchmark::Over the performance budget on the CI runner", file=sys.stderr)
    return "\n".join(lines) + "\n"


def sanity(path: str, report_paths) -> str:
    lines = []
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            s = json.load(f)
        ok = bool(s.get("pass"))
        lines.append(f"### Sanity over {s.get('seeds')} seeds: {'✅ pass' if ok else '❌ fail'}")
        fails = [p for p, v in find_booleans(s) if v is False and p != "pass"]
        lines += [f"- {p}" for p in fails[:30]]
    else:
        lines.append("### Sanity\nThe cross-seed check did not run (see the log).")
    reports = load_reports(p for p in report_paths if os.path.exists(p))
    if reports:
        lines += ["", "| Seed | Ends | Run time (s) | Per-seed checks failing |", "|---|---|---:|---|"]
        for r in reports:
            bad = [p for p, v in report_sanity(r).items() if not v]
            lines.append(f"| {r.seed} | {r.end[:10]} | {r.data.get('wallSeconds', '')} | {', '.join(bad) or 'none'} |")
    lines.append("\nThe world report page is under **Artifacts > world-report** on this run.")
    return "\n".join(lines) + "\n"


def main() -> int:
    if len(sys.argv) < 3:
        print(__doc__, file=sys.stderr)
        return 2
    mode, arg, rest = sys.argv[1], sys.argv[2], sys.argv[3:]
    out = {"tests": lambda: tests(arg), "bench": lambda: bench(arg), "sanity": lambda: sanity(arg, rest)}.get(mode)
    if out is None:
        print(f"Unknown mode {mode}", file=sys.stderr)
        return 2
    print(out())
    return 0


if __name__ == "__main__":
    sys.exit(main())
