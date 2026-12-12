#!/usr/bin/env python3
"""Build a phone-friendly HTML page from Meridian observer reports.

Usage:
    python3 tools/Reports/report_page.py reports/observe_seed*.json \
        [--sanity reports/sanity.json] [--bench reports/bench.json] \
        [--title "Meridian world report"] [--note "commit abc123"] -o reports/world.html

The page is one self-contained HTML file (no downloads, no libraries): a summary card with the
sanity and benchmark results, the largest nations at the end of the run, and a small chart for
every yearly figure each game system reports, one line per seed. New systems (war, navy, ...)
appear automatically once their report section has a "series".
"""
from __future__ import annotations

import argparse
import html
import json
import os
import sys
from typing import Any, Dict, List, Optional, Tuple

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from meridian_reports import (  # noqa: E402
    Metric, Report, collect_metrics, find_booleans, fmt, humanize, load_reports, report_sanity,
)

# Colour-blind-safe line colours (Okabe-Ito), one per seed; repeats after eight seeds.
COLOURS = ["#0072B2", "#E69F00", "#009E73", "#CC79A7", "#56B4E9", "#D55E00", "#F0E442", "#7F7F7F"]

# Figures worth seeing first in each section, when present.
HEADLINE = {
    "economy": ["gdp", "population", "meanTier", "meanStability", "inDefault", "debtToGdp"],
    "trade": ["prices.oil", "oilDemand", "agreements"],
    "tech": ["leaderTechs", "medianTechs"],
    "energy": ["worldTwh", "variableShare", "blackouts", "priceIndex"],
    "politics": ["democracies", "autocracies", "coups", "revolutions"],
    "diplomacy": ["averageOpinion", "alliances", "blocs"],
    "war": ["warsActive", "warsStarted", "battles", "provincesCeded", "occupied", "top3ProvinceShare"],
}

# Units for figures whose scale is not obvious from the name.
UNITS = {("economy", "gdp"): "$ billions, 1999 dollars", ("economy", "population"): "people"}

CSS = """
:root{color-scheme:light dark;--bg:#fafaf7;--fg:#1d1d1b;--muted:#6b6b66;--card:#ffffff;--line:#e3e2dc;--ok:#1a7f37;--bad:#c0392b}
@media (prefers-color-scheme:dark){:root{--bg:#16161a;--fg:#ececea;--muted:#9a9a94;--card:#202026;--line:#34343c;--ok:#4cc26b;--bad:#ff6b5e}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--fg);font:15px/1.45 -apple-system,BlinkMacSystemFont,"Segoe UI",Roboto,sans-serif}
main{max-width:980px;margin:0 auto;padding:14px}
h1{font-size:1.35rem;margin:.2rem 0}h2{font-size:1.1rem;margin:0}
.muted{color:var(--muted);font-size:.88rem}
.card{background:var(--card);border:1px solid var(--line);border-radius:12px;padding:12px 14px;margin:12px 0}
.pill{display:inline-block;border-radius:999px;padding:1px 9px;font-weight:600;font-size:.85rem}
.ok{color:var(--ok)}.bad{color:var(--bad)}.pill.ok{background:color-mix(in srgb,var(--ok) 15%,transparent)}.pill.bad{background:color-mix(in srgb,var(--bad) 15%,transparent)}
table{border-collapse:collapse;width:100%;font-size:.9rem}td,th{padding:4px 6px;border-bottom:1px solid var(--line);text-align:left}td.n,th.n{text-align:right;font-variant-numeric:tabular-nums}
.scroll{overflow-x:auto}
details{background:var(--card);border:1px solid var(--line);border-radius:12px;margin:12px 0}
summary{cursor:pointer;padding:12px 14px;font-weight:600;font-size:1.05rem;list-style:none}summary::-webkit-details-marker{display:none}
summary::after{content:"+";float:right;color:var(--muted)}details[open] summary::after{content:"\\2212"}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(280px,1fr));gap:10px;padding:0 12px 12px}
.chart{border:1px solid var(--line);border-radius:10px;padding:8px}
.chart h3{font-size:.9rem;margin:0 0 2px;font-weight:600}
.chart .val{font-size:.8rem;color:var(--muted);min-height:1.2em;font-variant-numeric:tabular-nums}
svg{width:100%;height:auto;display:block;touch-action:pan-y}
svg text{fill:var(--muted);font-size:10px}svg .axis{stroke:var(--line)}svg .cursor{stroke:var(--muted);stroke-dasharray:3 3}
.legend span{display:inline-flex;align-items:center;margin-right:10px;font-size:.85rem}.legend i{width:14px;height:3px;border-radius:2px;margin-right:4px;display:inline-block}
ul.fails{margin:.3rem 0 0;padding-left:1.1rem}
"""

