#!/usr/bin/env python3
"""Balance sweep: tries values for defines.json keys and reports which settings pass the sanity checks.

Usage:
  python3 scripts/sweep.py [--until 2100-01-01] [--seeds "1 2 3 4 5"] [--grid] KEY=V1,V2,... [KEY=...]

Examples:
  python3 scripts/sweep.py military.war_exhaustion_monthly=0.2,0.3,0.4
  python3 scripts/sweep.py --grid --seeds "1 2 3" a.x=1,2 b.y=0.5,0.7

Each setting runs scripts/observe.sh against a scratch copy of content/ (only defines.json changes;
content/ itself is never touched). By default each key is varied on its own, with the others left at their
current values; --grid tries every combination. A baseline run with no changes comes first.

Output: one table, printed and saved to reports/sweep.md, with the failing checks for each setting.
Iterate with 3-5 seeds and short runs; use many seeds only to confirm the final choice.
"""
import argparse
import itertools
import json
import os
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def parse_value(text):
    try:
        return json.loads(text)
    except json.JSONDecodeError:
        return text


def set_key(defines, dotted, value):
    node = defines
    parts = dotted.split(".")
    for p in parts[:-1]:
        if p not in node or not isinstance(node[p], dict):
            sys.exit(f"Unknown defines section: {dotted}")
        node = node[p]
    if parts[-1] not in node:
        sys.exit(f"Unknown defines key: {dotted}")
    node[parts[-1]] = value


def scratch_content(changes):
    src = os.path.join(ROOT, "content")
    dst = tempfile.mkdtemp(prefix="sweep_content_")
    for name in os.listdir(src):
        if name == "defines.json":
            continue
        os.symlink(os.path.join(src, name), os.path.join(dst, name))
    with open(os.path.join(src, "defines.json"), encoding="utf-8") as fh:
        defines = json.load(fh)
    for k, v in changes:
        set_key(defines, k, v)
    with open(os.path.join(dst, "defines.json"), "w", encoding="utf-8") as fh:
        json.dump(defines, fh, indent=2)
    return dst


def run(changes, until, seeds):
    content = scratch_content(changes)
    try:
        env = dict(os.environ, CONTENT=content, SEEDS=seeds, VERBOSE="0")
        proc = subprocess.run(["bash", "scripts/observe.sh", until], cwd=ROOT, env=env,
                              capture_output=True, text=True)
        if proc.returncode not in (0, 4):
            sys.exit(proc.stderr or proc.stdout or "Observer failed before sanity checks")
        if any(w in proc.stdout for w in ("ERROR", "observer run failed")):
            return "ERROR", ["observer run crashed; see reports/observe_seed*.log"]
        summary = subprocess.run([sys.executable, "scripts/sanity_summary.py", "reports/sanity.json"],
                                 cwd=ROOT, capture_output=True, text=True)
        lines = summary.stdout.strip().splitlines()
        fails = [l.strip()[2:] for l in lines[1:] if l.strip().startswith("- ")]
        return ("PASS" if summary.returncode == 0 else "FAIL"), fails
    finally:
        shutil.rmtree(content, ignore_errors=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--until", default="2100-01-01")
    ap.add_argument("--seeds", default="1 2 3 4 5")
    ap.add_argument("--skip-baseline", action="store_true", help="reuse a previously measured baseline")
    ap.add_argument("--grid", action="store_true", help="try every combination instead of one key at a time")
    ap.add_argument("params", nargs="+", metavar="KEY=V1,V2")
    args = ap.parse_args()

    axes = []
    for p in args.params:
        if "=" not in p:
            sys.exit(f"Expected KEY=V1,V2,...: {p}")
        k, vals = p.split("=", 1)
        axes.append((k, [parse_value(v) for v in vals.split(",")]))

    configs = [] if args.skip_baseline else [[]]
    if args.grid:
        configs += [list(zip([k for k, _ in axes], combo)) for combo in itertools.product(*[v for _, v in axes])]
    else:
        configs += [[(k, v)] for k, vals in axes for v in vals]

    rows = []
    for changes in configs:
        label = ", ".join(f"{k}={json.dumps(v)}" for k, v in changes) or "baseline"
        print(f"running: {label}", flush=True)
        result, fails = run(changes, args.until, args.seeds)
        rows.append((label, result, fails))

    out = [f"# Sweep: until {args.until}, seeds {args.seeds}", "",
           "| Setting | Result | Failing checks |", "|---|---|---|"]
    for label, result, fails in rows:
        out.append(f"| {label} | {result} | {'; '.join(fails) or '—'} |")
    text = "\n".join(out) + "\n"
    os.makedirs(os.path.join(ROOT, "reports"), exist_ok=True)
    with open(os.path.join(ROOT, "reports", "sweep.md"), "w", encoding="utf-8") as fh:
        fh.write(text)
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
