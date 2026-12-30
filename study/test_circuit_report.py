import json
from pathlib import Path
import tempfile
import unittest
import circuit_report as report


def sample(count=14, pace="Humanized"):
    rows, outcomes = [], []
    for i in range(1,count+1):
        rows.append(dict(task=i, kind=report.KINDS[(i-1)%7], success=i!=3, trusted=True,
                         elapsedMs=9000, firstActionMs=2300, clicks=2, pathPx=320, moveSamples=60,
                         letters=0, wheelEvents=0, reversals=0, corrections=0, focusLoss=0,
                         views=1, holdMs=None, intervalMs=None, overlapFraction=None, resumeMs=None,
                         clickHoldMs=0, interrupted=i%7==0))
        outcomes.append(dict(index=i, success=i!=3, advanced=True, released=True,
                             seconds=9, inference=5, calls=3, load=0, layouts=1))
    return dict(pace=pace,study=dict(protocol="DeskLab-1", viewport=[1100,720,1], rows=rows),
                outcomes=outcomes,elapsedSeconds=count*9+3)


class CircuitTests(unittest.TestCase):
    def read(self, run):
        with tempfile.TemporaryDirectory() as tmp:
            file = Path(tmp)/"sample.json"
            file.write_text(json.dumps(run),encoding="utf-8")
            return report.load_run(file,"Humanized")

    def test_prefix_keeps_failures_zeros_and_missing(self):
        text = report.compare([self.read(sample()),sample(16,"Balanced"),self.read(sample(20))])
        self.assertIn("13/14",text)
        self.assertIn("19/20",text)
        self.assertIn("0.00 | —",text)
        self.assertIn("Incorrect filed cases across the run — 3.",text)
        self.assertIn("14 cases",text)

    def test_order(self):
        run=sample()
        run["study"]["rows"].reverse()
        with self.assertRaises(ValueError):
            self.read(run)

    def test_viewport(self):
        run=sample()
        run["study"]["viewport"][2]=1.25
        with self.assertRaises(ValueError):
            report.compare([sample(),sample(),run])

    def test_wrong_or_inconsistent(self):
        for k,v in (("success",False),("index",2),("seconds",float("nan")),("advanced",False)):
            run=sample()
            run["outcomes"][0][k]=v
            with self.assertRaises(ValueError):
                self.read(run)

    def test_missing_interrupt(self):
        run=sample()
        run["study"]["rows"][6]["interrupted"]=False
        with self.assertRaises(ValueError):
            self.read(run)

    def test_incomplete_attempt(self):
        run=sample()
        run["outcomes"].append(dict(seconds=1,advanced=False,released=False))
        text=report.compare([self.read(run),sample(),sample()])
        self.assertIn("| no | 1 | 1 |",text)


if __name__ == "__main__":
    unittest.main()