JS = """
document.querySelectorAll('svg[data-series]').forEach(function(svg){
  var d=JSON.parse(svg.getAttribute('data-series'));var out=svg.parentNode.querySelector('.val');
  var cur=svg.querySelector('.cursor');
  function show(evt){
    var r=svg.getBoundingClientRect();var x=(evt.clientX-r.left)/r.width*d.w;
    if(x<d.l||x>d.w-d.r){return}
    var year=d.x0+(x-d.l)/(d.w-d.l-d.r)*(d.x1-d.x0);
    var parts=[];var best=null;
    d.lines.forEach(function(line){var p=null,bd=1e9;line.pts.forEach(function(q){var dd=Math.abs(q[0]-year);if(dd<bd){bd=dd;p=q}});
      if(p){parts.push('<b style="color:'+line.c+'">'+line.s+'</b> '+p[1]);if(best===null)best=p[0]}});
    if(best!==null){out.innerHTML=Math.floor(best)+': '+parts.join(' · ');
      var cx=d.l+(best-d.x0)/(d.x1-d.x0)*(d.w-d.l-d.r);cur.setAttribute('x1',cx);cur.setAttribute('x2',cx);cur.style.display='';}
  }
  svg.addEventListener('pointermove',show);svg.addEventListener('pointerdown',show);
});
"""


def nice_ticks(lo: float, hi: float) -> Tuple[float, float]:
    if hi == lo:
        pad = abs(hi) * 0.1 or 1.0
        return lo - pad, hi + pad
    return lo, hi


def chart_svg(metric: Metric, seed_colours: Dict[Any, str]) -> str:
    w, h, l, r, t, b = 320, 150, 40, 8, 8, 18
    pts_all = [p for pts in metric.lines.values() for p in pts]
    x0 = min(p[0] for p in pts_all)
    x1 = max(p[0] for p in pts_all)
    if x1 == x0:
        x1 = x0 + 1
    y0, y1 = nice_ticks(min(p[1] for p in pts_all), max(p[1] for p in pts_all))
    if y0 > 0 and y0 < (y1 - y0) * 0.6:
        y0 = 0.0  # Anchor at zero when that costs little resolution.

    def sx(x: float) -> float:
        return l + (x - x0) / (x1 - x0) * (w - l - r)

    def sy(y: float) -> float:
        return t + (1 - (y - y0) / (y1 - y0)) * (h - t - b)

    parts = [f'<line class="axis" x1="{l}" y1="{h - b}" x2="{w - r}" y2="{h - b}"/>',
             f'<line class="axis" x1="{l}" y1="{t}" x2="{l}" y2="{h - b}"/>']
    for frac in (0.0, 0.5, 1.0):
        yv = y0 + (y1 - y0) * frac
        parts.append(f'<text x="{l - 4}" y="{sy(yv) + 3:.1f}" text-anchor="end">{html.escape(fmt(yv))}</text>')
    for xv in sorted({x0, (x0 + x1) / 2, x1}):
        parts.append(f'<text x="{sx(xv):.1f}" y="{h - 4}" text-anchor="middle">{int(round(xv))}</text>')
    data_lines = []
    for seed, pts in metric.lines.items():
        c = seed_colours.get(seed, "#888")
        path = " ".join(f"{'M' if i == 0 else 'L'}{sx(x):.1f},{sy(y):.1f}" for i, (x, y) in enumerate(pts))
        parts.append(f'<path d="{path}" fill="none" stroke="{c}" stroke-width="1.6" stroke-linejoin="round"/>')
        data_lines.append({"s": f"seed {seed}", "c": c, "pts": [[round(x, 1), fmt(y)] for x, y in pts]})
    parts.append(f'<line class="cursor" x1="0" y1="{t}" x2="0" y2="{h - b}" style="display:none"/>')
    payload = {"w": w, "l": l, "r": r, "x0": x0, "x1": x1, "lines": data_lines}
    return (f'<svg viewBox="0 0 {w} {h}" role="img" aria-label="{html.escape(metric.label)}" '
            f"data-series='{html.escape(json.dumps(payload, separators=(',', ':')), quote=True)}'>"
            + "".join(parts) + "</svg>")


