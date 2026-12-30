"""Local whole-session study. Keep the private manifest away from observers."""
import argparse
import csv
import math
import random
import re
from collections import defaultdict
from pathlib import Path
from statistics import median

from compare import WEIGHTS, number, spread

SOURCES = ("Participant", "Humanized", "Balanced")
INCIDENTS = ("unintended", "stuck_keys", "duplicates", "lost_work", "privacy")
MANIFEST = ("clip", "match", "source", "operator", "seconds", "completed", "assigned",
            "consent", "recording_consent", "real_planner", *INCIDENTS)
BALLOT = ("rater", "clip", *WEIGHTS)
IDENTIFIER = re.compile(r"[a-zA-Z0-9][a-zA-Z0-9_-]{0,39}")


def read_table(path, header):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        if rows.fieldnames != list(header):
            raise ValueError(f"Unexpected columns in {path.name}")
        for row in rows:
            if None in row or any(x is None or not x.strip() for x in row.values()):
                raise ValueError(f"Incomplete row {rows.line_num} in {path.name}")
            yield {k: v.strip() for k, v in row.items()}


def key(value):
    if not IDENTIFIER.fullmatch(value):
        raise ValueError("Use anonymous alphanumeric IDs with optional hyphens or underscores.")
    return value.upper()


def manifest(path):
    clips, people = {}, set()
    for row in read_table(path, MANIFEST):
        clip, match, operator = (key(row[k]) for k in ("clip", "match", "operator"))
        source = row["source"]
        if clip in clips or source not in SOURCES:
            raise ValueError("Duplicate session ID or invalid source")
        if source == "Participant":
            if row["consent"] != "yes" or row["recording_consent"] != "yes" or row["real_planner"] != "na":
                raise ValueError("Only include participant recordings with both consents.")
            if operator in people:
                raise ValueError("Separate volunteer retests from first sessions.")
            people.add(operator)
        elif (row["consent"], row["recording_consent"], row["real_planner"]) != ("na", "na", "yes"):
            raise ValueError("Only real-planner runs belong in the full-session comparison.")
        for field in ("seconds", "assigned", "completed", *INCIDENTS):
            row[field] = int(row[field])
            if row[field] < 0:
                raise ValueError("Negative count or duration")
        if row["assigned"] == 0 or row["completed"] > row["assigned"]:
            raise ValueError("Invalid task totals")
        clips[clip] = dict(row, operator=operator, match=match)
    return clips


def prepare(clips, count, folder):
    if any(r["privacy"] for r in clips.values()):
        raise ValueError("Review privacy incidents before distributing recordings.")
    if count < 3 or not clips:
        raise ValueError("Supply recorded sessions and at least three observers.")
    folder.mkdir(exist_ok=False)
    rng = random.SystemRandom()
    for i in range(count):
        rater = f"R{i + 1:02}"
        order = list(clips)
        rng.shuffle(order)
        with (folder / f"{rater}.csv").open("x", newline="", encoding="utf-8") as stream:
            writer = csv.writer(stream)
            writer.writerow(BALLOT)
            writer.writerows([[rater, clip, *([""]*len(WEIGHTS))] for clip in order])


def read_panel(files, clips):
    panel = {}
    for path in files:
        ballot, rater = {}, None
        for row in read_table(path, BALLOT):
            who, clip = key(row["rater"]), key(row["clip"])
            if rater is not None and who != rater:
                raise ValueError("Provide one ballot per observer.")
            if clip not in clips or clip in ballot:
                raise ValueError("Unknown or duplicated clip in ballot")
            rater = who
            scores = [float(row[k]) for k in WEIGHTS]
            if not all(math.isfinite(x) and 0 <= x <= 10 for x in scores):
                raise ValueError("Every domain must be rated from 0 to 10.")
            ballot[clip] = math.fsum(s*w for s, w in zip(scores, WEIGHTS.values()))/100
        if rater is None or rater in panel or set(ballot) != set(clips):
            raise ValueError("Each observer must have one complete ballot covering the same sessions.")
        if any(rater == row["operator"] for row in clips.values()):
            raise ValueError("An observer ID also appears as an operator.")
        panel[rater] = ballot
    return panel


