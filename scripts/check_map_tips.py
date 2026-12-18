"""Check mode registration, keyboard hints and both tooltip paths without launching Godot."""
import re
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "client" / "scripts"
main = (root / "Main.cs").read_text(encoding="utf-8")
view = (root / "MapView.cs").read_text(encoding="utf-8")
tips = (root / "Main.MapTips.cs").read_text(encoding="utf-8")
modes = set(re.findall(r"\w+", re.search(r"enum MapMode\s*\{([^}]+)", view)[1]))
keys = re.findall(r'\(MapMode\.(\w+), "[^"]+"\)', main.split("[] ModeKeys =")[1].split("};")[0])
help_text = main.split('map mode ({key})')[1].split("modes.AddChild")[0]
buttons = re.findall(r'MapMode\.(\w+) => "\\n[^"]+', help_text)
hover = re.findall(r"case MapMode\.(\w+):", tips)
for label, names in (("hotkeys", keys), ("button tips", buttons), ("province tips", hover)):
    if set(names) != modes or len(names) != len(modes):
        raise SystemExit(f"{label}: missing {modes-set(names)}, extra {set(names)-modes}, duplicates {len(names)-len(set(names))}")
    print(f"{label}: {len(names)} of {len(modes)}")