def ordered_metrics(section: str, metrics: List[Metric]) -> List[Metric]:
    first = HEADLINE.get(section, [])
    rank = {k: i for i, k in enumerate(first)}
    return sorted(metrics, key=lambda m: (rank.get(m.key, len(rank)), m.key.count("."), m.key.lower()))


def sanity_card(sanity: Optional[Dict[str, Any]], reports: List[Report]) -> str:
    rows = []
    if sanity is not None:
        ok = bool(sanity.get("pass"))
        fails = [p for p, v in find_booleans(sanity) if v is False and p != "pass"]
        rows.append(f'<p>Cross-seed sanity checks: <span class="pill {"ok" if ok else "bad"}">{"pass" if ok else "fail"}</span></p>')
        if fails:
            rows.append('<ul class="fails">' + "".join(f"<li>{html.escape(f)}</li>" for f in fails[:30]) + "</ul>")
    else:
        fails = []
        for r in reports:
            for p, v in report_sanity(r).items():
                if v is False:
                    fails.append(f"seed {r.seed}: {p}")
        label = "ok" if not fails else "bad"
        rows.append(f'<p>Per-seed sanity checks: <span class="pill {label}">{"pass" if not fails else f"{len(fails)} failing"}</span></p>')
        if fails:
            rows.append('<ul class="fails">' + "".join(f"<li>{html.escape(f)}</li>" for f in fails[:30]) + "</ul>")
    return "".join(rows)


def bench_card(bench: Optional[Dict[str, Any]]) -> str:
    if not bench or not isinstance(bench.get("checks"), list):
        return ""
    ok = bool(bench.get("withinBudget"))
    rows = "".join(
        f'<tr><td>{html.escape(str(c.get("metric")))}</td><td class="n">{fmt(c.get("value", 0))}</td>'
        f'<td class="n">{fmt(c.get("budget", 0))}</td><td class="{"ok" if c.get("pass") else "bad"}">{"OK" if c.get("pass") else "over"}</td></tr>'
        for c in bench["checks"])
    return (f'<div class="card"><h2>Performance <span class="pill {"ok" if ok else "bad"}">'
            f'{"within budget" if ok else "over budget"}</span></h2>'
            f'<p class="muted">{bench.get("years", "?")} game years on seed {bench.get("seed", "?")}, {bench.get("wallSeconds", "?")} s</p>'
            f'<div class="scroll"><table><tr><th>Measure</th><th class="n">Value</th><th class="n">Budget</th><th></th></tr>{rows}</table></div></div>')


