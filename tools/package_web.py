#!/usr/bin/env python3
"""Packages a Godot web export for hosts with a per-file size limit (such as Claude artifacts).

Files over the limit are split into NAME.part1, NAME.part2, ...; a small script added to index.html
rebuilds them in the browser when the whole file is missing. Usage:

    python3 tools/package_web.py build-export/web [--limit-mib 30]
"""
import argparse
import html
import os
import sys

SHIM = """<script>
// Added by tools/package_web.py: rejoin files that were split to fit the host's size limit.
(() => {
  const realFetch = window.fetch.bind(window);
  window.fetch = async (input, init) => {
    const res = await realFetch(input, init);
    const url = typeof input === 'string' ? input : input.url;
    if (res.ok || !/\\.wasm($|\\?)/.test(url)) return res;
    const parts = [];
    for (let i = 1; ; i++) {
      const p = await realFetch(url + '.part' + i, init);
      if (!p.ok) break;
      parts.push(await p.arrayBuffer());
    }
    if (!parts.length) return res;
    return new Response(new Blob(parts), { status: 200, headers: { 'Content-Type': 'application/wasm' } });
  };
})();
</script>
"""

DESCRIPTION = ("Sharrum, a Bronze Age grand strategy game in development, running in the browser. "
               "Watch the realms of the Aegean and Anatolia from 1350 BCE, or rule one by setting its grain tax, "
               "palace rations and famine relief, on a painted parchment map you pan and pinch. "
               "A play-test build of a historical strategy simulation.")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("export_dir")
    ap.add_argument("--limit-mib", type=float, default=30.0)
    args = ap.parse_args()
    limit = int(args.limit_mib * 1024 * 1024)
    index = os.path.join(args.export_dir, "index.html")
    if not os.path.isfile(index):
        print("no index.html in", args.export_dir, file=sys.stderr)
        return 1

    for name in sorted(os.listdir(args.export_dir)):
        path = os.path.join(args.export_dir, name)
        if not os.path.isfile(path) or os.path.getsize(path) <= limit or ".part" in name:
            continue
        with open(path, "rb") as f:
            data = f.read()
        n = 0
        for n, start in enumerate(range(0, len(data), limit), 1):
            with open(f"{path}.part{n}", "wb") as out:
                out.write(data[start:start + limit])
        os.remove(path)
        print(f"split {name} ({len(data) / 1048576:.1f} MiB) into {n} parts")

    with open(index, encoding="utf-8") as f:
        page = f.read()
    if "tools/package_web.py" not in page:
        head = SHIM + f'<meta name="claude:search" content="{html.escape(DESCRIPTION)}">\n'
        page = page.replace("<head>", "<head>\n" + head, 1)
        with open(index, "w", encoding="utf-8") as f:
            f.write(page)
        print("added the rejoin script to index.html")
    return 0


if __name__ == "__main__":
    sys.exit(main())
