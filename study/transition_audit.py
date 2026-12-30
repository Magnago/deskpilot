"""Pair Continuity logs and native page recordings. No planner calls or scoring."""
from pathlib import Path
from statistics import median
import argparse
import json
import re

def require(ok, reason):
    if not ok:
        raise ValueError(reason)

def typing_report(rows):
    if not any('typing' in r for r in rows):
        return []
    require(all('typing' in r for r in rows),'partial typing audit')
    lines=['','### Printable key timing','',
        'Only passages with at least 20 printable presses are shown. The full span runs from first to last printable keydown. Active timing excludes only the single interval crossing the instrumented interruption, including the disabled period and recovery. All other gaps remain. Rates use 12,000 times the number of intervals divided by elapsed milliseconds. They describe gross key throughput. Exactness is reported separately. A missing or unresolved interruption has no active estimate.','',
        '| Case | Exact | Presses | Full ms | Full WPM | Disabled ms | After unlock ms | Crossing ms | Active WPM | Active range ms | Active gaps ≤100 ms |',
        '|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|']
    for r in rows:
        n=r['letters']-1
        if n<19:continue
        m=r['typing']
        span,active,bridge=m['spanMs'],m['activeMs'],m['bridgeMs']
        paused=r.get('interrupted',False)
        resume=r.get('resumeMs')
        disabled=r.get('unlockDelayMs')
        require((bridge is None or bridge>=0) and span>=0 and active>=0 and abs(span-active-(bridge or 0))<=.16,'invalid typing span')
        require((bridge is not None)==(resume is not None),'missing interruption timing')
        if bridge is not None:
            require(paused and disabled is not None and min(disabled,resume)>=0 and
                    bridge+1.1>=disabled+resume,'invalid interruption timing')
        count=n-int(bridge is not None)
        low,high,short=m['shortestMs'],m['longestMs'],m['shortPairs']
        require(type(short) is int and 0<=short<=count and 0<=low<=high and
                (short==0 or low<=100) and (short==count or high>=100) and
                low-.11<=active/count<=high+.11,'invalid active intervals')
        measured=not paused or bridge is not None
        def rate(k,t):return f'{12000*k/t:.1f}' if t>0 else None
        fields=[r['task'],r['success'],n+1,span,rate(n,span),disabled,resume,bridge,
                rate(count,active) if measured else None,f'{low}–{high}' if measured else None,
                f'{short}/{count}' if measured else None]
        lines.append('| '+' | '.join('—' if x is None else str(x) for x in fields)+' |')
    return lines

def completion(log,event,times):
    """Attribute only a single request ending in a click. Include review fallback costs."""
    checked=times.get('form-review',[])
    confirmation=times.get('form-confirm',[])
    accepted=log.splitlines().count('Confirmed the proposed result against a stable post-click view.')
    # Each review occurs inside a measured decision. A decision can fail or
    # request more evidence without reaching a final local check.
    require(accepted<=len(confirmation)<=len(checked)<=len(times.get('form-click',[])) and
            all(checked.count(ms)<=times.get('review-model',[]).count(ms) and
                checked.count(ms)<=times.get('decision',[]).count(ms) for ms in set(checked)),
            'inconsistent form review timings')
    if event.get('editRetry') or log.count('Run   ·')!=1:return None
    stamps=list(re.finditer(r'(?m)^(\d+)\s+·\s+(\w+)[^\n·]*·\s+(\d+)[.,](\d\d) s\s*$',log))
    if not stamps or stamps[-1][2]!='click':return None
    last=stamps[-1]
    after=round(1000*event['seconds'])-(1000*int(last[3])+10*int(last[4]))
    require(after>=-5,'last click later than request')
    calls=len(re.findall(r'(?m)^Decision \d+\s+·',log[last.end():]))
    return dict(after=max(0,after),decisions=calls,proposed=len(checked),accepted=accepted,
                confirm_ms=sum(confirmation),review_ms=sum(checked))