def nations_card(report: Report, top: int = 12) -> str:
    econ = report.data.get("economy")
    nations = econ.get("nations") if isinstance(econ, dict) else None
    if not isinstance(nations, list) or not nations:
        return ""

    def end_gdp(n: Dict[str, Any]) -> float:
        g = n.get("gdp")
        return float(g[-1]) if isinstance(g, list) and g else float(g or 0)

    rows = []
    for n in sorted(nations, key=end_gdp, reverse=True)[:top]:
        pop = n.get("population")
        pop_end = pop[-1] if isinstance(pop, list) and pop else pop
        g = n.get("gdp")
        g0 = g[0] if isinstance(g, list) and g else None
        tier = n.get("tier")
        tier_end = tier[-1] if isinstance(tier, list) and tier else tier
        rows.append(
            f'<tr><td>{html.escape(str(n.get("name", n.get("id"))))}</td><td class="n">{fmt(end_gdp(n))}</td>'
            f'<td class="n">{fmt(g0) if g0 is not None else ""}</td><td class="n">{fmt(pop_end or 0)}</td>'
            f'<td class="n">{html.escape(str(tier_end))}</td><td class="n">{html.escape(str(n.get("rating", "")))}</td></tr>')
    return (f'<div class="card"><h2>Largest economies in {html.escape(report.end[:4])} (seed {report.seed})</h2>'
            '<p class="muted">GDP in billions of 1999 dollars.</p><div class="scroll"><table>'
            '<tr><th>Nation</th><th class="n">GDP</th><th class="n">1999</th><th class="n">People</th><th class="n">Tier</th><th class="n">Rating</th></tr>'
            + "".join(rows) + "</table></div></div>")


def build_page(reports: List[Report], sanity: Optional[Dict[str, Any]], bench: Optional[Dict[str, Any]],
               title: str, note: str) -> str:
    seeds = [r.seed for r in reports]
    seed_colours = {s: COLOURS[i % len(COLOURS)] for i, s in enumerate(seeds)}
    metrics = collect_metrics(reports)
    ends = sorted({r.end for r in reports})
    summary = [f'<div class="card"><h1>{html.escape(title)}</h1>',
               f'<p class="muted">{len(reports)} seed{"s" if len(reports) != 1 else ""}, 1999 to {html.escape(", ".join(e[:10] for e in ends))}'
               + (f" · {html.escape(note)}" if note else "") + "</p>",
               sanity_card(sanity, reports),
               '<div class="legend">' + "".join(f'<span><i style="background:{seed_colours[s]}"></i>seed {html.escape(str(s))}</span>' for s in seeds) + "</div>",
               '<p class="muted">Tap or drag on a chart to read the values for a year.</p></div>']
    body = ["".join(summary), bench_card(bench)]
    if reports:
        body.append(nations_card(reports[0]))
    for i, (section, ms) in enumerate(metrics.items()):
        charts = []
        for m in ordered_metrics(section, ms):
            unit = UNITS.get((section, m.key))
            label = f"{m.label} ({unit})" if unit else m.label
            charts.append(f'<div class="chart"><h3>{html.escape(label)}</h3>{chart_svg(m, seed_colours)}<div class="val"></div></div>')
        body.append(f'<details{" open" if i == 0 else ""}><summary>{html.escape(humanize(section))} '
                    f'<span class="muted">({len(ms)} charts)</span></summary><div class="grid">{"".join(charts)}</div></details>')
    return ("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">"
            "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">"
            f"<title>{html.escape(title)}</title><style>{CSS}</style></head><body><main>"
            + "".join(body) + f"</main><script>{JS}</script></body></html>")


def load_json(path: Optional[str]) -> Optional[Dict[str, Any]]:
    if not path or not os.path.exists(path):
        return None
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def main(argv: Optional[List[str]] = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("reports", nargs="+", help="observer report JSON files (one per seed)")
    ap.add_argument("--sanity", help="cross-seed sanity JSON from --sanity (optional)")
    ap.add_argument("--bench", help="benchmark JSON from --bench --report (optional)")
    ap.add_argument("--title", default="Meridian world report")
    ap.add_argument("--note", default="", help="extra text for the header, e.g. a commit")
    ap.add_argument("-o", "--out", default="reports/world.html")
    a = ap.parse_args(argv)
    reports = load_reports(p for p in a.reports if os.path.exists(p))
    if not reports:
        print("No observer reports found.", file=sys.stderr)
        return 2
    page = build_page(reports, load_json(a.sanity), load_json(a.bench), a.title, a.note)
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with open(a.out, "w", encoding="utf-8") as f:
        f.write(page)
    n = sum(len(v) for v in collect_metrics(reports).values())
    print(f"Wrote {a.out}: {len(reports)} seeds, {n} charts, {len(page) // 1024} KB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
