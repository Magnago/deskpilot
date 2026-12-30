"""Compare anonymous DP-Lab-1 exports, and optionally summarize blinded ratings.
Run with Python 3.10+. No third-party packages, local files only.
"""
import argparse
import csv
import json
import math
from collections import defaultdict
from pathlib import Path
from statistics import median, quantiles

WEIGHTS = dict(mouse=15, keyboard=15, scroll=10, attention=15, planning=15,
               recovery=10, learning=10, continuity=10)
METRICS = ("elapsedMs", "firstActionMs", "moveMs", "pathPx", "clicks", "holdMs",
           "intervalMs", "overlapFraction", "corrections", "wheelEvents", "reversals", "resumeMs")
NAMES = ("Pointing", "Copying", "Comparison", "Reading", "Resuming", "New layout")


def read_sample(path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    sample = data.get("study", data)
    if sample.get("protocol") != "DP-Lab-1":
        raise ValueError(f"{path.name} has a different protocol")
    source = sample.get("source")
    group = data.get("pace") if source == "agent" else "Participant" if source == "participant" else None
    if group not in ("Participant", "Humanized", "Balanced"):
        raise ValueError(f"{path.name} has no valid comparison group")
    rows = sample.get("rows", [])
    if [r["task"] for r in rows] != list(range(1, 7)):
        raise ValueError(f"{path.name} is incomplete. Log the interruption separately.")
    for row in rows:
        if type(row["success"]) is not bool or type(row["skipped"]) is not bool:
            raise ValueError("Results must be boolean")
        for metric in (*METRICS, "focusLoss", "pastes"):
            val = row[metric]
            if val is None and metric in ("firstActionMs", "moveMs", "holdMs", "intervalMs", "overlapFraction", "resumeMs"):
                continue
            if type(val) not in (int, float) or not math.isfinite(val) or val < 0:
                raise ValueError(f"Invalid {metric} in {path.name}")
            if metric == "overlapFraction" and val > 1:
                raise ValueError("Overlap fraction exceeds one")
    size = sample["viewport"]
    if len(size) != 3 or not all(type(x) in (float, int) and 0 < x < 100000 for x in size):
        raise ValueError("Invalid viewport")
    return group, tuple(size), rows


def number(value):
    return f"{value:.3f}".rstrip("0").rstrip(".")


def spread(values):
    if not values:
        return "n/a"
    center = median(values)
    if len(values) < 4:
        return f"{number(center)} (n={len(values)})"
    low, _, high = quantiles(values, n=4, method="inclusive")
    return f"{number(center)} [{number(low)}, {number(high)}] (n={len(values)})"


def aggregate(files):
    cohorts = defaultdict(lambda: defaultdict(list))
    for path in files:
        group, size, rows = read_sample(path)
        cohorts[size][group].append(rows)
    out = ["# DeskPilot pilot results", "",
           "Timing entries show medians and, from four sessions, the middle 50% in brackets. "
           "All trials count toward accuracy. Timing summaries use successful tasks without paste or focus loss. "
           "Each file represents one session. Do not count repeat sessions as independent people.", ""]
    if not files:
        out.append("No measurement files supplied.")
    for size, groups in cohorts.items():
        out.extend([f"## Viewport {size[0]} × {size[1]} at scale {size[2]}", ""])
        for g, sessions in sorted(groups.items()):
            rows = [r for s in sessions for r in s]
            unit = "session" if len(sessions) == 1 else "sessions"
            out.append(f"- **{g}**  {len(sessions)} {unit}, {sum(r['success'] for r in rows)}/{len(rows)} correct, "
                       f"{sum(r['skipped'] for r in rows)} skipped, "
                       f"{sum(bool(r['focusLoss'] or r['pastes']) for r in rows)} with focus loss or paste.")
        if not groups.get("Participant") or not groups.get("Humanized"):
            out.extend(["", "**Matched human comparison unavailable for this viewport.**"])
        order = [g for g in ("Participant", "Humanized", "Balanced") if groups.get(g)]
        out.extend(["", "| Exercise | Measure | " + " | ".join(order) + " |",
                    "|" + "---|" * (2 + len(order))])
        for i, name in enumerate(NAMES):
            for field in METRICS:
                entries = []
                for g in order:
                    vals = [s[i][field] for s in groups[g] if s[i]["success"] and not s[i]["pastes"]
                            and not s[i]["focusLoss"] and s[i][field] is not None]
                    entries.append(spread(vals))
                if any(v != "n/a" for v in entries):
                    out.append(f"| {name} | {field} | " + " | ".join(entries) + " |")
        out.append("")
    out.append("First action time includes any planning delay. Pointer span includes pauses between movements. "
               "Neither measure directly measures eye gaze or comprehension.")
    return out


def ratings(path):
    # One row per rater and recording, joined to source only after scoring.
    by_rater = defaultdict(lambda: defaultdict(list))
    seen = set()
    sources = {}
    with path.open(encoding="utf-8-sig", newline="") as fh:
        for row in csv.DictReader(fh):
            rater, clip, group = (row[k].strip() for k in ("rater", "clip", "source"))
            if not rater or not clip or group not in ("Humanized", "Balanced", "Participant"):
                raise ValueError("Missing rater, clip or source")
            if (rater, clip) in seen or sources.setdefault(clip, group) != group:
                raise ValueError("Duplicate rating or conflicting source")
            seen.add((rater, clip))
            scores = [float(row[k]) for k in WEIGHTS]
            if not all(0 <= x <= 10 for x in scores):
                raise ValueError("Ratings must be finite and between 0 and 10")
            by_rater[group][rater].append(sum(x*w for x, w in zip(scores, WEIGHTS.values())) / 100)
    out = ["", "## Observer ratings", "", "Each observer contributes one median per group. "
           "Weights follow the study protocol. These descriptive scores alone cannot establish equivalence.", ""]
    for group in ("Participant", "Humanized", "Balanced"):
        values = [median(x) for x in by_rater[group].values()]
        out.append(f"- {group}  {spread(values)}")
    if not by_rater["Humanized"] or not by_rater["Participant"]:
        out.append("Missing human or agent ratings. No rating comparison is available.")
    return out


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sessions", type=Path, nargs="*")
    parser.add_argument("--ratings", type=Path)
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    paths = [p for item in args.sessions for p in (sorted(item.glob("*.json")) if item.is_dir() else [item])]
    if len({p.resolve() for p in paths}) != len(paths):
        parser.error("The same file was supplied more than once")
    report = aggregate(paths)
    if args.ratings:
        report.extend(ratings(args.ratings))
    else:
        report.extend(["", "**No blinded observer ratings supplied. No resemblance score assigned.**"])
    result = "\n".join(report) + "\n"
    if args.out:
        args.out.write_text(result, encoding="utf-8")
    else:
        print(result)


if __name__ == "__main__":
    main()
