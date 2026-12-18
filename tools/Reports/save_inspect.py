#!/usr/bin/env python3
"""Look inside Meridian save files, and find where two saves stop matching.

Usage:
    python3 tools/Reports/save_inspect.py info SAVE
    python3 tools/Reports/save_inspect.py show SAVE [PATH]          e.g. nations[USA].economy
    python3 tools/Reports/save_inspect.py diff SAVE_A SAVE_B [--limit 40] [--tolerance 0]
    python3 tools/Reports/save_inspect.py first-split DIR_A DIR_B   pairs of snapshot saves, by file name

A save is gzip-compressed JSON: {"format": "meridian-save", "version", "contentHash", "stateHash", "state"}.

`diff` walks both states and lists every field that differs, with the path written the way `show`
takes it. Lists of entities are matched by their "id" and labelled with their "name", so a line reads
like `nations[12 Brazil].economy.treasury: 41.2 -> 41.3`.

`first-split` takes two folders of snapshots from runs that should be identical (same seed, same
commands; see scripts/divergence.sh), finds the earliest snapshot date whose state hashes differ,
and diffs that pair. That is where nondeterminism first shows up (CLAUDE.md hard rule 3).

Exit codes: 0 same / ok, 1 different, 2 bad input.
"""
from __future__ import annotations

import argparse
import gzip
import json
import math
import os
import re
import sys
from typing import Any, Dict, Iterator, List, Optional, Tuple

ENTITY_KEYS = ("id", "Id")
NAME_KEYS = ("name", "Name", "realRef")


def load_save(path: str) -> Dict[str, Any]:
    try:
        with gzip.open(path, "rt", encoding="utf-8") as f:
            env = json.load(f)
    except (OSError, json.JSONDecodeError, EOFError) as e:
        raise SystemExit(f"{path}: not a readable Meridian save ({e})")
    if not isinstance(env, dict) or env.get("format") != "meridian-save":
        raise SystemExit(f"{path}: not a Meridian save (format {env.get('format') if isinstance(env, dict) else '?'})")
    return env


def entity_label(item: Any, index: int) -> str:
    if isinstance(item, dict):
        ident = next((item[k] for k in ENTITY_KEYS if k in item), None)
        name = next((item[k] for k in NAME_KEYS if isinstance(item.get(k), str)), None)
        if ident is not None and name:
            return f"{ident} {name}"
        if ident is not None:
            return str(ident)
        if name:
            return name
    return str(index)


def keyed(items: List[Any]) -> Optional[Dict[Any, Tuple[str, Any]]]:
    """Map entity id -> (label, item) when every item is a dict with a unique id; else None."""
    out: Dict[Any, Tuple[str, Any]] = {}
    for i, item in enumerate(items):
        if not isinstance(item, dict):
            return None
        ident = next((item[k] for k in ENTITY_KEYS if k in item), None)
        if ident is None or ident in out:
            return None
        out[ident] = (entity_label(item, i), item)
    return out


def same(a: Any, b: Any, tol: float) -> bool:
    if isinstance(a, bool) or isinstance(b, bool):
        return a is b
    if isinstance(a, (int, float)) and isinstance(b, (int, float)):
        if tol == 0:
            return a == b or (isinstance(a, float) and isinstance(b, float) and math.isnan(a) and math.isnan(b))
        return abs(a - b) <= tol * max(1.0, abs(a), abs(b))
    return a == b