def follow_up(log,row,event,times):
    """Command completions only. Never pair two attempts or an interrupted edit."""
    guarded=len(times.get('form-click',[]))
    if guarded:
        require(len(times.get('form-empty',[]))>=guarded and
                len(times.get('form-readback',[]))>=guarded*2,'incomplete form guard trace')
    if (row['kind'] not in ('Stock comparison','Cost calculation','Log research','Dispatch note')
            or not row['route'].endswith('field type file') or row.get('interrupted')
            or event.get('editRetry') or log.count('Run   ·')!=1 or 'Recheck   ·' in log):
        return None
    stamps=list(re.finditer(r'(?m)^(\d+)\s+·\s+(\w+)[^\n·]*·\s+(\d+)[.,](\d\d) s\s*$',log))
    if len(stamps)<3 or [m[2] for m in stamps[-3:]]!=['click','type','click']:return None
    if sum(m[2]=='type' for m in stamps)!=1:return None
    before,after=stamps[-2:]
    if int(before[1])+1!=int(after[1]):return None
    def ms(m):return 1000*int(m[3])+10*int(m[4])
    gap=ms(after)-ms(before)
    require(gap>=0,'backwards command time')
    extra=len(re.findall(r'(?m)^Decision \d+\s+·',log[before.end():after.start()]))
    require(not guarded or (guarded==1 and not extra),'unmatched form click')
    return dict(gap=gap,extra=extra,guarded=bool(guarded),checks=sum(times.get('form-readback',[])))

