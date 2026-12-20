"""List order factories in player-facing code and check coverage across branches."""
from pathlib import Path
import re, sys
root = Path(__file__).resolve().parents[1]
files = root/'client/scripts'
orders = {}
for path in sorted(files.rglob("*.cs")):
    if path.name == 'Main.ClickProbe.cs': continue
    for n,line in enumerate(path.read_text().splitlines(),1):
        if '_runner.Enqueue' in line: continue
        for match in re.finditer(r'\bnew (?:\w+\.)*(\w+Command|Answer|Hold|BidReply|Assess|Respond|Enact|Negotiate|Operations)\b|Ventures\.Order\(', line):
            key = match[1] or 'Ventures.Order'
            orders.setdefault(key,[]).append(f'[{path.name} L{n}](../{path.relative_to(root)}#L{n})')
dest=root/'docs/COMMANDS_6_7.md'
if '--check' in sys.argv:
    missing=set(re.findall(r'^\| `([\w.]+)`',dest.read_text(), re.M))-set(orders)
    if missing: sys.exit('Missing order sites '+str(sorted(missing)))
    print(len(orders),'order families found')
else:
    dest.write_text('''# Campaign order inventory

Read with [the interface audit](UX_AUDIT_6_7.md). Links identify order construction on the indexed branch. One family may contain several actions. Startup fixtures, debug injections and host administration are excluded. A match checks that a call site exists. Reachability and state-dependent choices need rendered tests.

| Order family | Client sites |
| --- | --- |
'''+''.join(f'| `{name}` | {", ".join(orders[name])} |\n' for name in sorted(orders)))