def diff(a: Any, b: Any, path: str, tol: float) -> Iterator[Tuple[str, Any, Any]]:
    if isinstance(a, dict) and isinstance(b, dict):
        for k in sorted(set(a) | set(b), key=str):
            p = f"{path}.{k}" if path else str(k)
            if k not in a:
                yield p, "<missing>", b[k]
            elif k not in b:
                yield p, a[k], "<missing>"
            else:
                yield from diff(a[k], b[k], p, tol)
    elif isinstance(a, list) and isinstance(b, list):
        ka, kb = keyed(a), keyed(b)
        if ka is not None and kb is not None:
            for ident in sorted(set(ka) | set(kb), key=lambda x: (str(type(x)), x)):
                label = (ka.get(ident) or kb.get(ident))[0]
                p = f"{path}[{label}]"
                if ident not in ka:
                    yield p, "<missing>", "<added>"
                elif ident not in kb:
                    yield p, "<present>", "<missing>"
                else:
                    yield from diff(ka[ident][1], kb[ident][1], p, tol)
        else:
            if len(a) != len(b):
                yield f"{path}.length", len(a), len(b)
            for i, (x, y) in enumerate(zip(a, b)):
                yield from diff(x, y, f"{path}[{entity_label(x, i)}]", tol)
    elif not same(a, b, tol):
        yield path, a, b


def short(v: Any, width: int = 80) -> str:
    s = json.dumps(v, separators=(",", ":")) if not isinstance(v, str) else v
    return s if len(s) <= width else s[: width - 3] + "..."


def resolve(state: Any, path: str) -> Any:
    """Follow a path like `nations[12].economy` or `nations[Brazil].economy` (id, name or index)."""
    node = state
    for part in re.findall(r"[^.\[\]]+|\[[^\]]*\]", path):
        if part.startswith("["):
            sel = part[1:-1].strip()
            if not isinstance(node, list):
                raise SystemExit(f"'{sel}' selects from a list, but {type(node).__name__} is here")
            found = None
            for i, item in enumerate(node):
                label = entity_label(item, i)
                ident = label.split(" ", 1)[0]
                if sel in (label, ident) or (isinstance(item, dict) and sel.lower() in
                                             [str(item.get(k, "")).lower() for k in NAME_KEYS]):
                    found = item
                    break
            if found is None and sel.isdigit() and int(sel) < len(node):
                found = node[int(sel)]
            if found is None:
                raise SystemExit(f"Nothing matches [{sel}]")
            node = found
        else:
            if not isinstance(node, dict) or part not in node:
                keys = ", ".join(sorted(node)[:40]) if isinstance(node, dict) else type(node).__name__
                raise SystemExit(f"No field '{part}' here. Fields: {keys}")
            node = node[part]
    return node


def cmd_info(a: argparse.Namespace) -> int:
    env = load_save(a.save)
    st = env.get("state", {})
    clock = st.get("clock", {}) if isinstance(st, dict) else {}
    print(f"file         {a.save} ({os.path.getsize(a.save) // 1024} KB)")
    for k in ("format", "version", "stateHash", "contentHash"):
        print(f"{k:<12} {env.get(k)}")
    print(f"seed         {st.get('seed')}")
    print(f"date         {clock.get('date', clock)}")
    print(f"player       {st.get('playerNation')}")
    print("contents:")
    for k, v in st.items():
        size = len(v) if isinstance(v, (list, dict)) else ""
        print(f"  {k:<28} {type(v).__name__:<5} {size}")
    return 0


def cmd_show(a: argparse.Namespace) -> int:
    env = load_save(a.save)
    node = resolve(env.get("state"), a.path) if a.path else env.get("state")
    if isinstance(node, dict) and a.depth is not None:
        node = {k: (f"<{type(v).__name__} {len(v)}>" if isinstance(v, (dict, list)) else v) for k, v in node.items()}
    print(json.dumps(node, indent=1, ensure_ascii=False)[: a.max_chars])
    return 0


def print_diffs(diffs: List[Tuple[str, Any, Any]], limit: int) -> None:
    by_area: Dict[str, int] = {}
    for p, _, _ in diffs:
        area = re.split(r"[.\[]", p, maxsplit=1)[0]
        by_area[area] = by_area.get(area, 0) + 1
    print(f"{len(diffs)} differences: " + ", ".join(f"{k} {v}" for k, v in sorted(by_area.items(), key=lambda kv: -kv[1])))
    for p, x, y in diffs[:limit]:
        delta = ""
        if isinstance(x, (int, float)) and isinstance(y, (int, float)) and not isinstance(x, bool):
            delta = f"   (diff {y - x:+.6g})"
        print(f"  {p}: {short(x)} -> {short(y)}{delta}")
    if len(diffs) > limit:
        print(f"  ... {len(diffs) - limit} more (use --limit)")


