"""Compare repeated task/layout pairs within complete Continuity-1 runs."""
from pathlib import Path
from statistics import median
import argparse
from circuit_report import load_run, KINDS, require, number
from continuity_report import audit, labels, render

LAYOUTS = ("standard", "alternate", "compact", "alternate compact")
CYCLE = len(KINDS) * len(LAYOUTS)


def pairs(run, common):
    """First cycle vs latest complete repeat of each cell within the common prefix."""
    audit(run)
    rows = run["study"]["rows"]
    require(2*CYCLE <= common <= len(rows), "Need two disjoint four-order blocks")
    grouped = {}
    for i, row in enumerate(rows):
        order, task = divmod(i, len(KINDS))
        key = row["kind"], row["layout"]
        require(key == (KINDS[task], LAYOUTS[(order + task) % len(LAYOUTS)]),
                f"Unexpected task or layout for case {i+1}")
        require(row["firstActionMs"] is not None and row["firstActionMs"] <= row["elapsedMs"] + 1,
                "Invalid first event")
        if row["interrupted"]:
            require(row["retained"] == (3, 7, 11, 5)[order % 4], "Unexpected interruption boundary")
            require(not row["success"] or number(row["resumeMs"]), "Missing recovery time")
        if i < common:
            grouped.setdefault(key, []).append(i)
    require(len(grouped) == CYCLE and all(len(v) >= 2 for v in grouped.values()), "Incomplete cycle")
    return [(v[0], v[-1]) for v in grouped.values()]


def delta(run, indices, field, source="page"):
    rows = run["study"]["rows"] if source=="page" else run["outcomes"]
    changes = [rows[b][field]-rows[a][field] for a,b in indices
               if rows[b][field] is not None and rows[a][field] is not None
               and (field != "longestGapMs" or (rows[b][field]>0 and rows[a][field]>0))]
    if not changes:
        return "—"
    return f"{round(median(changes),2) or 0:+.2f} ({len(changes)})"


def summary(runs):
    require(len(runs) in (1,3), "Provide either one full run or all three")
    if len(runs)==3:
        render(runs)
        require(runs[1]["pace"]=="Robot","Expected baseline, Robot and Human")
        require(len({tuple(r["study"]["viewport"]) for r in runs})==1,"Unequal viewports")
        names=labels(runs)
    else:
        names=[runs[0]["pace"]]
    common=min(len(r["outcomes"]) for r in runs)
    out=["# Repeated tasks on matching layouts", "",
         f"Each comparison uses the first {common} cases. The first and last 28 cases of that prefix each contain all seven tasks on all four layouts. Each early case is paired with its last repeat on the same layout. Values and search targets still vary. Trends cannot establish learning or fatigue.", "",
         "Signed changes are medians of late minus early differences. Parentheses give the number of pairs with both measurements. A zero gap can mean a single input and is omitted from gap changes. Time to first input includes any review of the preceding case. The largest gap is between page events within a case. It can include a disabled field. Request and model time overlap.", ""]
    for name,run in zip(names,runs):
        matched=pairs(run,common)
        rows=run["study"]["rows"]
        out += [f"## {name}", "",
                f"The full session had {sum(not row['success'] for row in rows)} incorrect filings in {len(rows)} cases. "
                f"Cases outside the matched prefix total {len(rows)-common}.", "",
                "| Task | Correct early / late | Request s | Model s | First input ms | Largest gap ms | Cursor step px |",
                "|---|---|---:|---:|---:|---:|---:|"]
        for kind in (*KINDS, "All"):
            group=[(a,b) for a,b in matched if kind=="All" or rows[a]["kind"]==kind]
            early,late=(sum(rows[p[i]]["success"] for p in group) for i in (0,1))
            values=[delta(run,group,k,"request") for k in ("seconds","inference")]
            values.extend(delta(run,group,k) for k in ("firstActionMs","longestGapMs","meanStepPx"))
            out.append(f"| {kind} | {early}/{len(group)} to {late}/{len(group)} | "+" | ".join(values)+" |")
        out += ["", "### Interrupted entries", "",
                "| Characters retained | Cases | Disabled ms | First printable key after unlock ms | Exact early / late |",
                "|---:|---|---|---|---|"]
        for a,b in matched:
            x,y=rows[a],rows[b]
            if x["kind"]!=KINDS[-1]:
                continue
            show=lambda key:" / ".join(str(r[key]) if r[key] is not None else "—" for r in (x,y))
            out.append(f"| {show('retained')} | {a+1} / {b+1} | {show('unlockDelayMs')} | {show('resumeMs')} | {show('success')} |")
        edits=[r for r in rows if r["kind"]==KINDS[5]]
        scroll=[r for r in rows if r["kind"]==KINDS[3]]
        out+=["",f"Across the entire session, {sum(r['preserved'] for r in edits)}/{len(edits)} amendments kept both neighboring strings throughout the edit. {sum(r['reversals']>0 for r in scroll)}/{len(scroll)} log lookups reversed direction at least once.", ""]
        for title,selected in [("Incorrect filings", [r for r in rows if not r["success"]]),
                               ("Amendments with a changed neighbor",[r for r in edits if not r["preserved"]]),
                               ("Repeated edit requests", [r for r,e in zip(rows,run["outcomes"]) if e.get("editRetry")])]:
            out.append(f"- {title} across all cases — "+(", ".join(str(r['task']) for r in selected) or "none"))
        out+=["", "### Five largest gaps between page inputs across the session", "",
               "| Case | Task | Layout | Gap ms | Disabled ms | Request s | Model s | Exact |",
               "|---:|---|---|---:|---:|---:|---:|---|"]
        for row in sorted((r for r in rows if r["longestGapMs"]>0),key=lambda r:-r["longestGapMs"])[:5]:
            e=run["outcomes"][row["task"]-1]
            out.append(f"| {row['task']} | {row['kind']} | {row['layout']} | {row['longestGapMs']} | "
                       f"{row['unlockDelayMs'] if row['interrupted'] else '—'} | {e['seconds']:.2f} | {e['inference']:.2f} | {row['success']} |")
        out.append("")
    return "\n".join(out)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runs",type=Path,nargs="+")
    parser.add_argument("--mode",choices=["Humanized","Robot"],default="Humanized",help="Expected pace for one run")
    parser.add_argument("-o",type=Path,required=True)
    args=parser.parse_args()
    modes=[args.mode] if len(args.runs)==1 else ["Humanized","Robot","Humanized"]
    require(len(args.runs)==len(modes),"Use one or three input files")
    data=[load_run(path,mode,"Continuity-1") for path,mode in zip(args.runs,modes)]
    args.o.write_text(summary(data),encoding="utf-8")
