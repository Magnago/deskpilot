import unittest
from score_gate import AREAS, assess


class ReviewTests(unittest.TestCase):
    def setUp(self):
        self.rows = [dict(area=name, mode="Human", score="9.5", reviewer="test", independent="yes",
                          evidence="test", limitations="test", source_sha256="a"*64) for name in AREAS]

    def test_no_rounding(self):
        self.assertTrue(assess(self.rows)[2])
        self.rows[0]["score"] = "9.499999999999"
        self.assertFalse(assess(self.rows)[2])

    def test_floor(self):
        for row in self.rows:
            row["score"] = "10"
        self.rows[0]["score"] = "8.999999999999"
        self.assertEqual(assess(self.rows)[1:], (["pointing"], False))
        self.rows[0]["score"] = "9.0"
        self.assertTrue(assess(self.rows)[2])

    def test_both_thresholds_inclusive(self):
        self.rows[0]["score"] = "9.0"
        self.rows[1]["score"] = "10"
        self.assertEqual(assess(self.rows), (9.5, [], True))
        self.rows[1]["score"] = "9.999999999999"
        self.assertEqual(assess(self.rows)[1:], ([], False))

    def test_previous_minimum_is_insufficient(self):
        self.assertEqual(assess([dict(row, score="9.0") for row in self.rows]), (9, [], False))

    def test_reject(self):
        for name, value in (("mode", "Robot"), ("area", "safety"), ("independent", "no"),
                            ("evidence", ""), ("reviewer", ""), ("score", "10.01"),
                            ("score", "NaN"), ("source_sha256", "b"*64)):
            with self.assertRaises(ValueError):
                assess([dict(self.rows[0], **{name:value})]+self.rows[1:])
        with self.assertRaises(ValueError):
            assess(self.rows[:-1])
