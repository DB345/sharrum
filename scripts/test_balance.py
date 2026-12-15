"""Tests for the Phase 18 summary. Run with python3 scripts/test_balance.py."""
import json
import tempfile
import unittest
from pathlib import Path

from balance import AREAS, ROOT, summarize


class BalanceTests(unittest.TestCase):
    def setUp(self):
        self.defines = json.loads((ROOT / "content/defines.json").read_text())
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.campaign = {k: {"sanity": {}} for k in AREAS}
        decades = {str(y): 20 for y in range(2000, 2200, 10)}
        self.campaign.update(seed=1, start="1999-01-01", end="2200-01-01", contentHash="baseline",
            climate=dict(targetYearTemperature=2.5, temperature=4, noSolutions=False),
            workforce=dict(opened=1, firstAutomation=2070), intelligence={"pass": True},
            deterrence={"pass": True}, strategy=dict(initial=[1, 2, 3], final=[1, 2, 4],
            minimum=190, maximum=210, largestShare=.3))
        self.campaign["war"].update(series=[dict(warsStarted=400)], warsByDecade=decades,
                                    sanity={"longWar": {"long": False}})
        self.campaign["politics"].update(series=[dict(governmentChanges=400, nations=200)],
            changesByDecade=decades, sanity={"newNations2100": {"count": 3, "pass": True}})
        self.campaign["trade"]["sanity"]["oilPeak"] = {"peakYear": 2040, "pass": True}
        self.campaign["corporations"]["series"] = [dict(corporations=22)]
        self.campaign["economy"]["sanity"]["bankruptNations"] = []

    def save(self, seed):
        path = Path(self.folder.name) / f"{seed}.json"
        path.write_text(json.dumps(dict(self.campaign, seed=seed)))
        return path

    def test_joint_threshold_and_membership(self):
        paths = [self.save(i) for i in range(4)]
        self.campaign["strategy"]["final"] = [3, 1, 2]
        paths.append(self.save(4))
        text, passed = summarize(paths, self.defines)
        self.assertTrue(passed)
        self.assertIn("4 of 5 (80%)", text)
        self.campaign["strategy"]["final"] = [1, 2, 4]
        self.campaign["climate"]["targetYearTemperature"] = 1.8
        self.save(0)
        self.assertFalse(summarize(paths, self.defines)[1])

    def test_rejects_partial_duplicate_and_mixed_runs(self):
        first = self.save(1)
        with self.assertRaises(ValueError):
            summarize([first, first], self.defines)
        self.campaign["contentHash"] = "other"
        with self.assertRaises(ValueError):
            summarize([first, self.save(2)], self.defines)
        self.campaign["end"] = "2100-01-01"
        with self.assertRaises(ValueError):
            summarize([self.save(3)], self.defines)


if __name__ == "__main__":
    unittest.main()
