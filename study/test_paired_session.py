import unittest
from test_continuity_report import build
from paired_session import pairs, delta, summary, LAYOUTS, CYCLE


def sessions():
    runs=build()
    runs[0]["controller"]="8.9.0.0"
    for run,mode in zip(runs[1:],["Robot","Humanized"]):
        run.update(pace=mode,controller="8.10.0.0",controllerBuild="B"*64)
    for r in runs:
        for i,row in enumerate(r["study"]["rows"]):
            order,task=divmod(i,7)
            row["layout"]=LAYOUTS[(order+task)%4]
            if row["interrupted"]:
                row.update(retained=(3,7,11,5)[order%4],resumeMs=1250)
    return runs


class PairedSessionTests(unittest.TestCase):
    def test_last_matches_include_incomplete_order(self):
        run=sessions()[0]
        found=pairs(run,97)
        self.assertEqual(len(found),CYCLE)
        self.assertEqual({b for a,b in found},set(range(97-CYCLE,97)))
        self.assertTrue(all((b-a)%CYCLE==0 for a,b in found))
        with self.assertRaises(ValueError):pairs(run,55)

    def test_pair_before_aggregation(self):
        run=sessions()[0]
        for i,value in enumerate([100,500,300,120,1000,280]):
            run["study"]["rows"][i]["firstActionMs"]=value
        self.assertEqual(delta(run,[(0,3),(1,4),(2,5)],"firstActionMs"),"+20.00 (3)")
        run["study"]["rows"][3]["meanStepPx"]=None
        self.assertEqual(delta(run,[(0,3),(1,4)],"meanStepPx"),"+0.00 (1)")
        run["study"]["rows"][3]["longestGapMs"]=0
        self.assertEqual(delta(run,[(0,3)],"longestGapMs"),"—")

    def test_missing_and_mismatched(self):
        for key,value in [("layout","compact"),("retained",11),("resumeMs",None)]:
            run=sessions()[0]
            if key=="layout":value="standard"
            run["study"]["rows"][6][key]=value
            with self.assertRaises(ValueError):summary([run])
        runs=sessions()
        runs[2]["study"]["viewport"][2]=2
        with self.assertRaises(ValueError):summary(runs)

    def test_keep_unmatched_failures(self):
        runs=sessions()
        last=runs[-1]
        last["study"]["rows"][103]["preserved"]=False
        last["outcomes"][-1]["success"]=False
        last["study"]["rows"][-1]["success"]=False
        text=summary(runs)
        self.assertIn("prefix total 7",text)
        self.assertIn("across all cases — 3, 105",text)
        self.assertIn("changed neighbor across all cases — 104",text)
        self.assertIn("first 98 cases",text)
        self.assertIn("28/28",text)
