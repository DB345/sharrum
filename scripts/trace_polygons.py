"""Instrument a disposable CI checkout to identify degenerate draw calls."""
from pathlib import Path
import re

root = Path("client/scripts")
for path in root.rglob("*.cs"):
    before = path.read_text(encoding="utf-8")
    after = re.sub(r"(?:(\w+)\.)?DrawColoredPolygon\(",
                   lambda m: "global::PolygonProbe.Paint(" + (m[1] or "this") + ", ", before)
    if before != after:
        path.write_text(after, encoding="utf-8")
(root / "PolygonProbe.cs").write_text("""
using Godot;
using System.Runtime.CompilerServices;
internal static class PolygonProbe
{
    public static void Paint(CanvasItem canvas, Vector2[] shape, Color color,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (Geometry2D.TriangulatePolygon(shape).Length == 0)
            GD.Print($"POLYGON {file}:{line} {string.Join<Vector2>(",", shape)}");
        canvas.DrawColoredPolygon(shape, color);
    }
}
""", encoding="utf-8")
