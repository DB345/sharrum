"""Play a two-seat turn on a real local host, restart it and verify the checkpoint."""
import json
import os
import re
import subprocess
import tempfile
import urllib.request
from contextlib import contextmanager
from pathlib import Path


@contextmanager
def host(directory):
    env = dict(os.environ, MERIDIAN_SLOT="integration", XDG_DATA_HOME=directory)
    dotnet = ["dotnet", "src/Meridian.Headless/bin/Release/net8.0/Meridian.Headless.dll"]
    proc = subprocess.Popen(dotnet + ["--host", "183,80"], env=env, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    try:
        codes = {}
        address = None
        for line in proc.stdout:
            if line.startswith("Private campaign at "):
                address = line.split()[3]
            match = re.search(r'\[(183|80)\] ([A-F0-9]{32})$', line.strip())
            if match:
                codes[int(match[1])] = match[2]
                if len(codes) == 2:
                    break
            elif "Exception" in line or "error" in line.lower():
                print(line.strip()[:180])
        assert address and len(codes) == 2, "Host did not open the expected seats"

        def send(seat, action="view", revision=0):
            body = json.dumps(dict(action=action, revision=revision)).encode()
            req = urllib.request.Request(address + "/play", data=body,
                    headers={"X-Seat": codes[seat], "Content-Type": "application/json"})
            with urllib.request.urlopen(req, timeout=40) as response:
                view = json.load(response)
                assert not view.get("error"), view.get("error")
                assert view["nation"] == seat
                return view

        yield send, set(codes.values())
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()


def main():
    with tempfile.TemporaryDirectory() as root:
        with host(root) as (play, seats):
            start = play(183)
            vote = play(183, "ready", start["revision"])
            month = play(80, "ready", vote["revision"])
            assert month["date"] != start["date"]
            play(183, "ready", month["revision"])
        save = Path(root)/"Meridian"/"Host"/"campaign-integration.json"
        assert save.stat().st_size > 0
        with host(root) as (play, new_seats):
            assert not seats.intersection(new_seats)
            restored = play(80)
            assert restored["date"] == month["date"]
            assert restored["treasury"] == month["treasury"]
            assert all(not seat["ready"] for seat in restored["seats"])
            print("Host restored two seats and the treasury on", restored["date"],
                  "with fresh codes and clear votes.")


if __name__ == "__main__":
    main()
