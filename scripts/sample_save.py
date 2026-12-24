#!/usr/bin/env python3
"""Writes src/Meridian.Sim.Tests/samples/save-vN.br from the current build (docs/SAVES.md). Give a .sav file to pack that one instead."""
import json, gzip, pathlib, subprocess, sys, tempfile

root = pathlib.Path(__file__).resolve().parent.parent
samples = root / "src/Meridian.Sim.Tests/samples"
with tempfile.TemporaryDirectory() as tmp:
    if len(sys.argv) > 1:
        save = pathlib.Path(sys.argv[1])
    else:
        subprocess.run(["dotnet", "run", "--project", str(root / "src/Meridian.Headless"), "-c", "Release", "--", "--seed", "7", "--until", "1999-03-01",
                        "--snapshot-every", "1m", "--snapshot-dir", tmp, "--content", str(root / "content")], check=True, stdout=subprocess.DEVNULL)
        save = sorted(pathlib.Path(tmp).glob("*.sav"))[-1]
    data = gzip.open(save).read()
    version = json.loads(data)["version"]
    out = samples / f"save-v{version}.br"
    if out.exists():
        sys.exit(f"{out.name} already exists. Old samples are never replaced.")
    samples.mkdir(exist_ok=True)
    raw = pathlib.Path(tmp) / "raw"
    raw.write_bytes(data)
    subprocess.run(["node", "-e", "const z=require('zlib'),f=require('fs'),c=z.constants;const d=f.readFileSync(process.argv[1]);"
                    "f.writeFileSync(process.argv[2],z.brotliCompressSync(d,{params:{[c.BROTLI_PARAM_QUALITY]:11,[c.BROTLI_PARAM_LGWIN]:24}}))", str(raw), str(out)], check=True)
    print(out.name, out.stat().st_size)