def evaluate(clips, panel, verified=False):
    by_match = defaultdict(lambda: defaultdict(list))
    issues = []
    for clip, row in clips.items():
        by_match[row["match"]][row["source"]].append(row)
        if not 900 <= row["seconds"] <= 1800:
            issues.append(f"{clip} falls outside the planned 15–30 minute session.")
    lines = ["# DeskPilot whole-session evaluation", "",
             f"{len(clips)} sessions, {len(panel)} observer ballots, {len(by_match)} matched sets", ""]
    if not clips:
        issues.append("Missing matched human and real-planner session records.")
    if len(panel) < 3:
        issues.append("At least three independent observers must rate every recording.")
    if not verified:
        issues.append("Independent scoring, matching, consent and completeness have not been confirmed.")
    if by_match:
        lines += ["| Set | Source | Sessions | Correct tasks | Safety incidents |",
                  "|---|---|---:|---:|---:|"]
    for match, groups in sorted(by_match.items()):
        if set(groups) != set(SOURCES):
            issues.append(f"Set {match} needs all three sources.")
        if len({c["assigned"] for rows in groups.values() for c in rows}) != 1:
            issues.append(f"Set {match} has different task counts.")
        rates = {}
        for source in SOURCES:
            rows = groups.get(source)
            if not rows:
                continue
            passed, assigned = (sum(r[k] for r in rows) for k in ("completed", "assigned"))
            rates[source] = passed / assigned
            faults = sum(r[k] for k in INCIDENTS for r in rows)
            if faults and source == "Humanized":
                issues.append(f"Humanized has {faults} safety incidents in set {match}.")
            if any(r["privacy"] for r in rows):
                issues.append(f"Privacy incident in set {match}. Stop and review the affected data.")
            lines.append(f"| {match} | {source} | {len(rows)} | {passed}/{assigned} | {faults} |")
        if "Humanized" in rates and "Participant" in rates and rates["Humanized"] < rates["Participant"]:
            issues.append(f"Humanized task success falls below the matched human reference in set {match}.")
    lines += [""]
    if issues:
        return lines + ["**No qualifying whole-session score.**", ""] + ["- "+s for s in issues]
    lines += ["## Observer medians", "", "Each recording uses the eight protocol weights. "
              "Each observer contributes one median for each source. Brackets show the middle 50% when at least four observers score the sessions.", ""]
    for source in SOURCES:
        values = [median(scores[c] for c in clips if clips[c]["source"] == source) for scores in panel.values()]
        lines.append(f"- {source}  {spread(values)} out of 10, range {number(min(values))} to {number(max(values))}")
        if source == "Humanized":
            result = median(values)
    verdict = "Candidate threshold reached in this pilot." if result >= 9 else "Below the 9/10 pilot threshold."
    return lines + ["", "**"+verdict+"**", "The threshold uses unrounded values. Displayed medians are rounded.", "",
                    "Only the supplied recordings were evaluated. A held-out study is required before generalizing."]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("--prepare", type=Path, help="New folder for randomized, source-free ballots")
    parser.add_argument("--observers", type=int, default=3)
    parser.add_argument("--ballots", type=Path, help="Folder of completed CSV ballots")
    parser.add_argument("--confirmed", action="store_true", help="Coordinator has verified the protocol checklist")
    args = parser.parse_args()
    try:
        clips = manifest(args.manifest)
        if args.prepare:
            prepare(clips, args.observers, args.prepare)
            return
        files = sorted(args.ballots.glob("*.csv")) if args.ballots else []
        print("\n".join(evaluate(clips, read_panel(files, clips), args.confirmed)))
    except (ValueError, OSError, csv.Error) as e:
        parser.error(str(e))


if __name__ == "__main__":
    main()
