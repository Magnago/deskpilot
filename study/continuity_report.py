"""Audit three independent Windows controller trials on the same extended exercise."""
import argparse
import collections
import re
import json
from pathlib import Path

from circuit_report import ARMS, KINDS, compare, load_run, median, number, require


def audit(run):
    require(run["study"]["protocol"] == "Continuity-1" and run["planner"] == "Terra Medium",
            "Use the same real planner and continuity exercise")
    require(run["plannedMinutes"] == 30 and 1800 <= run["elapsedSeconds"] <= 2200,
            "Incomplete or over-time trial. Keep it in the failure log.")
    require(re.fullmatch(r"[A-F0-9]{64}", run["fixture"]), "Missing fixture digest")
    rows = run["study"]["rows"]
    require(len(rows) == len(run["outcomes"]) and len(rows) >= 14, "Incomplete attempts")
    for row, event in zip(rows, run["outcomes"]):
        require(event.get("editRetry") in (None, "key space", "key ctrl+z", "type"), "Unexpected study retry")
        require(event["calls"] > 0 and event["inference"] > 0, "No planner measurements")
        require(event["released"] is True and row["focusLoss"] == 0, "Release or focus violation")
        require(row["layout"] in ("standard", "alternate", "compact", "alternate compact"), "Bad layout")
        require(type(row["preserved"]) is bool and isinstance(row["route"], str) and row["route"],
                "Missing transition trace")
        for k in ("logTravel", "logStops", "longestGapMs"):
            require(number(row[k]), f"Unexpected {k}")
        for k in ("unlockDelayMs", "retained", "meanStepPx", "firstReadMs"):
            require(row[k] is None or number(row[k]), f"Unexpected {k}")
        if row["interrupted"]:
            require(row["kind"] == KINDS[-1] and row["retained"] and row["unlockDelayMs"],
                    "Missing interruption data")
    return run


def labels(runs):
    if runs[1]["pace"]=="Robot":
        return ("8.9.0 Humanized baseline", "Robot", "Human")
    return ARMS


