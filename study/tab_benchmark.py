"""Summarize anonymous volunteer and DeskPilot runs, without pooling task lengths."""
import csv
import math
import statistics
import sys
from collections import defaultdict


def summarize(rows):
    groups = defaultdict(list)
    for i, row in enumerate(rows, 2):
        mode, level = row["condition"], row["level"]
        seconds = float(row["first_check_seconds"])
        if (mode not in ("volunteer", "human_mode", "robot") or level not in ("short", "extended")
                or not math.isfinite(seconds) or seconds <= 0 or row["first_correct"] not in ("0", "1")):
            raise ValueError(f"Invalid result on line {i}")
        groups[level, mode].append((seconds, row["first_correct"] == "1"))
    for level in ("short", "extended"):
        for mode in ("volunteer", "human_mode", "robot"):
            runs = groups[level, mode]
            if not runs:
                yield f"{level} {mode} — no observations"
                continue
            correct = [t for t, ok in runs if ok]
            note = f"{level} {mode} — {len(correct)}/{len(runs)} correct on first check"
            if correct:
                note += (f", median {statistics.median(correct):.1f} s"
                         f", range {min(correct):.1f}–{max(correct):.1f} s")
            yield note


if __name__ == "__main__":
    with open(sys.argv[1], newline="", encoding="utf-8-sig") as source:
        for line in summarize(csv.DictReader(source)):
            print(line)
