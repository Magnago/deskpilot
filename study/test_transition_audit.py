import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from transition_audit import report, records

class TransitionAuditTests(unittest.TestCase):
    def setUp(self):
        folder=TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.p=Path(folder.name)/'human'
        self.arm=dict(planner='Terra Medium',controllerBuild='A'*64,fixture='B'*64,pace='Humanized',
            study=dict(protocol='Continuity-1',viewport=[1200,670,1.25],
                rows=[dict(task=1,kind='Amendment',layout='wide',trusted=True,success=True,focusLoss=0,
                    firstActionMs=5000,longestGapMs=1100,route='field type file')]),
            outcomes=[dict(index=1,success=True,released=True,advanced=True,seconds=9,inference=6,calls=2)])
        self.log='PASS  case 1 ready on local page\nRun first dispatch 2100 ms\nTiming (ms) decision [4800,1200] post-model [144,0] review-model [1200] entry-overlap [152,96]\nPASS  case 1 advanced once, no stuck input\n'
        self.save()
    def save(self):
        self.p.with_suffix('.json').write_text(json.dumps(self.arm))
        self.p.with_suffix('.log').write_text(self.log,encoding="utf-8")
    def test_reviews_and_overlaps(self):
        self.assertIn('| 1/1 | 9.00 | 6.00 | 1 | 1200 | 144 | 248 |',report([self.p]))
    def test_resumption_timing_attribution(self):
        self.arm["study"]["rows"][0].update(interrupted=True,resumeMs=2335)
        self.log=self.log.replace("Run first", "Decision 1 · 2 actions\n1 · click · 1 s\n"
            "Recheck · Entry interrupted after 3\nDecision 2 · 3 actions\n2 · click · 2 s\n"
            "Verified the existing insertion point. No End key needed.\n3 · type 4 chars\nRun first")
        self.log=self.log.replace("decision [","entry-prepare [50,173] click [321,453] resume-exact [835] resume-overlap [205] decision [")
        self.save()
        self.assertIn("| 1 | 2335 | 1200 | 453 | 173 | 205 |",report([self.p]))
        self.log=self.log.replace("Decision 2 · 3","Decision 2 · 4")
        self.save()
        self.assertIn("| 1 | 2335 | — | — | — | — |",report([self.p]))
    def test_conditional_decision_spans_unlock(self):
        self.arm["study"]["rows"][0].update(interrupted=True,resumeMs=850)
        self.log=self.log.replace("Run first","Conditional suffix confirmed against the enabled editor.\nRun first")
        self.log=self.log.replace("decision [","return-planned [1200] return-ready [19] decision [")
        self.save()
        self.assertIn("| 1 | 1 | 0 | 1200 | 19 |",report([self.p]))
        self.log=self.log.replace("return-planned [1200]","return-planned [1201]")
        self.save()
        with self.assertRaisesRegex(ValueError,"unmatched conditional decision"):records(self.p)
    def test_discarded_plan_is_separate(self):
        self.arm["study"]["rows"][0].update(interrupted=True,resumeMs=5200)
        self.log=self.log.replace("Run first","Discarded the conditional plan without input. Inspect a fresh view.\nRun first")
        self.save()
        self.assertIn("| 1 | 0 | 1 | 0 | 0 |",report([self.p]))
    def test_form_timings(self):
        self.arm['study']['rows'][0]['kind']='Stock comparison'
        self.log=self.log.replace("Run first","1   ·   click    ·   1.20 s\n2   ·   type 3 chars   ·   1.83 s\n"
            "3   ·   click    ·   2.49 s\nRun   ·   first").replace("decision [","form-empty [3] form-readback [4,8] form-click [508] decision [")
        self.save()
        self.assertIn('| Stock comparison | True | 660 | 0 | True | 12 |',report([self.p]))
        self.log=self.log.replace('4,8','4')
        self.save()
        with self.assertRaisesRegex(ValueError,'incomplete form'):records(self.p)
        self.log=self.log.replace("form-click [508] ","").replace("3   ·   click","Decision 2   ·   1 actions\n3   ·   click")
        self.save()
        self.assertIn('| Stock comparison | True | 660 | 1 | False | — |',report([self.p]))
        self.log=self.log.replace('Decision 2','Recheck   ·   Lost focus\nDecision 2')
        self.save()
        self.assertNotIn('### Form completion',report([self.p]))
    def test_post_click_confirmation(self):
        self.log=self.log.replace("Run first","3   ·   click    ·   4.25 s\nDecision 2   ·   1 actions\n"
            "Confirmed the proposed result against a stable post-click view.\nRun   ·   first").replace(
            "decision [","form-empty [6] form-readback [8,8] form-click [210] form-review [1200] form-confirm [170] decision [")
        self.save()
        self.assertIn('| 4750 | 1 | 1 | 1 | 1200 | 170 |',report([self.p]))
        self.log=self.log.replace("form-confirm [170]","")
        self.save()
        with self.assertRaisesRegex(ValueError,'form review timings'):records(self.p)
    def test_post_click_clock(self):
        self.log=self.log.replace("Run first","1   ·   click    ·   9.01 s\nRun   ·   first")
        self.save()
        with self.assertRaisesRegex(ValueError,'later than request'):records(self.p)
        self.arm["outcomes"][0]["editRetry"]="key space"
        self.save()
        self.assertNotIn('### After the last click',report([self.p]))
    def test_full_span_includes_recovery(self):
        row=self.arm['study']['rows'][0]
        row.update(letters=22,interrupted=True,unlockDelayMs=1000,resumeMs=2000,
            typing=dict(spanMs=5000,activeMs=2000,bridgeMs=3000,shortestMs=60,
                        longestMs=160,shortPairs=13))
        self.save()
        self.assertIn('| 22 | 5000 | 50.4 | 1000 | 2000 | 3000 | 120.0 | 60–160 | 13/20 |',report([self.p]))
        row['typing']['bridgeMs']=2900
        self.save()
        with self.assertRaisesRegex(ValueError,'typing span'):report([self.p])
        row['typing']['spanMs']=4900
        self.save()
        with self.assertRaisesRegex(ValueError,'interruption timing'):report([self.p])
    def test_uninterrupted_and_incomplete(self):
        row=self.arm['study']['rows'][0]
        row.update(letters=21,typing=dict(spanMs=3000,activeMs=3000,bridgeMs=None,
            shortestMs=90,longestMs=310,shortPairs=3))
        self.save()
        self.assertIn('| 21 | 3000 | 80.0 | — | — | — | 80.0 | 90–310 | 3/20 |',report([self.p]))
        row['interrupted']=True
        self.save()
        self.assertIn('| 21 | 3000 | 80.0 | — | — | — | — | — | — |',report([self.p]))
    def test_no_fast_gaps_with_slow_minimum(self):
        self.arm['study']['rows'][0].update(letters=21,typing=dict(spanMs=3000,
            activeMs=3000,bridgeMs=None,shortestMs=120,longestMs=230,shortPairs=5))
        self.save()
        with self.assertRaisesRegex(ValueError,'active intervals'):report([self.p])
    def test_keep_errors(self):
        self.arm['outcomes'][0]['success']=self.arm['study']['rows'][0]['success']=False
        self.save()
        self.assertIn('0/1',report([self.p]))
    def test_missing_timings(self):
        self.log=self.log.replace('post-model [144,0]','')
        self.save()
        with self.assertRaises(ValueError):records(self.p)
    def test_mismatched_build(self):
        previous=self.p
        self.p=self.p.parent/'robot'
        self.arm['controllerBuild']='D'*64
        self.save()
        with self.assertRaises(ValueError):report([previous,self.p])
    def test_release(self):
        self.arm['outcomes'][0]['released']=False
        self.save()
        with self.assertRaises(ValueError):records(self.p)