def render(runs):
    require(len(runs) == 3, "Three arms required")
    for run in runs:
        audit(run)
    modes=[r["pace"] for r in runs]
    if modes==["Humanized","Robot","Humanized"]:
        require(re.fullmatch(r"[A-F0-9]{64}",runs[1].get("controllerBuild","")) and
                runs[1]["controllerBuild"]==runs[2].get("controllerBuild"),"Candidate binaries differ or are unverified")
        require(runs[0]["controller"]=="8.9.0.0" and
                runs[1]["controller"]==runs[2]["controller"]!="8.9.0.0","Wrong baseline or unmatched candidate versions")
    else:
        require(modes==["Humanized","Balanced","Humanized"], "Unexpected mode")
        require(runs[0]["controller"] == runs[1]["controller"] == "8.8.1.0" and
                runs[2]["controller"] != runs[0]["controller"], "Unexpected controller versions")
    require(len({r["fixture"] for r in runs}) == 1, "Mixed exercises")
    n = min(len(r["study"]["rows"]) for r in runs)
    require(len({tuple(x["layout"] for x in r["study"]["rows"][:n]) for r in runs}) == 1,
            "The matched layouts differ")
    lines = [compare(runs, 30, labels(runs)), "## Session continuity", "",
             "Each action trace collapses consecutive events of the same kind. A repeated successful route can be useful. Repetition alone carries no penalty. The gap is the median of the longest observed within-case gaps between clicks, scrolls and key presses. A single event has no measured gap. Model time overlaps perception and movement.", "",
             "| Mode | Version | Unique interruption routes / attempts | Amendments with intact surrounding text throughout | Log travel px | Scroll bursts | Longest gap ms |",
             "|---|---|---|---|---:|---:|---:|"]
    for label, run in zip(labels(runs), runs):
        rows = run["study"]["rows"][:n]
        resumes = [r["route"] for r in rows if r["interrupted"]]
        edits = [r["preserved"] for r in rows if r["kind"] == KINDS[5]]
        scroll = [r for r in rows if r["kind"] == KINDS[3]]
        gaps = [r for r in rows if r["longestGapMs"] > 0]
        lines.append(f"| {label} | {run['controller']} | {len(set(resumes))}/{len(resumes)} | "
                     f"{sum(edits)}/{len(edits)} | {median(scroll,'logTravel')} | {median(scroll,'logStops')} | "
                     f"{median(gaps,'longestGapMs')} |")
    lines += ["", "Scroll bursts are groups of observed log movements separated by at least 350 ms. The preservation check watches the prefix and suffix after each edit. An exact final result can still include a full rewrite.", "",
              "### Early, middle and late matched work", "",
              "Case groups use whole seven-case orders, with up to three consecutive orders per window. The columns report medians. Time to entry is measured from case presentation until field contact or printable input. It includes planning and search and cannot establish gaze or comprehension.", "",
              "| Mode | Cases | Correct | Case s | Model s | To entry ms | Cursor step px | Resume ms |",
              "|---|---|---:|---:|---:|---:|---:|---:|"]
    orders = n//7
    span = min(3, max(1, orders//3))
    for label, run in zip(labels(runs), runs):
        for first in sorted({0, (orders-span)//2, orders-span}):
            a, b = first*7, (first+span)*7
            rows = run["study"]["rows"][a:b]
            events = run["outcomes"][a:b]
            lines.append(f"| {label} | {a+1}–{b} | {sum(r['success'] for r in rows)}/{len(rows)} | "
                         f"{median(events,'seconds')} | {median(events,'inference')} | "
                         f"{median(rows,'firstReadMs')} | {median(rows,'meanStepPx')} | {median(rows,'resumeMs')} |")
    lines += ["", "### Recovery detail", ""]
    for label, run in zip(labels(runs), runs):
        interrupted = [x for x in run["study"]["rows"][:n] if x["interrupted"]]
        routes = collections.Counter(x["route"] for x in interrupted)
        lines += [f"**{label}**", ""]
        for route, count in routes.most_common():
            lines.append(f"- {count} × {route}")
        lines.append("")
    lines += ["### Additional study requests", "",
              "A refused editing operation remains blocked. When the same case is still active and all inputs are released, the harness may request one new inspection with the same limits. Times and call counts include that request.", ""]
    for label, run in zip(labels(runs),runs):
        retries = [f"case {event['index']} ({event['editRetry']})"
                   for event in run["outcomes"] if event.get("editRetry")]
        lines.append(f"- {label} - " + (", ".join(retries) or "none"))
    lines += ["", "Local samples only. Median case time includes final verification. Page telemetry and controller telemetry use different start and stop points. No human performance or observer ratings are inferred.", ""]
    return "\n".join(lines)


def dashboard(runs):
    render(runs)
    data=[]
    fields=dict(kind="kind",ok="success",interrupt="interrupted",clicks="clicks",wheel="wheelEvents",
                resume="resumeMs",first="firstActionMs",button="clickHoldMs",key="intervalMs",
                travel="pathPx",route="route",retained="retained",pause="unlockDelayMs",
                preserved="preserved",corrections="corrections")
    for label, run in zip(labels(runs), runs):
        rows=[]
        for row, event in zip(run["study"]["rows"],run["outcomes"]):
            rows.append(dict(s=event["seconds"],ai=event["inference"],retry=bool(event.get("editRetry")),
                             **{name:row[source] for name,source in fields.items()}))
        w,h,scale=run["study"]["viewport"]
        data.append(dict(label=label,version=run["controller"],seconds=run["elapsedSeconds"],
                         screen=f"{w} x {h} at {scale}x",calls=sum(e["calls"] for e in run["outcomes"]),
                         rows=rows))
    source=Path(__file__).with_name("ContinuityReport.html").read_text(encoding="utf-8-sig")
    return source.replace("@@PAYLOAD@@",json.dumps(data,allow_nan=False,separators=(",",":")).replace("<",r"\u003c"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", nargs=3, type=Path)
    parser.add_argument("-o", "--output", type=Path)
    parser.add_argument("--html", type=Path)
    parser.add_argument("--modes",action="store_true",help="Compare 8.9.0 Humanized, Robot and Human")
    args = parser.parse_args()
    trials = [load_run(f, p, "Continuity-1") for f, p in
              zip(args.files, ("Humanized", "Robot" if args.modes else "Balanced", "Humanized"))]
    result = render(trials)
    if args.html:
        args.html.write_text(dashboard(trials),encoding="utf-8")
    if args.output:
        args.output.write_text(result, encoding="utf-8")
    else:
        print(result)
