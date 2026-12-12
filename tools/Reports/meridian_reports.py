"""Shared helpers for reading Meridian headless observer reports.

Standard library only, so the tools run anywhere Python 3.9+ is installed (CI, a laptop, a phone shell).

An observer report (``dotnet run --project src/Meridian.Headless -- --seed N --until DATE --report PATH``)
is a JSON object. Each game system adds a section (``economy``, ``trade``, ``tech``, ``energy``,
``politics``, ``diplomacy``, and later ones) that usually holds a yearly ``series`` list and a
``sanity`` object. These helpers read any section generically, so new phases show up without
code changes here.
"""
from __future__ import annotations

import json
import math
import os
import re
import statistics
from dataclasses import dataclass, field
from typing import Any, Dict, Iterable, Iterator, List, Optional, Tuple

# Top-level keys that are run metadata, not game systems.
META_KEYS = {
    "kind", "seed", "start", "end", "daysSimulated", "monthlyPulses", "yearlyPulses", "stateHash",
    "contentHash", "world", "wallSeconds", "timing", "commandsApplied", "commandsRejected", "events",
    "variables", "snapshots",
}

# Section order for display; unknown sections follow alphabetically.
SECTION_ORDER = ["economy", "trade", "tech", "energy", "politics", "diplomacy", "war", "military", "navy", "air"]


@dataclass
class Report:
    path: str
    data: Dict[str, Any]

    @property
    def seed(self) -> Any:
        return self.data.get("seed", os.path.basename(self.path))

    @property
    def end(self) -> str:
        return str(self.data.get("end", ""))

    def sections(self) -> List[str]:
        names = [k for k, v in self.data.items() if k not in META_KEYS and isinstance(v, dict)]
        return sorted(names, key=section_sort_key)

    def series(self, section: str) -> List[Dict[str, Any]]:
        sec = self.data.get(section)
        if isinstance(sec, dict) and isinstance(sec.get("series"), list):
            return [row for row in sec["series"] if isinstance(row, dict)]
        return []


def section_sort_key(name: str) -> Tuple[int, str]:
    return (SECTION_ORDER.index(name) if name in SECTION_ORDER else len(SECTION_ORDER), name)


def load_report(path: str) -> Report:
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError(f"{path}: not a JSON object")
    return Report(path, data)


def load_reports(paths: Iterable[str]) -> List[Report]:
    reports = [load_report(p) for p in paths]
    reports = [r for r in reports if r.data.get("kind", "observer") == "observer"]
    return sorted(reports, key=lambda r: (str(type(r.seed)), r.seed))


def is_number(v: Any) -> bool:
    return isinstance(v, (int, float)) and not isinstance(v, bool) and math.isfinite(v)


def flatten_numbers(obj: Any, prefix: str = "", max_depth: int = 2) -> Iterator[Tuple[str, float]]:
    """Yield (dotted.key, number) for numbers in a dict, descending into nested dicts.

    Lists are skipped: in report rows they hold per-tier or per-nation detail, not one trend line.
    """
    if not isinstance(obj, dict):
        return
    for k, v in obj.items():
        key = f"{prefix}.{k}" if prefix else str(k)
        if is_number(v):
            yield key, float(v)
        elif isinstance(v, dict) and max_depth > 0:
            yield from flatten_numbers(v, key, max_depth - 1)


def row_year(row: Dict[str, Any]) -> Optional[float]:
    for key in ("date", "year"):
        v = row.get(key)
        if is_number(v):
            return float(v)
        if isinstance(v, str):
            m = re.match(r"^(-?\d{1,4})(?:-(\d{2}))?", v)
            if m:
                year = int(m.group(1))
                month = int(m.group(2) or 1)
                return year + (month - 1) / 12.0
    return None


@dataclass
class Metric:
    """One numeric field of one section, across seeds: {seed: [(year, value), ...]}."""
    section: str
    key: str
    lines: Dict[Any, List[Tuple[float, float]]] = field(default_factory=dict)

    @property
    def label(self) -> str:
        return humanize(self.key)

    def is_flat(self) -> bool:
        values = {v for pts in self.lines.values() for _, v in pts}
        return len(values) <= 1


