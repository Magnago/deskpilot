"""Check independent engineering reviews. This tool never assigns ratings or changes the goal."""
import argparse
import csv
from fractions import Fraction
from pathlib import Path
import re

MIN_MEAN = Fraction("9.5")
MIN_CATEGORY = Fraction("9.0")
AREAS = ("pointing", "drag", "editing", "reading", "transfers", "workflows",
         "session", "recovery", "transitions", "safety")


def assess(rows):
    if len(rows) != len(AREAS) or {r["area"] for r in rows} != set(AREAS):
        raise ValueError("Exactly one review of each of the ten categories is required")
    if len({r["source_sha256"] for r in rows}) != 1:
        raise ValueError("Do not mix builds")
    scores = {}
    for row in rows:
        area = row["area"]
        if not re.fullmatch(r"[a-fA-F0-9]{64}", row["source_sha256"]):
            raise ValueError("Identify the reviewed source archive")
        if row["mode"] != "Human" or row["independent"] != "yes":
            raise ValueError(f"Missing independent Human review for {area}")
        if not all(row[k].strip() for k in ("reviewer", "evidence", "limitations")):
            raise ValueError(f"Missing reviewer, evidence or limitations for {area}")
        if not re.fullmatch(r"(?:[0-9]|10)(?:\.[0-9]{1,12})?", row["score"]):
            raise ValueError(f"Expected decimal score for {area}")
        scores[area] = Fraction(row["score"])
        if scores[area] > 10:
            raise ValueError("Maximum score is 10")
    mean = sum(scores.values()) / 10
    low = [area for area in AREAS if scores[area] < MIN_CATEGORY]
    return mean, low, not low and mean >= MIN_MEAN


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("review", type=Path)
    args = parser.parse_args()
    try:
        with args.review.open(encoding="utf-8-sig", newline="") as f:
            mean, low, passed = assess(list(csv.DictReader(f)))
    except (ValueError, KeyError, AttributeError, TypeError) as exc:
        parser.error(str(exc))
    print("Exact mean", mean, "Minimum mean", MIN_MEAN, "Categories below", float(MIN_CATEGORY), low)
    print("Verify independence and evidence separately. Numeric criteria", "PASS" if passed else "FAIL")
    raise SystemExit(0 if passed else 1)
