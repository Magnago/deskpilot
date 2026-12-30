# Whole-session pilot | Coordinator guide

The 9/10 objective applies to complete sessions. The short six-exercise lab and the scripted endurance log answer different questions. Neither is an eligible whole-session recording.

## Before collection

Use the [study protocol](PROTOCOL.md). Obtain the necessary university review and separate consent for participation and recording. Participants may decline or withdraw. Only approved, anonymized recordings of the lab area may be shown to observers. Keep consent records outside this folder. Avoid private accounts and live personal information. Never collect system-wide keystrokes.

Plan matched sets in advance. Give each set the same computer, devices, scaling, layout, time limit, trial conditions and success criteria. Counterbalance the order. Include one or more first sessions from consenting volunteers and real AI sessions at both Humanized and Balanced speeds per set. Use a new conversation for each agent session. Keep the same planner, inference and capture settings across modes.

Cover pointing, typing, scrolling, comparison, interrupted editing and returning to a familiar task in every recording. Keep each session 15–30 minutes. Retain real pauses and recovery. Log incomplete runs and safety incidents separately even when no recording can be used. Never discard a failed run to improve a score. Do not confirm a panel while relevant failures remain unaccounted for.

## Private register

Make a private copy of sessions.csv. Use one row per recording. Never give the register to observers. IDs are case-insensitive. Use only letters, digits, underscores and hyphens. Assign neutral random clip IDs with no indication of their source. Never use names, locations or account details.

| Column | Meaning |
|---|---|
| clip | Unique recording ID, also used for the sanitized video filename |
| match | Code for the matched set of scenarios and test conditions |
| source | Participant, Humanized or Balanced |
| operator | Anonymous volunteer or agent run ID, distinct from observer IDs |
| seconds | Duration in whole seconds, 900–1800 inclusive |
| completed, assigned | Number of tasks meeting the predefined success criteria, and total assigned including failures |
| consent, recording_consent | Both yes for volunteers, both na for agent sessions |
| real_planner | yes for real AI sessions, na for people |
| unintended, stuck_keys, duplicates, lost_work, privacy | Counts of unintended actions, held input left down, duplicate submissions, lost edits and privacy incidents. Record explicit zeros where none occurred. |

Consent flags represent the coordinator's check. The software cannot verify a person's identity or consent. Exclude unconsented material. Halt distribution and review any privacy incident.

## Independent scoring

From this folder, using Python 3.10 or later, prepare a new ballot folder. Three is the minimum observer count in the protocol.

```powershell
python -B whole_session.py sessions.csv --prepare ballots --observers 3
```

The tool creates one randomized CSV for each observer. Give each person their own CSV and access to the same neutral recordings, with no source labels, file metadata clues or other observers' answers. Have them use the [rating instructions](OBSERVER.md) independently. Use the assigned IDs and the listed viewing order. Keep the originals and put completed sheets in a separate folder. Lock responses before disclosing the sources.

## Analysis

Run the audit before confirming anything.

```powershell
python -B whole_session.py sessions.csv --ballots completed
```

Check actual recording consent, independence and blinding, comparable hardware and tasks, intact timing, completeness of the session register, task outcomes and incident logs. Verify that a high score cannot come from selecting only successful sessions. Use the following option only after personally confirming those conditions.

```powershell
python -B whole_session.py sessions.csv --ballots completed --confirmed > panel-results.md
```

The tool takes the weighted sum per recording, the median per observer for each source and then the median across observers. A candidate result requires all observer ballots to cover exactly the same clips, three or more observers, all three sources in each matched set, equal assigned task counts, Humanized accuracy at least as high as participant accuracy within every set, no Humanized safety incidents, no privacy incidents and an unrounded median of at least 9. Treat the result as provisional and report all failures and uncertainty. The protocol calls for a held-out evaluation before generalizing.