def cmd_diff(a: argparse.Namespace) -> int:
    ea, eb = load_save(a.a), load_save(a.b)
    print(f"A {a.a}: hash {ea.get('stateHash')}")
    print(f"B {a.b}: hash {eb.get('stateHash')}")
    if ea.get("contentHash") != eb.get("contentHash"):
        print("Note: the saves were made with different content (defines or data files changed).")
    sa, sb = ea.get("state"), eb.get("state")
    if a.path:
        sa, sb = resolve(sa, a.path), resolve(sb, a.path)
    diffs = list(diff(sa, sb, a.path or "", a.tolerance))
    if not diffs:
        print("No differences" + (" within tolerance." if a.tolerance else "."))
        return 0
    print_diffs(diffs, a.limit)
    return 1


def snapshot_key(name: str) -> str:
    m = re.search(r"(\d{4}-\d{2}-\d{2})", name)
    return m.group(1) if m else name


def cmd_first_split(a: argparse.Namespace) -> int:
    def index(d: str) -> Dict[str, str]:
        if not os.path.isdir(d):
            raise SystemExit(f"{d}: not a folder")
        return {snapshot_key(f): os.path.join(d, f) for f in os.listdir(d) if f.endswith(".sav")}

    ia, ib = index(a.dir_a), index(a.dir_b)
    common = sorted(set(ia) & set(ib))
    if not common:
        raise SystemExit("No snapshot dates in common.")
    print(f"{len(common)} snapshot pairs, {common[0]} to {common[-1]}")
    previous = None
    for key in common:
        ha, hb = load_save(ia[key]).get("stateHash"), load_save(ib[key]).get("stateHash")
        if ha != hb:
            print(f"First difference: {key}" + (f" (last match {previous})" if previous else " (already different at the first snapshot)"))
            ns = argparse.Namespace(a=ia[key], b=ib[key], path=None, limit=a.limit, tolerance=0.0)
            cmd_diff(ns)
            return 1
        previous = key
    print("All snapshot pairs match: the two runs are identical.")
    return 0


def main(argv: Optional[List[str]] = None) -> int:
    ap = argparse.ArgumentParser(description="Look inside Meridian saves and find where two saves differ.")
    sub = ap.add_subparsers(dest="cmd", required=True)
    p = sub.add_parser("info", help="envelope, date and what the state holds")
    p.add_argument("save")
    p.set_defaults(fn=cmd_info)
    p = sub.add_parser("show", help="print part of the state, e.g. nations[Brazil].economy")
    p.add_argument("save")
    p.add_argument("path", nargs="?")
    p.add_argument("--depth", type=int, help="1 = list fields without expanding them")
    p.add_argument("--max-chars", type=int, default=20000)
    p.set_defaults(fn=cmd_show)
    p = sub.add_parser("diff", help="list the fields that differ between two saves")
    p.add_argument("a")
    p.add_argument("b")
    p.add_argument("--path", help="only compare this part of the state")
    p.add_argument("--limit", type=int, default=40)
    p.add_argument("--tolerance", type=float, default=0.0, help="relative tolerance for numbers (default exact)")
    p.set_defaults(fn=cmd_diff)
    p = sub.add_parser("first-split", help="earliest differing snapshot between two runs' folders")
    p.add_argument("dir_a")
    p.add_argument("dir_b")
    p.add_argument("--limit", type=int, default=40)
    p.set_defaults(fn=cmd_first_split)
    a = ap.parse_args(argv)
    return a.fn(a)


if __name__ == "__main__":
    sys.exit(main())
