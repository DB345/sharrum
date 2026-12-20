"""Exercise a named host on loopback, then verify a real process restart. Keep seat codes private."""
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import urllib.request
from contextlib import contextmanager

@contextmanager
def host(home, resumed=False):
    process = subprocess.Popen(
        ["dotnet", "src/Meridian.Headless/bin/Release/net8.0/Meridian.Headless.dll", "--host", "183,80"],
        env={**os.environ, "MERIDIAN_SLOT":"review", "XDG_DATA_HOME":home},
        stdout=subprocess.PIPE, text=True)
    try:
        seats = {}
        for line in process.stdout:
            match = re.search(r"\[(\d+)\] ([0-9A-F]{32})", line)
            if match:
                seats[int(match[1])] = match[2]
            if len(seats)==2:
                break
        assert set(seats)=={80,183}, "Host did not start both seats"
        def submit(nation, action="view", **values):
            payload = {"action":action,"revision":0,**values}
            request = urllib.request.Request("http://127.0.0.1:5080/play", json.dumps(payload).encode(),
                {"Content-Type":"application/json","X-Seat":seats[nation]})
            with urllib.request.urlopen(request, timeout=60) as response:
                status=json.load(response)
            assert status["nation"]==nation and not status["error"],status.get("error")
            return status
        if os.environ.get("MERIDIAN_SESSION") == "join" and resumed:
            # Only the restarted host runs the rendered client. Never log seat secrets.
            subprocess.run(["xvfb-run","-a","-s","-screen 0 1920x1080x24",os.environ["GODOT"],
                "--path","client","--resolution","1600x900","--audio-driver","Dummy",
                "--","--nation","183","--zoom","5","--click-probe"],
                check=True, timeout=290, env={**os.environ,"MERIDIAN_TEST_SEAT":seats[183]})
        yield submit
    finally:
        process.terminate()
        process.wait(timeout=20)

with tempfile.TemporaryDirectory() as home:
    with host(home) as submit:
        first=submit(183)
        rate=0.28 if abs(first['taxRate']-0.28)>0.001 else 0.29
        change=submit(183,"tax",rate=rate,revision=first["revision"])
        assert abs(change['taxRate']-rate)<1e-6
        vote=submit(183,"ready",revision=change["revision"])
        after=submit(80,"ready",revision=vote["revision"])
        assert first["date"]!=after["date"]
        saved=submit(183)
        submit(183,"ready",revision=saved["revision"])
    assert list(Path(home).rglob("campaign-review.json"))
    with host(home, resumed=True) as submit:
        current=submit(183)
        for field in ("nation","date","gdp","taxRate","treasury"):
            assert saved[field]==current[field],field
        assert not any(seat["ready"] for seat in current["seats"])
        assert submit(80)["date"]==current["date"]
        print("Two-seat tax order, month close and host restart verified",current["date"])