def collect_metrics(reports: List[Report]) -> Dict[str, List[Metric]]:
    """Return {section: [Metric, ...]} for every numeric series field in any report."""
    out: Dict[str, Dict[str, Metric]] = {}
    for r in reports:
        for section in r.sections():
            for row in r.series(section):
                year = row_year(row)
                if year is None:
                    continue
                for key, value in flatten_numbers(row):
                    if key in ("year",):
                        continue
                    m = out.setdefault(section, {}).setdefault(key, Metric(section, key))
                    m.lines.setdefault(r.seed, []).append((year, value))
    result: Dict[str, List[Metric]] = {}
    for section in sorted(out, key=section_sort_key):
        metrics = [m for m in out[section].values() if not m.is_flat()]
        for m in metrics:
            for pts in m.lines.values():
                pts.sort()
        if metrics:
            result[section] = metrics
    return result


def humanize(key: str) -> str:
    """'gdp' -> 'GDP', 'debtToGdp' -> 'Debt to GDP', 'prices.oil' -> 'Prices: oil'."""
    parts = key.split(".")
    words = []
    for p in parts:
        s = re.sub(r"(?<=[a-z0-9])(?=[A-Z])", " ", p).replace("_", " ").strip()
        s = s[:1].upper() + s[1:]
        for acr in ("Gdp", "Twh", "Gw", "Ai", "Rp", "Pct"):
            s = re.sub(rf"\b{acr}\b", acr.upper(), s)
        words.append(s)
    if len(words) == 1:
        return words[0]
    return words[0] + ": " + " / ".join(w[:1].lower() + w[1:] for w in words[1:])


def find_booleans(obj: Any, prefix: str = "") -> Iterator[Tuple[str, bool]]:
    """Yield (path, bool) for every boolean in a nested JSON value: sanity results are booleans."""
    if isinstance(obj, bool):
        yield prefix, obj
    elif isinstance(obj, dict):
        for k, v in obj.items():
            yield from find_booleans(v, f"{prefix}.{k}" if prefix else str(k))
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            if isinstance(v, (dict, list, bool)):
                # Per-seed lists are labelled by their 'report' field when present.
                label = v.get("report") if isinstance(v, dict) else None
                yield from find_booleans(v, f"{prefix}[{os.path.basename(str(label)) if label else i}]")


def report_sanity(report: Report) -> Dict[str, bool]:
    """Booleans found in each section's own 'sanity' block of one observer report."""
    out: Dict[str, bool] = {}
    for section in report.sections():
        sec = report.data.get(section)
        if isinstance(sec, dict) and "sanity" in sec:
            for path, value in find_booleans(sec["sanity"], section):
                out[path] = value
    return out


def describe(values: List[float]) -> Dict[str, float]:
    vals = sorted(v for v in values if is_number(v))
    if not vals:
        return {}

    def pct(p: float) -> float:
        if len(vals) == 1:
            return vals[0]
        k = (len(vals) - 1) * p
        lo, hi = math.floor(k), math.ceil(k)
        return vals[lo] + (vals[hi] - vals[lo]) * (k - lo)

    return {
        "n": len(vals), "min": vals[0], "p10": pct(0.10), "median": statistics.median(vals),
        "p90": pct(0.90), "max": vals[-1], "mean": statistics.fmean(vals),
    }


def fmt(v: float) -> str:
    """Compact number formatting for tables and labels."""
    if not is_number(v):
        return str(v)
    a = abs(v)
    if a >= 1e12:
        return f"{v / 1e12:.2f}T"
    if a >= 1e9:
        return f"{v / 1e9:.2f}B"
    if a >= 1e6:
        return f"{v / 1e6:.2f}M"
    if a >= 1e4:
        return f"{v / 1e3:.1f}k"
    if a >= 100 or float(v).is_integer():
        return f"{v:.0f}"
    if a >= 1:
        return f"{v:.2f}"
    return f"{v:.3f}"