def records(path):
    path=Path(path)
    arm=json.loads(path.with_suffix('.json').read_text(encoding='utf-8-sig'))
    require(arm['planner']=='Terra Medium' and arm['study']['protocol']=='Continuity-1','unexpected protocol')
    require(re.fullmatch('[A-F0-9]{64}',arm['controllerBuild']), 'missing controller identity')
    log=path.with_suffix('.log').read_text(encoding='utf-8-sig')
    parts=re.split(r'(?m)^PASS  case (\d+) ready on local page', log)[1:]
    rows=arm['study']['rows']
    require(len(rows)==len(arm['outcomes'])==len(parts)//2 and rows, 'unmatched recordings')
    out=[]
    for row,event,(n,s) in zip(rows,arm['outcomes'],zip(parts[::2],parts[1::2])):
        index=row['task']
        require(index==int(n)==event['index']==len(out)+1, 'case mismatch')
        require(row['success']==event['success'] and row['trusted'] and event['released']
                and event['advanced'] and row['focusLoss']==0, 'outcome or delivery mismatch')
        require(f'case {n} advanced once, no stuck input' in s,'missing case close')
        times={}
        for t in re.findall(r'(?m)^Timing \(ms\).*$',s):
            for k,nums in re.findall(r'([\w-]+) \[([\d,]+)\]',t):
                times.setdefault(k,[]).extend(map(int,nums.split(',')))
        decisions=times.get('decision',[])
        require(len(decisions)==event['calls'] and len(times.get('post-model',[]))==len(decisions),
                f'case {n} has incomplete decision timings')
        dispatch=re.search(r'first dispatch (\d+) ms',s)
        require(dispatch is not None,'missing first dispatch')
        total=lambda k:sum(times.get(k,[]))
        require(total('review-model')<=sum(decisions),'review outside planner totals')
        # Identify the simple interruption sequence by logged actions. Other
        # plans stay in the report without inferred per-action attribution.
        stage=s.split("Recheck",1)
        refocus=(len(stage)==2 and stage[1].count('Entry interrupted after')==1
                 and re.search(r'(?m)^1\s+·\s+click\s+·',stage[0])
                 and re.search(r'(?m)^Decision 1\s+·\s+2 actions',stage[0])
                 and re.search(r'(?m)^Decision 2\s+·\s+3 actions',stage[1])
                 and 'Verified the existing insertion point. No End key needed.' in stage[1]
                 and re.search(r'(?m)^2\s+·\s+click\s+·',stage[1])
                 and re.search(r'(?m)^3\s+·\s+type \d+ chars',stage[1])
                 and len(times.get('entry-prepare',[]))==2
                 and len(times.get('click',[]))>=2 and len(decisions)>=2
                 and len(times.get('resume-exact',[]))==1 and not event.get('editRetry'))
        prepared=s.splitlines().count("Conditional suffix confirmed against the enabled editor.")
        discarded=sum(line.startswith("Discarded the conditional plan without input.") for line in s.splitlines())
        planned=times.get("return-planned",[])
        require(prepared==len(planned) and all(t in decisions for t in planned),
                f'case {n} unmatched conditional decision')
        if refocus and prepared:
            require(planned==[decisions[1]],f'case {n} conditional decision mismatch')
        out.append(dict(case=index,prepared=prepared,discarded=discarded,
            conditional_ms=sum(planned),ready_ms=total('return-ready'),kind=row['kind'],layout=row['layout'],exact=row['success'],
            follow=follow_up(s,row,event,times),completion=completion(s,event,times),
            first=row['firstActionMs'],dispatch=int(dispatch[1]),gap=row['longestGapMs'],
            case_s=event['seconds'],model_s=event['inference'],calls=len(decisions),
            review=total('review-model'),reviews=len(times.get('review-model',[])),
            post=total('post-model'),overlap=total('entry-overlap'),preparation=total('entry-prepare'),
            wait=total('entry-pause'),resumed=len(times.get('resume-exact',[])),route=row['route'],
            interrupted=row.get('interrupted',False),resume=row.get('resumeMs'),checked=bool(refocus),
            replan=decisions[1] if refocus else None,refocus=times['click'][1] if refocus else None,
            restart=times['entry-prepare'][1] if refocus else None,
            resume_credit=times.get('resume-overlap',[None])[0] if refocus else None))
    return arm,out

def report(paths):
    runs=[records(path) for path in paths]
    if len(runs)>1:
        base=runs[0][0]
        for arm,_ in runs[1:]:
            require(arm['controllerBuild']==base['controllerBuild'] and arm['fixture']==base['fixture']
                    and arm['study']['viewport']==base['study']['viewport'],'unmatched controller, viewport or fixture')
        for rows in zip(*(data for _,data in runs)):
            require(len({(r['kind'],r['layout']) for r in rows})==1,'unmatched layouts')
    common=min(len(data) for _,data in runs)
    lines=['# Transition timing | Continuity-1','',f'Matched first {common} cases. All recorded rows appear below.',
        'These measurements describe local planner trials. They cannot produce a human resemblance score.',
        '','| Mode | Exact | Median request s | Median model s | Review calls | Review ms | After model ms | Preparation overlap ms |',
        '|---|---:|---:|---:|---:|---:|---:|---:|']
    for arm,data in runs:
        a=data[:common]
        totals=lambda k:sum(r[k] for r in a)
        mid=lambda k:median(r[k] for r in a)
        lines.append(f"| {arm['pace']} | {totals('exact')}/{common} | {mid('case_s'):.2f} | {mid('model_s'):.2f} | {totals('reviews')} | {totals('review')} | {totals('post')} | {totals('overlap')} |")
    lines+=['','Review time is part of model time. After model measures the remaining wait after a reply until planning, reading, approach and validation have joined. Preparation overlap is the part of the sampled typing delay already covered by focus, input delivery and transition work. It is a controller measurement, not a measured improvement in end-to-end task time. Totals in milliseconds cover the matched cases.',
        '','The first page event is a press, wheel event or keydown. The page may start its timer during the previous request. Dispatch starts at the current request. Neither measures gaze. The largest gap excludes the wait for first input. Never add overlapping intervals.']
    for arm,data in runs:
        lines+=['',f"## {arm['pace']} | {len(data)} cases",'',f"Controller SHA256 {arm['controllerBuild']}",'',
                '| Case | Task | Exact | First page ms | Dispatch ms | Largest gap ms | Review ms | After model ms | Preparation overlap ms | Disabled check ms | Verified suffixes | Route |',
                '|---:|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|']
        for r in data:
            lines.append('| '+' | '.join(str(r[k]) for k in ('case','kind','exact','first','dispatch','gap','review','post','overlap','wait','resumed','route'))+' |')
        forms=[r for r in data if r['follow'] is not None]
        if forms:
            lines+=['','### Form completion','',
                'Elapsed time from the completion of a type command to the completion of its next click, rounded to 10 ms. It includes any intervening decision, movement and button hold. These are command receipts, not keydown times. The table covers matching uninterrupted form paths only. The readback cost is already included in elapsed time. A dash means the extra guard was not recorded. Outcomes and retries remain in the case table.','',
                '| Case | Task | Exact | Type to click ms | Intervening decisions | Guarded | Readback ms |',
                '|---:|---|---|---:|---:|---|---:|']
            for r in forms:
                f=r['follow']
                lines.append(f"| {r['case']} | {r['kind']} | {r['exact']} | {f['gap']} | {f['extra']} | {f['guarded']} | {f['checks'] if f['guarded'] else '—'} |")
        completed=[r for r in data if r['completion'] is not None]
        if completed:
            lines+=['','### After the last click','',
                'The request clock includes verification, model replies and cleanup. The final click receipt is rounded to 10 ms. Excludes retries across requests and cases ending in other actions. Decision counts use logged replies after the click. Proposals count new post-click model reviews of provisional form answers. Their duration is part of review time. A local check can reject a changed result.','',
                '| Case | Task | Exact | Remaining ms | Decisions | Proposals | Accepted | Proposal review ms | Local check ms |',
                '|---:|---|---|---:|---:|---:|---:|---:|---:|']
            for r in completed:
                f=r['completion']
                lines.append('| '+' | '.join(map(str,[r['case'],r['kind'],r['exact'],f['after'],f['decisions'],
                    f['proposed'],f['accepted'],f['review_ms'],f['confirm_ms']]))+' |')
        lines+=typing_report(arm['study']['rows'])
        paused=[r for r in data if r['interrupted']]
        if paused:
            lines+=['','### Return to typing', '',
                    'Resume measures time from the browser enabling the field until the first printable key. Decision, click and preparation timings are shown only for a directly logged refocus click, verified omission of End and exact suffix after a single initial typing attempt. Credit is the portion of typing preparation overlapped with other work. A dash indicates missing instrumentation or a different action sequence. Intervals can overlap.', '',
                    '| Case | Resume ms | Second decision ms | Refocus click ms | Remaining preparation ms | Resume credit ms |',
                    '|---:|---:|---:|---:|---:|---:|']
            for r in paused:
                lines.append('| '+' | '.join('—' if r[k] is None else str(r[k]) for k in
                              ('case','resume','replan','refocus','restart','resume_credit'))+' |')
            if any(r['prepared'] or r['discarded'] for r in paused):
                lines+=['','Conditional decisions can begin while the field is disabled. Their durations are part of overall model time. Do not subtract them from the time after unlock. Readiness covers the subsequent editor check and any remaining wait. Confirmed plans still require live input checks. Discarded plans contribute no typing.','',
                        '| Case | Confirmed plans | Discarded plans | Confirmed decision ms | Readiness ms |',
                        '|---:|---:|---:|---:|---:|']
                for r in paused:
                    lines.append('| '+' | '.join(str(r[k]) for k in
                                 ('case','prepared','discarded','conditional_ms','ready_ms'))+' |')
    return '\n'.join(lines)+'\n'

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stems',nargs='+',type=Path,help='paths without .json and .log')
    parser.add_argument('-o',type=Path,required=True)
    args=parser.parse_args()
    args.o.write_text(report(args.stems),encoding='utf-8')
