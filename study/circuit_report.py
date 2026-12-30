"""Compare the DeskLab Windows runs. No participant or observer scoring."""
from pathlib import Path
import argparse
import json
import math
import statistics

KINDS = ("Route selection", "Stock comparison", "Cost calculation", "Log research",
         "Dispatch note", "Amendment", "Interrupted entry")
ARMS = ("Previous Humanized", "Balanced", "Candidate Humanized")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def number(value):
    return type(value) in (int, float) and math.isfinite(value) and value >= 0


def load_run(path, pace, protocol="DeskLab-1"):
    run = json.loads(Path(path).read_text(encoding="utf-8-sig"))
    require(run["pace"] == pace, f"{path} has the wrong mode")
    summary = run["study"]
    require(protocol in ("DeskLab-1", "Continuity-1") and summary["protocol"] == protocol, "Unexpected lab version")
    require(len(summary["viewport"]) == 3 and all(number(n) and n > 0 for n in summary["viewport"]),
            "Invalid viewport")
    require(number(run["elapsedSeconds"]), "Invalid runtime")
    rows = summary["rows"]
    events = run["outcomes"]
    require(0 < len(rows) <= (210 if protocol == "Continuity-1" else 84) and len(events) >= len(rows), "No aligned rows")
    for i, (row, event) in enumerate(zip(rows, events), 1):
        require(row["task"] == event["index"] == i and row["kind"] == KINDS[(i-1) % len(KINDS)],
                f"Out of order at {i}")
        require(type(row["success"]) is bool and row["success"] is event["success"] and
                event["advanced"] is True, f"Inconsistent result {i}")
        require(type(event["released"]) is bool and row["trusted"] is True and row["clicks"] > 0,
                f"No trusted interaction at {i}")
        require(all(number(event[k]) for k in ("seconds", "inference", "calls", "load", "layouts")),
                "Invalid controller metrics")
        for k in ("clicks", "pathPx", "moveSamples", "letters", "elapsedMs", "wheelEvents",
                  "reversals", "corrections", "focusLoss", "views"):
            require(number(row[k]), f"Invalid {k} at {i}")
        for k in ("resumeMs", "firstActionMs", "holdMs", "clickHoldMs", "intervalMs", "overlapFraction"):
            require(row[k] is None or number(row[k]), f"Invalid {k} at {i}")
        require(row["overlapFraction"] is None or row["overlapFraction"] <= 1, "Invalid overlap")
        require(row["kind"] != "Interrupted entry" or row["interrupted"] is True or not row["success"],
                "Missed interruption")
    require(number(sum(e["seconds"] for e in events)) and
            sum(e["seconds"] for e in events) <= run["elapsedSeconds"]+1,
            "Case duration exceeds elapsed time")
    return run


def median(rows, field):
    values = [r[field] for r in rows if r[field] is not None]
    return "—" if not values else f"{statistics.median(values):.2f}"


def block(rows):
    return sum(r["success"] for r in rows)


def compare(runs, minutes=15, labels=ARMS):
    require(len(runs) == 3, "Three arms required")
    require(len({tuple(run["study"]["viewport"]) for run in runs}) == 1, "Viewports differ")
    n = min(len(run["study"]["rows"]) for run in runs)
    require(n >= 7, "Insufficient data for one matched work order")
    lines = ["# DeskLab | Real planner and native Windows input", "",
             f"Matched prefix of {n} cases, including errors. Viewport {runs[0]['study']['viewport']} in CSS pixels and device scale. Each mode received the same brief and sample sequence.",
             "", "## All recorded work", "",
             f"| Condition | Exact / filed | Seconds | Filed per minute | ≥{minutes} min | Unreleased | Unfiled attempts |",
             "|---|---:|---:|---:|---|---:|---:|"]
    for name, run in zip(labels, runs):
        rows = run["study"]["rows"]
        events = run["outcomes"]
        seconds = run["elapsedSeconds"]
        lines.append(f"| {name} | {block(rows)}/{len(rows)} | {seconds:.1f} | {60*len(rows)/seconds:.2f} | "
                     f"{'yes' if seconds>=60*minutes else 'no'} | {sum(not e['released'] for e in events)} | {len(events)-len(rows)} |")
    lines += ["", "## Matched cases", "",
              "| Condition | Exact | Case s | Model s | First input ms | Travel px | Move samples | Click hold ms | Key hold ms | Key interval ms | Overlap fraction | Resume ms |",
              "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|"]
    for name, run in zip(labels, runs):
        rows, events = run["study"]["rows"][:n], run["outcomes"][:n]
        values = [median(events,"seconds"),median(events,"inference")]
        values += [median(rows,k) for k in ("firstActionMs","pathPx","moveSamples","clickHoldMs",
                                             "holdMs","intervalMs","overlapFraction","resumeMs")]
        lines.append(f"| {name} | {block(rows)}/{n} | " + " | ".join(values) + " |")
    lines += ["", "Values are medians over cases with measurements. Zero is a measurement. A dash means unavailable. Key statistics use printable keys and overlap records whether another key was held on keydown. Timing includes planning and checks. Model time overlaps other work. Travel accumulates between pointer samples inside the exercise area only.", "",
              "| Condition | Clicks | Wheel events | Reversals | Backspace/delete | Window blurs | Model calls |",
              "|---|---:|---:|---:|---:|---:|---:|"]
    for name, run in zip(labels, runs):
        rows, events = run["study"]["rows"][:n], run["outcomes"][:n]
        totals = [str(sum(row[k] for row in rows)) for k in ("clicks","wheelEvents","reversals","corrections","focusLoss")]
        lines.append(f"| {name} | " + " | ".join(totals) + f" | {sum(e['calls'] for e in events)} |")
    lines += ["", "## Exact outcomes and median case seconds", "",
              "| Work | " + " | ".join(labels) + " |", "|---|---:|---:|---:|"]
    for kind in KINDS:
        cells = []
        for run in runs:
            rows = run["study"]["rows"][:n]
            subset = [r for r in rows if r["kind"] == kind]
            durations = [e for e,r in zip(run["outcomes"],rows) if r["kind"] == kind]
            cells.append(f"{block(subset)}/{len(subset)} · {median(durations,'seconds')} s")
        lines.append(f"| {kind} | " + " | ".join(cells) + " |")
    lines += ["", "## Early and late work", "",
              "Each complete work order contains seven case types. The last comparison uses the last complete matched order. Samples, layout, model latency and action choices vary, so a timing difference cannot isolate fatigue or learning.", ""]
    for name,run in zip(labels,runs):
        rows = run["study"]["rows"]
        events = run["outcomes"][:(n//7)*7]
        failures = ", ".join(str(r["task"]) for r in rows if not r["success"]) or "none"
        drift = (f"First and last median seconds {median(events[:7],'seconds')} and {median(events[-7:],'seconds')}."
                 if len(events)>=14 else "Only one complete matched order.")
        lines.append(f"- {name}. {drift} Incorrect filed cases across the run — {failures}.")
    lines += ["", "This is an engineering comparison on repeated local exercises. It cannot produce a human resemblance score. See the run logs for incomplete or aborted attempts and the controller's recovery decisions."]
    return "\n".join(lines)+"\n"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for arm in ("previous","balanced","candidate"):
        parser.add_argument(arm,type=Path)
    parser.add_argument("-o","--output",type=Path)
    args = parser.parse_args()
    report = compare([load_run(file,pace) for file,pace in zip(
        (args.previous,args.balanced,args.candidate),("Humanized","Balanced","Humanized"))])
    if args.output:
        args.output.write_text(report,encoding="utf-8")
    else:
        print(report)
