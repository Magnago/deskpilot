import csv
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from compare import METRICS, WEIGHTS, aggregate, ratings, read_sample


class PilotTests(unittest.TestCase):
    def setUp(self):
        work = TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.path = Path(work.name)

    def sample(self, file, source="participant", width=1200):
        rows = [dict.fromkeys(METRICS, 0) | dict(task=n, success=n != 1, skipped=n == 1,
                    focusLoss=0, pastes=0, holdMs=None, elapsedMs=1234) for n in range(1, 7)]
        data = dict(protocol="DP-Lab-1", source=source, viewport=[width, 700, 1], rows=rows)
        if source == "agent":
            data = dict(study=data, pace="Humanized")
        path = self.path / file
        path.write_text(json.dumps(data))
        return path

    def test_matched(self):
        human = self.sample("sample.json")
        agent = self.sample("trial.json", "agent")
        lines = "\n".join(aggregate([human, agent]))
        self.assertIn("5/6 correct, 1 skipped", lines)
        self.assertNotIn("unavailable", lines)
        self.assertNotIn("Pointing | elapsedMs", lines)
        self.assertNotIn("holdMs", lines)

    def test_mismatch(self):
        lines = "\n".join(aggregate([self.sample("sample.json"), self.sample("trial.json", "agent", 999)]))
        self.assertEqual(lines.count("unavailable"), 2)

    def test_missing_data(self):
        path = self.sample("sample.json")
        obj = json.loads(path.read_text())
        obj["rows"].pop()
        path.write_text(json.dumps(obj))
        with self.assertRaises(ValueError):
            read_sample(path)

    def test_blind_sheet(self):
        self.assertEqual(sum(WEIGHTS.values()), 100)
        path = self.path / "sheet.csv"
        with path.open("w", newline="") as stream:
            write = csv.writer(stream).writerow
            write(["rater", "clip", "source", *WEIGHTS])
            write(["X", "A", "Humanized", *([4] * 8)])
            write(["X", "B", "Humanized", *([6] * 8)])
        self.assertIn("Humanized  5 (n=1)", "\n".join(ratings(path)))
        with path.open("a", newline="") as stream:
            csv.writer(stream).writerow(["X", "A", "Humanized", *([8] * 8)])
        with self.assertRaises(ValueError):
            ratings(path)


if __name__ == "__main__":
    unittest.main()
