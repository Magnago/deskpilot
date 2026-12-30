import unittest

import continuity_report as report
from test_circuit_report import sample


def build():
    runs = [sample(98), sample(100,"Balanced"), sample(105)]
    for i, run in enumerate(runs):
        run.update(controller="8.8.1.0" if i < 2 else "8.9.0.0", plannedMinutes=30,
                   elapsedSeconds=1804, fixture="A"*64, planner="Terra Medium")
        run["study"]["protocol"]="Continuity-1"
        for row in run["study"]["rows"]:
            row.update(layout="alternate", route="field type file", preserved=True,
                       retained=4 if row["interrupted"] else None,
                       unlockDelayMs=1350 if row["interrupted"] else None,
                       longestGapMs=1600, logTravel=0, logStops=0, firstReadMs=2500, meanStepPx=25)
    return runs


class ContinuityTests(unittest.TestCase):
    def test_longer_matched_prefix(self):
        report_text=report.render(build())
        self.assertIn("98 cases",report_text)
        self.assertIn("14/14",report_text)
        self.assertIn("97/98",report_text)
        self.assertIn("30 min",report_text)

    def test_two_modes(self):
        runs=build()
        runs[0]["controller"]="8.9.0.0"
        runs[1].update(pace="Robot",controller="8.10.0.0",controllerBuild="A"*64)
        runs[2]["controllerBuild"]="A"*64
        runs[2]["controller"]="8.10.0.0"
        self.assertIn("8.9.0 Humanized baseline",report.render(runs))
        self.assertIn("Robot",report.dashboard(runs))
        self.assertNotIn("Balanced",report.render(runs))
        runs[2]["controllerBuild"]="F"*64
        with self.assertRaises(ValueError):
            report.render(runs)
        runs[2]["controllerBuild"]="A"*64
        runs[2]["controller"]="8.10.1.0"
        with self.assertRaises(ValueError):
            report.render(runs)

    def test_reject_unmatched(self):
        for key, value in [("fixture","C"*64),("controller","8.8.1.0"),
                           ("elapsedSeconds",1799),("plannedMinutes",0),("planner","Other")]:
            runs=build()
            runs[2][key]=value
            with self.assertRaises(ValueError):
                report.render(runs)

    def test_dashboard_uses_only_aggregate_fields(self):
        runs=build()
        runs[0]["study"]["rows"][0]["draft"]="hidden sample"
        runs[0]["study"]["rows"][0]["route"]="</script><script>malicious"
        page=report.dashboard(runs)
        self.assertNotIn("hidden sample",page)
        self.assertNotIn("</script><script>malicious",page)
        self.assertNotIn("@@PAYLOAD@@",page)
        self.assertIn("Candidate Humanized",page)

    def test_retries(self):
        runs=build()
        runs[1]["outcomes"][40]["editRetry"]="key space"
        self.assertIn("case 41 (key space)",report.render(runs))
        runs[1]["outcomes"][40]["editRetry"]="key ctrl+v"
        with self.assertRaises(ValueError):
            report.render(runs)

    def test_incomplete(self):
        for key, value in [("layout","standard"), ("preserved",None),
                           ("focusLoss",1), ("retained",None), ("route","")]:
            runs=build()
            runs[1]["study"]["rows"][6][key]=value
            with self.assertRaises(ValueError):
                report.render(runs)


if __name__=="__main__":
    unittest.main()
