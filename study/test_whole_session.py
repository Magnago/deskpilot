"""Synthetic, temporary fixtures exercise the analysis only."""
import csv
import tempfile
import unittest
from pathlib import Path

from whole_session import MANIFEST, SOURCES, evaluate, manifest, prepare, read_panel


class PanelTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.csv = self.root / "sessions.csv"
        self.folder = self.root / "ballots"
        self.rows = [["C1","A",SOURCES[0],"P1",960,8,9,"yes","yes","na",0,0,0,0,0],
                     ["C2","A",SOURCES[1],"D1",990,8,9,"na","na","yes",0,0,0,0,0],
                     ["C3","A",SOURCES[2],"D2",970,7,9,"na","na","yes",0,0,0,0,0]]

    def write(self):
        with self.csv.open("w",newline="") as f:
            csv.writer(f).writerows([MANIFEST,*self.rows])
        return manifest(self.csv)

    def ballot_files(self, marks=(7,9,10)):
        self.clips=self.write()
        prepare(self.clips,3,self.folder)
        files=sorted(self.folder.glob("*.csv"))
        for path,mark in zip(files,marks):
            with path.open() as f:
                rows=list(csv.reader(f))
            self.assertNotIn("source",rows[0])
            self.assertEqual({r[1] for r in rows[1:]},set(self.clips))
            for r in rows[1:]:
                r[2:]=[str(mark)]*8
            with path.open("w",newline="") as f:
                csv.writer(f).writerows(rows)
        return files

    def test_qualified_panel_and_review(self):
        panel=read_panel(self.ballot_files(),self.clips)
        self.assertIn("Candidate threshold", "\n".join(evaluate(self.clips,panel,True)))
        self.assertIn("No qualifying","\n".join(evaluate(self.clips,panel)))
        panel.pop("R03")
        self.assertIn("No qualifying","\n".join(evaluate(self.clips,panel,True)))

    def test_unrounded_threshold(self):
        panel=read_panel(self.ballot_files((8,8.9999,10)),self.clips)
        self.assertIn("Below the 9/10","\n".join(evaluate(self.clips,panel,True)))

    def test_incomplete_and_duplicate_ballots(self):
        files=self.ballot_files()
        with self.assertRaises(ValueError):
            read_panel([*files,files[0]],self.clips)
        lines=files[0].read_text().splitlines()
        files[0].write_text("\n".join(lines[:-1]))
        with self.assertRaises(ValueError):
            read_panel(files,self.clips)

    def test_missing_evidence(self):
        self.assertIn("No qualifying","\n".join(evaluate({},{})))
        for index,column,bad in [(0,"consent","no"),(0,"recording_consent","no"),(1,"real_planner","no")]:
            with self.subTest(column=column):
                key=MANIFEST.index(column)
                old=self.rows[index][key]
                self.rows[index][key]=bad
                with self.assertRaises(ValueError):
                    self.write()
                self.rows[index][key]=old

    def test_high_ratings_cannot_override_accuracy_safety_or_matching(self):
        panel=read_panel(self.ballot_files(),self.clips)
        for column,value in [("completed",7),("seconds",899),("assigned",10),("match","B"),
                             ("duplicates",1),("privacy",1),("lost_work",1),("unintended",1),("stuck_keys",1)]:
            with self.subTest(column=column):
                row=self.clips["C2"]
                old=row[column]
                row[column]=value
                self.assertIn("No qualifying","\n".join(evaluate(self.clips,panel,True)))
                row[column]=old


if __name__=="__main__":
    unittest.main()
